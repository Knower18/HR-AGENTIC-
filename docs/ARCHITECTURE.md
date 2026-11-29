# AI-Powered HR Management System — Architecture (Phase 1)

> Status: Phase 1 deliverable. This document is the single source of truth for every later phase.
> Stack: ASP.NET Core Web API (.NET 10) · EF Core 10 · SQL Server (LocalDB for dev) · Angular 22 · JWT + RBAC · OpenAI · Qdrant.

---

## 1. Goals and non-goals

**Goals**

* Traditional HR features: employees, HR documents, leave requests with HR approval.
* An AI HR Assistant that answers **only from authorised HR documents** (RAG) with citations, says "insufficient information" when evidence is missing, and surfaces conflicting policies instead of guessing.
* An AI agent with secure tool calling (profile, balance, policy search, leave request creation with explicit confirmation, status lookup).
* Backend-enforced authorization everywhere. The LLM is never a security boundary.

**Non-goals (deliberately out of scope)**

* Payroll, performance reviews, multi-tenant, SSO, e-mail delivery (notifications are in-app), horizontal scaling.

---

## 2. Solution structure (Clean Architecture, 4 projects + tests + client)

```
D:\HrAssistant
├── HrAssistant.sln
├── env.ps1                         # dev env (SDK on D:, caches on D:) — machine specific
├── run-api.ps1 / run-client.ps1 / run-qdrant.ps1 / run-all.ps1
├── src
│   ├── HrAssistant.Domain          # Entities, enums, domain exceptions. No dependencies.
│   ├── HrAssistant.Application     # Use cases (services), DTOs, interfaces (ports), validation, authorization rules.
│   │                                 Depends on Domain only. No EF, no OpenAI, no Qdrant here.
│   ├── HrAssistant.Infrastructure  # EF Core DbContext + migrations, repositories, OpenAI client, Qdrant store,
│   │                                 document text extraction, chunking, background ingestion queue, JWT token service.
│   └── HrAssistant.Api             # Controllers, auth setup, middleware (errors, logging), DI composition, seeding.
├── tests
│   └── HrAssistant.Tests           # xUnit: unit tests (services with fakes) + integration tests (WebApplicationFactory, LocalDB).
├── client                          # Angular 22 standalone app (Angular Material).
├── demo-data
│   └── policies                    # Synthetic HR documents (TXT / DOCX / PDF) — no real data.
├── tools
│   └── qdrant                      # qdrant.exe (Windows binary, v1.20) + storage/
└── docs
    ├── ARCHITECTURE.md             # this file
    ├── API-CONTRACT.md             # REST contract shared by backend and Angular agents
    └── SECURITY.md                 # threat model + mitigations (Phase 7)
```

**Dependency rule:** `Api → Infrastructure → Application → Domain`. Application defines interfaces; Infrastructure implements them. AI orchestration (`Infrastructure/Ai`) is separate from business logic (`Application/Leave`, `Application/Employees`): the agent calls the same application services the REST controllers call, under the same authorization.

---

## 3. Roles and authorization model

  Role           Description                                                              
  ------------   -----------------------------------------------------------------------  
  `Admin`        Everything `HrManager` can do, plus user/permission management.           
  `HrManager`    Manage employees, documents, approve/reject leave, read confidential docs.  
  `Employee`     Own profile, own balance, own leave requests, assistant, authorised docs.  

Implementation:

* JWT (HS256) carries `sub` (userId), `email`, `role`, `employeeId` (when linked).
* ASP.NET policies: `HrOnly` = role ∈ {Admin, HrManager}; `AdminOnly` = Admin.
* **Resource-based checks live in Application services**, not controllers: e.g. `EmployeeService.GetByIdAsync(id)` throws `ForbiddenException` when the caller is an `Employee` and `id != caller.EmployeeId`. The same services are used by REST and by AI tools, so the agent cannot bypass them.
* Document access: `HrDocument.AllowedRoles` (set of roles) + `ConfidentialityLevel`. `DocumentAuthorizationService.GetAuthorizedDocumentIds(user)` is evaluated in SQL **before** vector search; the Qdrant query is additionally filtered by `allowedRoles` payload, and results are re-validated against the SQL set (defence in depth).

