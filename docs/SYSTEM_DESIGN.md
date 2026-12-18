# System Design: Arthavest Wealth Portal

Written before implementation and kept in step with the code.
Assumptions referenced as `A-nn` are defined in [ASSUMPTIONS.md](ASSUMPTIONS.md).
Reasons and rejected alternatives are in [DESIGN_DECISIONS.md](DESIGN_DECISIONS.md).

## 1. Requirements

### 1.1 Explicit (from the assignment sheet)

| ID | Requirement | Where it is met |
|---|---|---|
| R1 | Register and create profiles | Identity + Profile modules |
| R2 | Apply for banking products | Products + Applications modules |
| R3 | Upload KYC documents | Documents module |
| R4 | Track application status | Applications module (status + history timeline) |
| R5 | Receive approval/rejection notifications | Notifications module (in-app + email) |
| R6 | AI: ticket summarization | Support + AI module |
| R7 | AI: suggested response generation | Support + AI module |
| R8 | AI: sentiment analysis | Support + AI module |
| R9 | AI: next-best actions | Support + AI module |
| R10 | "Secure web application" | Section 11 |
| R11 | Full stack .NET Core + AWS/Azure | .NET 10 + AWS |

### 1.2 Implied (needed for the explicit ones to work)

- Somebody must verify KYC documents and decide applications: a back-office officer (A-02).
- "Customer issues" must come from somewhere: customers raise support tickets (A-03).
- Staff accounts must be created by somebody: an administrator (A-02).
- Financial decisions must be traceable: an audit trail (A-14).

### 1.3 Non-functional

| Quality | Target | How |
|---|---|---|
| Security | OWASP ASVS L1-style controls | Section 11 |
| Integrity | No partial writes, no lost updates | One transaction per use case, unique indexes, `rowversion` |
| Reliability | AI or email outage never blocks a business action | Outbox + retries, AI fallback engine |
| Performance | Typical API read under 300 ms locally | Projection queries, paging, indexes |
| Scalability | Horizontal scale-out of the API | Stateless API, JWT, shared DB and object storage |
| Maintainability | New developer can place any rule quickly | Four layers, one-way dependencies |
| Observability | Any failed request traceable | Structured JSON logs, correlation ID, health checks |

### 1.4 Out of scope

Core-banking account opening, payments, credit-bureau checks, real KYC-registry integration, mobile apps, deployment itself.

## 2. Users and permissions

| Capability | Customer | KycOfficer | SupportAgent | Admin |
|---|:--:|:--:|:--:|:--:|
| Register self, manage own profile | Yes | | | |
| Browse products | Yes | Yes | Yes | Yes |
| Create / submit / withdraw own application | Yes | | | |
| Upload and view own KYC documents | Yes | | | |
| View any application, verify documents, decide | | Yes | | |
| Raise and reply on own tickets | Yes | | | |
| Work the ticket queue, use AI assistant | | | Yes | |
| Create staff users, activate/deactivate users | | | | Yes |
| Enable/disable products, read audit log, dashboard | | | | Yes |

Admins deliberately cannot decide applications or read tickets: separation of duties (A-15).

## 3. High-level architecture

```mermaid
flowchart LR
  subgraph Browser
    SPA["React + TypeScript SPA"]
  end
  subgraph App["ASP.NET Core 10 (one deployable)"]
    API["REST API /api/v1"]
    BG["Outbox background worker"]
  end
  SPA -- "HTTPS, JWT bearer + refresh cookie" --> API
  API -- "EF Core" --> DB[("SQL Server / Amazon RDS")]
  BG -- "poll outbox" --> DB
  API -- "IDocumentStorage" --> S3["Local disk (dev) / Amazon S3 (prod)"]
  BG -- "IEmailSender" --> SES["File drop / Amazon SES (adapter ready)"]
  API -- "ITicketAssistant" --> AI["Rule engine / Google Gemini / Claude on Bedrock"]
  BG -- "auto-analyse new tickets" --> AI
```

A **modular monolith**: one process, clear internal modules. Four or five modules, one team and one database do not justify microservices.

## 4. Backend architecture

```mermaid
flowchart TB
  Api["WealthPortal.Api<br/>controllers, middleware, auth policies, composition root"]
  Infra["WealthPortal.Infrastructure<br/>EF Core, Identity, JWT, S3/SES/Gemini/Bedrock adapters, outbox worker"]
  App["WealthPortal.Application<br/>use-case services, DTOs, interfaces (ports)"]
  Dom["WealthPortal.Domain<br/>entities, state machines, business rules"]
  Api --> App
  Api --> Infra
  Infra --> App
  App --> Dom
```

Dependencies point inward. `Domain` references nothing. `Application` defines interfaces such as `IDocumentStorage`; `Infrastructure` implements them.

### Modules

