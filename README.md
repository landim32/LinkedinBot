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

The bot will open Firefox, log into LinkedIn, search for jobs using your configured filters, and automatically apply to positions that match your profile. The cycle repeats every `SearchIntervalMinutes` (default: 5 min).

> On the first run, Playwright may require browser installation. Run: `powershell -Command "playwright install firefox"`

---

## 🛠️ Technologies Used

### Core Framework
- **.NET 8.0** — Target framework with implicit usings and nullable reference types

### Browser Automation
- **Microsoft.Playwright 1.49.0** — Browser automation with a persistent Firefox context (Chromium optional) for session persistence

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
    "UserDataDir": "./user-data/firefox",
    "Channel": "chrome",
    "Engine": "firefox"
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
| **LinkedIn** | `VerificationCodeFromConsole` | Ask for the e-mail verification code on the console (Docker: `docker attach linkedinbot-worker`, needs `stdin_open`/`tty`) instead of waiting for the browser window | `false` |
| **LinkedIn** | `VerificationCodeTimeoutMinutes` | How long to wait for that code | `15` |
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
| **Browser** | `UserDataDir` | Path to persist browser session (one folder per engine) | `./user-data/firefox` |
| **Browser** | `Channel` | Chromium only: browser channel (`chrome` for local, `chromium` for Docker) | `chrome` |
| **Browser** | `Engine` | Browser engine: `firefox` or `chromium` (uses `Channel`). Firefox is the default: LinkedIn refused the e-mail verification code from headless Chromium | `firefox` |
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
- Firefox for Playwright (installed in step 2); Google Chrome only if you set `Browser:Engine` to `chromium`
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
powershell -Command "playwright install firefox"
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

Create the `.env` and set `POSTGRES_PASSWORD` (required, e.g. `openssl rand -hex 24`; Docker Compose does not start without it):

```bash
cp .env.example .env
```

Edit `LinkedinBot.Worker/appsettings.json` — set your LinkedIn/OpenAI credentials. The Worker defaults are already configured for Docker:

```json
{
  "JobSearch": {
    "InteractivePrompt": false
  },
  "DataConnection": {
    "Provider": "postgres",
    "ConnectionString": "Host=postgres;Database=linkedinbot;Username=linkedinbot;Password=your-POSTGRES_PASSWORD"
  },
  "Browser": {
    "Headless": true,
    "Engine": "firefox",
    "UserDataDir": "/app/user-data/firefox"
  }
}
```

#### 2. Build and run

```bash
docker compose up --build
```

This starts PostgreSQL + Worker. The Worker auto-applies database migrations on startup.

#### Login verification code

`docker-compose.yml` already runs the Worker with Firefox (LinkedIn refused the e-mail code from headless Chromium), with `stdin_open`/`tty` and `LinkedIn__VerificationCodeFromConsole=true`. When the log asks for the code:

```bash
docker attach linkedinbot-worker   # type only the code; detach with Ctrl+P, Ctrl+Q (Ctrl+C stops the bot)
```

Login screenshots are saved to `./docker-debug/` (gitignored: they show your e-mail). If the login fails, the Worker pauses instead of retrying; resume with `docker compose restart worker`.

#### `.env` variables

Only `POSTGRES_PASSWORD` is required; without the others the defaults below apply:

| Variable | Default | Effect |
|----------|---------|--------|
| `POSTGRES_PASSWORD` | — (required) | Password of the Postgres user, used by Postgres, the Worker and the API. An existing `postgres-data` volume keeps its original password (old default `linkedinbot`) |
| `BROWSER_ENGINE` | `firefox` | `chromium` uses `Browser__Channel` instead |
| `BROWSER_USER_DATA_DIR` | `/app/user-data/firefox` | Browser profile folder; use one per engine |
| `LINKEDIN_VERIFICATION_CODE_FROM_CONSOLE` | `true` | `false` waits 120 s for the verification in the browser window |

#### Personal override (optional)

`docker-compose.override.yml` is gitignored and should hold only your personal paths. For example, to mount your resume PDF:

```yaml
services:
  worker:
    volumes:
      - ./LinkedinBot.Worker/appsettings.json:/app/appsettings.json:ro
      - ./LinkedinBot.Worker/resume.md:/app/resume.md:ro
      - /path/to/your/resume.pdf:/app/resume.pdf:ro
    environment:
      Resume__PdfPath: /app/resume.pdf
```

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
  - DataConnection__ConnectionString=Host=postgres;Database=linkedinbot;Username=linkedinbot;Password=${POSTGRES_PASSWORD}
  - Browser__Headless=true
  - Browser__Engine=firefox