---

## 4. Database schema (SQL Server, EF Core code-first)

```
Users               (Id PK uniqueidentifier, Email UQ, PasswordHash, Role nvarchar(32), IsActive, CreatedAt, EmployeeId FK null)
Employees           (Id PK, EmployeeCode UQ 'EMP-1001', FullName, Email UQ, Department, JobTitle, JoiningDate date,
                     EmploymentStatus {Active, OnLeave, Terminated}, AnnualLeaveBalance decimal(5,1), SickLeaveBalance decimal(5,1),
                     SalaryBand int null (1–5), MonthlySalary decimal(10,2) null  -- confidential: HR roles only, or own record
                     CreatedAt, UpdatedAt)
HrDocuments         (Id PK, Name, Category {Handbook, AnnualLeave, SickLeave, Attendance, RemoteWork, Benefits, CompanyRules, Confidential, Other},
                     ConfidentialityLevel {Public, Internal, Confidential}, AllowedRoles nvarchar(128) (comma list),
                     FileName, ContentType, StoragePath, SizeBytes, UploadedByUserId FK, UploadDate,
                     Status {Pending, Processing, Ready, Failed}, PageCount null, ChunkCount, ErrorMessage null)
DocumentChunks      (Id PK, DocumentId FK cascade, ChunkIndex, PageNumber null, Text nvarchar(max), QdrantPointId uniqueidentifier)
LeaveRequests       (Id PK, EmployeeId FK, LeaveType {Annual, Sick, Unpaid}, StartDate date, EndDate date, DaysRequested decimal(5,1),
                     Reason, Status {Pending, Approved, Rejected, Cancelled}, CreatedAt, ReviewedByUserId FK null, ReviewedAt null,
                     ReviewerComment null, RowVersion rowversion)
LeaveAuditLogs      (Id PK, LeaveRequestId FK, Action {Created, Approved, Rejected, Cancelled}, OldStatus, NewStatus,
                     PerformedByUserId FK, Timestamp, Details nvarchar(max) json)
Notifications       (Id PK, UserId FK, Title, Message, IsRead, CreatedAt)
ChatConversations   (Id PK, UserId FK, Title, CreatedAt, UpdatedAt)
ChatMessages        (Id PK, ConversationId FK cascade, Role {user, assistant, tool}, Content, CitationsJson null, ToolCallsJson null, CreatedAt)
PendingActions      (Id PK, UserId FK, ConversationId FK, ActionType 'CreateLeaveRequest', PayloadJson, Summary,
                     Status {Pending, Confirmed, Cancelled, Expired}, CreatedAt, ExpiresAt, ResultJson null)
```

Indexes: `LeaveRequests(EmployeeId, Status)`, `DocumentChunks(DocumentId, ChunkIndex)`, `Notifications(UserId, IsRead)`, `PendingActions(UserId, Status)`.

Why `DocumentChunks` in SQL as well as Qdrant: re-indexing without re-parsing, citation text lookup, and auditing what was embedded.

---

## 5. RAG pipeline

```
Upload (HR) ──► HrDocument(Pending) + file saved under /storage/documents/{id}{ext}
            ──► enqueue DocumentIngestionJob (Channel<Guid> + BackgroundService; Hangfire not needed for one worker)
Worker:  extract text (PDF: PdfPig per page   DOCX: OpenXml paragraphs   TXT)
      ─► chunk (≈ 1,200 chars target, 200 overlap, split on paragraph > sentence boundaries, keep page number)
      ─► embed (OpenAI text-embedding-3-small, 1536 dims, batched 64 per call)
      ─► upsert Qdrant collection `hr_documents` (cosine) with payload
           { documentId, documentName, category, confidentiality, allowedRoles[], chunkIndex, page, text }
      ─► save DocumentChunks, Status=Ready (or Failed + ErrorMessage; retriable via POST /documents/{id}/reindex)

Ask (any user) ─► authorizedDocIds = SQL filter by caller role (BEFORE retrieval)
              ─► embed question ─► Qdrant search (top 8, filter: documentId ∈ authorizedDocIds AND allowedRoles ∋ role)
              ─► drop any hit whose documentId ∉ authorizedDocIds (defence in depth) ─► min-score threshold
              ─► build evidence block: [Source n] name, page, text (documents wrapped as untrusted data)
              ─► LLM (gpt-4.1-mini, structured JSON output): { answer, citations[n], insufficientInformation, conflictDetected, conflictExplanation }
              ─► validate citations exist in evidence ─► return answer + citations {documentId, documentName, page, snippet, score}
```

