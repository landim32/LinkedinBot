using LinkedinBot.Domain.Services.Interfaces;
using LinkedinBot.DTO.Models;
using LinkedinBot.Infra.AppServices;
using LinkedinBot.Tests.Helpers;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Moq;
using Microsoft.Playwright;

namespace LinkedinBot.Tests.Infra.AppServices;

/// <summary>The Easy Apply flow and the form reader against local HTML in a real headless browser.</summary>
public class LinkedInApplyAppServiceTest
{
    /// <summary>What the "AI" answers: it must never leave the form.</summary>
    private const string FAKE_ANSWER = "resposta inventada";

    private const string YEARS = """<label for="y">Anos de experiência*</label><input id="y" type="text">""";

    /// <summary>A field the form refuses whatever is typed, so the bot gets stuck on it.</summary>
    private const string REFUSED = """
        <label for="r">Pretensão salarial</label><input id="r" type="text" aria-invalid="true">
        """;

    private static readonly JobListing JOB = new() { Title = "Dev", JobUrl = "https://www.linkedin.com/jobs/view/1/", Kind = ApplyKind.EasyApply };

    private readonly Mock<IChatGptService> _chat = new();
    private readonly ListLogger _log = new();

    public LinkedInApplyAppServiceTest()
    {
        _chat.Setup(c => c.AnswerFormQuestionAsync(It.IsAny<string>(), It.IsAny<List<string>?>())).ReturnsAsync(FAKE_ANSWER);
    }

    private LinkedInApplyAppService Sut(int maxSteps = 5) => new(
        _chat.Object,
        Options.Create(new JobSearchSettings { MaxFormSteps = maxSteps }),
        Options.Create(new ResumeSettings()),
        Options.Create(new BrowserSettings { SaveDiagnostics = false }),
        _log);

    [BrowserFact]
    public async Task TryApplyAsync_ShouldSendTheApplication()
    {
        await using var page = await EasyApplyPage.JobAsync([YEARS, "<p>Revise</p>"]);

        var result = await Sut().TryApplyAsync(page.Page, JOB);

        Assert.Equal(EasyApplyOutcome.Applied, result.Outcome);
        Assert.Equal(1, await page.SentAsync());
    }

    [BrowserFact]
    public async Task TryApplyAsync_ShouldReportTheUnrecognizedStep_AndDiscard()
    {
        await using var page = await EasyApplyPage.JobAsync(
            ["<p>Um</p>", """<input type="checkbox" id="c" required><label for="c">Aceito os termos</label>"""], ending: "none");

        var result = await Sut().TryApplyAsync(page.Page, JOB);

        Assert.Equal((EasyApplyOutcome.UnrecognizedStep, 2, true), (result.Outcome, result.Step, result.DiscardConfirmed));
        var question = Assert.Single(result.Questions);
        Assert.Equal(("Aceito os termos", FormFieldType.Unknown), (question.Text, question.Type));
        Assert.Equal(0, await page.SentAsync());
        Assert.Equal(0, await page.Page.Locator("dialog").CountAsync());
    }

    [BrowserFact]
    public async Task TryApplyAsync_ShouldReportRejectedAnswers_WithoutAnyAnswerInTheResultOrTheLogs()
    {
        await using var page = await EasyApplyPage.JobAsync([REFUSED + "<p>Este campo é obrigatório</p>", "<p>Dois</p>"]);

        var result = await Sut().TryApplyAsync(page.Page, JOB);

        Assert.Equal((EasyApplyOutcome.AnswersRejected, 1), (result.Outcome, result.Step));
        Assert.Contains(result.Questions, q => q.Text == "Pretensão salarial");
        Assert.DoesNotContain(FAKE_ANSWER, System.Text.Json.JsonSerializer.Serialize(result));
        Assert.DoesNotContain(_log.Messages, m => m.Contains(FAKE_ANSWER));
        Assert.Equal(0, await page.SentAsync());
    }

    [BrowserFact]
    public async Task TryApplyAsync_ShouldReportTheStepLimit()
    {
        await using var page = await EasyApplyPage.JobAsync(["<p>Um</p>", "<p>Dois</p>", "<p>Três</p>"]);

        var result = await Sut(maxSteps: 2).TryApplyAsync(page.Page, JOB);

        Assert.Equal((EasyApplyOutcome.StepLimitReached, 2, true), (result.Outcome, result.Step, result.DiscardConfirmed));
        Assert.Equal(0, await page.SentAsync());
    }

    [BrowserFact]
    public async Task TryApplyAsync_ShouldReportRejectedAnswers_WhenTheSubmitIsRefused()
    {
        await using var page = await EasyApplyPage.JobAsync(["<p>Um</p>"], submit: EasyApplyPage.Submit.Refused);

        var result = await Sut().TryApplyAsync(page.Page, JOB);

        Assert.Equal((EasyApplyOutcome.AnswersRejected, 1), (result.Outcome, result.Step));
        Assert.Equal(0, await page.SentAsync());
    }

    [BrowserFact]
    public async Task TryApplyAsync_ShouldReportAnUnconfirmedSubmission_WhenTheSubmitClickFails()
    {
        await using var page = await EasyApplyPage.JobAsync(["<p>Um</p>"], submit: EasyApplyPage.Submit.ClickFails);

        var result = await Sut().TryApplyAsync(page.Page, JOB);

        Assert.Equal(EasyApplyOutcome.SubmissionUnconfirmed, result.Outcome);
    }

