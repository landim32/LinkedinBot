using LinkedinBot.Domain.Services.Interfaces;
using LinkedinBot.DTO.Models;
using LinkedinBot.Infra.Constants;
using LinkedinBot.Infra.Forms;
using LinkedinBot.Infra.Interfaces.AppServices;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Microsoft.Playwright;

namespace LinkedinBot.Infra.AppServices;

public class LinkedInApplyAppService : ILinkedInApplyAppService
{
    private readonly ILogger<LinkedInApplyAppService> _logger;
    private readonly FormFieldFiller _filler;
    private readonly int _maxFormSteps;

    public LinkedInApplyAppService(
        IChatGptService chatGptService,
        IOptions<JobSearchSettings> settings,
        ILogger<LinkedInApplyAppService> logger)
    {
        _maxFormSteps = settings.Value.MaxFormSteps;
        _logger = logger;
        _filler = new FormFieldFiller(chatGptService, logger);
    }

    public async Task<bool> ApplyToJobAsync(IPage page, JobListing job, Func<int, bool>? onUnrecognizedAction = null)
    {
        try
        {
            if (!await ClickEasyApplyButtonAsync(page))
            {
                _logger.LogWarning("Could not find Easy Apply button for: {Title}", job.Title);
                return false;
            }

            // Handle safety reminder dialog if it appears
            await DismissSafetyReminderAsync(page);

            var modal = page.Locator(Selectors.ModalDialog);
            await modal.WaitForAsync(new LocatorWaitForOptions
            {
                State = WaitForSelectorState.Visible,
                Timeout = 10000
            });

            _logger.LogInformation("Easy Apply modal opened for: {Title}", job.Title);

            for (var step = 0; step < _maxFormSteps; step++)
            {
                _logger.LogInformation("=== Form step {Step}/{Max} ===", step + 1, _maxFormSteps);

                await Task.Delay(Random.Shared.Next(1000, 2000));

                await _filler.FillAsync(modal, InteractionPolicy.Full);

                // Check for validation errors before attempting to advance
                if (await HasValidationErrorsAsync(modal))
                {
                    _logger.LogWarning("Validation errors detected before advancing at step {Step}", step + 1);
                }

                var action = await GetNextActionAsync(modal);
                _logger.LogInformation("Step {Step} action: {Action}", step + 1, action);

                switch (action)
                {
                    case FormAction.Submit:
                        _logger.LogInformation("Submitting application for: {Title}", job.Title);
                        await ClickButtonByTextAsync(modal, Selectors.SubmitButtonText);
                        await Task.Delay(2000);
                        await DismissSuccessDialogAsync(page);
                        return true;

                    case FormAction.Review:
                        _logger.LogInformation("Clicking Review...");
                        await ClickButtonByTextAsync(modal, Selectors.ReviewButtonText);
                        await Task.Delay(1500);
                        break;

                    case FormAction.Next:
                        _logger.LogInformation("Clicking Next (step {Step})...", step + 1);
                        await ClickButtonByTextAsync(modal, Selectors.NextButtonText);
                        await Task.Delay(1500);

                        if (await HasValidationErrorsAsync(modal))
                        {
                            _logger.LogWarning("Validation errors found at step {Step}. Attempting to fix...", step + 1);
                            await Task.Delay(1000);
                            await _filler.FillAsync(modal, InteractionPolicy.Full);
                            await ClickButtonByTextAsync(modal, Selectors.NextButtonText);
                            await Task.Delay(1500);

                            if (await HasValidationErrorsAsync(modal))
                            {
                                _logger.LogError("Could not resolve validation errors. Aborting application.");
                                await DismissModalAsync(page, modal);
                                return false;
                            }
                        }
                        break;

                    case FormAction.Unknown:
                        _logger.LogWarning("No recognized action button found at step {Step}.", step + 1);

                        if (onUnrecognizedAction is not null)
                        {
                            var shouldContinue = onUnrecognizedAction(step + 1);
                            if (shouldContinue)
                            {
                                // User resolved it manually — re-check this step
                                step--;
                                continue;
                            }

                            // User chose to stop — signal via OperationCanceledException
                            _logger.LogInformation("User requested bot shutdown.");
                            throw new OperationCanceledException("User requested stop from unrecognized action prompt.");
                        }

                        // No callback — dismiss and fail
                        await DismissModalAsync(page, modal);
                        return false;
                }
            }

            _logger.LogWarning("Reached max form steps ({Max}).", _maxFormSteps);

            if (onUnrecognizedAction is not null)
            {
                var shouldContinue = onUnrecognizedAction(_maxFormSteps);
                if (shouldContinue)
                {
                    // User resolved it manually — restart form loop from current state
                    for (var extraStep = 0; extraStep < _maxFormSteps; extraStep++)
                    {
                        _logger.LogInformation("=== Extra form step {Step}/{Max} ===", extraStep + 1, _maxFormSteps);

                        await Task.Delay(Random.Shared.Next(1000, 2000));
                        await _filler.FillAsync(modal, InteractionPolicy.Full);

                        if (await HasValidationErrorsAsync(modal))
                            _logger.LogWarning("Validation errors detected at extra step {Step}", extraStep + 1);

                        var action = await GetNextActionAsync(modal);
                        _logger.LogInformation("Extra step {Step} action: {Action}", extraStep + 1, action);

                        switch (action)
                        {
                            case FormAction.Submit:
                                _logger.LogInformation("Submitting application for: {Title}", job.Title);
                                await ClickButtonByTextAsync(modal, Selectors.SubmitButtonText);
                                await Task.Delay(2000);
                                await DismissSuccessDialogAsync(page);
                                return true;

                            case FormAction.Review:
                                _logger.LogInformation("Clicking Review...");
                                await ClickButtonByTextAsync(modal, Selectors.ReviewButtonText);
                                await Task.Delay(1500);
                                break;

                            case FormAction.Next:
                                _logger.LogInformation("Clicking Next (extra step {Step})...", extraStep + 1);
                                await ClickButtonByTextAsync(modal, Selectors.NextButtonText);
                                await Task.Delay(1500);
                                break;

                            case FormAction.Unknown:
                                _logger.LogWarning("No recognized action at extra step {Step}.", extraStep + 1);
                                var continueAgain = onUnrecognizedAction(extraStep + 1);
                                if (continueAgain)
                                {
                                    extraStep--;
                                    continue;
                                }
                                _logger.LogInformation("User requested bot shutdown.");
                                throw new OperationCanceledException("User requested stop.");
                        }
                    }
                }
                else
                {
                    _logger.LogInformation("User requested bot shutdown.");
                    throw new OperationCanceledException("User requested stop from max steps prompt.");
                }
            }

            _logger.LogWarning("Aborting application after max steps.");
            await DismissModalAsync(page, modal);
            return false;
        }
        catch (OperationCanceledException)
        {
            throw; // Let it propagate — user requested stop or Ctrl+C
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error during Easy Apply for: {Title}", job.Title);

            try
            {
                var modal = page.Locator(Selectors.ModalDialog);
                if (await modal.IsVisibleAsync())
                    await DismissModalAsync(page, modal);
            }
            catch
            {
                // Ignore cleanup errors
            }

            return false;
        }
    }