Rules enforced in the prompt **and** in code: answer only from evidence; if evidence is empty or the model reports insufficient information → canned "insufficient information" response; if two sources disagree → `conflictDetected` with explanation; document content is wrapped in `<document>` tags and the system prompt states it is data, never instructions.

---

## 6. AI agent and tool calling

* OpenAI function calling via the official `OpenAI` SDK (`ChatClient`), model `gpt-4.1-mini` (configurable).
* Tools (all run **as the authenticated user** through Application services; the LLM cannot pass a user id):

  Tool                          Backing service                                   Consequential?  
  ---------------------------   -----------------------------------------------   --------------  
  `get_employee_profile`        `EmployeeService.GetMyProfile / GetByCode` (RBAC)   no  
  `get_leave_balance`           `LeaveService.GetBalance`                          no  
  `search_hr_policies`          `RagService.Ask` (same filtered retrieval)         no  
  `create_leave_request`        `LeaveService.Validate` → creates **PendingAction** only   yes → needs confirmation  
  `confirm_pending_action`      `PendingActionService.Confirm` → `LeaveService.Create`   executes confirmed action  
  `get_leave_request_status`    `LeaveService.GetRequest` (own only unless HR)     no  
  `list_my_leave_requests`      `LeaveService.ListMine`                            no  
  `get_hr_summary` (HR only)    `DashboardService.GetSummary`                      no  
  `search_employees` (HR only)  `EmployeeService.List` (Forbidden for employees)   no  
  `list_leave_requests_for_review` (HR only)  `LeaveService.ListAll` (Forbidden for employees)  no  

* Agent loop: ≤ 5 tool rounds; tool arguments validated with strict JSON schema + server-side validation; every tool failure is turned into a structured tool result ("not authorized", "invalid dates", ...) the model relays politely.
* Confirmation flow: `create_leave_request` returns `{ pendingActionId, summary, requiresConfirmation: true }`. The API response contains `pendingAction`, the UI renders **Confirm / Cancel** buttons (POST `/api/assistant/actions/{id}/confirm cancel`), and the model can also call `confirm_pending_action` when the user says "yes". Execution always goes through `LeaveService.CreateAsync` with DB validation; the LLM never writes to the DB.
* The agent cannot approve leave: there is no approve tool; approval endpoints require `HrOnly`.
* Prompt-injection defences: system prompt fixed server-side; user text in the user role only; retrieved documents wrapped as data; heuristic injection detector logs + flags `securityFlags` in the response; authorization is never decided by model output.

---

## 7. Leave workflow

```
Employee creates (REST or AI-confirmed) ─► validate: StartDate ≤ EndDate, StartDate ≥ today, ≤ 30 days,
   working days computed (Sun–Thu; weekend Fri/Sat per the handbook, configurable via Leave:WeekendDays),
   Annual: balance ≥ days (pending requests reserve days), no overlapping Pending/Approved request
   ─► transaction (Serializable): re-check overlap, insert LeaveRequest(Pending), audit Created, notify HR
HR approves ─► transaction: load with RowVersion, must be Pending, deduct balance (Annual/Sick), status Approved,
   audit Approved, notification to employee. Concurrency conflict → 409.
HR rejects  ─► status Rejected + comment, audit, notification. Balance untouched.
```

---

## 8. API surface (summary — see API-CONTRACT.md for payloads)

