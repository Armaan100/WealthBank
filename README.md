# WealthBank

WealthBank is a full-stack digital banking platform built for Incedo's
pre-joining assessment. It covers the end-to-end lifecycle of a retail
banking customer — registration, KYC verification, product applications,
support tickets, and staff/admin operations — on top of a role-based
back office.

- **Frontend**: React (Vite), deployed at **https://wealthbank.gogoiarmaan.dev**
- **Backend**: ASP.NET Core (.NET 10) Web API, deployed at **https://api.gogoiarmaan.dev**
- **Database**: PostgreSQL (AWS RDS)
- **Document storage**: AWS S3
- **Email**: AWS SES
- **Real-time**: SignalR (in-app notification push)
- **AI assistant**: an LLM (via OpenRouter) that helps support staff triage tickets
- **Infra**: EC2 (API container) + Cloudflare (CDN/WAF in front of both the
  frontend static assets and the API origin)

---

## 1. What this application does

WealthBank models a bank's retail operations from both the customer side
and the back-office side.

### Customer-facing features

- **Registration & login** with email verification, forgot/reset password,
  and a forced password change flow for staff accounts on first login.
- **Profile management** — personal details, address, employment, and a
  government ID (PAN-style) that's hashed before storage, never stored or
  shown in plaintext.
- **KYC (Know Your Customer) verification** — upload four document types
  (ID proof, address proof, photo, PAN card); each one is reviewed
  independently and the overall KYC status rolls up from them.
- **Product catalog & applications** — browse 5 products (Savings
  Account, Fixed Deposit, Credit Card, Personal Loan, Wealth Advisory),
  check eligibility (age/income/employment rules), save a draft, upload
  any extra required documents (e.g. income proof for a credit card),
  and submit for review.
- **Support tickets** — raise a ticket (general query, KYC issue, or
  linked to a specific application), message back and forth with staff,
  and reopen a resolved ticket within a 7-day window.
- **Real-time notifications** — in-app (via SignalR) and email, for KYC
  decisions, application status changes, ticket replies, and more.

### Staff & admin features

- **Officer** — reviews KYC documents and product applications assigned
  to them; can request access to a customer's case/application if it
  isn't assigned to them yet (subject to admin approval); also inherits
  the Agent ticket-queue capabilities (pick up, reply, resolve, close),
  since a KYC-rejection follow-up ticket should be worked by the same
  officer, not handed to a stranger.