| Module | Responsibility |
|---|---|
| Identity | Registration, login, token refresh, password change, staff accounts |
| Profile | Personal, financial and risk data of a customer |
| Products | Catalogue and eligibility rules |
| Documents | KYC upload, versioning, verification, secure download |
| Applications | Application lifecycle and review |
| Support | Tickets, conversation, queue |
| Assistant | AI analysis, PII redaction, fallback, feedback capture |
| Notifications | In-app notifications, email through the outbox |
| Audit | Append-only record of sensitive actions |

## 5. Frontend architecture

React 19 + TypeScript + Vite. Feature folders, one API client, server state in TanStack Query, auth state in a React context, forms in react-hook-form. No Redux: nearly all state is server state.

```mermaid
flowchart LR
  Page["Feature page"] --> Hook["useQuery / useMutation"]
  Hook --> Client["api/client.ts<br/>adds bearer token, refreshes once on 401"]
  Client --> API["/api/v1"]
  Auth["AuthProvider<br/>access token in memory only"] --- Client
```

## 6. Database

```mermaid
erDiagram
  USERS ||--o| CUSTOMER_PROFILES : has
  USERS ||--o{ REFRESH_TOKENS : owns
  USERS ||--o{ KYC_DOCUMENTS : uploads
  USERS ||--o{ PRODUCT_APPLICATIONS : submits
  USERS ||--o{ TICKETS : raises
  USERS ||--o{ NOTIFICATIONS : receives
  PRODUCTS ||--o{ PRODUCT_DOCUMENT_REQUIREMENTS : requires
  PRODUCTS ||--o{ PRODUCT_APPLICATIONS : "applied for"
  PRODUCT_APPLICATIONS ||--o{ APPLICATION_STATUS_CHANGES : records
  PRODUCT_APPLICATIONS |o--o{ TICKETS : "may concern"
  TICKETS ||--o{ TICKET_MESSAGES : contains
  TICKETS ||--o{ TICKET_ANALYSES : "analysed by AI"
  PRODUCT_APPLICATIONS {
    guid Id PK
    string ReferenceNumber UK
    guid CustomerId FK
    guid ProductId FK
    decimal Amount
    string Status
    rowversion RowVersion
  }
  KYC_DOCUMENTS {
    guid Id PK
    guid CustomerId FK
    string Type
    string Status
    string StorageKey UK
    string Sha256
  }
  CUSTOMER_PROFILES {
    guid UserId PK
    string TaxIdEncrypted
    string TaxIdHash UK
    date DateOfBirth
    decimal AnnualIncome
  }
  TICKET_ANALYSES {
    guid Id PK
    guid TicketId FK
    string Summary
    string Sentiment
    string SuggestedResponse
    string Provider
  }
```

Key constraints: one open application per customer per product (filtered unique index), one current document per type (filtered unique index), unique tax-ID hash, unique reference numbers from SQL sequences, positive amounts by check constraint, `rowversion` on applications, tickets and profiles. `OUTBOX_MESSAGES` and `AUDIT_ENTRIES` stand alone.

## 7. Core workflows

### 7.1 Application state machine

```mermaid
stateDiagram-v2
  [*] --> Draft: customer applies
  Draft --> Submitted: submit (profile, eligibility, documents checked)
  Submitted --> UnderReview: officer takes it
  UnderReview --> InfoRequired: officer asks for more
  InfoRequired --> Submitted: customer resubmits
  UnderReview --> Approved: all required documents verified
  UnderReview --> Rejected: reason mandatory
  Draft --> Withdrawn
  Submitted --> Withdrawn
  UnderReview --> Withdrawn
  InfoRequired --> Withdrawn
  Approved --> [*]
  Rejected --> [*]
  Withdrawn --> [*]
```

### 7.2 Decision and notification

```mermaid
sequenceDiagram
  participant O as KYC officer
  participant API
  participant DB as SQL Server
  participant W as Outbox worker
  participant E as Email sender
  O->>API: POST /review/applications/{id}/approve (rowVersion)
  API->>API: Application.Approve(...) checks state and documents
  API->>DB: one transaction: status + history + notification + outbox + audit
  DB-->>API: committed (or 409 if rowVersion is stale)
  API-->>O: 200
  W->>DB: claim pending outbox message
  W->>E: send email
  W->>DB: mark processed, or schedule retry
```

### 7.3 AI assistance

```mermaid
sequenceDiagram
  participant A as Support agent
  participant API
  participant R as PiiRedactor
  participant AI as AI model (Gemini or Claude)
  participant F as Rule engine
  A->>API: POST /support/tickets/{id}/analysis
  API->>API: same conversation hash? return stored analysis
  API->>R: redact PAN, Aadhaar, cards, phones, emails
  R->>AI: structured-output request with timeout
  alt success
    AI-->>API: summary, sentiment, reply draft, actions
  else timeout, error, refusal, bad output
    API->>F: deterministic fallback
    F-->>API: same shape, flagged as fallback
  end
  API->>API: store analysis
  API-->>A: AI panel (agent edits and sends; nothing is auto-sent)
```

