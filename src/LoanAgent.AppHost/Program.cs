var builder = DistributedApplication.CreateBuilder(args);
var mcp = builder.AddProject<Projects.LoanAgent_McpServer>("loan-mcp");
builder.AddProject<Projects.LoanAgent_Service>("loan-agent")
    .WithReference(mcp);
builder.Build().Run();