- **Agent** — works the general support ticket queue: pick up, reply
  (with optional internal-only notes staff see but customers don't), set
  priority, resolve, and close tickets.
- **Admin / SubAdmin** — create and manage staff accounts (SubAdmin,
  Officer, Agent), assign KYC cases and applications directly, approve or
  decline staff access requests, view an audit log of system actions, and
  see an operations dashboard (applications by status/product, average
  decision time, SLA breaches, open ticket count). There is exactly one
  seeded Main Admin; SubAdmins are created by the Main Admin and only see
  activity from staff they created.
- **AI assistant (staff-only, ticket side panel)** — summarizes a
  ticket's conversation, gauges customer sentiment/urgency over time,
  suggests next-best-actions, and can draft a reply in a chosen tone.
  Falls back to a friendly "AI unavailable" message instead of breaking
  the ticket view if the AI provider is down or not configured.

### How ticket routing works (the detail worth knowing)

- A ticket about **KYC documents** auto-routes to whichever officer is
  currently handling that customer's KYC case.
- A ticket **linked to a specific product application** (e.g. "what's
  happening with my credit card application?") auto-routes to whichever
  officer that application is already assigned to — so the customer never
  has to re-explain their case to someone new.
- Any other **general** ticket lands in the open queue, where any
  Agent/Officer/Admin can pick it up.

---

## 2. Role summary

| Role | Can do |
|---|---|
| Customer | Register, manage profile, submit KYC & applications, raise/track tickets |
| Agent | Work the general ticket queue |
| Officer | Review KYC + applications assigned to them, request access to unassigned cases, work tickets (same as Agent) |
| SubAdmin | Create Officer/Agent accounts, assign/approve access requests, view own team's dashboard & audit log |
| Admin (Main Admin, exactly one, seeded) | Everything a SubAdmin can do, bank-wide, plus create SubAdmins |

---

## 3. Trying the deployed app

Live URLs:
- App: https://wealthbank.gogoiarmaan.dev
- API: https://api.gogoiarmaan.dev

**As a customer**: just register a new account from the homepage with a
real email you can check (registration, verification, and password reset
all send real emails via AWS SES). Then complete your profile, upload KYC
documents, and try applying for a product (e.g. Savings Account, which
has no income requirement and no extra documents, is the quickest path to
a submitted application) and raising a ticket.

**As staff/admin**: staff accounts (Admin/SubAdmin/Officer/Agent) aren't
self-service — they're created by an Admin/SubAdmin from
`/admin/staff`, or seeded directly. If you'd like a login to the staff
side to see the review queues, dashboard, and AI assistant panel, ask me
for a set of demo credentials rather than registering one yourself, since
staff accounts aren't created through the public registration form.

---

## 4. Running it locally

### Prerequisites
- .NET 10 SDK
- Node.js 20+
- Docker (for Postgres, LocalStack S3, and Mailpit)

### 1. Start infrastructure stand-ins

```
docker compose up -d
```

This starts:
- **Postgres** on `localhost:5432`
- **LocalStack** (S3) on `localhost:4566`
- **Mailpit** (fake SMTP + web UI) on `localhost:8025` — every email the
  app sends shows up here instead of actually being delivered, so you can
  read verification/reset/notification emails without owning a mail
  server.

### 2. Configure backend secrets

The backend reads its real secrets from .NET User Secrets locally (never
committed, never baked into `appsettings.*.json`). From `backend/`:

```
cd backend/src/WealthBank.Api
dotnet user-secrets set "ConnectionStrings:Database" "Host=localhost;Port=5432;Database=wealthbank;Username=wealthbank;Password=wealthbank_dev_password"
dotnet user-secrets set "Jwt:SigningKey" "<any string at least 32 characters long>"
dotnet user-secrets set "Security:GovIdHashKey" "<any string at least 32 characters long>"
dotnet user-secrets set "SeedAdmin:Password" "<a password meeting the complexity rules>"
dotnet user-secrets set "OpenRouter:ApiKey" "<your OpenRouter API key>"
```

The `OpenRouter:ApiKey` is only needed if you want the AI assistant panel
to actually return results — without it, the app still runs fine and the
AI panel just shows a graceful "unavailable" state instead of erroring.

### 3. Apply database migrations

```
dotnet tool install --global dotnet-ef
dotnet ef database update --project src/WealthBank.Infrastructure --startup-project src/WealthBank.Api
```

### 4. Run the backend

```
dotnet run --project src/WealthBank.Api
```

The API starts on `http://localhost:5000`, seeds its 4 role names, the 5
product catalog entries, and the one Main Admin account
(`admin@wealthbank.local` / the password you set above) on first boot.

### 5. Run the frontend

```
cd frontend
npm install
npm run dev
```

Opens on `http://localhost:5173`. Vite's dev server proxies `/api`,
`/hubs`, and `/health` through to the backend on `http://localhost:5000`,
so the browser only ever sees one origin and there's no CORS setup
needed locally. If you need to point it at a different API URL instead,
set `VITE_API_URL` in a `.env` file in `frontend/`.

### 6. Run the tests

```
cd backend
dotnet test
```

This runs unit tests (`WealthBank.Domain.Tests`,
`WealthBank.Application.Tests`) and integration tests
(`WealthBank.Api.IntegrationTests`) that spin up the real API against the
Postgres/LocalStack containers from step 1.

---

## 5. Architecture notes

- **Clean/layered architecture**: `WealthBank.Domain` (entities, business
  rules) → `WealthBank.Application` (use-case abstractions) →
  `WealthBank.Infrastructure` (EF Core, AWS SDK, email, AI client) →
  `WealthBank.Api` (controllers, auth, middleware). Dependencies only
  point inward.
- **Auth**: ASP.NET Core Identity + JWT access/refresh tokens, with a
  `MustChangePassword` flag that locks a freshly-created staff account to
  only the change-password endpoint until they pick their own password.
- **Security**: government ID numbers are hashed (HMAC) before storage,
  never retained in plaintext; a `OriginVerifyMiddleware` rejects any
  request to the API that didn't come through Cloudflare, so the EC2
  origin can't be hit directly.
- **CI/CD**: GitHub Actions runs the full test suite (with real
  Postgres/LocalStack service containers) on every push. On `main`, the
  frontend auto-deploys to Cloudflare on any push touching `frontend/`,
  and once the test suite passes, the backend auto-builds its Docker
  image, pushes it to ECR, and redeploys it on EC2 over SSM — a push to
  `main` with green tests is the only step needed to ship either side,
  with no manual deploy step left.
- **Why OpenRouter instead of AWS Bedrock for the AI assistant**: Bedrock
  was the original design, but this AWS account hit a new-account
  restriction blocking on-demand model invocation (confirmed across two
  different models and two different regions, same
  `ValidationException: Operation not allowed`) — not a design or cost
  decision. The feature's design, prompts, and guardrails are unchanged;
  only the `ILlmClient` implementation swapped from a Bedrock Runtime
  client to an OpenRouter REST client, so moving back is a one-class
  change if Bedrock access is ever granted.
