using var builder = DistributedApplication.CreateBuilder(args);
var mcp = builder.AddProject<Projects.LoanAgent_McpServer>("loan-mcp");
builder.AddProject<Projects.LoanAgent_Service>("loan-coordinator")
    .WithReference(mcp)
    .WithEnvironment("MCP_SERVER_URL", mcp.GetEndpoint("http"));
builder.Build().Run();
