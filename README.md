

https://github.com/user-attachments/assets/4b81699f-caca-4b85-ad72-5348c0c7ef7d



# Arthavest Wealth Portal

A full-stack wealth management portal. Customers register, complete a profile, upload KYC documents, apply for banking and investment products, and follow each application. KYC officers review and decide, and customers are notified. Support agents answer tickets with an AI assistant that summarises each ticket, reads its sentiment, drafts a reply and suggests next actions.

Built for an internship pre-assessment (Project 3: Wealth Management, .NET Core + AWS).

## Live demo

**http://13.206.8.225**

- Deployed on AWS (Mumbai). HTTPS through CloudFront is waiting for AWS account verification, so the site is plain HTTP for now. **Use made-up data only, and don't use a password you use anywhere else.**
- Register as a customer to try it. Staff accounts aren't public.
- The server is sometimes stopped to save cloud credits, so the site may be offline.

![Arthavest cloud architecture](docs/images/architecture.png)

## Features

| Role | Can do |
|---|---|
| **Customer** | Register and sign in · complete a profile (PAN encrypted at rest) · upload KYC documents · apply for products · track status · get approval and rejection notifications · raise support tickets |
| **KYC officer** | See a review queue · verify or reject documents · approve or reject applications with a reason |
| **Support agent** | Work tickets · use the AI assistant (summary, sentiment, suggested reply, next best actions) · edit and send replies |
| **Administrator** | Create staff accounts · switch products on or off · read the audit log · see an overview |

## Tech stack

| Layer | Technology |
|---|---|
| Backend | ASP.NET Core on .NET 10, EF Core 10, ASP.NET Core Identity, JWT |
| Database | SQL Server 2022 (Docker locally, Amazon RDS in the cloud) |
| Frontend | React 19, TypeScript, Vite, TanStack Query, react-hook-form |
| AI | Google Gemini, with a local rule engine as fallback. Claude on Amazon Bedrock is also supported |
| Cloud | AWS: EC2, RDS, S3, IAM, Session Manager, CloudFront |
| Tests | xUnit, NSubstitute, WebApplicationFactory, Vitest |

## Architecture in short

![Arthavest application architecture](docs/images/application-architecture.png)

- **Modular monolith.** One deployable app serves both the REST API and the built React pages. One team and one database don't justify microservices, and the module boundaries keep it easy to split later.
- **Clean Architecture.** Four projects with dependencies pointing inward: `Api` → `Application` → `Domain`, with `Infrastructure` implementing the interfaces that `Application` defines. Business rules live in the domain entities, so they're tested without a database.
- **Security.**
  - Short-lived JWT access tokens plus a rotating refresh token in an `HttpOnly`, `Secure`, `SameSite=Strict` cookie.
  - Every query filters by the signed-in owner, so other people's records return 404.
  - Rate limits on sign-in, uploads and the AI.
  - Strict security headers.
  - Uploaded files are checked by their real contents, not their extension.
- **Data protection.** The PAN is encrypted with AES-GCM, plus a keyed hash so the database can enforce uniqueness without reading it. KYC files sit in a private S3 bucket and are only served through the API after an ownership check.
- **Reliability.**
  - Notifications use a **transactional outbox**: the decision and its notification are saved in one transaction, and a background worker sends them with retries.
  - **Optimistic concurrency** (`rowversion`) stops two officers from overwriting each other's decision.
- **AI with guard rails.**
  - Names, PANs, phone numbers and emails are removed before a ticket is sent to the model.
  - The model must answer in a fixed JSON schema.
  - Any error or timeout falls back to the local rule engine.
  - Nothing is sent to a customer without an agent's review.

The details and the reasons are in [docs/SYSTEM_DESIGN.md](docs/SYSTEM_DESIGN.md) and [docs/DESIGN_DECISIONS.md](docs/DESIGN_DECISIONS.md).

## Project structure

```text
src/
  WealthPortal.Domain/          Entities and business rules (applications, customers, documents, products, support)
  WealthPortal.Application/     Use cases, contracts, ports (interfaces), PII redaction, AI orchestration
  WealthPortal.Infrastructure/  EF Core, Identity, encryption, S3 and local storage, email, Gemini/Bedrock/rule engine, outbox
  WealthPortal.Api/             Controllers, middleware, rate limiting, security headers, Program.cs
frontend/
  src/features/                 Pages by area: public, account, customer, review, desk, admin
  src/api, src/auth, src/lib    API client with token refresh, auth context, helpers
tests/
  WealthPortal.UnitTests/         Domain rules, redaction, AI parsing, encryption, file checks
  WealthPortal.IntegrationTests/  Real HTTP pipeline against a real SQL Server
docs/                           System design, design decisions, assumptions, architecture diagram
Dockerfile                      Builds the React app and the API into one image
docker-compose.yml              Local SQL Server for development
scripts/setup-dev.ps1           Creates local secrets and the .env file
```