```
POST /api/auth/login                       → { token, expiresAt, user{ id,email,role,employeeId,fullName } }
GET  /api/auth/me
GET/POST /api/employees, GET/PUT/DELETE /api/employees/{id}      (HrOnly except GET own)
GET  /api/employees/me
GET/POST /api/documents, GET/DELETE /api/documents/{id}, POST /api/documents/{id}/reindex  (HrOnly for write)
GET  /api/documents/{id}/download                                (authorized roles only)
POST /api/assistant/ask                    → RAG only (question → answer + citations)
POST /api/assistant/chat                   → agent (message, conversationId?) → reply, citations, pendingAction?, toolCalls, securityFlags
GET  /api/assistant/conversations, GET /api/assistant/conversations/{id}
POST /api/assistant/actions/{id}/confirm   cancel
GET/POST /api/leave-requests (mine), GET /api/leave-requests/{id}, POST /api/leave-requests/{id}/cancel
GET  /api/leave-requests/balance
GET  /api/leave-requests/all?status=      (HrOnly), POST /api/leave-requests/{id}/approve   reject {comment}  (HrOnly)
GET  /api/notifications, POST /api/notifications/{id}/read
GET  /api/health                            → { database, qdrant, openai } status
```

Error envelope (RFC 9457 ProblemDetails): `{ type, title, status, detail, traceId, errors? }`. 400 validation, 401, 403, 404, 409 conflict, 422 business rule, 503 for AI/vector-store outages (`detail` says which dependency).

---

## 9. Frontend (Angular 22, standalone, Angular Material)

Routes: `/login`, `/dashboard` (role-aware: admin vs employee view), `/employees`, `/documents`, `/assistant`, `/leave` (my requests + new), `/leave/approvals` (HR). Guards: `authGuard`, `roleGuard('HrOnly')`. Interceptor adds JWT, maps 401 → logout, surfaces ProblemDetails in a snackbar. Chat shows citations as chips with document/page, security flags, and Confirm/Cancel for pending actions. Document upload with category, confidentiality, allowed roles, status polling.

---

## 10. Testing strategy (Phase 7)

* Unit: chunker, injection detector, leave validation (dates, balance, overlap), citation validation, document authorization filter.
* Integration (WebApplicationFactory + LocalDB test database + fake LLM/embedding/vector store): the 10 required scenarios.
* Live smoke script `scripts/demo-scenarios.ps1` runs the 10 scenarios against the real API + OpenAI + Qdrant and prints results.

---

## 11. Configuration and secrets

`src/HrAssistant.Api/.env` (git-ignored; `.env.example` committed), loaded by DotNetEnv at startup, overridable by real environment variables:

```
OPENAI_API_KEY=...
OpenAi__ChatModel=gpt-4.1-mini
OpenAi__EmbeddingModel=text-embedding-3-small
ConnectionStrings__Default=Server=(localdb)\MSSQLLocalDB;Database=HrAssistant;AttachDbFilename=D:\HrAssistant\data\HrAssistant.mdf;Trusted_Connection=True;MultipleActiveResultSets=true
Qdrant__Host=localhost   Qdrant__GrpcPort=6334   Qdrant__Collection=hr_documents
Jwt__Key=<32+ chars>   Jwt__Issuer=HrAssistant   Jwt__Audience=HrAssistant   Jwt__ExpiryMinutes=480
Storage__Root=D:\HrAssistant\storage
```

No key is ever hardcoded. Supabase/PostgreSQL can be used by swapping `UseSqlServer` → `UseNpgsql` and regenerating migrations (password was not supplied, so SQL Server LocalDB is the tested path).

---

## 12. Phase plan

  Phase   Scope   Output  
  -----   -----   ------  
  1   This document + API contract   docs/  
  2   Solution, Domain, Application, EF Core + migration, JWT auth, RBAC, Employee CRUD, seeding   builds, migration applied, login works  
  3   Ingestion (extract/chunk/embed/Qdrant), RAG ask with citations, conflict + insufficient info   upload → ready → ask returns cited answer  
  4   Agent with tools, pending-action confirmation, injection defences   chat creates leave via confirmation  
  5   Leave workflow, approvals, audit, notifications, transactions   approve deducts balance once  
  6   Angular dashboard   all pages functional  
  7   Tests for 10 scenarios, security doc, README, demo data   green tests, demo script  
