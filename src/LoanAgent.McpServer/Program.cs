using Azure;
using Azure.Identity;
using Azure.Search.Documents;
using Azure.Search.Documents.Models;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddCors(o => o.AddDefaultPolicy(p => p.AllowAnyOrigin().AllowAnyHeader().AllowAnyMethod()));
var app = builder.Build();
app.UseCors();

app.MapGet("/health", () => Results.Ok(new { status = "healthy", protocol = "loan-mcp-tools-http" }));

app.MapPost("/tools/search-applicant", (SearchApplicantRequest request) =>
    Results.Ok(new
    {
        applicantId = request.ApplicantId,
        status = "active",
        profileCompleteness = 92,
        source = "applicant-system"
    }));

app.MapPost("/tools/calculate-loan", (LoanCalculationRequest request) =>
{
    var annualRate = 0.0625;
    var monthlyRate = annualRate / 12;
    var payments = request.TermMonths;
    var factor = Math.Pow(1 + monthlyRate, payments);
    var payment = request.Principal * monthlyRate * factor / (factor - 1);
    return Results.Ok(new { monthlyPayment = Math.Round(payment, 2), ruleVersion = "loan-calculation-v1" });
});

app.MapPost("/tools/vector-search", async (VectorSearchRequest request, IConfiguration config, CancellationToken ct) =>
{
    var endpoint = config["AZURE_SEARCH_ENDPOINT"];
    var index = config["AZURE_SEARCH_INDEX"] ?? "loan-documents";
    var apiKey = config["AZURE_SEARCH_API_KEY"];

    if (string.IsNullOrWhiteSpace(endpoint))
        return Results.Ok(new { documents = Array.Empty<object>(), note = "Configure Azure AI Search for vector retrieval." });

    SearchClient client;
    if (!string.IsNullOrWhiteSpace(apiKey))
        client = new SearchClient(new Uri(endpoint), index, new AzureKeyCredential(apiKey));
    else
        client = new SearchClient(new Uri(endpoint), index, new DefaultAzureCredential());

    var searchOptions = new SearchOptions
    {
        Size = 5,
        Filter = $"tenantId eq 'demo' and applicantId eq '{EscapeOData(request.ApplicantId)}'"
    };
    searchOptions.Select.Add("documentId");
    searchOptions.Select.Add("title");
    searchOptions.Select.Add("content");

    var response = await client.SearchAsync<LoanDocument>(request.Query, searchOptions, ct);
    var documents = new List<object>();
    await foreach (var result in response.Value.GetResultsAsync())
    {
        documents.Add(new { result.Document.documentId, result.Document.title, result.Document.content, result.Score });
    }
    return Results.Ok(new { documents });
});

app.Run();

static string EscapeOData(string value) => value.Replace("'", "''");

public sealed record SearchApplicantRequest(string ApplicantId);
public sealed record LoanCalculationRequest(decimal Principal, int TermMonths = 360);
public sealed record VectorSearchRequest(string ApplicantId, string Query);
public sealed class LoanDocument
{
    public string? documentId { get; set; }
    public string? title { get; set; }
    public string? content { get; set; }
}