```

### Persistent Data (Volumes)

| Volume | Purpose |
|--------|---------|
| `postgres-data` | PostgreSQL database (job history) |
| `worker-userdata` | Browser session data (login persistence) |
| `worker-logs` | Daily rolling log files |
| `./docker-debug` (bind mount) | Login screenshots |

---

## 🌐 SaaS API (in development)

`LinkedinBot.Api` is the base of a SaaS version, added **alongside** the bot — the Console and Worker modes above keep working exactly as before. It uses its own database (Postgres schema `saas`), where each user sees only their own data.

### Configuration

```bash
cp LinkedinBot.Api/appsettings.example.json LinkedinBot.Api/appsettings.json
```

- `SaasDatabase:ConnectionString` — Postgres for the SaaS (can be the same server/database as the Worker: everything goes in the `saas` schema).
- `SaasDatabase:ApplyMigrationsOnStartup` — apply the SaaS migrations when the API starts (default `true`; set `false` with several replicas and migrate once before the rollout).
- `Jwt:Secret` — **required**, at least 32 bytes (`openssl rand -base64 48`); in Docker set `JWT_SECRET` in `.env`. Never commit it.
- `Jwt:ExpirationDays` — token lifetime (default `90`); `Jwt:Issuer` / `Jwt:Audience` default to `linkedinbot`.
- `RateLimit:AuthPerMinute` — register/login requests per minute per client IP (default `10`).
- `RateLimit:ResumePer10Minutes` — resume uploads + regenerations per user in 10 minutes (default `5`; each one calls the AI).
- `ResumeUpload` — `MaxSizeBytes` (default 5 MB), `MaxPages` (`20`), `ExtractionTimeoutSeconds` (`20`), `MaxTextCharacters` sent to the AI (`30000`).
- `FileStorage:LocalPath` — folder of the uploaded PDFs (default `./data/files`; the `api-data` volume in Docker).
- `DataProtection:CertificatePath` / `CertificatePassword` — PFX (with private key) that encrypts the keys protecting the users' resumes and LinkedIn sessions. **Required outside Development** (the API does not start without it); never commit it. Create one with:

  ```bash
  mkdir -p LinkedinBot.Api/secrets
  openssl req -x509 -newkey rsa:3072 -nodes -days 3650 -subj "/CN=linkedinbot-dataprotection" \
    -keyout /tmp/dp.key -out /tmp/dp.crt
  openssl pkcs12 -export -inkey /tmp/dp.key -in /tmp/dp.crt -out LinkedinBot.Api/secrets/dataprotection.pfx \
    -passout pass:"$DATA_PROTECTION_CERTIFICATE_PASSWORD" && rm /tmp/dp.key /tmp/dp.crt
  ```

  Docker mounts `LinkedinBot.Api/secrets` read-only and reads the password from `DATA_PROTECTION_CERTIFICATE_PASSWORD` (`.env`). Keep a backup of the certificate: without it the stored resumes cannot be decrypted.
- `DataProtection:KeyLifetimeDays` — key rotation: a new key every N days (default `90`, minimum `7`); older keys keep decrypting.
- `OpenAI:Endpoint` — any OpenAI-compatible provider (e.g. Qwen) is also used for the resume conversion.
- `Swagger:Enabled` — Swagger outside Development (always on in Development).
- The shared bot sections (`OpenAI`, `DataConnection`, `Browser`) are the same as the Worker's.

### Run

```bash
dotnet run --project LinkedinBot.Api            # local
docker compose --profile api up --build         # Docker (port 8080)
```

Swagger UI at `/swagger` (always in Development; elsewhere with `Swagger:Enabled=true` — in Docker, `SWAGGER_ENABLED=true docker compose --profile api up`), health check at `/health`.

### Authentication

| Endpoint | Auth | Description |
|---|---|---|
| `POST /api/auth/register` | — | `{ name, email, password }` (password ≥ 8) → `201 { token, expiresAt, user }`; e-mail in use → `409` |
| `POST /api/auth/login` | — | `{ email, password }` → `200 { token, expiresAt, user }`; invalid → `401` |
| `GET /api/auth/me` | Bearer | the logged-in user |

Send `Authorization: Bearer {token}`. Tokens last 90 days; there is no refresh token — log in again when it expires (`401`).

Unexpected errors return `500` with a generic `{ "message" }` (details only in the logs); business errors return their HTTP status with `{ "message" }`.

### Search preferences

In the SaaS each user configures their own job searches (up to 10) instead of the `JobSearch` section of `appsettings.json`. The local bot (Console/Worker) keeps reading `JobSearch` as before.

| Endpoint | Description |
|---|---|
| `GET /api/search-preferences` | List the user's searches (oldest first) |
| `GET /api/search-preferences/{id}` | Get one search |
| `POST /api/search-preferences` | Create a search → `201`; 11th search → `409` |
| `PUT /api/search-preferences/{id}` | Replace a search (omitted fields go back to the defaults) |
| `DELETE /api/search-preferences/{id}` | Delete a search → `204` |

All require `Authorization: Bearer {token}`. Another user's search answers `404`. Invalid fields answer `400` with the errors per field. Omitted optional fields get the same defaults as the local bot:

| Field | Default | Rules |
|---|---|---|
| `name`, `keywords` | — | Required (up to 100 / 200 characters) |
| `geoId` | `106057199` (Brazil) | LinkedIn location id, digits only |
| `distance` | `25` | 0, 5, 10, 25, 50 or 100 |
| `experienceLevel` | `4` | Comma separated 1–6 (1 internship … 6 executive), stored sorted |
| `remoteFilter` | `2` | Comma separated 1–3 (1 on-site, 2 remote, 3 hybrid), stored sorted |
| `salaryExpectation` | `15000` | 0 – 10,000,000 |
| `searchIntervalMinutes` | `5` | 5 – 1440 |
| `compatibilityThreshold` | `0.6` | 0 – 1 (minimum AI confidence to apply) |
| `enabled` | `true` | |

### Resume

Each user has one resume (a new upload replaces it). The API reads the PDF text and converts it to Markdown with the AI. The user reviews and edits the Markdown, which the cloud bot will use instead of `resume.md` (#10). If the AI fails, the extracted text is kept and can be regenerated later.

| Endpoint | Description |
|---|---|
| `POST /api/resume` | Upload the PDF (multipart field `file`) → `201` (first) / `200` (replaced) |
| `GET /api/resume` | The resume with its Markdown |
| `PUT /api/resume/markdown` | `{ markdown }` → save the reviewed text (`400` if empty or over 50,000 characters) |
| `POST /api/resume/markdown/regenerate` | Convert the PDF text again with the AI (discards edits); AI down → `503` |
| `GET /api/resume/file` | Download the PDF |
| `DELETE /api/resume` | Remove the resume and the PDF → `204` |

All require `Authorization: Bearer {token}`; without a resume they answer `404`. Upload errors: no file `400`, too large `413`, not a PDF (checked by content) `415`, unreadable / no text (scanned) / too many pages `422`, upload rate limit `429`.

The resume is a secret: the file name, extracted text, Markdown and the PDF itself are stored only **encrypted** (ASP.NET Core Data Protection, bound to the user), and never logged.

### LinkedIn session

The cloud bot needs each user's LinkedIn session. The preferred way stores **no password**: the web panel or the browser extension sends the Playwright storage state with the user's LinkedIn cookies. Storing the LinkedIn e-mail/password is optional.

| Endpoint | Description |
|---|---|
| `GET /api/linkedin-session` | Status: has storage state, `li_at` expiry, cookie count, has credentials, masked e-mail — never a secret |
| `PUT /api/linkedin-session/storage-state` | Raw JSON body `{ "cookies": [...], "origins": [...] }` (Playwright storage state, up to 256 KB). Only `*.linkedin.com` cookies/origins are kept; the `li_at` login cookie is required |
| `PUT /api/linkedin-session/credentials` | Optional `{ "email", "password" }` |
| `DELETE /api/linkedin-session/credentials` | Remove only the e-mail/password → `204` |
| `DELETE /api/linkedin-session` | Disconnect: remove everything → `204` |

All require `Authorization: Bearer {token}`; without a session they answer `404`. Errors: not a storage state, no `li_at` or already expired `400`; body over 256 KB `413`; invalid credentials `400` (validation problem).

Everything is stored only **encrypted** (ASP.NET Core Data Protection, bound to the user and the field: a value copied to another account cannot be decrypted); the password and the cookies are never returned by the API nor written to logs. Keys rotate every `DataProtection:KeyLifetimeDays` (default 90); data encrypted with an older key is encrypted again with the current one when read. If the certificate or the keys are lost, the stored sessions cannot be decrypted and users must reconnect.

### Cloud bot (CloudWorker)

`LinkedinBot.CloudWorker` runs the bot in the cloud, per user, with [Hangfire](https://www.hangfire.io/) (Postgres storage in its own `hangfire` schema of the SaaS database). Once a minute a dispatcher queues one run for each search that is due (`searchIntervalMinutes` after the previous one) of every user that is not paused (nor stopped by a lost LinkedIn access) and has a resume and a LinkedIn session — **one active run per user** at a time. Failed runs are retried (`BotQueue:MaxAttempts`, `RetryDelaysSeconds`) and, after the last attempt, kept as **dead-letter**. Each run opens a **new, isolated browser context** (own cookies and storage) with the user's LinkedIn session, searches with the user's search settings, analyzes each new job with the AI against the user's resume and the search's `compatibilityThreshold`, applies to compatible **Easy Apply** jobs (external jobs, and forms the bot cannot complete, become `ManualPending`: the cloud never sends them) and saves the refreshed LinkedIn cookies again, encrypted.

| Endpoint | Description |
|---|---|
| `GET /api/bot` | Pause switch, `accessLost`, next run of each search and the latest 20 runs (`status`: `Queued`, `Running`, `Retrying`, `Succeeded`, `Skipped`, `DeadLetter`; `reason` is a fixed message, never error details) |
| `POST /api/bot/pause` | Pause: no new runs; queued runs and retries are skipped; a run in progress finishes |
| `POST /api/bot/resume` | Resume (also after a lost LinkedIn access, which the next run checks again): due searches are queued again within a minute |

All require `Authorization: Bearer {token}`.

#### Lost LinkedIn access

When a run finds the user logged out, the bot stops for that user: no new runs, no applications, and the jobs not processed are not counted as failures. `GET /api/bot` then returns `accessLost` (`null` otherwise); `paused` stays only the user's own pause.

```json
"accessLost": { "reason": "VerificationRequired", "detectedAt": "2026-12-28T17:42:10" }
```

| `reason` | What happened | How to get running again |
|---|---|---|
| `SessionExpired` | The session ended and there are no stored credentials (or it ended during a run) | Send a new session |
| `VerificationRequired` | LinkedIn asked for a security verification (never solved by the bot) | Complete it in your browser, then send a new session |
| `LoginRefused` | LinkedIn refused the stored e-mail/password (one attempt per run) | Fix the credentials or send a new session |
| `Unconfirmed` | The access could not be confirmed in 3 runs in a row | `POST /api/bot/resume`, or reconnect |

A network failure, a LinkedIn error (429/5xx) or a login form that does not show up only counts as an unconfirmed access: the bot only stops at the third in a row, and before that the user's next run waits 30 minutes. A confirmed access, a reconnection or `POST /api/bot/resume` ends the wait.

Saving a new session or credentials resumes the bot by itself (unless the user also paused it).

### Jobs (status flow)

Every job a search finds is tracked per user through the flow `Found → Analyzed → Incompatible | AutoApply | ManualPending → Applied | Failed`:

| Status | Meaning |
|---|---|
| `Found` | Collected by a search, not analyzed yet |
| `Analyzed` | Scored by the AI against the resume |
| `Incompatible` | Not compatible or below the search's `compatibilityThreshold` (final) |
| `AutoApply` | Compatible Easy Apply job: the bot applies |
| `ManualPending` | Compatible, but the user applies (external site, or an application the bot could not complete) |
| `Applied` | Applied (final) |
| `Failed` | An error on every one of 3 runs before the job was known to be compatible (final; a single error only retries the job in the next run). An `AutoApply` job goes to `ManualPending` instead |

Each job is classified by its apply button: **Easy Apply**, **external** or unknown. After the applications, the cloud bot runs the same search again without the Easy Apply filter, so external jobs show up too: up to `CloudBrowser:MaxExternalJobsPerRun` (default 10) new ones in up to `CloudBrowser:MaxExternalPages` (default 3) result pages, and no new job is started after 80% of `BotQueue:RunTimeoutMinutes` (the ones already collected continue in the next run). External jobs do not count against `MaxApplicationsPerRun`. A job whose button cannot be read keeps its status and, on the third run, waits for the user.

A compatible external job carries `externalApplyUrl`, the address on the employer's site. The bot reads it without filling or sending anything there, usually without loading the site. It is a third-party address, and it is `null` when it could not be read (use `jobUrl`).

Every change is stored with its reason, the AI score and the date. A job the bot left half-way (e.g. the run timed out) continues in the next run where it stopped.

| Endpoint | Description |
|---|---|
| `GET /api/jobs` | The user's jobs, most recently updated first. Query: `status` (one or more, comma separated, e.g. `ManualPending,AutoApply`), `searchPreferenceId`, `page` (1–10000), `pageSize` (1–100, default 20) → `{ items, total, page, pageSize }` |
| `GET /api/jobs/{id}` | A job with its description and every status change (`fromStatus`, `toStatus`, `reason`, `score`, `createdAt`) |

Jobs waiting for the user carry `pendingReasonCode` (stable, unlike the `reason` text), `pendingStep` and `discardUnconfirmed` (a draft may be left on LinkedIn):

| `pendingReasonCode` | Meaning |
|---|---|
| `ExternalApplication` | Not an Easy Apply job |
| `UnknownApplyKind` | How to apply could not be read on 3 runs: check the job on LinkedIn |
| `UnrecognizedStep` | A form step without any known action |
| `AnswersRejected` | The form did not accept the bot's answers |
| `StepLimitReached` | More steps than `MaxFormSteps` |
| `RepeatedTechnicalError` | Technical errors on 3 attempts |
| `SubmissionUnconfirmed` | The application may have been sent: check LinkedIn. Never retried |

`GET /api/jobs/{id}` also returns `unansweredQuestions` (`question`, `fieldType`, `options`): the empty or refused fields of the step where the bot stopped. Answers are never stored.

#### Rolling back the job status flow migration

**This rollback is destructive.** The previous model only had `Applied`, `Skipped`, `Failed` and `Incompatible`, and it has no status history. Back up the two tables first:

```bash
pg_dump --table=saas.user_jobs --table=saas.job_status_transitions --file=jobs-backup.sql "<SaaS connection URI>"
```

Then stop the API and the CloudWorker and revert to the previous migration:

```bash
dotnet ef database update AddBotQueue --project LinkedinBot.Infra.Saas --startup-project LinkedinBot.Infra.Saas --context SaasDbContext \
  --connection "<SaaS connection string>"
