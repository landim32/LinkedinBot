using System.ClientModel;
using System.Text.Json;
using LinkedinBot.Domain.Services.Interfaces;
using LinkedinBot.DTO.Models;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using OpenAI;
using OpenAI.Chat;

namespace LinkedinBot.Infra.AppServices;

public class ChatGptAppService : IChatGptService
{
    private readonly ChatClient _client;
    private readonly string _resumeContent;
    private readonly int _salaryExpectation;
    private readonly ILogger<ChatGptAppService> _logger;

    public ChatGptAppService(
        IOptions<OpenAISettings> openAiSettings,
        IOptions<ResumeSettings> resumeSettings,
        IOptions<JobSearchSettings> jobSearchSettings,
        ILogger<ChatGptAppService> logger)
    {
        _logger = logger;
        _salaryExpectation = jobSearchSettings.Value.SalaryExpectation;
        var settings = openAiSettings.Value;

        // Endpoint allows any OpenAI-compatible provider (e.g. Qwen); empty uses the official OpenAI API.
        var options = new OpenAIClientOptions();
        if (!string.IsNullOrWhiteSpace(settings.Endpoint))
            options.Endpoint = new Uri(settings.Endpoint);

        _client = new ChatClient(settings.Model, new ApiKeyCredential(settings.ApiKey), options);

        var resumePath = Path.GetFullPath(resumeSettings.Value.MarkdownPath);
        _resumeContent = File.ReadAllText(resumePath);

        _logger.LogInformation("ChatGPT service initialized with model {Model} at {Endpoint}", settings.Model,
            string.IsNullOrWhiteSpace(settings.Endpoint) ? "api.openai.com" : settings.Endpoint);
    }

    public async Task<CompatibilityResult> AnalyzeJobCompatibilityAsync(JobListing job)
    {
        _logger.LogDebug("Analyzing compatibility for: {Title} at {Company}", job.Title, job.Company);

        var systemPrompt = """
            You are a job compatibility analyzer. Given a candidate's resume and a job listing,
            determine if the candidate is a good fit for the position.

            Consider:
            - Required skills vs candidate's skills (only what the resume actually states, at the stated level)
            - Experience level match: if the resume says the candidate has no professional experience,
              reject jobs that require prior professional experience or mid/senior seniority
            - Technology stack alignment with the technologies listed in the resume
            - The job should match the target roles in the resume's career objective section
              (if present); reject jobs in unrelated areas

            Respond ONLY with valid JSON matching this exact schema (no markdown, no extra text):
            {
              "isCompatible": true/false,
              "confidenceScore": 0.0 to 1.0,
              "reasoning": "brief explanation",
              "keyMatchingSkills": ["skill1", "skill2"],
              "missingRequirements": ["req1", "req2"]
            }
            """;

        var userPrompt = $"""
            ## Candidate Resume:
            {_resumeContent}

            ## Job Listing:
            Title: {job.Title}
            Company: {job.Company}
            Location: {job.Location}

            Description:
            {TruncateText(job.Description, 4000)}
            """;

        var messages = new List<ChatMessage>
        {
            new SystemChatMessage(systemPrompt),
            new UserChatMessage(userPrompt)
        };

        var completion = await _client.CompleteChatAsync(messages);
        var responseText = completion.Value.Content[0].Text.Trim();

        responseText = CleanJsonResponse(responseText);

        try
        {
            var result = JsonSerializer.Deserialize<CompatibilityResult>(responseText);
            return result ?? new CompatibilityResult { IsCompatible = false, Reasoning = "Failed to parse response" };
        }
        catch (JsonException ex)
        {
            _logger.LogWarning(ex, "Failed to parse compatibility response: {Response}", responseText);
            return new CompatibilityResult
            {
                IsCompatible = false,
                Reasoning = $"Parse error: {ex.Message}"
            };
        }
    }

    public async Task<string> AnswerFormQuestionAsync(string question, List<string>? options = null)
    {
        _logger.LogDebug("Answering form question: {Question}", question);

        var optionsText = options is { Count: > 0 }
            ? $"\n\nAvailable options (pick the best one exactly as written):\n- {string.Join("\n- ", options)}"
            : "";

        var systemPrompt = $"""
            You are helping fill out a job application form. Based on the candidate's resume,
            answer the question concisely and accurately.

            Rules:
            - If options are provided, reply with EXACTLY one of the provided options (copy it verbatim)
            - If the answer cannot be determined from the resume or the rules below and would have to be guessed,
              reply exactly UNKNOWN (with or without options) — never guess
            - If it's a text field, give a brief, professional answer
            - Never invent experience, skills, certifications or education that are not in the resume
            - This includes specific information missing from the resume (e.g. a graduation date, a document number,
              a specific date): reply exactly UNKNOWN
            - If asked about years of experience with a technology, base it strictly on the resume;
              academic study is not professional experience, so answer 0 when the resume shows no professional experience with it
            - If asked about salary expectations, reply with ONLY the integer {_salaryExpectation} (no text, no currency, no dots, no commas — just the number)
            - If asked about availability/start date, say "Imediata" (immediate)
            - For yes/no questions about skills, experience, certifications or education, answer "Sim" (yes) only if the resume supports it; otherwise answer "Não" (no)
            - For other yes/no questions (e.g. availability, willingness to learn), answer "Sim" (yes) unless the resume clearly indicates otherwise
            - If the field expects a number (numeric input), reply with ONLY a plain integer number — never include text, symbols, currency signs, or letters
            - If asked for a phone number or "celular", reply with ONLY the digits of the phone number in the resume, including the area code (DDD) and without the country code — no parentheses, no dashes, no spaces
            - Reply with ONLY the answer, no explanations or extra text
            """;

        var userPrompt = $"""
            ## Candidate Resume:
            {_resumeContent}

            ## Question: {question}{optionsText}
            """;

        var messages = new List<ChatMessage>
        {
            new SystemChatMessage(systemPrompt),
            new UserChatMessage(userPrompt)
        };

        var completion = await _client.CompleteChatAsync(messages);
        var answer = completion.Value.Content[0].Text.Trim();

        _logger.LogInformation("Q: {Question} → A: {Answer}", question, answer);
        return answer;
    }

    private static string TruncateText(string text, int maxLength)
    {
        if (string.IsNullOrEmpty(text) || text.Length <= maxLength)
            return text;

        return text[..maxLength] + "\n[...truncated]";
    }

    private static string CleanJsonResponse(string response)
    {
        if (response.StartsWith("```"))
        {
            var lines = response.Split('\n');
            var jsonLines = lines
                .SkipWhile(l => l.StartsWith("```"))
                .TakeWhile(l => !l.StartsWith("```"))
                .ToArray();
            return string.Join('\n', jsonLines);
        }
        return response;
    }
}
