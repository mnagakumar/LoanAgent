# LoanAgent

A reference implementation for a .NET loan-processing agent system aligned with Azure AI Foundry, Microsoft Agent Framework concepts, MCP, Azure AI Search, and microservices.

> Important: agents classify and coordinate work. Deterministic eligibility and loan-calculation services remain the system of record for decisions.

## Solution

- `LoanAgent.Service` — workflow/triage API and agent runtime
- `LoanAgent.McpServer` — MCP-compatible tools for applicant, document, eligibility, calculation, and vector-search operations
- `LoanAgent.Contracts` — shared domain messages
- `LoanAgent.AppHost` — local orchestration metadata
- `LoanAgent.Tests` — unit tests

## Run

Prerequisites: .NET 8 SDK.

```bash
dotnet restore
dotnet run --project src/LoanAgent.McpServer
dotnet run --project src/LoanAgent.Service
```

The service works locally without Azure credentials. Set these variables to enable Azure Foundry:

```bash
export FOUNDRY_ENDPOINT=https://<resource>.openai.azure.com/
export FOUNDRY_DEPLOYMENT=<deployment-name>
export FOUNDRY_API_KEY=<key>
export MCP_SERVER_URL=http://localhost:5081
export AZURE_SEARCH_ENDPOINT=https://<service>.search.windows.net
export AZURE_SEARCH_API_KEY=<key>
export AZURE_SEARCH_INDEX=loan-documents
```

Use Azure Managed Identity when deploying instead of API keys.

## Example API

```bash
curl -X POST http://localhost:5080/api/cases/demo/triage \
  -H 'content-type: application/json' \
  -d '{"applicantId":"A-1001","monthlyIncome":8500,"requestedAmount":450000,"creditScore":740,"loanPurpose":"Purchase"}'
```

## Architecture

```text
Web/BFF -> Workflow API -> Triage Agent
                         -> Deterministic domain tools through MCP
                         -> Azure AI Foundry models
MCP tools -> Azure AI Search vector/hybrid index
          -> SQL/operational stores
          -> Blob document storage
Workflow API -> Cosmos DB / durable state (production integration point)
```

## Security and production notes

- Replace in-memory repositories with Cosmos DB or your durable workflow store.
- Put identity and authorization at every tool boundary.
- Add tenant/case filters to every retrieval and MCP operation.
- Never allow an agent to bypass eligibility or calculation rules.
- Route consequential decisions through underwriter approval.
- Keep document and decision audit evidence; record model, prompt, rule, and tool versions.
- Azure AI Search is a derived retrieval index. Do not treat it as the system of record.