```

`--connection` is required: without it `dotnet ef` uses the fixed `localhost` connection string meant only for creating migrations.

| Status | Comes back as |
|---|---|
| `Found` | `Skipped` |
| `Analyzed` | `Skipped` |
| `Incompatible` | `Incompatible` |
| `AutoApply` | `Skipped` |
| `ManualPending` | `Skipped` |
| `Applied` | `Applied` |
| `Failed` | `Failed` |

Deleted: the whole `saas.job_status_transitions` table and the `found_at`, `processing_attempts`, `search_preference_id` and `should_apply` columns of `saas.user_jobs`. `analyzed_at` becomes required again (jobs never analyzed get their `found_at`).

Reverting to `AddBotQueue` also undoes every later migration, including `AddAccessLost` and `AddAccessRetryAt` (`access_lost_at`, `access_lost_reason`, `unconfirmed_runs` and `access_retry_at` of `saas.bot_states`): users stopped only by a lost LinkedIn access run again.

All require `Authorization: Bearer {token}`. Invalid query `400`; another user's job `404`. `reason` is a fixed message or the AI's reasoning, never error details.

```bash
cp LinkedinBot.CloudWorker/appsettings.example.json LinkedinBot.CloudWorker/appsettings.json
dotnet run --project LinkedinBot.CloudWorker    # local (the API applies the SaaS migrations)
docker compose --profile api up --build         # Docker: API + CloudWorker (--scale cloudworker=3 to scale)
```

`BotQueue` settings: `WorkerCount` (parallel runs per instance, default `2`), `MaxAttempts` (`3`), `RetryDelaysSeconds` (`[60, 300]`, the last one repeats), `RunTimeoutMinutes` (`30`), `MaxDispatchPerMinute` (`100`), `HangfireSchema` (`hangfire`). The CloudWorker needs the same `SaasDatabase` and `DataProtection` certificate as the API (it reads the users' LinkedIn sessions). A run that stays active longer than every attempt plus the retry delays and one hour is moved to dead-letter by the dispatcher, so a crashed worker never blocks a user. The queue never runs a user twice at the same time: Hangfire keeps renewing the reservation of a running job and the per-user lock lasts `RunTimeoutMinutes` + 5 minutes. The job of a crashed worker is back in the queue after `RunTimeoutMinutes` + 6 minutes, once that lock has expired. Both times are derived from `RunTimeoutMinutes`. The CloudWorker refuses to start if the storage options would break either rule.

`CloudBrowser` settings: `MaxConcurrentContexts` (browser contexts open at the same time per instance, default `2`), `TimezoneId` (`America/Sao_Paulo`), `ActionTimeoutSeconds` (`30`), `MaxContextMinutes` (`40`, must be greater than `BotQueue:RunTimeoutMinutes`: stuck contexts are closed by a watchdog), `MaxApplicationsPerRun` (`10`), `MaxFormSteps` (`20`), `ChromiumSandbox` (`true`; needs a non-root user — docker compose sets `false` because the image runs as root). The CloudWorker refuses to start unless `Browser:Headless` is `true` and `Browser:SaveDiagnostics` is `false` (the local bot's Easy Apply diagnostics would keep users' filled forms on disk). Each instance runs one Chromium; give the container enough shared memory (`shm_size: 1gb` in docker compose).

### Tests

```bash
dotnet test LinkedinBot.Tests       # unit tests
dotnet test LinkedinBot.ApiTests    # API tests against a running API (ApiBaseUrl, default http://localhost:5000)
```

The API tests log in with `Auth__Email` / `Auth__Password` (the account is registered on the first run). Start the API with a higher `RateLimit__AuthPerMinute` (e.g. `1000`) and `RateLimit__ResumePer10Minutes` (e.g. `100`) so the tests are not throttled:

```bash
export Auth__Email=apitests@example.com Auth__Password='choose-a-password'
dotnet test LinkedinBot.ApiTests
```

## 🧩 Chrome Extension

`extension/` holds the Chrome extension (TypeScript, Manifest V3) that signs in to the SaaS account. For now it only logs in and out; the queue of pending jobs and form filling come later. The interface is in Portuguese.

**Requirements:** Node 22.22.2 or newer (22.x), Google Chrome 140 or newer and the SaaS API running (see above).

### Install for development

```bash
cd extension
npm ci
npm run build        # writes extension/dist
```

1. Start the API (`dotnet run --project LinkedinBot.Api`, `http://localhost:5223`). With Docker compose the port is 8080: set `EXTENSION_API_URL=http://localhost:8080` before building.
2. Create an account if you have none (`POST /api/auth/register`, for example in Swagger). The extension does not register accounts.
3. In `chrome://extensions`, turn on **Developer mode**, click **Load unpacked** and choose `extension/dist`.
4. Open the extension and sign in. You stay signed in until the token expires, the API refuses it or you click **Sair**.

