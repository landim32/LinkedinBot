using System.Text;
using FluentAssertions;
using Flurl.Http;
using LinkedinBot.ApiTests.Fixtures;
using LinkedinBot.ApiTests.Helpers;
using LinkedinBot.DTO.Auth;
using LinkedinBot.DTO.Resumes;

namespace LinkedinBot.ApiTests.Controllers;

/// <summary>
/// api/resume. Each test uses a new account (one resume per user). The upload calls the AI: without a valid
/// OpenAI key the API keeps the extracted text (markdownGeneratedByAi = false), which these tests accept.
/// Uploads are rate limited per user (RateLimit:ResumePer10Minutes, default 5); each test stays below it.
/// </summary>
[Collection("ApiTests")]
public class ResumeControllerTests
{
    private const string PATH = "api/resume";

    private readonly ApiTestFixture _fixture;

    public ResumeControllerTests(ApiTestFixture fixture) => _fixture = fixture;

    private async Task<string> NewUserTokenAsync()
    {
        var result = await _fixture.CreateAnonymousRequest("api/auth/register")
            .PostJsonAsync(TestDataHelper.NewRegisterInfo())
            .ReceiveJson<AuthResult>();
        return result.Token;
    }

    private IFlurlRequest Request(string token, string path = PATH) =>
        _fixture.CreateAnonymousRequest(path).WithOAuthBearerToken(token).AllowAnyHttpStatus();

    private static Task<IFlurlResponse> Upload(IFlurlRequest request, byte[] content, string fileName = "Maria CV.pdf") =>
        request.PostMultipartAsync(mp => mp.AddFile("file", new MemoryStream(content), fileName, "application/pdf"));

    [Fact]
    public async Task Upload_ShouldCreateThenReplace_AndKeepTheResumeReadable()
    {
        var token = await NewUserTokenAsync();

        var created = await Upload(Request(token), TestDataHelper.NewResumePdf());
        created.StatusCode.Should().Be(201);
        var resume = await created.GetJsonAsync<ResumeInfo>();
        resume.ResumeId.Should().BePositive();
        resume.FileName.Should().Be("Maria CV.pdf");
        resume.Markdown.Should().NotBeNullOrWhiteSpace();
        if (!resume.MarkdownGeneratedByAi)
            resume.Markdown.Should().Contain("Maria Silva");

        var replaced = await Upload(Request(token), TestDataHelper.NewResumePdf("Joao Souza"), "joao.pdf");
        replaced.StatusCode.Should().Be(200);
        var updated = await replaced.GetJsonAsync<ResumeInfo>();
        updated.ResumeId.Should().Be(resume.ResumeId);
        updated.FileName.Should().Be("joao.pdf");

        var got = await Request(token).GetJsonAsync<ResumeInfo>();
        got.FileName.Should().Be("joao.pdf");

        await Request(token).DeleteAsync();
    }

    [Fact]
    public async Task UpdateMarkdown_ShouldSaveTheEditedText()
    {
        var token = await NewUserTokenAsync();
        await Upload(Request(token), TestDataHelper.NewResumePdf());

        var response = await Request(token, $"{PATH}/markdown").PutJsonAsync(new ResumeMarkdownUpdateInfo { Markdown = " # Edited " });

        response.StatusCode.Should().Be(200);
        var body = await response.GetJsonAsync<ResumeInfo>();
        body.Markdown.Should().Be("# Edited");
        body.MarkdownEditedByUser.Should().BeTrue();

        await Request(token).DeleteAsync();
    }

    [Fact]
    public async Task UpdateMarkdown_WithEmptyText_ShouldReturnValidationProblem()
    {
        var token = await NewUserTokenAsync();
        await Upload(Request(token), TestDataHelper.NewResumePdf());

        var response = await Request(token, $"{PATH}/markdown").PutJsonAsync(new ResumeMarkdownUpdateInfo { Markdown = "  " });

        response.StatusCode.Should().Be(400);
        (await response.GetStringAsync()).Should().Contain("markdown");

        await Request(token).DeleteAsync();
    }

    [Fact]
    public async Task Download_ShouldReturnTheOriginalPdf()
    {
        var token = await NewUserTokenAsync();
        var pdf = TestDataHelper.NewResumePdf();
        await Upload(Request(token), pdf);

        var response = await Request(token, $"{PATH}/file").GetAsync();

        response.StatusCode.Should().Be(200);
        response.ResponseMessage.Content.Headers.ContentType!.MediaType.Should().Be("application/pdf");
        (await response.GetBytesAsync()).Should().Equal(pdf);

        await Request(token).DeleteAsync();
    }

    [Fact]
    public async Task Delete_ShouldRemoveTheResume()
    {
        var token = await NewUserTokenAsync();
        await Upload(Request(token), TestDataHelper.NewResumePdf());

        (await Request(token).DeleteAsync()).StatusCode.Should().Be(204);
        (await Request(token).GetAsync()).StatusCode.Should().Be(404);
        (await Request(token, $"{PATH}/file").GetAsync()).StatusCode.Should().Be(404);
    }

    [Fact]
    public async Task Get_ShouldNotSeeTheResumeOfAnotherUser()
    {
        var alice = await NewUserTokenAsync();
        var bob = await NewUserTokenAsync();
        await Upload(Request(alice), TestDataHelper.NewResumePdf());

        (await Request(bob).GetAsync()).StatusCode.Should().Be(404);

        await Request(alice).DeleteAsync();
    }

    [Fact]
    public async Task Upload_WithContentThatIsNotAPdf_ShouldReturn415()
    {
        var token = await NewUserTokenAsync();

        var response = await Upload(Request(token), Encoding.ASCII.GetBytes("PK this is not a pdf"), "cv.pdf");

        response.StatusCode.Should().Be(415);
    }

    [Fact]
    public async Task Upload_WithAnUnreadablePdf_ShouldReturn422()
    {
        var token = await NewUserTokenAsync();

        var response = await Upload(Request(token), Encoding.ASCII.GetBytes("%PDF-1.4\nbroken"), "cv.pdf");

        response.StatusCode.Should().Be(422);
        (await response.GetStringAsync()).Should().Contain("message");
    }

    [Fact]
    public async Task Upload_WithoutFile_ShouldReturn400()
    {
        var token = await NewUserTokenAsync();

        var response = await Request(token).PostMultipartAsync(mp => mp.AddString("other", "value"));

        response.StatusCode.Should().Be(400);
    }

    [Fact]
    public async Task Get_WithoutResume_ShouldReturn404()
    {
        var token = await NewUserTokenAsync();

        (await Request(token).GetAsync()).StatusCode.Should().Be(404);
    }

    [Fact]
    public async Task Download_WithoutResume_ShouldReturn404WithAJsonMessage()
    {
        var token = await NewUserTokenAsync();

        var response = await Request(token, $"{PATH}/file").GetAsync();

        response.StatusCode.Should().Be(404);
        response.ResponseMessage.Content.Headers.ContentType!.MediaType.Should().Be("application/json");
        (await response.GetStringAsync()).Should().Contain("message");
    }

    [Fact]
    public async Task Get_WithoutToken_ShouldReturn401()
    {
        var response = await _fixture.CreateAnonymousRequest(PATH).AllowAnyHttpStatus().GetAsync();

        response.StatusCode.Should().Be(401);
    }
}
