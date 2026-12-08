# LinkedinBot - LinkedIn Easy Apply Automation

![.NET](https://img.shields.io/badge/.NET-8.0-512BD4?logo=dotnet)
![Playwright](https://img.shields.io/badge/Playwright-1.49.0-2EAD33?logo=playwright)
![OpenAI](https://img.shields.io/badge/OpenAI-GPT--4o-412991?logo=openai)
![License](https://img.shields.io/badge/License-MIT-green)

## Overview

**LinkedinBot** is an intelligent LinkedIn job application automation tool that uses **Playwright** for browser automation and **OpenAI GPT-4o** for AI-powered decision making. It automatically searches for jobs, evaluates compatibility with your resume, fills out Easy Apply forms, and submits applications — all with minimal manual intervention.

Built with **.NET 8.0** following **Clean Architecture** principles across 10 layered projects, with pluggable persistence (JSON, PostgreSQL, or SQLite), Docker support, and automatic versioning via GitVersion.

---

## 🚀 Features

- 🤖 **AI-Powered Job Analysis** — Uses GPT-4o to evaluate job compatibility against your resume with a configurable confidence threshold (default: 60%)
- 📝 **Smart Form Filling** — Automatically fills text inputs, textareas, selects, and radio groups using AI-generated answers
- 🔍 **Advanced Job Search** — Configurable search with keywords, boolean operators, location (GeoId), distance, experience level, and remote filters
- 🔄 **Continuous Execution** — Runs in a loop with configurable intervals, automatically searching for and applying to new jobs
- 💾 **Pluggable Persistence** — Choose between JSON file, PostgreSQL, or SQLite for job history storage via a single config switch
- 🐳 **Docker Ready** — Worker (headless BackgroundService) + Console modes, with Docker Compose for Postgres + Worker
- 🛡️ **Safety Dialog Handling** — Automatically dismisses LinkedIn's security reminder dialogs
- ⏸️ **Interactive Pause** — Pauses on unrecognized form elements, allowing manual resolution before continuing (Console mode)
- 🚫 **Job Dismissal** — Automatically dismisses incompatible jobs from the feed
- 📜 **Dynamic Scrolling** — Scrolls through entire job list pages to load all lazy-loaded content
- 🔢 **Numeric Field Sanitization** — Detects input types and sanitizes numeric fields (salary, phone, etc.)
- 🌐 **Multi-Language Placeholder Detection** — Recognizes select placeholders in Portuguese, Spanish, and English
- 📋 **Detailed Logging** — Step-by-step logging of every form action with Serilog (console + file)
- 🏷️ **Automatic Versioning** — GitVersion with ContinuousDelivery mode, auto-tagging and GitHub Releases on push to main

---

## ⚡ Quick Start

### 1. Set up your credentials

Copy the template and edit `appsettings.json`:

```bash
cp appsettings.example.json LinkedinBot.Console/appsettings.json
```

Open `LinkedinBot.Console/appsettings.json` and fill in your credentials:

```json
{
  "LinkedIn": {
    "Email": "your-email@example.com",
    "Password": "your-linkedin-password"
  },
  "OpenAI": {
    "ApiKey": "sk-proj-YOUR-OPENAI-KEY-HERE",
    "Model": "gpt-4o"
  },
  "JobSearch": {
    "Keywords": "(.NET OR C#) AND NOT Java",
    "SalaryExpectation": 15000
  }
}
```

> You can get your API key at [platform.openai.com/api-keys](https://platform.openai.com/api-keys). The remaining `JobSearch` and `Browser` settings can be left at their default values from the template.

### 2. Fill in your resume in `resume.md`

Copy the template and edit with your information:

```bash
cp resume.example.md LinkedinBot.Console/resume.md
```

Open `LinkedinBot.Console/resume.md` and follow this structure:

```markdown
# Your Full Name

**Your Title (e.g., Senior Developer)**

City, State | (555) 123-4567 | email@example.com

---

## Professional Summary

Summary of your experience, key skills, and career goals.
The bot uses this content to evaluate job compatibility and answer
Easy Apply form questions.

---

## Professional Experience

### Job Title — Company
**Period** | Location

- Key achievement or responsibility
- Key achievement or responsibility

**Technologies:** .NET, C#, SQL Server, Azure...

---

## Education

- **Degree** — University *(Period)*
```

> The more complete your resume, the better the AI will perform when filling out forms and evaluating job compatibility.

### 3. Run the bot

```bash
dotnet build
dotnet run --project LinkedinBot.Console
```

The bot will open Chrome, log into LinkedIn, search for jobs using your configured filters, and automatically apply to positions that match your profile. The cycle repeats every `SearchIntervalMinutes` (default: 5 min).

> On the first run, Playwright may require browser installation. Run: `powershell -Command "playwright install chromium"`

---

## 🛠️ Technologies Used

### Core Framework
- **.NET 8.0** — Target framework with implicit usings and nullable reference types

### Browser Automation
- **Microsoft.Playwright 1.49.0** — Browser automation with persistent Chrome context for session persistence

### AI Integration
- **OpenAI SDK 2.1.0** — GPT-4o integration for job compatibility analysis and intelligent form filling

### Persistence
- **Entity Framework Core 8.0.11** — ORM for PostgreSQL and SQLite providers
- **Npgsql.EntityFrameworkCore.PostgreSQL 8.0.11** — PostgreSQL provider
- **Microsoft.EntityFrameworkCore.Sqlite 8.0.11** — SQLite provider
- **System.Text.Json** — JSON file-based persistence (no external dependencies)

### Logging
- **Serilog** — Structured logging with console and daily-rolling file sinks

### Dependency Injection & Configuration
- **Microsoft.Extensions.Hosting 8.0.1** — Host builder with DI container and configuration
- **Microsoft.Extensions.DependencyInjection** — Service registration and lifetime management
- **Microsoft.Extensions.Options** — Strongly-typed settings binding from `appsettings.json`

### Versioning & CI/CD
- **GitVersion** — Semantic versioning with ContinuousDelivery mode
- **GitHub Actions** — Auto-tagging and release creation

---

## 📁 Project Structure

```
LinkedinBot/
├── LinkedinBot.DTO/                    # Data Transfer Objects (no dependencies)
│   ├── Models/
│   │   ├── AppSettings.cs              # All configuration POCOs
│   │   ├── JobListing.cs               # Job data model
│   │   ├── CompatibilityResult.cs      # AI analysis result
│   │   ├── ApplicationResult.cs        # Application outcome
│   │   └── JobHistoryEntry.cs          # Persistent history entry
│   └── Exceptions/
│       └── UnrecognizedFormActionException.cs
│
├── LinkedinBot.Domain/                 # Business logic (→ DTO)
│   └── Services/
│       ├── Interfaces/
│       │   ├── IChatGptService.cs      # AI service contract
│       │   └── IJobAnalyzerService.cs  # Job evaluation contract
│       └── JobAnalyzerService.cs       # Compatibility analysis (60% threshold)
│
├── LinkedinBot.Infra.Interfaces/       # Infrastructure contracts (→ DTO)
│   └── AppServices/
│       ├── IBrowserAppService.cs       # Playwright browser lifecycle
│       ├── ILinkedInAuthAppService.cs  # LinkedIn session management
│       ├── ILinkedInSearchAppService.cs # Job collection & dismissal
│       ├── ILinkedInApplyAppService.cs # Easy Apply form automation
│       └── IJobHistoryAppService.cs    # Job history persistence
│
├── LinkedinBot.Infra/                  # Implementations (→ Infra.Interfaces, Domain, DTO)
│   ├── AppServices/
│   │   ├── BrowserAppService.cs        # Playwright initialization
│   │   ├── LinkedInAuthAppService.cs   # Login with session persistence
│   │   ├── LinkedInSearchAppService.cs # Search URL builder & job scraping
│   │   ├── LinkedInApplyAppService.cs  # Form filling & submission
│   │   └── ChatGptAppService.cs        # OpenAI API integration
│   └── Constants/
│       └── Selectors.cs                # Centralized LinkedIn DOM selectors
│
├── LinkedinBot.Infra.Json/             # JSON file persistence (→ Infra.Interfaces, DTO)
│   └── Repositories/
│       └── JsonJobHistoryRepository.cs
│
├── LinkedinBot.Infra.Postgres/         # PostgreSQL persistence (→ Infra.Interfaces, DTO)
│   ├── Data/
│   │   ├── JobHistoryDbContext.cs
│   │   └── Migrations/
│   └── Repositories/
│       └── PostgresJobHistoryRepository.cs
│
├── LinkedinBot.Infra.Sqlite/           # SQLite persistence (→ Infra.Interfaces, DTO)
│   ├── Data/
│   │   ├── SqliteJobHistoryDbContext.cs
│   │   └── Migrations/
│   └── Repositories/
│       └── SqliteJobHistoryRepository.cs
│
├── LinkedinBot.Application/            # DI wiring (→ all projects)
│   └── Initializer.cs                  # Service registration & config binding
│
├── LinkedinBot.Console/                # Interactive entry point (→ Application, Infra.Interfaces, Domain, DTO)
│   ├── Program.cs                      # Main orchestration loop
│   ├── appsettings.example.json        # Configuration template
│   └── resume.example.md              # Resume template
│
├── LinkedinBot.Worker/                 # Headless BackgroundService (→ Application, Infra.Interfaces, Domain, DTO)
│   ├── Program.cs                      # Hosted service setup
│   ├── LinkedInBotWorker.cs            # Background worker with scoped DbContext per cycle
│   └── appsettings.example.json        # Worker configuration template
│
├── .github/workflows/
│   ├── version-tag.yml                 # Auto-tag on push to main
│   └── create-release.yml              # Auto-release on minor/major version bumps
│
├── docker-compose.yml                  # Postgres + Worker + Console services
├── Dockerfile                          # Multi-stage build (SDK → Playwright runtime)
├── GitVersion.yml                      # Semantic versioning config
├── appsettings.example.json            # Root configuration template
├── resume.example.md                   # Resume template
├── .gitignore
├── LICENSE                             # MIT License
└── README.md
```

### Architecture

```
┌─────────────────────────────────────────────────────────────────────┐
│           LinkedinBot.Console / LinkedinBot.Worker                   │
│                    (Entry Points)                                    │
└──────────────────────────────┬──────────────────────────────────────┘
                               │
┌──────────────────────────────▼──────────────────────────────────────┐
│                    LinkedinBot.Application                           │
│                 (Initializer.cs — DI Wiring)                        │
└──────────────────────────────┬──────────────────────────────────────┘
                               │
      ┌──────────┬─────────────┼─────────────┬──────────┐
      ▼          ▼             ▼             ▼          ▼
┌──────────┐ ┌──────────┐ ┌──────────┐ ┌──────────┐ ┌──────────┐
│  .Infra  │ │.Infra.Json│ │.Infra.   │ │.Infra.   │ │ .Domain  │
│ Browser, │ │  JSON     │ │ Postgres │ │ Sqlite   │ │ Services │
│ AI, Auth │ │ Storage   │ │ EF Core  │ │ EF Core  │ │ Rules    │
└────┬─────┘ └────┬─────┘ └────┬─────┘ └────┬─────┘ └────┬─────┘
     │             │            │             │            │
     └─────────────┴────────────┴──────┬──────┴────────────┘
                                       ▼
                          ┌────────────────────────┐
                          │  .Infra.Interfaces     │
                          │  (Contracts + IPage)   │
                          └────────────┬───────────┘
                                       ▼
                              ┌─────────────────┐
                              │ LinkedinBot.DTO │
                              │ (Models/POCOs)  │
                              └─────────────────┘
```

---

## ⚙️ Environment Configuration

### 1. Copy the configuration templates

```bash
# For Console mode
cp appsettings.example.json LinkedinBot.Console/appsettings.json
cp resume.example.md LinkedinBot.Console/resume.md

# For Worker mode (Docker)
cp appsettings.example.json LinkedinBot.Worker/appsettings.json
cp resume.example.md LinkedinBot.Worker/resume.md
```

### 2. Edit `appsettings.json`

```json
{
  "LinkedIn": {
    "Email": "your-email@example.com",
    "Password": "your-linkedin-password"
  },
  "OpenAI": {
    "ApiKey": "sk-proj-your-openai-api-key-here",
    "Model": "gpt-4o"
  },
  "JobSearch": {
    "Keywords": "(.NET OR C#) AND NOT Java",
    "GeoId": "106057199",
    "Distance": 25,
    "ExperienceLevel": "4",
    "EasyApply": true,
    "RemoteFilter": "2",
    "MaxApplicationsPerRun": 50,
    "SearchIntervalMinutes": 5,
    "SalaryExpectation": 15000,
    "MaxFormSteps": 20,
    "InteractivePrompt": true
  },
  "DataConnection": {
    "Provider": "sqlite",
    "FilePath": "",
    "ConnectionString": "Data Source=job-history.db"
  },
  "Browser": {
    "Locale": "pt-BR",
    "Headless": false,
    "SlowMo": 500,
    "UserDataDir": "./user-data",
    "Channel": "chrome"
  },
  "Resume": {
    "MarkdownPath": "./resume.md"
  }
}
```

### 3. Edit `resume.md`

Write your resume in Markdown format. This is used by the AI to evaluate job compatibility and answer form questions. See `resume.example.md` for the expected structure.

### Configuration Reference

| Section | Setting | Description | Default |
|---------|---------|-------------|---------|
| **LinkedIn** | `Email` | Your LinkedIn email | — |
| **LinkedIn** | `Password` | Your LinkedIn password | — |
| **OpenAI** | `ApiKey` | OpenAI API key | — |
| **OpenAI** | `Model` | GPT model to use | `gpt-4o` |
| **JobSearch** | `Keywords` | Search keywords (supports boolean operators) | — |
| **JobSearch** | `GeoId` | LinkedIn geographic ID | `106057199` |
| **JobSearch** | `Distance` | Search radius in km | `25` |
| **JobSearch** | `ExperienceLevel` | LinkedIn experience filter (`4` = Mid-Senior) | `4` |
| **JobSearch** | `EasyApply` | Only show Easy Apply jobs | `true` |
| **JobSearch** | `RemoteFilter` | Remote work filter (`2` = Remote) | `2` |
| **JobSearch** | `MaxApplicationsPerRun` | Max applications per cycle | `50` |
| **JobSearch** | `SearchIntervalMinutes` | Minutes between search cycles | `5` |
| **JobSearch** | `SalaryExpectation` | Salary value for form fields | `15000` |
| **JobSearch** | `MaxFormSteps` | Max form steps before pausing | `20` |
| **JobSearch** | `InteractivePrompt` | Pause on unrecognized forms (`true` for Console, `false` for Worker) | `true` |
| **DataConnection** | `Provider` | Persistence provider: `sqlite`, `postgres`, or `json` | `sqlite` |
| **DataConnection** | `FilePath` | Path to JSON history file (only for `json` provider) | — |
| **DataConnection** | `ConnectionString` | Database connection string (for `sqlite` or `postgres` providers) | `Data Source=job-history.db` |
| **Browser** | `Locale` | Browser locale | `pt-BR` |
| **Browser** | `Headless` | Run browser without UI | `false` |
| **Browser** | `SlowMo` | Delay between actions (ms) | `500` |
| **Browser** | `UserDataDir` | Path to persist browser session | `./user-data` |
| **Browser** | `Channel` | Browser channel (`chrome` for local, `chromium` for Docker) | `chrome` |
| **Resume** | `MarkdownPath` | Path to your resume.md | `./resume.md` |

---

## 💾 Data Connection (Persistence)

The bot tracks which jobs have been analyzed to avoid re-processing. All persistence settings are consolidated under the `DataConnection` section in `appsettings.json`.

### JSON (default)

Stores job history in a local JSON file. Best for local/Console usage — no database required.

```json
"DataConnection": {
  "Provider": "json",
  "FilePath": "./job-history.json",
  "ConnectionString": ""
}
```

- File is created automatically on first run
- DI lifetime: **Singleton** (in-memory cache + file persistence)
- No external dependencies

### PostgreSQL

Stores job history in a PostgreSQL database. Recommended for Docker/Worker deployments.

```json
"DataConnection": {
  "Provider": "postgres",
  "FilePath": "",
  "ConnectionString": "Host=localhost;Port=5432;Database=linkedinbot;Username=linkedinbot;Password=your_secure_password_here"
}
```

- Migrations are **auto-applied** on startup via `MigrateAsync()`
- DI lifetime: **Scoped** (per-scope DbContext)
- Requires a running PostgreSQL instance (see [Docker Setup](#-docker-setup))

### SQLite

Stores job history in a local SQLite database file. Good middle ground — structured storage without a separate database server.

```json
"DataConnection": {
  "Provider": "sqlite",
  "FilePath": "",
  "ConnectionString": "Data Source=job-history.db"
}
```

- Database file is created automatically
- Migrations are **auto-applied** on startup via `MigrateAsync()`
- DI lifetime: **Scoped** (per-scope DbContext)
- No external server required

### EF Core Migrations

If you modify the database schema, generate new migrations:

```bash
# PostgreSQL
dotnet ef migrations add <MigrationName> \
  --project LinkedinBot.Infra.Postgres \
  --startup-project LinkedinBot.Console \
  --context JobHistoryDbContext \
  --output-dir Data/Migrations

# SQLite
dotnet ef migrations add <MigrationName> \
  --project LinkedinBot.Infra.Sqlite \
  --startup-project LinkedinBot.Console \
  --context SqliteJobHistoryDbContext \
  --output-dir Data/Migrations
```

> Requires `dotnet-ef` tool: `dotnet tool install --global dotnet-ef`

---

## 🔧 Setup

### Prerequisites

- [.NET 8.0 SDK](https://dotnet.microsoft.com/download/dotnet/8.0)
- [Google Chrome](https://www.google.com/chrome/) (or Chromium)
- [OpenAI API Key](https://platform.openai.com/api-keys)
- A LinkedIn account

### Installation

#### 1. Clone the repository

```bash
git clone https://github.com/landim32/LinkedinBot.git
cd LinkedinBot
```

#### 2. Install Playwright browsers

```bash
powershell -Command "playwright install chromium"
```

#### 3. Configure the application

```bash
cp appsettings.example.json LinkedinBot.Console/appsettings.json
cp resume.example.md LinkedinBot.Console/resume.md
```

Edit both files with your credentials and resume (see [Environment Configuration](#️-environment-configuration)).

#### 4. Build and run

```bash
dotnet build
dotnet run --project LinkedinBot.Console
```

---

## 🐳 Docker Setup

The project includes two Docker targets: a **Worker** (BackgroundService, headless, Postgres) and the **Console** (interactive prompt).

### Prerequisites

- [Docker](https://docs.docker.com/get-docker/) and [Docker Compose](https://docs.docker.com/compose/install/)

### Worker (recommended for Docker)

The Worker runs as a BackgroundService with PostgreSQL for job history persistence. Unrecognized form elements are automatically skipped (no interactive prompt).

#### 1. Configure

```bash
cp appsettings.example.json LinkedinBot.Worker/appsettings.json
cp resume.example.md LinkedinBot.Worker/resume.md
```

Edit `LinkedinBot.Worker/appsettings.json` — set your LinkedIn/OpenAI credentials. The Worker defaults are already configured for Docker:

```json
{
  "JobSearch": {
    "InteractivePrompt": false
  },
  "DataConnection": {
    "Provider": "postgres",
    "ConnectionString": "Host=postgres;Database=linkedinbot;Username=linkedinbot;Password=linkedinbot"
  },
  "Browser": {
    "Headless": true,
    "Channel": "chromium"
  }
}
```

#### 2. Build and run

```bash
docker compose up --build
```

This starts PostgreSQL + Worker. The Worker auto-applies database migrations on startup.

#### 3. Stop

```bash
docker compose down
```

### Console (optional, for local dev)

```bash
docker compose --profile console up linkedinbot --build
```

### Docker Compose Commands

| Action | Command |
|--------|---------|
| Start Worker + Postgres | `docker compose up -d --build` |
| Start Console | `docker compose --profile console up linkedinbot --build` |
| Stop services | `docker compose down` |
| View status | `docker compose ps` |
| View logs | `docker compose logs -f worker` |
| Remove containers and volumes | `docker compose down -v` |

### Environment Variable Overrides

All settings can be overridden via environment variables using `__` (double underscore) as the section separator:

```yaml
environment:
  - JobSearch__Keywords=React AND TypeScript
  - JobSearch__MaxApplicationsPerRun=10
  - OpenAI__Model=gpt-4o-mini
  - DataConnection__Provider=postgres
  - DataConnection__ConnectionString=Host=postgres;Database=linkedinbot;Username=linkedinbot;Password=linkedinbot
  - Browser__Headless=true
  - Browser__Channel=chromium
```

### Persistent Data (Volumes)

| Volume | Purpose |
|--------|---------|
| `postgres-data` | PostgreSQL database (job history) |
| `worker-userdata` | Browser session data (login persistence) |
| `worker-logs` | Daily rolling log files |

---

## 🌐 SaaS API (in development)

`LinkedinBot.Api` is the base of a SaaS version, added **alongside** the bot — the Console and Worker modes above keep working exactly as before. It uses its own multi-tenant database (Postgres schema `saas`), ASP.NET Core Identity and JWT.

### Configuration

```bash
cp LinkedinBot.Api/appsettings.example.json LinkedinBot.Api/appsettings.json
```

- `SaasDatabase:ConnectionString` — Postgres for the SaaS (can be the same server/database as the Worker: everything goes in the `saas` schema).
- `Jwt:SigningKey` — random secret of at least 32 bytes. The API refuses to start with a missing, short or example key.
- `Email` — SMTP for confirmation/reset e-mails. Without `Email:SmtpHost` they are only logged (body at `Debug` level), fine for local development.
- `WebApp:BaseUrl` — web panel URL used in e-mail links.

### Run

```bash
dotnet run --project LinkedinBot.Api            # local
docker compose --profile api up --build         # Docker (port 8080)
```

Swagger UI at `/swagger` (always in Development; elsewhere with `Swagger:Enabled=true`), health check at `/health`.

### Authentication endpoints

| Endpoint | Auth | Description |
|----------|------|-------------|
| `POST /api/auth/register` | anonymous | Create account (`email`, `password`, `name`) and send confirmation e-mail |
| `POST /api/auth/confirm-email` | anonymous | Confirm e-mail (`userId`, `token` from the link) |
| `POST /api/auth/resend-confirmation` | anonymous | Send a new confirmation link |
| `POST /api/auth/login` | anonymous | Returns access + refresh token. `client`: `web` (default) or `extension` |
| `POST /api/auth/refresh` | anonymous | Exchange a refresh token for a new pair (rotation) |
| `POST /api/auth/logout` | anonymous | Revoke a refresh token |
| `POST /api/auth/forgot-password` | anonymous | Send password reset link |
| `POST /api/auth/reset-password` | anonymous | Set a new password (`email`, `token`, `newPassword`); ends all sessions |
| `POST /api/auth/extension-token` | web token | Issue a token pair for the browser extension |
| `GET /api/auth/me` | web or extension token | Current user |

Access tokens last 15 minutes; refresh tokens 14 days (web) or 30 days (extension). Extension tokens are only accepted by endpoints explicitly opened to the extension. Login is locked for 15 minutes after 5 wrong passwords, and `/api/auth/*` is limited to 10 requests per minute per IP.

### Search preferences

In the SaaS each user configures their own job searches (up to 10) instead of the `JobSearch` section of `appsettings.json` — the API's `appsettings.json` only holds global settings (OpenAI, database, JWT, e-mail). The local bot keeps reading `JobSearch` as before.

| Endpoint | Description |
|----------|-------------|
| `GET /api/search-preferences` | List the user's searches |
| `GET /api/search-preferences/{id}` | Get one search |
| `POST /api/search-preferences` | Create a search |
| `PUT /api/search-preferences/{id}` | Replace a search |
| `DELETE /api/search-preferences/{id}` | Delete a search |

All require a web panel token. Fields (omitted optional fields get the same defaults as the local bot):

| Field | Default | Rules |
|-------|---------|-------|
| `name`, `keywords` | — | Required (up to 100 / 200 characters) |
| `geoId` | `106057199` (Brazil) | LinkedIn location id, digits only |
| `distance` | `25` | 0, 5, 10, 25, 50 or 100 |
| `experienceLevel` | `4` | Comma separated 1–6 (1 internship … 6 executive) |
| `remoteFilter` | `2` | Comma separated 1–3 (1 on-site, 2 remote, 3 hybrid) |
| `salaryExpectation` | `15000` | 0 – 10,000,000 |
| `searchIntervalMinutes` | `5` | 5 – 1440 |
| `compatibilityThreshold` | `0.6` | 0 – 1 (minimum AI confidence to apply) |
| `enabled` | `true` | |

### Resume

In the SaaS each user uploads their resume as a PDF instead of keeping `resume.md` next to the bot (the local bot keeps using `resume.md`).

| Endpoint | Description |
|----------|-------------|
| `POST /api/resume` | Upload the PDF (`multipart/form-data`, field `file`, up to 5 MB). Replaces the previous one |
| `GET /api/resume` | Resume info + Markdown |
| `PUT /api/resume/markdown` | Save the user's edits to the Markdown (`{ "markdown": "..." }`) |
| `POST /api/resume/markdown/regenerate` | Convert again with the AI (discards edits) |
| `GET /api/resume/file` | Download the PDF |
| `DELETE /api/resume` | Remove resume and PDF |

On upload the API checks it is really a PDF, extracts the text (PdfPig) and asks the OpenAI model (`OpenAI` section) to turn it into Markdown in the same structure as `resume.example.md`. If the AI is unavailable the upload still succeeds with the plain text, which the user can edit or regenerate later. Scanned PDFs (no text) are rejected. Uploads/regenerations are limited to 5 per 10 minutes per user (`ResumeUpload:RateLimitPer10Minutes`).

### LinkedIn session

The cloud bot needs each user's LinkedIn session. The preferred way stores **no password**: the browser extension (or the panel) sends the Playwright storage state with the user's LinkedIn cookies. Storing e-mail/password is optional.

| Endpoint | Auth | Description |
|----------|------|-------------|
| `GET /api/linkedin-session` | web or extension | Status (has session, cookie expiry, has credentials, masked e-mail) — never secrets |
| `PUT /api/linkedin-session/storage-state` | web or extension | Playwright storage state `{ "cookies": [...], "origins": [...] }`. Only LinkedIn cookies/origins are kept; the `li_at` login cookie is required |
| `PUT /api/linkedin-session/credentials` | web | Optional `{ "email", "password" }` |
| `DELETE /api/linkedin-session/credentials` | web | Remove only e-mail/password |
| `DELETE /api/linkedin-session` | web or extension | Disconnect: remove everything |

Everything is encrypted with ASP.NET Core Data Protection, bound to the user (a value copied to another account cannot be decrypted); the password is never returned by the API nor written to logs. Keys rotate every `DataProtection:KeyLifetimeDays` (default 90); data encrypted with an older key is re-encrypted with the current one when read.

The Data Protection keys live in the SaaS database, so they are themselves encrypted with a certificate (`DataProtection:CertificatePath` / `CertificatePassword`). **Outside Development the API refuses to start without it.** To create one:

```bash
mkdir -p LinkedinBot.Api/secrets && cd LinkedinBot.Api/secrets
openssl req -x509 -newkey rsa:3072 -sha256 -days 1825 -nodes -subj "/CN=LinkedinBot DataProtection" -keyout dp.key -out dp.crt
openssl pkcs12 -export -inkey dp.key -in dp.crt -out dataprotection.pfx   # choose a password
rm dp.key dp.crt
```

Put the password in `DataProtection:CertificatePassword` (in `LinkedinBot.Api/appsettings.json`). Docker Compose mounts `LinkedinBot.Api/secrets` read-only. `secrets/` and `*.pfx` are ignored by git and Docker builds. Keep a backup of the certificate: without it the stored sessions cannot be decrypted (users would need to reconnect).

PDFs are stored per user under `FileStorage:LocalPath` (Docker volume `api-data`); the storage is behind `IFileStorageAppService`, so S3/Azure Blob can replace the local disk later. Uploaded files are ignored by git and Docker builds (`**/data/files/`).

### Cloud bot queue (`LinkedinBot.CloudWorker`)

The cloud bot runs each user's searches as **Hangfire** jobs (storage: the SaaS Postgres, schema `hangfire`). The local Worker (`LinkedinBot.Worker`) is not changed.

- A recurring **dispatcher** (every minute) queues one run for each enabled search whose `NextRunAt` is due, then sets `NextRunAt = now + SearchIntervalMinutes`. It only picks users who are not paused, have no active run (**one run per user at a time**), and have both a resume and a LinkedIn session.
- Each run is a `bot_runs` row: `Queued → Running → Succeeded | Skipped`. On failure it becomes `Retrying` and is retried after `BotQueue:RetryDelaysSeconds`. After `BotQueue:MaxAttempts` it becomes `DeadLetter` and stays in Hangfire's *Failed* list for inspection.
- `BotQueue:WorkerCount` sets how many runs one instance executes in parallel. You can run more instances: the dispatcher runs once at a time and a lock per user prevents two runs of the same user.
- **Each run** does the local Worker's cycle for one user's search: search, AI compatibility analysis (with the user's resume from the panel and the search's `CompatibilityThreshold`), Easy Apply, and job history. It reuses the local bot's LinkedIn services unchanged. Easy Apply forms the bot cannot fill are skipped (`ManualPendente` comes in issue #12).
- **Browser isolation:** each instance runs one Chromium. Every run gets a **new browser context** with the user's LinkedIn storage state; contexts share no cookies, storage or cache. Refreshed cookies are saved back (encrypted) after the run. If the session is not logged in, the bot tries the stored credentials (if any); otherwise the run is `Skipped` ("reconnect LinkedIn").
- **Memory / stuck browsers:** `CloudBrowser:MaxConcurrentContexts` caps open contexts per instance (keep it equal to `BotQueue:WorkerCount`). Every Playwright action has a `CloudBrowser:ActionTimeoutSeconds` timeout. On run timeout or shutdown the context is closed, which aborts any hung call. A watchdog force-closes contexts open longer than `CloudBrowser:MaxContextMinutes`, and a crashed Chromium is relaunched on the next run.
- **Scaling:** `docker compose --profile api up --scale cloudworker=3`.
- **Job status:** every job found goes through `Found → Analyzed → Incompatible | AutoApply | ManualPending → Applied | Failed`. Each change is recorded with its reason, AI score and date. Jobs left half-way (e.g. the per-run application limit was reached) continue in the next run.
- **Jobs API** (web panel or extension token):
  - `GET /api/jobs?status=ManualPending,AutoApply&searchPreferenceId=…&page=1&pageSize=20` — the user's jobs, most recently updated first (`pageSize` max 100).
  - `GET /api/jobs/{id}` — one job with description, matching skills, missing requirements and every status transition.
- **Privacy:** the AI prompts are generic (no technology filter, no personal data). The local bot's apply service logs form answers at Information level, so the CloudWorker example config raises that logger to `Warning`.

```bash
cp LinkedinBot.CloudWorker/appsettings.example.json LinkedinBot.CloudWorker/appsettings.json
dotnet run --project LinkedinBot.CloudWorker      # local (needs the SaaS Postgres, the API's migrations and Playwright's Chromium)
docker compose --profile api up --build           # Docker: starts it together with the API
```

It needs the **same** Data Protection certificate and password as the API (it reads the users' LinkedIn sessions).

Panel endpoints (web panel token):

| Method | Route | Description |
|---|---|---|
| `GET` | `/api/bot` | `paused`, next run of each search, last 20 runs (status, attempts, error) |
| `POST` | `/api/bot/pause` | Stops new runs; queued runs and retries are skipped. A run in progress finishes |
| `POST` | `/api/bot/resume` | Resumes |

---

## 🔄 How It Works

### Application Flow

```
1. Initialize Browser (persistent Chrome context)
        │
2. Ensure LinkedIn Login (session persistence)
        │
3. ┌──► Search Jobs (configurable filters)
   │        │
   │    4. Scroll & Collect All Jobs
   │        │
   │    5. Filter Already Analyzed (via job history)
   │        │
   │    6. For Each New Job:
   │    │   ├── Analyze Compatibility with GPT-4o (≥60% threshold)
   │    │   ├── If Incompatible → Dismiss from feed
   │    │   └── If Compatible + Easy Apply:
   │    │       ├── Click "Easy Apply"
   │    │       ├── Handle Safety Reminder (if shown)
   │    │       ├── Fill Form Steps (text, select, radio, textarea)
   │    │       ├── Submit Application
   │    │       └── Save Result to History
   │    │
   │    7. Print Cycle Summary
   │    │
   └────8. Wait N Minutes → Next Cycle
```

### Console vs Worker

| Feature | Console | Worker |
|---------|---------|--------|
| Entry point | `Program.cs` (top-level) | `LinkedInBotWorker.cs` (BackgroundService) |
| Interactive prompt | Yes (pauses on unrecognized forms) | No (skips automatically) |
| Default persistence | JSON file | PostgreSQL |
| Default browser | Chrome (visible) | Chromium (headless) |
| Graceful shutdown | `Ctrl+C` | SIGTERM / Docker stop |
| DbContext scope | Single scope | Fresh scope per cycle |

### Interactive Pause (Console only)

When `InteractivePrompt` is `true` and the bot encounters an unrecognized form element, it pauses:

```
Resolve the issue manually in the browser, then:
[C] Continue processing this job
[S] Stop the bot
Choice:
```

### Graceful Shutdown

Press `Ctrl+C` (Console) or send SIGTERM (Worker/Docker) to gracefully stop the bot. It finishes the current operation, prints a session summary, and closes the browser.

---

## 🔄 CI/CD

### GitHub Actions

Two workflows automate versioning and releases:

**1. Version and Tag** (`version-tag.yml`)
- **Trigger:** Push to `main` or manual dispatch
- Uses GitVersion to calculate the semantic version
- Creates and pushes a git tag `v{version}` if it doesn't already exist

**2. Create Release** (`create-release.yml`)
- **Trigger:** After "Version and Tag" workflow completes successfully
- Creates a release branch `releases/v{version}` for minor/major bumps
- Creates a GitHub Release with auto-generated notes
- Patch-only changes are tagged but do not create a release

### Commit Message Conventions

| Prefix | Version Bump | Example |
|--------|-------------|---------|
| `major:` or `breaking:` | Major (X.0.0) | `major: redesign persistence layer` |
| `feat:` or `feature:` | Minor (0.X.0) | `feat: add SQLite provider` |
| `fix:` or `patch:` | Patch (0.0.X) | `fix: handle null selector` |
| `+semver: none` | No bump | `+semver: none update docs` |

---

## 🔍 Troubleshooting

### Common Issues

#### Playwright browser not found

**Solution:**
```bash
powershell -Command "playwright install chromium"
```

#### File lock errors during build

The bot process may be locking DLL files.

**Solution:**
```bash
powershell -Command "Get-Process LinkedinBot.Console -ErrorAction SilentlyContinue | Stop-Process -Force"
dotnet build
```

#### LinkedIn selectors changed

LinkedIn frequently updates their DOM structure. If buttons or elements are not being found:

1. Inspect the element in Chrome DevTools
2. Update the selector in `LinkedinBot.Infra/Constants/Selectors.cs`
3. Rebuild and test

#### Select/Combo box not filling

If a select dropdown times out, check the logs for the option values. The bot uses the `value` attribute (not `innerText`) for reliable selection. If the placeholder text uses a language not yet supported, add it to `IsPlaceholderOption()` in `LinkedInApplyAppService.cs`.

#### Database connection issues (Postgres/SQLite)

**Check the DataConnection section:**
```json
"DataConnection": {
  "Provider": "postgres",
  "ConnectionString": "Host=localhost;Port=5432;Database=linkedinbot;Username=linkedinbot;Password=linkedinbot"
}
```

**Common causes:**
- PostgreSQL not running (Docker: `docker compose ps`)
- Wrong hostname (`localhost` for local, `postgres` for Docker networking)
- Missing database — migrations auto-apply on startup, but the server must be reachable

**For SQLite:**
- Ensure the directory is writable
- Default file: `job-history.db` in the working directory

---

## 🤝 Contributing

Contributions are welcome! Please feel free to submit a Pull Request.

### Development Setup

1. Fork the repository
2. Create a feature branch (`git checkout -b feature/AmazingFeature`)
3. Make your changes
4. Build and verify (`dotnet build`)
5. Commit your changes (`git commit -m 'feat: add some AmazingFeature'`)
6. Push to the branch (`git push origin feature/AmazingFeature`)
7. Open a Pull Request

### Coding Standards

- Follow Clean Architecture layer boundaries
- Use `Selectors.cs` for all LinkedIn DOM selectors
- Use `IOptions<T>` for all configuration access
- Log at `Information` level for user-visible actions
- Log at `Warning` level for recoverable errors
- Log at `Error` level for failures that abort operations

---

## 👨‍💻 Author

Developed by **[Rodrigo Landim Carneiro](https://github.com/landim32)**

---

## 📄 License

This project is licensed under the **MIT License** — see the [LICENSE](LICENSE) file for details.

---

## 🙏 Acknowledgments

- Built with [Microsoft Playwright](https://playwright.dev/dotnet/)
- Powered by [OpenAI GPT-4o](https://openai.com/)
- Structured logging with [Serilog](https://serilog.net/)

---

## 📞 Support

- **Issues**: [GitHub Issues](https://github.com/landim32/LinkedinBot/issues)

---

**⭐ If you find this project useful, please consider giving it a star!**