The extension asks only for its own storage and access to the API address. The password is never stored; the token stays in `chrome.storage.local`, closed to content scripts. The API needs no CORS change.

### Checks and packaging

| Command (in `extension/`) | Result |
|---|---|
| `npm run check` | Lint, type check and tests |
| `npm run build` | Development build in `dist/` |
| `npm run package:dev` | Development zip in `artifacts/` |
| `npm run package` | Zip for users in `artifacts/` |

| Variable | Development | Package for users |
|---|---|---|
| `EXTENSION_API_URL` | Optional, default `http://localhost:5223` | Required, `https`, origin only |
| `EXTENSION_VERSION` | Optional, default `0.0.1-dev` | Required, like the release tag (`0.5.0` or `v0.5.0`) |

Set them in the environment or in `extension/.env` (see `.env.example`; the environment wins).

Releases carry the extension zip once the repository variable `EXTENSION_API_URL` (Settings → Secrets and variables → Actions → Variables) holds the production address. Until then the release is created without it, with a warning.

## 🔄 How It Works

### Application Flow

```
1. Initialize Browser (persistent Firefox context)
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
| Default browser | Firefox (visible) | Firefox (headless) |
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

Three workflows automate versioning, releases and the extension checks:

**1. Version and Tag** (`version-tag.yml`)
- **Trigger:** Push to `main` or manual dispatch
- Uses GitVersion to calculate the semantic version
- Creates and pushes a git tag `v{version}` if it doesn't already exist

**2. Create Release** (`create-release.yml`)
- **Trigger:** After "Version and Tag" workflow completes successfully
- Creates a release branch `releases/v{version}` for minor/major bumps
- Creates a GitHub Release with auto-generated notes
- Patch-only changes are tagged but do not create a release
- After a release is created, the `extension-package` job attaches the Chrome extension zip, if the variable `EXTENSION_API_URL` is set

**3. Chrome Extension** (`extension.yml`)
- **Trigger:** Pull requests that touch `extension/`
- Runs lint, type check and tests, builds a development zip and publishes it as a workflow artifact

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
powershell -Command "playwright install firefox"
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
