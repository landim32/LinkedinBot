using System.Text.Json;
using LinkedinBot.Application;
using LinkedinBot.Domain.Services.Interfaces;
using LinkedinBot.DTO.Models;
using LinkedinBot.Infra.Interfaces.AppServices;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using Microsoft.Playwright;
using Serilog;

Log.Logger = new LoggerConfiguration()
    .WriteTo.Console()
    .CreateBootstrapLogger();

using var cts = new CancellationTokenSource();

Console.CancelKeyPress += (_, e) =>
{
    e.Cancel = true;
    Log.Information("Ctrl+C detected. Finishing current cycle and shutting down...");
    cts.Cancel();
};

var sessionResults = new List<ApplicationResult>();
var sessionStartedAt = DateTime.UtcNow;

try
{
    Log.Information("=== LinkedIn Easy Apply Bot ===");
    Log.Information("Press Ctrl+C to stop gracefully.");

    var host = Host.CreateDefaultBuilder(args)
        .UseSerilog((context, services, loggerConfig) =>
        {
            loggerConfig.ReadFrom.Configuration(context.Configuration);
        })
        .ConfigureServices((context, services) =>
        {
            services.RegisterServices(context.Configuration);
        })
        .Build();

    using var scope = host.Services.CreateScope();
    var provider = scope.ServiceProvider;

    var browserService = provider.GetRequiredService<IBrowserAppService>();
    var authService = provider.GetRequiredService<ILinkedInAuthAppService>();
    var searchService = provider.GetRequiredService<ILinkedInSearchAppService>();
    var applyService = provider.GetRequiredService<ILinkedInApplyAppService>();
    var analyzerService = provider.GetRequiredService<IJobAnalyzerService>();
    var historyService = provider.GetRequiredService<IJobHistoryAppService>();
    var externalApplyService = provider.GetRequiredService<IExternalApplyAppService>();
    var routingService = provider.GetRequiredService<IJobRoutingService>();
    var settings = provider.GetRequiredService<IOptions<JobSearchSettings>>().Value;
    var browserSettings = provider.GetRequiredService<IOptions<BrowserSettings>>().Value;

    // Validated at startup by Initializer; parse leniently here.
    var applicationMode = Enum.TryParse<ApplicationMode>(settings.ApplicationMode, ignoreCase: true, out var parsedMode)
        ? parsedMode
        : ApplicationMode.EasyApplyOnly;

    Log.Information("Application mode: {Mode} (max open tabs: {MaxTabs})",
        applicationMode, browserSettings.MaxOpenTabs);

    // 1. Initialize browser and load history
    await browserService.InitializeAsync();
    var page = await browserService.GetPageAsync();
    await historyService.LoadAsync();

    // 2. Ensure logged in
    await authService.EnsureLoggedInAsync(page);

    var cycleNumber = 0;

    // 3. Main loop
    while (!cts.Token.IsCancellationRequested)
    {
        cycleNumber++;
        Log.Information("");
        Log.Information("========== CYCLE {Cycle} ==========", cycleNumber);

        try
        {
            // 3a. Re-check login (session may expire in long runs)
            if (cycleNumber > 1)
            {
                await authService.EnsureLoggedInAsync(page);
            }

            // 3b. Search and collect jobs
            var allJobs = await searchService.CollectJobsAsync(page);
            Log.Information("Found {Count} jobs matching search criteria.", allJobs.Count);

            // 3c. Filter out already-analyzed jobs
            var newJobs = allJobs.Where(j => !historyService.IsJobAnalyzed(j.JobUrl)).ToList();
            Log.Information("{New} new jobs to analyze (skipped {Skipped} already analyzed).",
                newJobs.Count, allJobs.Count - newJobs.Count);

            if (newJobs.Count == 0)
            {
                Log.Information("No new jobs found this cycle.");
                PrintCycleSummary(cycleNumber, [], allJobs.Count);
                await WaitForNextCycle(settings.SearchIntervalMinutes, cts.Token);
                continue;
            }

            // 3d. Process each new job
            var cycleResults = new List<ApplicationResult>();
            var appliedCount = sessionResults.Count(r =>
                r.Status == ApplicationStatus.Applied
                || r.Status == ApplicationStatus.PreparedExternally);

            foreach (var job in newJobs)
            {
                if (cts.Token.IsCancellationRequested)
                {
                    Log.Information("Shutdown requested. Finishing current cycle...");
                    break;
                }

                if (appliedCount >= settings.MaxApplicationsPerRun)
                {
                    Log.Information("Reached max applications per run ({Max}). Waiting for next cycle.",
                        settings.MaxApplicationsPerRun);
                    break;
                }

                try
                {
                    Log.Information("--- Processing: {Title} at {Company} ---", job.Title, job.Company);

                    // Analyze compatibility with ChatGPT
                    var (shouldApply, compatibility) = await analyzerService.EvaluateJobAsync(job);

                    if (!shouldApply)
                    {
                        var result = new ApplicationResult
                        {
                            Job = job,
                            Status = ApplicationStatus.Incompatible,
                            Reason = compatibility.Reasoning
                        };
                        cycleResults.Add(result);
                        sessionResults.Add(result);
                        Log.Information("Skipped (incompatible): {Reason}", compatibility.Reasoning);

                        await historyService.SaveJobResultAsync(ToHistoryEntry(job, result, compatibility));
                        await searchService.DismissJobAsync(page, job.JobUrl);
                        continue;
                    }

                    // Decide what to do with this posting, given the active mode
                    var route = routingService.Route(applicationMode, job.Kind);

                    if (route.Action == RouteAction.Skip)
                    {
                        var result = new ApplicationResult
                        {
                            Job = job,
                            Status = ApplicationStatus.Skipped,
                            Reason = route.Reason
                        };
                        cycleResults.Add(result);
                        sessionResults.Add(result);
                        Log.Information("Skipped: {Reason}", route.Reason);

                        await historyService.SaveJobResultAsync(ToHistoryEntry(job, result, compatibility));
                        continue;
                    }

                    if (route.Action == RouteAction.PrepareExternal)
                    {
                        // Tab budget: pause rather than open a tab beyond the ceiling
                        var openTabs = browserService.CountAssistedTabs();
                        if (openTabs >= browserSettings.MaxOpenTabs)
                        {
                            if (!settings.InteractivePrompt)
                            {
                                Log.Warning(
                                    "Open-tab ceiling reached ({Open}/{Max}) and no interactive prompt is " +
                                    "available. Ending cycle.", openTabs, browserSettings.MaxOpenTabs);
                                break;
                            }

                            var keepGoing = PromptUserAtTabLimit(openTabs, browserSettings.MaxOpenTabs,
                                browserService.CountAssistedTabs);

                            if (!keepGoing)
                            {
                                Log.Information("User requested stop at the open-tab ceiling.");
                                cts.Cancel();
                                break;
                            }
                        }

                        var session = await externalApplyService.PrepareApplicationAsync(page, job, cts.Token);

                        var externalResult = new ApplicationResult
                        {
                            Job = job,
                            Status = session is not null
                                ? ApplicationStatus.PreparedExternally
                                : ApplicationStatus.Failed,
                            Reason = session is not null
                                ? "Application page opened and pre-filled; awaiting your submission"
                                : "Could not reach the employer's application page"
                        };
                        cycleResults.Add(externalResult);
                        sessionResults.Add(externalResult);

                        await historyService.SaveJobResultAsync(
                            ToHistoryEntry(job, externalResult, compatibility, session));

                        if (session is not null)
                        {
                            appliedCount++;
                            Log.Information(
                                "Prepared externally: {Title} at {Company} — {Filled} field(s) filled, " +
                                "tab left open for you ({Count}/{Max})",
                                job.Title, job.Company, session.Fill.Filled, appliedCount,
                                settings.MaxApplicationsPerRun);
                        }

                        // An externally prepared posting is NOT dismissed — the application is not
                        // complete, so it must stay visible in the feed.
                        await Task.Delay(Random.Shared.Next(3000, 7000), cts.Token);
                        continue;
                    }

                    // Navigate to job and apply
                    await page.GotoAsync(job.JobUrl, new PageGotoOptions
                    {
                        WaitUntil = WaitUntilState.DOMContentLoaded,
                        Timeout = 30000
                    });

                    await Task.Delay(Random.Shared.Next(2000, 4000), cts.Token);

                    Func<int, bool>? onUnrecognized = settings.InteractivePrompt
                        ? PromptUserToContinue : null;
                    var success = await applyService.ApplyToJobAsync(page, job, onUnrecognized);

                    var appResult = new ApplicationResult
                    {
                        Job = job,
                        Status = success ? ApplicationStatus.Applied : ApplicationStatus.Failed,
                        AppliedAt = success ? DateTime.UtcNow : null,
                        Reason = success ? null : "Application process failed"
                    };
                    cycleResults.Add(appResult);
                    sessionResults.Add(appResult);

                    await historyService.SaveJobResultAsync(ToHistoryEntry(job, appResult, compatibility));

                    if (success)
                    {
                        appliedCount++;
                        Log.Information("Successfully applied to: {Title} at {Company} ({Count}/{Max})",
                            job.Title, job.Company, appliedCount, settings.MaxApplicationsPerRun);
                    }

                    // Rate limiting between applications
                    await Task.Delay(Random.Shared.Next(3000, 7000), cts.Token);
                }
                catch (OperationCanceledException)
                {
                    throw; // Let it propagate to exit the loop
                }
                catch (Exception ex)
                {
                    Log.Error(ex, "Error processing job: {Title} at {Company}", job.Title, job.Company);

                    var failResult = new ApplicationResult
                    {
                        Job = job,
                        Status = ApplicationStatus.Failed,
                        Reason = ex.Message
                    };
                    cycleResults.Add(failResult);
                    sessionResults.Add(failResult);

                    await historyService.SaveJobResultAsync(ToHistoryEntry(job, failResult));
                }
            }

            PrintCycleSummary(cycleNumber, cycleResults, allJobs.Count);
        }
        catch (OperationCanceledException)
        {
            Log.Information("Cycle {Cycle} interrupted by shutdown.", cycleNumber);
            break;
        }
        catch (Exception ex)
        {
            Log.Error(ex, "Error during cycle {Cycle}. Will retry next cycle.", cycleNumber);
        }

        await WaitForNextCycle(settings.SearchIntervalMinutes, cts.Token);
    }

    // 4. Session summary
    PrintSessionSummary(sessionResults, sessionStartedAt, cycleNumber);

    await browserService.DisposeAsync();
    Log.Information("Browser closed. Goodbye!");
}
catch (OperationCanceledException)
{
    PrintSessionSummary(sessionResults, sessionStartedAt, 0);
    Log.Information("Shutdown complete.");
}
catch (Exception ex)
{
    Log.Fatal(ex, "Application terminated unexpectedly");
}
finally
{
    await Log.CloseAndFlushAsync();
}

