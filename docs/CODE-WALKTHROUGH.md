# Code walkthrough — what to open and what to say (15 minutes)

Open the files in this order. Each block = one file, one sentence of "why", and the lines to point at.

---

## 1. Shape of the solution (1 min)

**Open:** `HrAssistant.sln`, then the Explorer tree.

> "Clean architecture with four projects. `Domain` has entities and enums only. `Application` has the use cases and
> the interfaces (ports) it needs. `Infrastructure` implements those ports: EF Core, OpenAI, Qdrant, PDF/DOCX parsing.
> `Api` is controllers, JWT, middleware and DI. Dependencies only point inward: Api → Infrastructure → Application → Domain.
> AI orchestration lives in `Application/Assistant`; business rules live in `Application/Leave` and `Employees`.
> The agent calls the *same* services as the REST controllers, so it can never bypass authorization."

---

## 2. Authentication and RBAC (2 min)

**Open:** `src/HrAssistant.Api/Program.cs`
- JWT bearer setup: issuer, audience, signing key from `.env` (`Jwt__Key`, must be ≥ 32 chars or startup fails).
- `SetFallbackPolicy(RequireAuthenticatedUser)` → every endpoint needs a token unless `[AllowAnonymous]`.
- Policies `HrOnly` (Admin, HrManager) and `AdminOnly`.

**Open:** `src/HrAssistant.Api/Services/CurrentUser.cs`
> "Identity comes only from validated JWT claims: user id, role, employee id. Never from the request body or the model."

**Open:** `src/HrAssistant.Application/Employees/EmployeeService.cs` → `GetByIdAsync`, `GetByCodeAsync`, `RequireHr()`
> "Controllers give a fast 403 via policies, but the real rule is in the service: an Employee can only read their own
> record, HR can read everyone. Because the AI tools call this same method, the model cannot read someone else's data."

**Open:** `src/HrAssistant.Api/Controllers/DocumentsController.cs` — class-level `[Authorize(Policy = HrOnly)]`
> "Document management is HR-only. Employees get document knowledge only through the assistant, which is role-filtered."

---

## 3. Data model (1 min)

**Open:** `src/HrAssistant.Domain/Entities/` (Employee, HrDocument, LeaveRequest, PendingAction)
- `HrDocument.AllowedRoles` + `IsAccessibleBy(role)` — per-document access list.
- `LeaveRequest.RowVersion` — optimistic concurrency so a request can't be approved twice.
- `Employee.SalaryBand / MonthlySalary` — confidential fields, HR-only through the service.
- `PendingAction` — an AI-proposed action waiting for a human click.

**Open:** `src/HrAssistant.Infrastructure/Persistence/AppDbContext.cs` + `Configurations/`, `Migrations/`
> "EF Core code-first, enums stored as strings, migrations applied at startup, then an idempotent seeder."

---

## 4. RAG pipeline (4 min) — the core of the assessment

**Open:** `src/HrAssistant.Application/Documents/DocumentIngestionService.cs`
> "Upload → extract text per page → chunk → embed → upsert to Qdrant → save chunks in SQL → status Ready.
> It runs on a background worker (`Infrastructure/Ingestion/DocumentIngestionWorker.cs`, a Channel-based queue —
> simpler than Hangfire for one worker). Failures set status Failed with the error, and `reindex` retries."

**Open:** `src/HrAssistant.Infrastructure/Documents/TextChunker.cs`
> "~1,200 characters, 200 overlap, split on paragraphs then sentences, never mid-word, never across a page —
> so every chunk knows its page number and citations are exact."

**Open:** `src/HrAssistant.Application/Documents/DocumentAuthorizationService.cs`
> "This runs **before** retrieval. In SQL: which Ready documents may this role read? Admin/HR: all; Employee: only
> documents whose AllowedRoles contains Employee."

**Open:** `src/HrAssistant.Application/Assistant/RagService.cs` → `AskAsync`
- Step 2: authorized ids (SQL). Empty set → canned "insufficient information", **no LLM call**.
- Step 3: embed question, search Qdrant **with the document-id + role filter pushed into the query**.
- Step 4: defence in depth — any hit outside the authorized set is dropped and logged.
- `SelectDiverse`: max N chunks per document so a second policy that disagrees still reaches the model (conflict detection).
- Step 5: structured answer; citations validated against the evidence indexes (the model can only cite what it was given).
- `GuardAi` / `GuardVectorStore`: OpenAI or Qdrant failures become **503 ProblemDetails**, never 500.

**Open:** `src/HrAssistant.Infrastructure/VectorStore/QdrantVectorStore.cs` → `SearchAsync`
> "Qdrant filter: `must documentId ∈ authorized` and, for employees, `allowedRoles contains role`. Both fields have
> keyword payload indexes."

**Open:** `src/HrAssistant.Infrastructure/Ai/OpenAiAnswerGenerator.cs`
- Fixed server-side system prompt; evidence wrapped in `<document>` tags declared **untrusted data**.
- Strict JSON schema output: `answer, citedSources, insufficientInformation, conflictDetected, conflictExplanation`.
> "Rule 4 tells the model to report both positions when documents disagree — that's how the 21 vs 24 days conflict
> between the Handbook and the Annual Leave Policy is surfaced instead of silently picking one."

