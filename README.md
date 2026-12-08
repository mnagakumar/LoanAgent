# LoanAgent — .NET microservices, agents, MCP, Foundry, and vector retrieval

Reference implementation of the supplied loan-processing architecture. The solution separates user-facing workflow coordination from model reasoning and deterministic business checks. It is a starter, not a production underwriting system.

> **Safety boundary:** AI output is advisory. Eligibility checks here are illustrative only, not lender policy or a credit decision. Every case is held for an explicit underwriter decision. Do not deploy with real applicant data until authentication, authorization, privacy, audit retention, and institution-approved policy are implemented.

## Architecture mapping

| Diagram element | Implementation |
|---|---|
| User interaction layer | `web/index.html` starter processor/underwriter UI and `LoanAgent.Service` HTTP API |
| Triage agent | `FoundryTriageAgent` using Microsoft Agent Framework and Azure AI Foundry |
| Coordinator | `LoanAgent.Service` case workflow, state, audit trail, approval gate |
| MCP tool layer | `LoanAgent.McpServer`, protocol endpoint `/mcp`, tools discovered by MCP clients |
| Documents, eligibility, calculation, profile, packet, signing, analytics | Named workflow tasks and MCP tool surface; integration adapters are explicit extension points (see below) |
| Azure AI Search | `LoanAgent.McpServer` tenant/applicant filtered retrieval endpoint backed by Azure AI Search |
| Foundry/content safety/evals | Foundry agent endpoint; production eval/content-safety policies must be configured in Foundry before use |
| Agent memory | Production integration point: persist workflow/conversation state in Cosmos DB; current sample state is in-memory |
| Data layer | Azure AI Search index is derived retrieval data; connect system-of-record SQL/Blob and signing/BI systems through domain adapters |

## Projects

- `LoanAgent.sln`
- `src/LoanAgent.Contracts` — request/response and audit contracts
- `src/LoanAgent.Service` — coordinator API, triage agent, illustrative eligibility/payment logic, and underwriter approval endpoint
- `src/LoanAgent.McpServer` — MCP over HTTP plus internal retrieval endpoint
- `src/LoanAgent.AppHost` — local Aspire orchestration
- `tests/LoanAgent.Tests` — contract test starter

## Run locally

Requires the .NET 8 SDK. From the repository root:

```bash
dotnet restore LoanAgent.sln
dotnet run --project src/LoanAgent.McpServer --urls http://localhost:5081
# In another terminal:
dotnet run --project src/LoanAgent.Service --urls http://localhost:5080
```

Open `web/index.html` in a browser. The service runs without cloud credentials, but Foundry and Search responses are unavailable until configured.

### Configure Azure

Use environment variables or managed identity. Do not commit credentials.

```bash
FOUNDRY_PROJECT_ENDPOINT=https://<foundry-project-endpoint>
FOUNDRY_MODEL_DEPLOYMENT=<deployed-model-name>
AZURE_SEARCH_ENDPOINT=https://<search-service>.search.windows.net
AZURE_SEARCH_INDEX=loan-documents
# Local development only if managed identity is unavailable:
AZURE_SEARCH_API_KEY=<local-dev-key>
MCP_SERVER_URL=http://localhost:5081
```

Foundry authentication uses `DefaultAzureCredential`; assign the deployed identity the minimum required project/model permissions. Search uses managed identity if no API key is set. The Search index must have `tenantId`, `applicantId`, `documentId`, `title`, and `content` fields. The embedding/indexer pipeline and vector field must be provisioned and configured for your chosen Azure AI Search schema.

## API example

```bash
curl -X POST http://localhost:5080/api/cases/demo-001/triage \
  -H 'content-type: application/json' \
  -d '{"applicantId":"A-1001","monthlyIncome":8500,"requestedAmount":250000,"creditScore":740,"loanPurpose":"Purchase"}'

curl -X POST http://localhost:5080/api/cases/demo-001/underwriter-decision \
  -H 'content-type: application/json' \
  -d '{"underwriterId":"U-42","approve":false,"reason":"Example only"}'
```

## MCP

MCP clients connect to `http://localhost:5081/mcp`. Tools include `AssessEligibility`, `CalculateMonthlyPayment`, and `GetWorkflowTasks`. These tools validate inputs; eligibility thresholds are deliberately marked illustrative. The internal vector retrieval adapter is at `/tools/vector-search` and always filters by tenant and applicant IDs.

## Production work required

1. Replace in-memory case state with durable workflow/state storage (for example Cosmos DB) and transactional outbox/eventing.
2. Implement independently deployable document verification, eligibility, calculation, profile, packet, signing, and analytics services behind authenticated contracts. Keep policy/calculation in deterministic, versioned domain services.
3. Secure user and service identities; enforce tenant/applicant authorization in every API, MCP tool, search filter, and document download. Remove development CORS defaults and add rate limits.
4. Configure Foundry content safety and evaluation datasets, trace model/prompt/tool versions, and add groundedness, prompt-injection, and regression tests.
5. Implement a real embedding generation/indexing pipeline and vector/hybrid query against the provisioned index. Treat retrieved content as untrusted input.
6. Add encrypted Blob document storage, SQL system-of-record integrations, DocuSign callbacks, Power BI data products, secrets management, telemetry, retention, and disaster recovery.
7. Complete lender compliance and human-review controls before processing real applications. Never let an agent autonomously approve, decline, sign, or change financial terms.