// --- Helper methods ---

static void PrintCycleSummary(int cycleNumber, List<ApplicationResult> results, int totalJobsFound)
{
    Log.Information("");
    Log.Information("--- Cycle {Cycle} Summary ---", cycleNumber);
    Log.Information("Total jobs found:    {Total}", totalJobsFound);
    Log.Information("New jobs processed:  {Processed}", results.Count);
    Log.Information("Applied:             {Applied}", results.Count(r => r.Status == ApplicationStatus.Applied));
    Log.Information("Prepared externally: {Prepared} (awaiting your submission)", results.Count(r => r.Status == ApplicationStatus.PreparedExternally));
    Log.Information("Incompatible:        {Incompatible}", results.Count(r => r.Status == ApplicationStatus.Incompatible));
    Log.Information("Skipped:             {Skipped}", results.Count(r => r.Status == ApplicationStatus.Skipped));
    Log.Information("Failed:              {Failed}", results.Count(r => r.Status == ApplicationStatus.Failed));
    Log.Information("----------------------------");
}

static void PrintSessionSummary(List<ApplicationResult> results, DateTime startedAt, int totalCycles)
{
    var elapsed = DateTime.UtcNow - startedAt;

    Log.Information("");
    Log.Information("========== SESSION SUMMARY ==========");
    Log.Information("Total cycles:        {Cycles}", totalCycles);
    Log.Information("Session duration:    {Duration}", elapsed.ToString(@"hh\:mm\:ss"));
    Log.Information("Total jobs analyzed: {Total}", results.Count);
    Log.Information("Applied:             {Applied}", results.Count(r => r.Status == ApplicationStatus.Applied));
    Log.Information("Prepared externally: {Prepared} (awaiting your submission)", results.Count(r => r.Status == ApplicationStatus.PreparedExternally));
    Log.Information("Incompatible:        {Incompatible}", results.Count(r => r.Status == ApplicationStatus.Incompatible));
    Log.Information("Skipped:             {Skipped}", results.Count(r => r.Status == ApplicationStatus.Skipped));
    Log.Information("Failed:              {Failed}", results.Count(r => r.Status == ApplicationStatus.Failed));
    Log.Information("=====================================");

    var appliedJobs = results.Where(r => r.Status == ApplicationStatus.Applied).ToList();
    if (appliedJobs.Count > 0)
    {
        Log.Information("");
        Log.Information("Applied to:");
        foreach (var r in appliedJobs)
        {
            Log.Information("  - {Title} at {Company}", r.Job.Title, r.Job.Company);
        }
    }

    var preparedJobs = results.Where(r => r.Status == ApplicationStatus.PreparedExternally).ToList();
    if (preparedJobs.Count > 0)
    {
        Log.Information("");
        Log.Information("Prepared for you to submit (tabs left open):");
        foreach (var r in preparedJobs)
        {
            Log.Information("  - {Title} at {Company} -> {Url}",
                r.Job.Title, r.Job.Company, r.Job.ExternalApplyUrl ?? "(destination unknown)");
        }
    }
}