## Run it locally

Needs: .NET 10 SDK, Node.js 20.19 or newer, Docker Desktop.

Once only:

```powershell
powershell -ExecutionPolicy Bypass -File scripts/setup-dev.ps1
```

```powershell
npm install --prefix frontend
```

Every time:

```powershell
docker compose up -d
```

```powershell
dotnet run --project src/WealthPortal.Api
```

In a second terminal:

```powershell
npm run dev --prefix frontend
```

Open http://localhost:5173. The database is created and filled on first start. API explorer: http://localhost:5080/swagger.

Alternatively, run `npm run build --prefix frontend` once; then only the API is needed, at http://localhost:5080.

### Demo accounts (development only)

| Email | Role |
|---|---|
| customer@arthavest.test | Customer with a profile |
| officer@arthavest.test, officer2@arthavest.test | KYC officers |
| agent@arthavest.test | Support agent |
| admin@arthavest.test | Administrator |

The shared password is `Seed:DemoPassword` in [appsettings.Development.json](src/WealthPortal.Api/appsettings.Development.json). It's used only in Development; production creates no demo users. Emails are written to `src/WealthPortal.Api/App_Data/mail`.

### Use Gemini locally (optional)

Store your key with user-secrets, never in a file in this repository:

```powershell
dotnet user-secrets set "Assistant:Provider" "Gemini" --project src/WealthPortal.Api
```

```powershell
dotnet user-secrets set "Assistant:GeminiApiKey" "<your key>" --project src/WealthPortal.Api
```

## Test

```powershell
dotnet test
```

```powershell
npm test --prefix frontend
```

There are 186 .NET tests (119 unit, 67 integration) and 30 frontend tests. Integration tests need the Docker SQL Server; they create and drop their own database.

## Deploy on AWS

How it's deployed now (ap-south-1):

1. **RDS for SQL Server** (private), a private **S3** bucket, and an **IAM role** for the server. No access keys are used.
2. An **EC2** instance (Amazon Linux 2023) with that role, reached through **Session Manager** (no SSH).
3. The source is copied to the server and built with `docker build -t arthavest .`.
4. The settings go in a root-only environment file. The container runs with:
   ```bash
   docker run -d --name arthavest --restart unless-stopped -p 80:8080 --env-file /root/app.env arthavest:latest
   ```
5. **CloudFront** in front, for HTTPS.

Settings the server needs (names only; values are secrets):

| Setting | Purpose |
|---|---|
| `ConnectionStrings__Default` | RDS connection |
| `Jwt__SigningKey` | Signs access tokens (48 random bytes, base64) |
| `DataProtection__EncryptionKey`, `DataProtection__HashKey` | PAN encryption and hashing (32 random bytes each, base64) |
| `Database__MigrateOnStartup=true` | Creates and updates the tables on start |
| `Storage__Provider=S3`, `Storage__BucketName`, `AWS_REGION` | Document storage |
| `Seed__AdminEmail`, `Seed__AdminPassword` | First administrator |
| `Proxy__TrustForwardedHeaders` | `true` only when CloudFront is the only way in |
| `Assistant__Provider=Gemini`, `Assistant__GeminiApiKey` | AI assistant (optional) |

## Current status and limits

- **HTTPS:** CloudFront is configured but waiting for AWS account verification. Until then the app is served over plain HTTP, so the secure refresh cookie isn't kept and refreshing the page signs you out.
- **Email:** customers see their notifications in the app. Emails are only written to files inside the container; sending real email (for example with Amazon SES) is a next step.
- **AI:** Gemini runs on the free tier, so only made-up data should be used.
- **Single server:** one EC2 instance and a single-AZ database. Production would add a load balancer, two or more app servers, Multi-AZ RDS, Secrets Manager, CloudWatch alarms and a CI/CD pipeline.

## Documentation

| Document | Contents |
|---|---|
| [docs/SYSTEM_DESIGN.md](docs/SYSTEM_DESIGN.md) | Requirements, roles, architecture, database, workflows, API, security, testing, deployment |
| [docs/DESIGN_DECISIONS.md](docs/DESIGN_DECISIONS.md) | Each design decision, the alternatives and the trade-off |
| [docs/ASSUMPTIONS.md](docs/ASSUMPTIONS.md) | Assumptions made where the brief was silent |