## 8. API design

REST under `/api/v1`, JSON, camelCase, enums as strings. Errors are RFC 9457 `application/problem+json` with `title`, `detail`, `status`, `errorCode`, `traceId` and `errors` for field validation. Lists are paged: `{ items, page, pageSize, totalCount }`.

| Status | Meaning here |
|---|---|
| 200/201/204 | Success |
| 400 | Malformed or invalid input |
| 401 | Missing/expired/invalid token |
| 403 | Signed in but wrong role |
| 404 | Not found, **or not yours** (existence is not revealed) |
| 409 | Stale `rowVersion`, duplicate, or a unique constraint |
| 413/415 | File too large / wrong type |
| 422 | Valid input that breaks a business rule |
| 429 | Rate limit |

## 9. Authentication and authorization

- ASP.NET Core Identity: PBKDF2 password hashing, lockout after 5 failures, 12-character policy.
- Access token: JWT, 15 minutes, held only in browser memory.
- Refresh token: 256-bit random, 7 days, `HttpOnly; Secure; SameSite=Strict` cookie scoped to `/api/v1/auth`, stored **hashed**, rotated on every use. Reuse of a rotated token revokes the whole family.
- Role policies on controllers plus ownership filters inside queries (`WHERE CustomerId = @me`).

## 10. Error handling and logging

One `IExceptionHandler` turns typed exceptions into ProblemDetails. Unexpected errors return a generic 500 with a trace ID; details go to logs only. JSON console logs with a correlation ID scope. Passwords, tokens, PAN and message bodies are never logged.

## 11. Security and data protection

| Threat | Control |
|---|---|
| Credential stuffing | Atomic failure counter and lockout, rate limit per IP (/64 for IPv6), uniform login error |
| Session races | Row lock on the user for every token change |
| Work flooding | Ticket rate limit, one waiting analysis per ticket, email before AI work |
| XSS stealing tokens | Access token in memory, refresh in HttpOnly cookie, CSP, React escaping |
| CSRF on refresh | SameSite=Strict + required custom header |
| IDOR | Ownership in the query itself, 404 on mismatch |
| SQL injection | EF Core parameterisation only |
| Malicious upload | Size cap, extension allow-list, magic-byte check, random key, stored outside web root, `nosniff` + attachment |
| Sensitive data at rest | PAN AES-256-GCM encrypted, masked in responses, HMAC blind index for uniqueness; S3 SSE |
| PII to AI | Redaction before the call: PAN, Aadhaar, cards, accounts, phones, emails and the customer's profile name |
| Prompt injection | Ticket text passed as data, schema-constrained output, action allow-list, human sends every reply |
| Lost updates | `rowversion` -> 409 |
| Repudiation | Audit entries in the same transaction as the action |
| Secrets in source | User-secrets in dev, a root-only environment file on the server in prod, startup validation |

## 12. Scalability, performance, reliability

- Stateless API scales horizontally behind a load balancer.
- Outbox claims use `UPDLOCK, READPAST`, so several workers do not process the same message.
- At-least-once delivery with exponential backoff and a dead-letter state after 5 attempts.
- Read queries use `AsNoTracking` projections to DTOs; no lazy loading.
- EF Core connection resiliency is enabled for transient SQL faults.
- AI calls have a hard timeout and a fallback.

## 13. Testing strategy

| Level | Scope |
|---|---|
| Domain unit tests | State machine, eligibility, profile rules |
| Component unit tests | Redaction, rule engine, file signatures, encryption, resilience decorator, AI output parsing |
| Integration tests | Real HTTP pipeline + real SQL Server: auth, ownership, workflow, concurrency, uploads, outbox |
| Frontend tests | API client refresh logic, formatting, key components |
| Manual | Full journeys in a browser |

## 14. AWS deployment (as deployed, December 2026)

Runs on an AWS free-plan account in Mumbai (ap-south-1).

| Concern | Service | Notes |
|---|---|---|
| App | One Docker container on **EC2** (t3.small, Amazon Linux 2023) | Image built on the server from the source; restarts automatically |
| HTTPS edge | **CloudFront** | Configured; waiting for AWS account verification. Until then the app is served over HTTP |
| Database | **RDS for SQL Server** Express | Private; only the app's security group can reach port 1433 |
| Documents | **S3**, private bucket | All public access blocked; files pass through the API |
| Access | **IAM role** on the server, **Session Manager** for admin | No access keys, no SSH port |
| Secrets | Root-only environment file on the server | Keys generated on the server, never in Git or the image |
| AI | **Google Gemini** (free tier) | Falls back to the rule engine on any error; Claude on Bedrock is the alternative adapter |
| Email | File drop inside the container | The SES adapter exists but is not switched on |

Production would add: HTTPS everywhere, Secrets Manager, SES, CloudWatch logs and alarms, Multi-AZ RDS, and two or more app servers behind a load balancer.