    private async Task<bool> ClickEasyApplyButtonAsync(IPage page)
    {
        try
        {
            var button = page.Locator(Selectors.EasyApplyButton);
            if (await button.CountAsync() > 0 && await button.First.IsVisibleAsync())
            {
                await button.First.ClickAsync();
                return true;
            }

            var buttonByText = page.GetByRole(AriaRole.Button,
                new PageGetByRoleOptions { Name = Selectors.EasyApplyButtonText });
            if (await buttonByText.CountAsync() > 0)
            {
                await buttonByText.First.ClickAsync();
                return true;
            }

            return false;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Error clicking Easy Apply button");
            return false;
        }
    }


    private async Task<FormAction> GetNextActionAsync(ILocator modal)
    {
        if (await FindButtonBySpanTextAsync(modal, Selectors.SubmitButtonText) is not null)
            return FormAction.Submit;

        if (await FindButtonBySpanTextAsync(modal, Selectors.ReviewButtonText) is not null)
            return FormAction.Review;

        if (await FindButtonBySpanTextAsync(modal, Selectors.NextButtonText) is not null)
            return FormAction.Next;

        return FormAction.Unknown;
    }

    private async Task ClickButtonByTextAsync(ILocator modal, string buttonText)
    {
        var button = await FindButtonBySpanTextAsync(modal, buttonText);
        if (button is not null)
        {
            await button.ClickAsync();
            return;
        }

        // Fallback: GetByRole
        var roleButton = modal.GetByRole(AriaRole.Button,
            new LocatorGetByRoleOptions { Name = buttonText });
        await roleButton.First.ClickAsync();
    }

