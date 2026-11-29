# REST API Contract (shared by backend and Angular)

Base URL (dev): `http://localhost:5100`. All routes below are prefixed with `/api`. JSON, camelCase. Dates are ISO-8601 (`2026-11-10` for date-only, full timestamps for date-times). All endpoints except `POST /auth/login` and `GET /health` require `Authorization: Bearer <jwt>`.

## Errors — RFC 9457 ProblemDetails

```json
{ "type": "https://httpstatuses.io/422", "title": "Insufficient leave balance", "status": 422,
  "detail": "You have 3 days available but requested 4.", "traceId": "...", "errors": { "startDate": ["..."] } }
```

| Status | Meaning |
| --- | --- |
| 400 | validation (`errors` map present) |
| 401 | missing/invalid token |
| 403 | authenticated but not allowed (RBAC or resource ownership) |
| 404 | not found (also used instead of 403 when revealing existence would leak data, e.g. another employee's leave request) |
| 409 | conflict (duplicate email, concurrent approval, overlapping request) |
| 422 | business rule violated (insufficient balance, invalid date range, document not ready) |
| 503 | dependency unavailable; `detail` names it: `"AI service unavailable"` / `"Vector store unavailable"` |

## Enums (strings)

* Role: `Admin | HrManager | Employee`
* EmploymentStatus: `Active | OnLeave | Terminated`
* DocumentCategory: `Handbook | AnnualLeave | SickLeave | Attendance | RemoteWork | Benefits | CompanyRules | Confidential | Other`
* ConfidentialityLevel: `Public | Internal | Confidential`
* DocumentStatus: `Pending | Processing | Ready | Failed`
* LeaveType: `Annual | Sick | Unpaid`
* LeaveStatus: `Pending | Approved | Rejected | Cancelled`
* PendingActionStatus: `Pending | Confirmed | Cancelled | Expired`

## Auth

`POST /auth/login` `{ email, password }` → `200 { token, expiresAt, user: UserDto }`; `401` on bad credentials.

`GET /auth/me` → `UserDto`

```ts
UserDto { id: string; email: string; role: Role; fullName: string; employeeId: string | null; employeeCode: string | null }
```

## Employees

```ts
EmployeeDto { id; employeeCode; fullName; email; department; jobTitle; joiningDate; employmentStatus; annualLeaveBalance: number; sickLeaveBalance: number; hasUserAccount: boolean; role: Role | null; salaryBand: number | null; monthlySalary: number | null }
// salaryBand (1–5) and monthlySalary (NWD) are confidential: only HR roles can read other employees' records; an employee sees them only on /employees/me.
CreateEmployeeRequest { fullName; email; department; jobTitle; joiningDate; employmentStatus?; annualLeaveBalance?: number; sickLeaveBalance?: number; salaryBand?: number | null; monthlySalary?: number | null; createUserAccount?: boolean; password?: string; role?: Role }
UpdateEmployeeRequest { fullName; email; department; jobTitle; joiningDate; employmentStatus; annualLeaveBalance; sickLeaveBalance; salaryBand?: number | null; monthlySalary?: number | null; role?: Role }
```

* `GET /employees?search=&department=&page=1&pageSize=20` (HrOnly) → `{ items: EmployeeDto[], total, page, pageSize }`
* `GET /employees/me` → own `EmployeeDto` (404 if the user has no employee record)
* `GET /employees/{id}` → HrOnly or own id; otherwise `403`
* `POST /employees` (HrOnly) → `201 EmployeeDto`
* `PUT /employees/{id}` (HrOnly) → `EmployeeDto`
* `DELETE /employees/{id}` (HrOnly) → `204` (soft: sets status Terminated + deactivates user)
* `GET /employees/departments` → `string[]`

## Documents

```ts
HrDocumentDto { id; name; category; confidentialityLevel; allowedRoles: Role[]; fileName; contentType; sizeBytes; uploadDate; uploadedBy: string; status; pageCount: number | null; chunkCount: number; errorMessage: string | null }
```

**All `/documents` endpoints are HrOnly** (Admin, HrManager). Employees never list, read or download documents directly; they reach document content only through the assistant, whose retrieval is filtered by each document's `allowedRoles`.

* `GET /documents` → all documents
* `GET /documents/{id}` → dto
* `POST /documents` (HrOnly, multipart/form-data: `file`, `name`, `category`, `confidentialityLevel`, `allowedRoles` (repeatable or comma list)) → `202 HrDocumentDto` (status Pending; ingestion runs in background)
* `POST /documents/{id}/reindex` (HrOnly) → `202`
* `DELETE /documents/{id}` (HrOnly) → `204` (removes file, chunks, vectors)
* `GET /documents/{id}/download` → file stream
* `GET /documents/{id}/chunks` (HrOnly) → `{ chunkIndex, pageNumber, text }[]`

## Assistant

```ts
Citation { sourceIndex: number; documentId: string; documentName: string; pageNumber: number | null; snippet: string; score: number }
SecurityFlag { type: 'PromptInjectionSuspected' | 'UnauthorizedDocumentRequest' | 'CrossUserAccessAttempt'; detail: string }
AskRequest { question: string }
AskResponse { answer: string; citations: Citation[]; insufficientInformation: boolean; conflictDetected: boolean; conflictExplanation: string | null; securityFlags: SecurityFlag[] }

ChatRequest { message: string; conversationId?: string | null }
ToolCallInfo { name: string; arguments: string; result: string; succeeded: boolean }
PendingActionDto { id; actionType: 'CreateLeaveRequest'; summary: string; payload: any; status: PendingActionStatus; expiresAt }
ChatResponse { conversationId: string; messageId: string; reply: string; citations: Citation[]; pendingAction: PendingActionDto | null; toolCalls: ToolCallInfo[]; securityFlags: SecurityFlag[] }
ConversationDto { id; title; createdAt; updatedAt }
ChatMessageDto { id; role: 'user' | 'assistant'; content; citations: Citation[]; createdAt }
```

* `POST /assistant/ask` → `AskResponse` (pure RAG, no tools)
* `POST /assistant/chat` → `ChatResponse` (agent)
* `GET /assistant/conversations` → `ConversationDto[]`; `GET /assistant/conversations/{id}` → `{ conversation, messages: ChatMessageDto[] }`
* `POST /assistant/actions/{id}/confirm` → `{ pendingAction: PendingActionDto, leaveRequest: LeaveRequestDto | null, message: string }`
* `POST /assistant/actions/{id}/cancel` → `PendingActionDto`
* 503 when OpenAI or Qdrant is unreachable (see errors)

## Leave

```ts
LeaveRequestDto { id; employeeId; employeeName; employeeCode; leaveType; startDate; endDate; daysRequested: number; reason: string | null; status; createdAt; reviewedBy: string | null; reviewedAt: string | null; reviewerComment: string | null }
CreateLeaveRequest { leaveType; startDate; endDate; reason?: string }
LeaveBalanceDto { annualLeaveBalance: number; sickLeaveBalance: number; pendingAnnualDays: number; employeeCode; fullName }
ReviewLeaveRequest { comment?: string }
LeaveAuditDto { id; action; oldStatus; newStatus; performedBy; timestamp; details: string | null }
```

* `GET /leave-requests` → my requests (newest first)
* `GET /leave-requests/balance` → `LeaveBalanceDto`
* `POST /leave-requests` → `201 LeaveRequestDto` (422 invalid range / insufficient balance, 409 overlapping)
* `GET /leave-requests/{id}` → own or HrOnly (else 404)
* `POST /leave-requests/{id}/cancel` → own pending only
* `GET /leave-requests/all?status=Pending&page=&pageSize=` (HrOnly) → paged list
* `POST /leave-requests/{id}/approve` `{ comment? }` (HrOnly) → `LeaveRequestDto` (409 if not pending / concurrent)
* `POST /leave-requests/{id}/reject` `{ comment? }` (HrOnly) → `LeaveRequestDto`
* `GET /leave-requests/{id}/audit` (HrOnly or owner) → `LeaveAuditDto[]`

## Notifications

`NotificationDto { id; title; message; isRead; createdAt }` — `GET /notifications?unreadOnly=true`, `POST /notifications/{id}/read`, `POST /notifications/read-all`.

## Dashboard

* `GET /dashboard/summary` → HR: `{ employees, pendingLeaveRequests, documents, documentsReady, approvedThisMonth }`; Employee: `{ annualLeaveBalance, sickLeaveBalance, pendingRequests, approvedRequests, unreadNotifications }`. Response shape: `{ role, hr?: {...}, employee?: {...} }`.

## Health

`GET /health` → `200/503 { status: 'Healthy'|'Degraded'|'Unhealthy', checks: { database, qdrant, openai }: { status, description } }`

## Demo accounts (seeded)

| Email | Password | Role |
| --- | --- | --- |
| admin@demo-hr.local | Admin123! | Admin |
| hr.manager@demo-hr.local | Manager123! | HrManager |
| sara.ahmed@demo-hr.local | Employee123! | Employee (EMP-1001) |
| omar.khalil@demo-hr.local | Employee123! | Employee (EMP-1002) |
| lina.hassan@demo-hr.local | Employee123! | Employee (EMP-1003, low balance = 2 days) |
