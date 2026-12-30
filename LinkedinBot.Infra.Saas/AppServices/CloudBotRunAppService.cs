using System.Security.Cryptography;
using System.Text;
using LinkedinBot.Domain.Saas.Models;
using LinkedinBot.Domain.Saas.Repositories.Interfaces;
using LinkedinBot.Domain.Saas.Services.Interfaces;
using LinkedinBot.DTO.Exceptions;
using LinkedinBot.DTO.Models;
using LinkedinBot.Infra.AppServices;
using LinkedinBot.Infra.Interfaces.AppServices;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Microsoft.Playwright;

namespace LinkedinBot.Infra.Saas.AppServices;

/// <summary>
/// One cloud bot run for one of the current user's searches (Scoped, inside the job scope whose user is the run's
/// user). Reads the user's search, resume and LinkedIn session through the user-filtered services, opens an isolated
/// browser context (<see cref="IBrowserPoolAppService"/>) with the user's storage state and runs
/// <see cref="CloudBotCycleAppService"/> in a DI scope of its own, where <see cref="CloudRunContext"/> carries the user's
/// settings to the local LinkedIn services. After a completed cycle the refreshed LinkedIn cookies are stored again
/// (encrypted). The resume PDF is written to a private temporary folder for the Easy Apply upload and deleted at the end.
/// </summary>
public class CloudBotRunAppService : ICloudBotRunAppService
{
    internal const string RESUME_FILE_NAME = "resume.pdf";

    private readonly ISearchPreferenceRepository _searches;
    private readonly IResumeService _resumes;
    private readonly ILinkedInSessionService _sessions;
    private readonly ICurrentUserAccessor _currentUser;
    private readonly IBrowserPoolAppService _browsers;
    private readonly IServiceScopeFactory _scopes;
    private readonly CloudBrowserSettings _settings;
    private readonly BotQueueSettings _queue;
    private readonly ILogger<CloudBotRunAppService> _logger;
    private readonly ILinkedInAccessService _access;

    /// <summary>Share of the run timeout after which no more external jobs are started.</summary>
    private const double EXTERNAL_SEARCH_TIME_SHARE = 0.8;

    internal TimeProvider Clock { get; set; } = TimeProvider.System;

    /// <summary>Root of the per-run temporary folders (tests point it elsewhere).</summary>
    internal string TempRoot { get; set; } = Path.Combine(Path.GetTempPath(), "linkedinbot-cloud");

    public CloudBotRunAppService(
        ISearchPreferenceRepository searches,
        IResumeService resumes,
        ILinkedInSessionService sessions,
        ICurrentUserAccessor currentUser,
        IBrowserPoolAppService browsers,
        IServiceScopeFactory scopes,
        IOptions<CloudBrowserSettings> settings,
        IOptions<BotQueueSettings> queue,
        ILinkedInAccessService access,
        ILogger<CloudBotRunAppService> logger)
    {
        _access = access;
        _searches = searches;
        _resumes = resumes;
        _sessions = sessions;
        _currentUser = currentUser;
        _browsers = browsers;
        _scopes = scopes;
        _settings = settings.Value;
        _queue = queue.Value;
        _logger = logger;
    }