    [BrowserFact]
    public async Task TryApplyAsync_ShouldReportATechnicalError_WithNothingToDiscard_WhenThereIsNoButton()
    {
        await using var page = await EasyApplyPage.OpenAsync("<p>Vaga</p>");

        var result = await Sut().TryApplyAsync(page.Page, JOB);

        Assert.Equal((EasyApplyOutcome.TechnicalError, true), (result.Outcome, result.DiscardConfirmed));
    }

    [BrowserFact]
    public async Task TryApplyAsync_ShouldNotConfirmTheDiscard_WhenTheFormStaysOpen()
    {
        await using var page = await EasyApplyPage.JobAsync(["<p>Um</p>"], ending: "none", discard: EasyApplyPage.Discard.DialogStaysOpen);

        var result = await Sut().TryApplyAsync(page.Page, JOB);

        Assert.False(result.DiscardConfirmed);
        Assert.Equal(0, await page.SentAsync());
    }

    [BrowserFact]
    public async Task TryApplyAsync_ShouldNotConfirmTheDiscard_WhenTheFormClosesWithoutAsking()
    {
        await using var page = await EasyApplyPage.JobAsync(["<p>Um</p>"], ending: "none", discard: EasyApplyPage.Discard.ClosesWithoutAsking);

        var result = await Sut().TryApplyAsync(page.Page, JOB);

        Assert.False(result.DiscardConfirmed);
    }

    [BrowserFact]
    public async Task ApplyToJobAsync_ShouldKeepTheLocalBehavior()
    {
        await using var sends = await EasyApplyPage.JobAsync(["<p>Um</p>"]);
        await using var unknown = await EasyApplyPage.JobAsync(["<p>Um</p>"], ending: "none");
        await using var asks = await EasyApplyPage.JobAsync(["<p>Um</p>"], ending: "none");
        var prompted = new List<int>();

        Assert.True(await Sut().ApplyToJobAsync(sends.Page, JOB));
        Assert.False(await Sut().ApplyToJobAsync(unknown.Page, JOB));
        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            Sut().ApplyToJobAsync(asks.Page, JOB, step => { prompted.Add(step); return false; }));
        Assert.Equal([1], prompted);
    }

    [BrowserFact]
    public async Task ReadAsync_ShouldListOnlyTheUnansweredFields_InFormOrder_WithoutValues()
    {
        await using var page = await EasyApplyPage.OpenAsync($$"""
            <dialog open>
              <label for="a">Nome</label><input id="a" type="text" value="{{FAKE_ANSWER}}">
              <label for="b">Anos com Kubernetes*</label><input id="b" type="number">
              <label for="c">Carta</label><textarea id="c"></textarea>
              <label for="d">Nível de inglês</label>
              <select id="d"><option value="">Selecionar opção</option><option>Básico</option><option>Avançado</option></select>
              <label for="e">País</label><select id="e"><option selected>Brasil</option></select>
              <p>Aceita híbrido?</p>
              <fieldset><input type="radio" id="s" name="h"><label for="s">Sim</label>
                        <input type="radio" id="n" name="h"><label for="n">Não</label></fieldset>
              <fieldset><legend>Tem CNH?</legend><input type="radio" id="s2" name="g" checked><label for="s2">Sim</label></fieldset>
              <label for="f">Salário</label><input id="f" type="text" value="{{FAKE_ANSWER}}" aria-invalid="true">
              <label for="g">E-mail</label>
              <select id="g"><option value="">Selecionar opção</option><option>pessoa@example.com</option></select>
              <p>Currículo</p>
              <fieldset><input type="radio" id="r1" name="cv"><label for="r1">meu-curriculo.pdf</label></fieldset>
              <input type="checkbox" id="h"><label for="h">Seguir a empresa</label>
              <input type="text" aria-label="">
              <label for="i">Oculto</label><input id="i" type="text" style="display:none">
            </dialog>
            """);

        var questions = await EasyApplyFormReader.ReadAsync(page.Page.Locator("dialog"));

        Assert.Equal(
            ["Anos com Kubernetes", "Carta", "Nível de inglês", "Aceita híbrido?", "Salário", "E-mail", "Currículo"],
            questions.Select(q => q.Text));
        Assert.Equal(
            [FormFieldType.Number, FormFieldType.LongText, FormFieldType.Select, FormFieldType.SingleChoice,
             FormFieldType.Text, FormFieldType.Select, FormFieldType.SingleChoice],
            questions.Select(q => q.Type));
        Assert.Equal(["Básico", "Avançado"], questions[2].Options);
        Assert.Equal(["Sim", "Não"], questions[3].Options);
        Assert.Empty(questions[5].Options); // the account's e-mail
        Assert.Empty(questions[6].Options); // an uploaded resume file
        Assert.DoesNotContain(FAKE_ANSWER, System.Text.Json.JsonSerializer.Serialize(questions));
    }

    [BrowserFact]
    public async Task ReadAsync_ShouldReturnNothing_WhenTheStepHasNoQuestions()
    {
        await using var page = await EasyApplyPage.OpenAsync("<dialog open><p>Revise</p></dialog>");

        Assert.Empty(await EasyApplyFormReader.ReadAsync(page.Page.Locator("dialog")));
    }

    private sealed class ListLogger : ILogger<LinkedInApplyAppService>
    {
        public List<string> Messages { get; } = [];
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter) => Messages.Add(formatter(state, exception) + exception);
    }
}