static JobHistoryEntry ToHistoryEntry(
    JobListing job,
    ApplicationResult result,
    CompatibilityResult? compatibility = null,
    ExternalApplySession? session = null)
{
    return new JobHistoryEntry
    {
        ExternalUrl = session?.DestinationUrl ?? job.ExternalApplyUrl,
        FieldsFilled = session?.Fill.Filled,
        JobUrl = job.JobUrl,
        Title = job.Title,
        Company = job.Company,
        Location = job.Location,
        Description = job.Description,
        Status = result.Status.ToString(),
        Reason = result.Reason,
        ConfidenceScore = compatibility?.ConfidenceScore,
        AiMessage = compatibility?.Reasoning,
        KeyMatchingSkills = compatibility?.KeyMatchingSkills is { Count: > 0 }
            ? JsonSerializer.Serialize(compatibility.KeyMatchingSkills) : null,
        MissingRequirements = compatibility?.MissingRequirements is { Count: > 0 }
            ? JsonSerializer.Serialize(compatibility.MissingRequirements) : null,
        AnalyzedAt = DateTime.UtcNow,
        AppliedAt = result.AppliedAt
    };
}

static bool PromptUserAtTabLimit(int openTabs, int maxTabs, Func<int> recountTabs)
{
    while (true)
    {
        Log.Warning("Bot paused: open-tab ceiling reached ({Open}/{Max}).", openTabs, maxTabs);
        Console.WriteLine();
        Console.WriteLine($"==> {openTabs} assisted-fill tab(s) are open, and the limit is {maxTabs}.");
        Console.WriteLine("    Review and submit the applications in those tabs, close the ones you");
        Console.WriteLine("    are done with, then:");
        Console.WriteLine("    [C] Continue — re-checks how many tabs are still open");
        Console.WriteLine("    [S] Stop the bot (open tabs are left untouched)");
        Console.Write("    Choice: ");

        string? input;
        while (true)
        {
            input = Console.ReadLine()?.Trim().ToUpperInvariant();
            if (input is "C" or "S") break;
            Console.Write("    Invalid option. Enter C or S: ");
        }

        if (input is "S") return false;

        // Re-count live tabs: closing tabs is what actually frees budget.
        openTabs = recountTabs();
        if (openTabs < maxTabs)
        {
            Log.Information("Resuming — {Open}/{Max} tabs open.", openTabs, maxTabs);
            return true;
        }

        Console.WriteLine();
        Console.WriteLine($"    Still {openTabs} tab(s) open, which is not below the limit of {maxTabs}.");
    }
}

static bool PromptUserToContinue(int step)
{
    Log.Warning("Bot paused: unrecognized form element at step {Step}. Waiting for user input...", step);
    Console.WriteLine();
    Console.WriteLine($"==> Unrecognized element in the form (step {step}).");
    Console.WriteLine("    Resolve the issue manually in the browser, then:");
    Console.WriteLine("    [C] Continue processing this job");
    Console.WriteLine("    [S] Stop the bot");
    Console.Write("    Choice: ");

    while (true)
    {
        var input = Console.ReadLine()?.Trim().ToUpperInvariant();
        if (input is "C") return true;
        if (input is "S") return false;
        Console.Write("    Invalid option. Enter C or S: ");
    }
}

static async Task WaitForNextCycle(int intervalMinutes, CancellationToken cancellationToken)
{
    try
    {
        Log.Information("Next cycle in {Minutes} minute(s)...", intervalMinutes);
        await Task.Delay(TimeSpan.FromMinutes(intervalMinutes), cancellationToken);
    }
    catch (OperationCanceledException)
    {
        Log.Information("Wait interrupted by shutdown.");
    }
}