---

## 5. AI agent and tool calling (3 min)

**Open:** `src/HrAssistant.Application/Assistant/AgentPrompts.cs`
> "System prompt is built by the server: today's date, the user's name, role and employee code come from the JWT,
> not from the chat. Strict scope: HR topics only. Rule 3/4: create_leave_request only *prepares*; confirm only after
> the user explicitly says yes. Rule 5: it can never approve."

**Open:** `src/HrAssistant.Application/Assistant/Tools/IAgentTool.cs` and `Tools/LeaveRequestTools.cs`
- Every tool has a strict JSON schema (`additionalProperties: false`).
- No tool takes a caller id — tools run as the authenticated user through the same services.
- `create_leave_request`: validates via `LeaveService.ValidateAsync`, then only inserts a `PendingAction` and returns
  `requiresConfirmation: true`.
- `IsConsequential` flags the two tools that change state.

**Open:** `src/HrAssistant.Application/Assistant/PendingActionService.cs` → `ConfirmAsync`
> "The only path that creates the leave request. It loads the action **for the current user only**, checks it is
> Pending and not expired, then calls `LeaveService.CreateAsync` — the same transactional code as the REST endpoint."

**Open:** `src/HrAssistant.Application/Assistant/AgentService.cs` → `ChatAsync`
> "One chat turn: sanitize + injection flags → load conversation → system prompt + last 20 messages → tool loop
> (max 5 rounds, in `Infrastructure/Ai/OpenAiAgentChatClient.cs`) → collect tool calls, citations and any pending
> action from typed tool results (never from model text) → persist → return."

**Open:** `src/HrAssistant.Application/Assistant/Tools/HrTools.cs`
> "HR-only tools (headcount, directory with compensation, pending reviews). Authorization isn't decided here —
> the services throw Forbidden for employees and the tool returns a structured `not_authorized` result."

**Open:** `src/HrAssistant.Application/Assistant/Security/PromptInjectionDetector.cs`
> "Heuristics only — they flag and log; they are never the security boundary. The boundary is the backend RBAC."

---

## 6. Leave workflow and transactions (2 min)

**Open:** `src/HrAssistant.Application/Leave/LeaveRules.cs`
> "Pure, unit-tested rules: start ≤ end, not in the past, ≤ 30 days, working days > 0 (Sun–Thu week), balance minus
> days already reserved by pending requests, no overlap."

**Open:** `src/HrAssistant.Application/Leave/LeaveService.cs` → `CreateAsync`, `ReviewAsync`
- Create: `Serializable` transaction, overlap re-checked inside, audit row, HR notification.
- Approve/Reject: must be Pending, deduct balance, audit with balance before/after, notify employee, single
  `SaveChanges`; `DbUpdateConcurrencyException` (RowVersion) → 409. Balance can never be deducted twice.

---

## 7. Frontend (1 min)

**Open:** `client/src/app/app.routes.ts` (guards), `core/auth.interceptor.ts`, `core/error.interceptor.ts`,
`features/assistant/assistant.component.ts`
> "Angular 22 standalone + Material, signals. Guards hide HR pages; the backend enforces anyway. The interceptor adds the
> JWT and turns ProblemDetails into readable errors. The chat renders citations, security notices, the conflict banner,
> the Confirm/Cancel card for pending actions, and a 'How I answered' panel with the tool calls."

---

## 8. Tests and reliability (1 min)

**Open:** `tests/HrAssistant.Tests/Integration/` and `docs/TESTING.md`
> "78 tests. Integration tests boot the real API on a LocalDB test database with deterministic fakes for OpenAI and
> Qdrant (`Fakes/`). All 10 required scenarios are mapped to named tests in TESTING.md, including OpenAI failure and
> Qdrant outage → 503. `scripts/demo-scenarios.ps1` runs the scenarios live against the real services."

---

## Likely questions → where the answer is

| Question | Answer / file |
| --- | --- |
| How do you stop the model seeing confidential docs? | `DocumentAuthorizationService` (SQL, before retrieval) + Qdrant filter + post-check in `RagService` step 4 |
| How do you stop prompt injection? | Server-side prompts, documents as data (`OpenAiAnswerGenerator`), flags (`PromptInjectionDetector`), and RBAC in services — the model never decides authorization |
| Can the AI approve leave? | No approve tool exists; approve endpoints are HrOnly; `AgentPrompts` rule 5 |
| What if OpenAI / Qdrant is down? | `DependencyUnavailableException` → 503 ProblemDetails (`ExceptionHandlingMiddleware`); health endpoint shows Degraded |
| Why chunks in SQL as well as Qdrant? | Re-index without re-parsing, auditing, citation snippets (`DocumentChunk`) |
| Why no Hangfire? | One in-process worker (Channel) is enough and simpler; swap is a one-class change |
| Why SQL Server LocalDB not Supabase? | Spec said SQL Server; Postgres swap = `UseNpgsql` + regenerate migrations |
| Duplicate requests / double approval? | Serializable transaction + overlap re-check; RowVersion concurrency token → 409 |
| Where are secrets? | `.env` (git-ignored), loaded by DotNetEnv into configuration; nothing hardcoded |