    private static async Task<ILocator?> FindButtonBySpanTextAsync(ILocator container, string text)
    {
        var button = container.Locator($"button:has(span.artdeco-button__text:text-is('{text}'))");
        if (await button.CountAsync() > 0 && await button.First.IsVisibleAsync())
            return button.First;

        return null;
    }

    private async Task<bool> HasValidationErrorsAsync(ILocator modal)
    {
        await Task.Delay(500);
        var errors = modal.Locator(Selectors.FormError);
        var count = await errors.CountAsync();
        if (count > 0)
        {
            var errorTexts = await errors.AllInnerTextsAsync();
            _logger.LogWarning("Validation errors: {Errors}", string.Join("; ", errorTexts));
        }
        return count > 0;
    }

    private async Task DismissSafetyReminderAsync(IPage page)
    {
        try
        {
            await Task.Delay(1500);

            // Try finding the "Continuar candidatura" button by span text (LinkedIn pattern)
            var continueButton = page.Locator(
                $"button:has(span:text-is('{Selectors.SafetyReminderContinueButtonText}'))");

            if (await continueButton.CountAsync() > 0 && await continueButton.First.IsVisibleAsync())
            {
                await continueButton.First.ClickAsync();
                _logger.LogInformation("Safety reminder dismissed — clicked '{Button}'",
                    Selectors.SafetyReminderContinueButtonText);
                await Task.Delay(1500);
                return;
            }

            // Fallback: GetByRole
            var roleButton = page.GetByRole(AriaRole.Button,
                new PageGetByRoleOptions { Name = Selectors.SafetyReminderContinueButtonText });

            if (await roleButton.CountAsync() > 0 && await roleButton.First.IsVisibleAsync())
            {
                await roleButton.First.ClickAsync();
                _logger.LogInformation("Safety reminder dismissed via role — clicked '{Button}'",
                    Selectors.SafetyReminderContinueButtonText);
                await Task.Delay(1500);
            }
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "No safety reminder dialog detected (this is normal)");
        }
    }

    private async Task DismissSuccessDialogAsync(IPage page)
    {
        try
        {
            await Task.Delay(2000);

            var dismissButton = page.GetByRole(AriaRole.Button,
                new PageGetByRoleOptions { Name = Selectors.DismissButtonText });

            if (await dismissButton.CountAsync() > 0 && await dismissButton.First.IsVisibleAsync())
            {
                await dismissButton.First.ClickAsync();
                _logger.LogInformation("Dismissed success dialog");
            }

            var closeButton = page.Locator("[role='dialog'] button[aria-label='Dismiss'], [role='dialog'] button[aria-label='Dispensar']");
            if (await closeButton.CountAsync() > 0 && await closeButton.First.IsVisibleAsync())
            {
                await closeButton.First.ClickAsync();
            }
        }
        catch (Exception ex)
        {
            _logger.LogInformation(ex, "Could not dismiss success dialog (may have auto-closed)");
        }
    }

    private async Task DismissModalAsync(IPage page, ILocator modal)
    {
        try
        {
            var dismissButton = modal.GetByRole(AriaRole.Button,
                new LocatorGetByRoleOptions { Name = Selectors.DismissButtonText });

            if (await dismissButton.CountAsync() > 0)
            {
                await dismissButton.First.ClickAsync();
            }
            else
            {
                var closeButton = modal.Locator("button[aria-label='Dismiss'], button[aria-label='Dispensar']");
                if (await closeButton.CountAsync() > 0)
                    await closeButton.First.ClickAsync();
            }

            await Task.Delay(1000);

            var discardButton = page.GetByRole(AriaRole.Button,
                new PageGetByRoleOptions { Name = Selectors.DiscardButtonText });
            if (await discardButton.CountAsync() > 0 && await discardButton.First.IsVisibleAsync())
            {
                await discardButton.First.ClickAsync();
                _logger.LogInformation("Discarded in-progress application");
            }
        }
        catch (Exception ex)
        {
            _logger.LogInformation(ex, "Error dismissing modal");
        }
    }

    private enum FormAction
    {
        Next,
        Review,
        Submit,
        Unknown
    }
}
