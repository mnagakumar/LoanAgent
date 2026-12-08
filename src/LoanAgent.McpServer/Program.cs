using Azure;
using Azure.Identity;
using Azure.Search.Documents;
using Azure.Search.Documents.Models;
using ModelContextProtocol.Server;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddMcpServer().WithHttpTransport().WithToolsFromAssembly();
var app = builder.Build();
app.MapGet("/health", () => Results.Ok(new { status = "healthy", mcpEndpoint = "/mcp" }));
app.MapMcp("/mcp");

// Compatibility HTTP endpoints are for internal service-to-service calls; agent tool discovery uses /mcp.
app.MapPost("/tools/vector-search", async (VectorSearchRequest request, IConfiguration config, CancellationToken ct) =>
{
    if (string.IsNullOrWhiteSpace(request.ApplicantId) || string.IsNullOrWhiteSpace(request.TenantId) || string.IsNullOrWhiteSpace(request.Query))
        return Results.BadRequest(new { error = "tenantId, applicantId, and query are required." });
    var endpoint = config["AZURE_SEARCH_ENDPOINT"];
    if (string.IsNullOrWhiteSpace(endpoint)) return Results.Ok(new { documents = Array.Empty<object>(), note = "Azure AI Search is not configured; no evidence was retrieved." });
    var index = config["AZURE_SEARCH_INDEX"] ?? "loan-documents";
    var key = config["AZURE_SEARCH_API_KEY"];
    var client = string.IsNullOrWhiteSpace(key)
        ? new SearchClient(new Uri(endpoint), index, new DefaultAzureCredential())
        : new SearchClient(new Uri(endpoint), index, new AzureKeyCredential(key));
    var options = new SearchOptions { Size = 5, Filter = $"tenantId eq '{OData(request.TenantId)}' and applicantId eq '{OData(request.ApplicantId)}'" };
    options.Select.Add("documentId"); options.Select.Add("title"); options.Select.Add("content");
    var search = await client.SearchAsync<LoanDocument>(request.Query, options, ct);
    var results = new List<object>();
    await foreach (var item in search.Value.GetResultsAsync())
        results.Add(new { item.Document.documentId, item.Document.title, item.Document.content, score = item.Score });
    return Results.Ok(new { documents = results, retrievalMode = "Azure AI Search hybrid lexical/vector index (query-vector generation is configured by the index pipeline)." });
});
app.Run();

static string OData(string value) => value.Replace("'", "''", StringComparison.Ordinal);
public sealed record VectorSearchRequest(string TenantId, string ApplicantId, string Query);
public sealed class LoanDocument { public string? documentId { get; set; } public string? title { get; set; } public string? content { get; set; } }

[McpServerToolType]
public static class LoanMcpTools
{
    [McpServerTool, System.ComponentModel.Description("Run the illustrative, deterministic loan eligibility checks. This is not a credit decision.")]
    public static object AssessEligibility(
        [System.ComponentModel.Description("Credit score from 300 through 850.")] int creditScore,
        [System.ComponentModel.Description("Requested principal amount.")] decimal requestedAmount,
        [System.ComponentModel.Description("Gross monthly income.")] decimal monthlyIncome)
    {
        if (creditScore is < 300 or > 850 || requestedAmount <= 0 || monthlyIncome <= 0)
            throw new ArgumentException("Score must be 300-850 and income/amount must be positive.");
        var reasons = new List<string>();
        if (creditScore < 620) reasons.Add("Below illustrative score threshold of 620.");
        if (requestedAmount / monthlyIncome > 8m) reasons.Add("Amount exceeds illustrative 8x monthly-income check.");
        return new { eligibleForWorkflow = reasons.Count == 0, policyVersion = "illustrative-policy-v1", reasons };
    }

    [McpServerTool, System.ComponentModel.Description("Calculate an estimated fixed-rate monthly payment. Not a loan offer or quote.")]
    public static decimal CalculateMonthlyPayment(decimal principal, decimal annualRatePercent, int termMonths)
    {
        if (principal <= 0 || annualRatePercent < 0 || termMonths <= 0) throw new ArgumentOutOfRangeException(nameof(principal));
        if (annualRatePercent == 0) return decimal.Round(principal / termMonths, 2);
        var rate = (double)(annualRatePercent / 1200m);
        var factor = Math.Pow(1 + rate, termMonths);
        return decimal.Round((decimal)((double)principal * rate * factor / (factor - 1)), 2);
    }

    [McpServerTool, System.ComponentModel.Description("Return the supported workflow task names for a loan application.")]
    public static string[] GetWorkflowTasks() => ["document-verification", "applicant-profile-retrieval", "eligibility-assessment", "loan-calculation", "packet-assembly", "underwriter-review", "signing", "analytics"];
}
