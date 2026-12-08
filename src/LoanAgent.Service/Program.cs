using System.Collections.Concurrent;
using Azure;
using Azure.AI.OpenAI;
using Azure.Identity;
using LoanAgent.Contracts;

var builder = WebApplication.CreateBuilder(args);
var cases = new ConcurrentDictionary<string, CaseRecord>();

builder.Services.AddSingleton(cases);
builder.Services.AddSingleton<IAgentRuntime, AgentRuntime>();
builder.Services.AddHttpClient();
builder.Services.AddCors(o => o.AddDefaultPolicy(p => p.AllowAnyOrigin().AllowAnyHeader().AllowAnyMethod()));

var app = builder.Build();
app.UseCors();

app.MapGet("/health", () => Results.Ok(new { status = "healthy" }));

app.MapPost("/api/cases/{caseId}/triage", async (
    string caseId,
    TriageRequest request,
    ConcurrentDictionary<string, CaseRecord> store,
    IAgentRuntime agent,
    IHttpClientFactory httpClientFactory,
    IConfiguration configuration,
    CancellationToken cancellationToken) =>
{
    var eligibility = EvaluateEligibility(request);
    var monthlyPayment = CalculatePayment(request.RequestedAmount, 6.25m, 30);
    var mcpUrl = configuration["MCP_SERVER_URL"] ?? "http://localhost:5081";

    var searchContext = await SearchDocumentsAsync(
        httpClientFactory.CreateClient(), mcpUrl, request.ApplicantId, cancellationToken);

    var summary = await agent.TriageAsync(request, eligibility, searchContext, cancellationToken);

    var tasks = new List<string>
    {
        "Verify applicant documents",
        "Retrieve applicant profile",
        eligibility.Eligible ? "Prepare loan packet" : "Route to underwriter for exception review"
    };

    var status = eligibility.Eligible ? CaseStatus.Verifying : CaseStatus.AwaitingUnderwriter;
    var result = new TriageResult(caseId, status, summary, tasks, eligibility, monthlyPayment);
    store[caseId] = new CaseRecord(result, request, [new AuditEntry("loan-processor", "triage", DateTimeOffset.UtcNow, "Triage workflow created")]);

    return Results.Ok(result);
});

app.MapGet("/api/cases/{caseId}", (string caseId, ConcurrentDictionary<string, CaseRecord> store) =>
    store.TryGetValue(caseId, out var record) ? Results.Ok(record) : Results.NotFound());

app.Run();

static EligibilityDecision EvaluateEligibility(TriageRequest r)
{
    var reasons = new List<string>();
    if (r.CreditScore < 620) reasons.Add("Credit score is below the 620 policy floor.");
    if (r.RequestedAmount / r.MonthlyIncome > 8m) reasons.Add("Requested amount exceeds the 8x monthly-income policy check.");
    if (r.ApplicantId.Length == 0) reasons.Add("Applicant identifier is required.");
    return new EligibilityDecision(reasons.Count == 0, "eligibility-policy-v1", reasons);
}

static decimal CalculatePayment(decimal principal, decimal annualRatePercent, int years)
{
    if (principal <= 0 || years <= 0) return 0;
    var monthlyRate = (double)(annualRatePercent / 1200m);
    var payments = years * 12;
    var factor = Math.Pow(1 + monthlyRate, payments);
    var payment = (double)principal * monthlyRate * factor / (factor - 1);
    return decimal.Round((decimal)payment, 2);
}

static async Task<string> SearchDocumentsAsync(HttpClient client, string mcpUrl, string applicantId, CancellationToken ct)
{
    try
    {
        var response = await client.PostAsJsonAsync($"{mcpUrl}/tools/vector-search", new { applicantId, query = "income and loan documents" }, ct);
        if (!response.IsSuccessStatusCode) return "No retrieval evidence available.";
        return await response.Content.ReadAsStringAsync(ct);
    }
    catch
    {
        return "Document retrieval unavailable; human review required.";
    }
}

public sealed record CaseRecord(TriageResult Result, TriageRequest Request, IReadOnlyList<AuditEntry> Audit);

public interface IAgentRuntime
{
    Task<string> TriageAsync(TriageRequest request, EligibilityDecision eligibility, string retrievalContext, CancellationToken cancellationToken);
}

public sealed class AgentRuntime : IAgentRuntime
{
    private readonly IConfiguration _configuration;

    public AgentRuntime(IConfiguration configuration) => _configuration = configuration;

    public async Task<string> TriageAsync(TriageRequest request, EligibilityDecision eligibility, string retrievalContext, CancellationToken cancellationToken)
    {
        var endpoint = _configuration["FOUNDRY_ENDPOINT"];
        var deployment = _configuration["FOUNDRY_DEPLOYMENT"];
        var apiKey = _configuration["FOUNDRY_API_KEY"];

        if (string.IsNullOrWhiteSpace(endpoint) || string.IsNullOrWhiteSpace(deployment))
            return eligibility.Eligible
                ? "Applicant meets the current policy checks and can proceed to document verification."
                : "Applicant requires underwriter exception review before proceeding.";

        AzureOpenAIClient client;
        if (!string.IsNullOrWhiteSpace(apiKey))
            client = new AzureOpenAIClient(new Uri(endpoint), new AzureKeyCredential(apiKey));
        else
            client = new AzureOpenAIClient(new Uri(endpoint), new DefaultAzureCredential());

        var chat = client.GetChatClient(deployment);
        var prompt = $$"""
            Summarize this loan case in 2 sentences. Do not approve or decline a case.
            ApplicantId={{request.ApplicantId}}
            RequestedAmount={{request.RequestedAmount}}
            MonthlyIncome={{request.MonthlyIncome}}
            CreditScore={{request.CreditScore}}
            DeterministicEligibility={{eligibility.Eligible}}
            PolicyReasons={{string.Join("; ", eligibility.Reasons)}}
            RetrievalEvidence={{retrievalContext}}
            """;

        var response = await chat.CompleteChatAsync([new OpenAI.Chat.UserChatMessage(prompt)], cancellationToken: cancellationToken);
        return response.Value.Content[0].Text;
    }
}