    public async Task<CloudBotRunResult> RunAsync(long searchPreferenceId, CancellationToken cancellationToken)
    {
        try
        {
            return await RunSearchAsync(searchPreferenceId, cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException && !ReferenceEquals(LogSafe.Of(ex), ex))
        {
            // The queue logs what leaves here: without the address of a verification page.
            throw LogSafe.Of(ex);
        }
    }

    private async Task<CloudBotRunResult> RunSearchAsync(long searchPreferenceId, CancellationToken cancellationToken)
    {
        // Counted from here: waiting for a free browser is part of the run's time.
        var externalDeadline = Clock.GetUtcNow() + TimeSpan.FromMinutes(_queue.RunTimeoutMinutes * EXTERNAL_SEARCH_TIME_SHARE);
        var userId = _currentUser.UserId;
        if (userId <= 0)
            throw new InvalidOperationException("The cloud bot run needs the job's user to be set.");

        // User-filtered: another user's search reads as missing.
        var search = await _searches.GetByIdAsync(searchPreferenceId);
        if (search is null || !search.Enabled)
            return CloudBotRunResult.Skip(BotRun.REASON_SEARCH_UNAVAILABLE);

        var resumeMarkdown = await GetResumeMarkdownAsync();
        if (string.IsNullOrWhiteSpace(resumeMarkdown))
            return CloudBotRunResult.Skip(BotRun.REASON_NO_RESUME);

        // The version goes first: if the user changes the session between this read and the cookies, the version is
        // older than the cookies and the refreshed ones are discarded at the end, never the other way round.
        var sessionVersion = await _sessions.GetVersionAsync();
        var storageState = await _sessions.GetStorageStateAsync();
        var credentials = await _sessions.GetCredentialsAsync();
        if (storageState is null && credentials is null)
            return CloudBotRunResult.Skip(BotRun.REASON_NO_LINKEDIN_SESSION);

        var runFolder = Path.Combine(TempRoot, Guid.NewGuid().ToString("N"));
        try
        {
            var resumePdfPath = await WriteResumePdfAsync(runFolder, cancellationToken);

            await using var browser = await _browsers.AcquireAsync(userId, storageState, cancellationToken);
            using var runToken = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, browser.Closed);

            CloudBotRunResult result;
            try
            {
                await using var scope = _scopes.CreateAsyncScope();
                scope.ServiceProvider.GetRequiredService<ICurrentUserContext>().SetUser(userId);
                var run = scope.ServiceProvider.GetRequiredService<CloudRunContext>();
                run.Configure(search, resumeMarkdown, credentials, resumePdfPath, _settings, externalDeadline, Clock);

                var cycle = scope.ServiceProvider.GetRequiredService<CloudBotCycleAppService>();
                try
                {
                    result = await cycle.RunAsync(browser.Page, search, runToken.Token);
                }
                finally
                {
                    // Even if the run fails or loses the access later: it was not one more unconfirmed run.
                    if (run.AccessConfirmed)
                        await ResetUnconfirmedQuietlyAsync(sessionVersion);
                }
            }
            catch (Exception ex) when (runToken.IsCancellationRequested)
            {
                // Closing the context aborts the pending Playwright call ("target closed").
                // RunAsync lets cancellations through as they are, so the inner exception is cleaned here.
                if (cancellationToken.IsCancellationRequested)
                    throw ex as OperationCanceledException
                        ?? new OperationCanceledException("The run was cancelled (timeout or shutdown).", LogSafe.Of(ex), cancellationToken);

                // Closed by the watchdog (stuck) or a browser crash: a failed attempt, retried by the queue.
                throw new InvalidOperationException("The browser context was closed before the run finished.", ex);
            }

            // The cookies of a session LinkedIn ended are never kept.
            if (result.LostAccess is { } lost)
                return CloudBotRunResult.Skip((await _access.ReportAsync(lost, sessionVersion))!);

            if (result.SkipReason is null)
                await KeepRefreshedSessionAsync(browser, sessionVersion);
            return result;
        }
        finally
        {
            DeleteQuietly(runFolder);
        }
    }

    private async Task ResetUnconfirmedQuietlyAsync(LinkedInSessionVersion? sessionVersion)
    {
        try
        {
            await _access.ReportAsync(LinkedInAccess.Confirmed, sessionVersion);
        }
        catch (Exception ex)
        {
            _logger.LogWarning("Could not reset the unconfirmed runs ({ExceptionType}).", ex.GetType().Name);
        }
    }

    private async Task<string?> GetResumeMarkdownAsync()
    {
        try
        {
            return (await _resumes.GetAsync()).Markdown;
        }
        catch (NotFoundException)
        {
            return null;
        }
    }

    /// <summary>
    /// The user's PDF (decrypted) in a folder only this process can read, for the Easy Apply upload. Without it the run
    /// still goes on (forms that require a resume are not completed).
    /// </summary>
    private async Task<string?> WriteResumePdfAsync(string runFolder, CancellationToken cancellationToken)
    {
        try
        {
            var file = await _resumes.OpenFileAsync(cancellationToken);
            await using (file.Content)
            {
                if (OperatingSystem.IsWindows())
                    Directory.CreateDirectory(runFolder);
                else
                    Directory.CreateDirectory(runFolder, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);

                var path = Path.Combine(runFolder, RESUME_FILE_NAME);
                var options = new FileStreamOptions { Mode = FileMode.CreateNew, Access = FileAccess.Write };
                if (!OperatingSystem.IsWindows())
                    options.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;

                await using var output = new FileStream(path, options);
                await file.Content.CopyToAsync(output, cancellationToken);
                return path;
            }
        }
        catch (Exception ex) when (ex is AppException or IOException or UnauthorizedAccessException or CryptographicException)
        {
            // Never the message: it can carry the file name or decryption details.
            _logger.LogWarning("Resume PDF unavailable for this run ({ExceptionType}): Easy Apply uploads are off.", ex.GetType().Name);
            return null;
        }
    }

    /// <summary>
    /// LinkedIn refreshes cookies while browsing; keep them (encrypted) so the session lasts longer, but only if the
    /// session is still the one the run started with: a session the user disconnected, replaced or edited during the
    /// run is never recreated or overwritten. Discarding the cookies does not change the run's result.
    /// </summary>
    private async Task KeepRefreshedSessionAsync(IBrowserSession browser, LinkedInSessionVersion? sessionVersion)
    {
        if (sessionVersion is null)
            return;

        try
        {
            var json = await browser.ExportStorageStateAsync();
            await using var content = new MemoryStream(Encoding.UTF8.GetBytes(json), writable: false);
            await _sessions.TryRefreshStorageStateAsync(sessionVersion, content);
        }
        catch (Exception ex) when (ex is AppException or PlaywrightException)
        {
            _logger.LogWarning("Could not keep the refreshed LinkedIn session ({ExceptionType}).", ex.GetType().Name);
        }
    }

    private void DeleteQuietly(string folder)
    {
        try
        {
            if (Directory.Exists(folder))
                Directory.Delete(folder, recursive: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _logger.LogWarning("Could not delete the run's temporary folder ({ExceptionType}).", ex.GetType().Name);
        }
    }
}
