<!--
Sync Impact Report
==================
Version change: 3.0.2 → 3.1.0
Bump rationale: MINOR. Entra um segundo componente, a extensão do Chrome em `extension/`, com seção e
princípio próprios (issue #15, pedido do usuário, 2026-12-29). Nenhuma regra do backend é removida ou
redefinida.

Modified principles / sections:
  - Visão Geral do Projeto → dois componentes: backend (raiz) e extensão (`extension/`)
  - Skills Obrigatórias → skills de React para a interface da extensão
  - Regras Gerais → verificação de tipos, testes e build da extensão antes de uma mudança ser dada como pronta
  - Estrutura do Repositório → pasta `extension/`
  - Responsabilidades dos Agentes → `react-developer` (código e testes da extensão); fluxo atualizado

Added sections:
  - Extensão do Chrome (`extension/`), com o Princípio VI — Extensão com Privilégio Mínimo
Removed sections: nenhuma

Templates requiring updates:
  ✅ .specify/templates/plan-template.md — cita a v3.1.0; gate VI e testes da extensão
  ✅ .specify/templates/spec-template.md — sem mudança necessária
  ✅ .specify/templates/tasks-template.md — cita a v3.1.0 (antes v2.0.0, issue #45) e os testes da extensão
  ✅ CLAUDE.md — componentes e agentes
  ✅ .claude/agents/README.md, react-developer.md e qa-developer.md — `react-developer` passa a valer aqui
  ⚠ README.md e CLAUDE.md (comandos da extensão) — atualizar quando a extensão for implementada

Follow-up TODOs:
  - TODO(deploy): destino de produção não definido; dele depende o endereço da API no pacote da extensão.
  - Vindos da 3.0.0, não revisados nesta emenda: CLAUDE.md (Architecture/Conventions/Versioning) e
    README.md (camada SaaS), apontados como desatualizados; Nota de Migração (PRs #28–#36).
-->

# LinkedinBot Constitution

> Padrões obrigatórios de stack tecnológica, convenções de código, arquitetura, estrutura de pastas e
> responsabilidades dos agentes que devem ser seguidos por todos os contribuidores (pessoas e agentes).

## Visão Geral do Projeto

LinkedinBot busca vagas no LinkedIn, avalia a compatibilidade de cada vaga com o currículo usando IA
e se candidata — automaticamente pelo Easy Apply ou de forma assistida em sites de empregadores
(o bot preenche, o humano envia). Está evoluindo para um SaaS: uma API HTTP multiusuário e um
CloudWorker que roda o bot na nuvem por usuário. Os hosts locais (`Console`, `Worker`) continuam
existindo e funcionando sem o SaaS.

Componentes:

- **Backend** (.NET), na raiz do repositório: bot local e SaaS.
- **Extensão do Chrome** (TypeScript, Manifest V3), em `extension/`: cliente da API do SaaS.

Não há frontend web nem app mobile.

---

## Skills Obrigatórias

Para implementação de novas entidades e funcionalidades, as seguintes skills **DEVEM** ser utilizadas:

| Skill | Quando usar | Invocação |
|---|---|---|
| **dotnet-architecture** | Criar/modificar entidades, services, repositories, DTOs, migrations, DI no backend | `/dotnet-architecture` |
| **dotnet-auth** | Criar/alterar autenticação de usuários (JWT Bearer, cadastro, login, `me`, hash de senha, roles) na API | `/dotnet-auth` |
| **react-architecture** | Criar tipos, services, contexts e hooks da extensão, quando a interface usar React. Onde a skill divergir do Princípio VI (ex.: onde guardar o token), vale o princípio | `/react-architecture` |

**NÃO** reimplemente esses padrões manualmente — siga as skills.

TODO(deploy): o destino de produção ainda não foi definido. Quando for, adicionar `k8s-deploy`
(cluster Kubernetes) **ou** `deploy-prod` (servidor via SSH + docker compose) a esta tabela por emenda.

---

## Regras Gerais

- **Docker** roda apenas dentro do WSL2 (skill `wsl-docker`) — **NÃO** existe `docker` no Windows;
  não tente executá-lo diretamente no PowerShell/Git Bash.
- **Secrets** (connection strings, tokens, chaves, segredos JWT, cookies de sessão do LinkedIn,
  conteúdo do currículo) **NUNCA** entram no Git ou em logs. `appsettings.json`, `.env` e `resume.md`
  ficam no `.gitignore`; só as variantes `.example` são versionadas, e toda configuração nova DEVE
  ser espelhada no `.example` correspondente.
- **Versionamento** com GitVersion (`GitVersion.yml` + workflows `version-tag.yml` e
  `create-release.yml`, gerados pela skill `gitversion`).
- **Commits** usam o prefixo **`fix:`** (patch) por padrão. Outro prefixo — `feat:` (minor),
  `major:`/`breaking:`/`!` (major) — **somente** quando o usuário pedir explicitamente. Escopo
  opcional: `fix(api): ...`. Só commitar/push quando solicitado.
- **Documentação** em `docs/` (pt-BR por padrão, sufixo `.pt-BR.md`), mantida pelo agente `analyst`.
  Mudança de arquitetura, seções de configuração, lifetimes de DI ou comandos de build DEVE atualizar
  o `CLAUDE.md` no mesmo commit (drift de documentação é defeito).
- **`dotnet build`** DEVE passar sem novos warnings antes de qualquer mudança ser considerada pronta.
  Mudança em `extension/` DEVE também passar na verificação de tipos, nos testes e no build da extensão.
- Cada agente só altera as pastas sob sua responsabilidade (seção **Responsabilidades dos Agentes**).

---

## Estrutura do Repositório

O projeto tem dois componentes: o **backend**, na **raiz** do repositório, e a **extensão do Chrome**, em
`extension/`. Todo o código da extensão fica nessa pasta, fora do `LinkedinBot.sln`.
**NÃO** criar outros componentes nem pastas `backend/`, `frontend/` ou `mobile/` sem emendar esta constitution.

```text
/
├── LinkedinBot.sln
├── LinkedinBot.DTO/              # POCOs, settings, request/response — sem dependências
├── LinkedinBot.Domain/           # regras do bot local + interfaces (IChatGptService, JobAnalyzer, JobRouting)
├── LinkedinBot.Domain.Saas/      # regras de negócio do SaaS
├── LinkedinBot.Infra.Interfaces/ # contratos de infraestrutura (depende só de DTO)
├── LinkedinBot.Infra/            # Playwright + IA (AppServices, Forms/FormFieldFiller, Constants/Selectors)
├── LinkedinBot.Infra.Json/       # histórico de vagas em JSON (bot local)
├── LinkedinBot.Infra.Postgres/   # histórico de vagas em Postgres (bot local)
├── LinkedinBot.Infra.Sqlite/     # histórico de vagas em SQLite (bot local)
├── LinkedinBot.Infra.Saas/       # persistência e serviços externos do SaaS
├── LinkedinBot.Application/      # composition root: Initializer.cs (bot) + SaasInitializer.cs (SaaS)
├── LinkedinBot.Console/          # host interativo local
├── LinkedinBot.Worker/           # host headless local (Docker)
├── LinkedinBot.Api/              # host HTTP do SaaS
├── LinkedinBot.CloudWorker/      # host Hangfire do SaaS
├── LinkedinBot.Tests/            # testes unitários do SaaS (qa-developer)
├── LinkedinBot.ApiTests/         # testes de API do SaaS (qa-developer)
├── extension/                    # extensão do Chrome, TypeScript + Manifest V3 (react-developer)
├── docs/                         # documentação (analyst)
├── specs/                        # especificações Spec Kit
├── Dockerfile                    # único, parametrizado por ARG PROJECT
├── docker-compose.yml
└── .github/workflows/            # pipelines (devops-engineer)
```

---

## Responsabilidades dos Agentes

Toda tarefa DEVE ser executada pelo agente responsável. Um agente que receber uma tarefa fora do seu
escopo DEVE declarar que ela está fora do escopo, indicar o agente responsável e parar.

| Agente | Responsabilidade | Pastas |
|---|---|---|
| `analyst` | Documentação, README, diagramas Mermaid; especificações e análise de requisitos | `docs/`, `README.md`, `specs/` |
| `dotnet-developer` | Backend .NET: Clean Architecture, EF Core, migrations, validação, autenticação JWT (`dotnet-auth`), isolamento de dados por usuário, automação Playwright, configuração (classes `IOptions`) | `LinkedinBot.*/` (exceto projetos de teste) |
| `qa-developer` | Testes unitários (`LinkedinBot.Tests`) e testes de API (`LinkedinBot.ApiTests`) — só testes | `LinkedinBot.Tests/`, `LinkedinBot.ApiTests/` |
| `react-developer` | Extensão do Chrome: manifest, interface, login, chamadas à API, build local e testes | `extension/` |
| `devops-engineer` | Infraestrutura: Dockerfile, ambientes .NET (`dotnet-env`: `appsettings.{Ambiente}.json`, `docker-compose`, `.env`), deploy em produção (TODO(deploy)), pipelines | `deploy/`, `.github/workflows/`, `Dockerfile`, `docker-compose*.yml`, `appsettings.*.json`, `.env.example`, `.env.prod.example` |

### Regras de colaboração

- **Fluxo de uma funcionalidade**: `analyst` (especificação) → `dotnet-developer` → `qa-developer`
  (testes, quando a mudança tocar o SaaS) → `react-developer` (quando tocar a extensão) →
  `devops-engineer` (pipelines e deploy).
- Ajustes de aplicação exigidos pelo deploy (endpoint `/health`, forwarded headers, variáveis de
  ambiente) são feitos pelo `dotnet-developer`, a pedido do `devops-engineer`.

---

## Backend (`./`)

Responsável: `dotnet-developer` (testes: `qa-developer`).

### Stack Tecnológica

| Tecnologia | Versão | Finalidade |
|---|---|---|
| .NET | 8.0 | Runtime e framework principal (todos os projetos; multi-targeting exige emenda) |
| Entity Framework Core | 9.x | ORM e migrações — em **todos** os projetos EF (Postgres, Sqlite, Saas) |
| PostgreSQL | Latest | Banco do SaaS e provider opcional do bot local |
| SQLite | — | Provider padrão do histórico do bot local |
| Swashbuckle | 8.x | Swagger / OpenAPI |
| Microsoft.Playwright | 1.49.0 | Automação do navegador |
| OpenAI SDK | 2.1.0 | Cliente de IA (qualquer provedor compatível via `OpenAI:Endpoint`, ex.: Qwen) |
| Hangfire (+ PostgreSql) | 1.8.x | Fila do bot no CloudWorker |
| Serilog | 8.x | Logging estruturado |

- **NÃO** introduzir ORMs alternativos (Dapper, etc.) — EF Core é o único ORM permitido.
- **NÃO** misturar versões majors de EF Core entre projetos.
- Skills de apoio: `dotnet-env` (ambientes Development/Docker/Production — arquivos de ambiente
  pelo `devops-engineer`, classes `IOptions` pelo `dotnet-developer`),
  `dotnet-fluent-validation` (validação),
  `dotnet-test` / `dotnet-test-api` (testes, via `qa-developer`).

### Princípio I — Camadas da Clean Architecture (INEGOCIÁVEL)

O fluxo de dependências é fixo e NÃO pode ser violado:

- Bot local: `Console/Worker → Application → [Infra, Infra.Json, Infra.Postgres, Infra.Sqlite] → Infra.Interfaces → Domain → DTO`
- SaaS: `Api/CloudWorker → Application → [Infra.Saas → Infra, Domain] → Domain.Saas → Infra.Interfaces → DTO`

- `DTO` DEVE ter **zero** dependências de projeto **e de pacote**. Não há exceções: entidades que
  herdam de tipos de framework (ex.: `IdentityUser<Guid>`) NÃO ficam em `DTO`.
- `Domain` e `Domain.Saas` só podem depender de `Microsoft.Extensions.*` abstractions, além das
  camadas abaixo delas.
- `Infra.Interfaces` DEVE depender só de `DTO`. Exceção aceita e única: expor `IPage` (Playwright),
  porque os hosts orquestram o navegador diretamente — NÃO serve de precedente para outros tipos.
- Hosts (`Console`, `Worker`, `Api`, `CloudWorker`) NÃO referenciam projetos `Infra*` diretamente.
- O bot local NÃO depende do SaaS: `Domain`, `Infra`, `Infra.Json/Postgres/Sqlite`, `Console`,
  `Worker` e `Initializer.cs` NÃO podem referenciar `Domain.Saas`, `Infra.Saas` ou `SaasInitializer`.
- Nenhuma camada referencia uma camada acima dela; referências circulares são proibidas.

### Princípio II — Inversão de Dependência e Composição Centralizada

- Uma abstração pertence à camada que a **consome** (ex.: `IChatGptService` vive em `Domain` porque
  `JobAnalyzerService` depende dele).
- Todo registro de serviços de negócio e infraestrutura DEVE ficar em `LinkedinBot.Application`:
  `Initializer.RegisterServices()` (bot local) e `SaasInitializer` (`RegisterSaas()`,
  `RegisterCloudBot()`). Hosts só chamam esses métodos e configuram o próprio pipeline
  (autenticação, rate limiting, controllers, Swagger, servidor Hangfire) em `Extensions/` do host.
- Todo registro DEVE declarar um lifetime intencional:
  - **Singleton**: `ChatGptAppService`, `BrowserAppService`, `JsonJobHistoryRepository`
  - **Transient**: AppServices do LinkedIn (`Auth`, `Search`, `Apply`, `ExternalApply`),
    `JobAnalyzerService`, `JobRoutingService`
  - **Scoped**: repositórios com `DbContext` (`PostgresJobHistoryRepository`,
    `SqliteJobHistoryRepository`, repositórios do SaaS) — consumidos sempre dentro de um scope
    (o Worker cria um por ciclo; o CloudWorker um por job).

### Princípio III — Comportamento Dirigido por Configuração

- Toda configuração é consumida via `IOptions<T>` com classe tipada em `DTO`. Indexar
  `IConfiguration` diretamente fora da composição (`Application`/`Program.cs`) é proibido.
- Bot local: seções `LinkedIn`, `OpenAI`, `JobSearch`, `Browser`, `DataConnection`, `Resume`.
  Toda persistência do bot fica em `DataConnection` (`Provider`: `sqlite` padrão | `postgres` | `json`,
  `ConnectionString`, `FilePath`); todo provider implementa `IJobHistoryAppService` de forma idêntica
  e quem chama NÃO ramifica pelo provider ativo.
- Comportamento que difere entre hosts é configuração, não código duplicado
  (ex.: `InteractivePrompt` = `true` no Console, `false` no Worker).
- Configurações validadas na subida (falha rápida, antes de abrir o Playwright):
  `JobSearch:ApplicationMode` (`EasyApplyOnly` padrão | `ExternalOnly` | `Both`),
  `JobSearch:ExternalAssistedFill`, `Browser:MaxOpenTabs`. `ExternalOnly`/`Both` com
  `Browser:Headless=true` DEVE lançar exceção em `RegisterServices()`.

### Princípio IV — Integração Resiliente com o LinkedIn

- Todo seletor de DOM DEVE estar em `Infra/Constants/Selectors.cs`; seletores genéricos de sites de
  empregadores ficam na classe aninhada `Selectors.ExternalForm`. Strings de seletor inline são
  proibidas.
- Texto de seletores é pt-BR. A classificação Easy Apply × externa usa o **texto** do botão
  (`Candidatura simplificada`), nunca só a classe `.jobs-apply-button`.
- Quebra de DOM do LinkedIn é esperada e DEVE ser corrigível editando apenas `Selectors.cs`.
- Fluxos de automação degradam em vez de quebrar: formulário não reconhecido pausa para o usuário
  quando `InteractivePrompt=true` e é pulado com `Warning` quando `false`.
- `FormFieldFiller` é compartilhado entre o modal do Easy Apply e os sites de empregadores, regido
  por `InteractionPolicy` (`Full` pode acionar botões; `FillOnly` não).
- **Candidaturas externas NUNCA são enviadas pelo bot** — o humano envia.
- O filtro de compatibilidade por IA fica em `Domain/Services/JobAnalyzerService.cs` com limiar
  configurável (padrão 60%). Decisões de candidatura NÃO são tomadas em Infra.
- No SaaS, cada usuário tem navegador Playwright isolado; sessões do LinkedIn são guardadas
  criptografadas e nunca logadas.

### Princípio V — Observabilidade e Convenções

- Logging estruturado com Serilog: `Information` (ações visíveis ao usuário), `Debug` (detalhe de
  passos), `Warning` (falhas recuperáveis), `Error` (falha que aborta a vaga, o ciclo ou a requisição).
- **NUNCA** logar credenciais, senhas, hashes, tokens, cookies de sessão, chaves de API ou conteúdo do
  currículo, em nenhum nível.

### Convenções de Código (.NET)

| Elemento | Convenção | Exemplo |
|---|---|---|
| Namespaces | PascalCase, file-scoped | `namespace LinkedinBot.Domain.Services;` |
| Classes / Interfaces | PascalCase, interfaces com prefixo `I` | `JobAnalyzerService`, `IJobHistoryAppService` |
| Métodos | PascalCase; assíncronos com sufixo `Async` | `AnalyzeAsync()` |
| Propriedades | PascalCase | `JobId`, `CreatedAt` |
| Campos privados | _camelCase (`private readonly`) | `_repository`, `_logger` |
| Constantes | UPPER_CASE | `BUCKET_NAME` |

- O JSON da API usa o camelCase automático do ASP.NET Core (`System.Text.Json` com a política padrão);
  `[JsonPropertyName]` só quando o nome precisar fugir dessa regra.
- Respostas de erro de negócio usam `{ "message": "..." }`; erros de validação usam
  `ValidationProblemDetails`.

### Banco de Dados (PostgreSQL / EF Core)

Vale para todo modelo EF **novo ou alterado** do SaaS (o modelo do histórico do bot local fica como
está até ser alterado).

| Elemento | Convenção | Exemplo |
|---|---|---|
| Tabelas | snake_case plural | `search_preferences`, `bot_runs` |
| Colunas | snake_case | `user_id`, `created_at` |
| Primary Keys | `{entidade}_id`, bigint identity | `bot_run_id bigint PK` |
| Constraint PK | `{tabela}_pkey` | `bot_runs_pkey` |
| Foreign Keys | `fk_{pai}_{filho}` | `fk_user_bot_run` |
| Delete behavior | `ClientSetNull` | Nunca Cascade |
| Timestamps | `timestamp without time zone` | Sem timezone |
| Strings | `varchar` com MaxLength | `varchar(260)` |
| Booleans | `boolean` com default | `DEFAULT true` |
| Status/Enums | `integer` | `DEFAULT 1` |

- Mudança de schema EF DEVE ter migration para **todo** provider EF afetado, gerada com os comandos
  documentados no `CLAUDE.md`. Deixar um provider sem migration NÃO pode ser mergeado.
- O Worker aplica migrations na subida e roda com `Browser__Headless=true`.

> DbContext, Fluent API e migrações (`dotnet ef`) são detalhados na skill `dotnet-architecture`.

### Autenticação e Segurança

Autenticação de usuários **sempre** pela skill `dotnet-auth` — **NÃO** criar esquemas próprios e
**NÃO** usar NAuth (legado).

| Aspecto | Padrão |
|---|---|
| Esquema | JWT Bearer (`JwtBearerDefaults.AuthenticationScheme`), HS256 |
| Header | `Authorization: Bearer {token}` |
| Expiração | **90 dias** por padrão (`Jwt:ExpirationDays`), configurável por ambiente |
| Secret | `Jwt:Secret` com ≥ 32 bytes; a API não sobe sem ele |
| Claims | `sub` (userId), `email`, `name`, `jti`, `role` |
| Senha | `PasswordHasher` do ASP.NET Core Identity (PBKDF2 com salt) |
| Endpoints | `POST api/auth/register`, `POST api/auth/login`, `GET api/auth/me` |
| Usuário logado | `User.GetUserId()` (claim `sub`) — nunca do body/query |
| Proteção de rotas | `[Authorize]` na classe do controller, `[AllowAnonymous]` explícito nos públicos |

- **NUNCA** logar senha, hash ou token, nem expor connection strings ou secrets em respostas da API.
- Login inválido devolve sempre a mesma mensagem genérica (não revelar se o email existe).
- Controllers com dados sensíveis DEVEM ter `[Authorize]`.
- Todo dado de usuário é lido e gravado filtrando pelo usuário logado (ver Isolamento de Dados por Usuário).
- CORS `AllowAnyOrigin` apenas em Development.
- A API confia em forwarded headers (`X-Forwarded-For`/`X-Forwarded-Proto`) e expõe `/health`.

### Isolamento de Dados por Usuário

O LinkedinBot **não tem tenants**: cada usuário é dono dos próprios dados (modelo B2C). **NÃO** usar
a skill `dotnet-multi-tenant`, banco por tenant, `X-Tenant-Id` nem claim `tenant_id`.

- O SaaS usa **uma única base** PostgreSQL (`SaasDatabase:ConnectionString`), separada do histórico do
  bot local.
- Toda entidade pertencente a um usuário DEVE ter a coluna `user_id` (FK para `users`) e um filtro
  global no `SaasDbContext` pelo usuário corrente.
- O usuário corrente vem **sempre** da claim `sub` (API) ou do contexto do job (CloudWorker). **NUNCA**
  vem do body, da query ou de um header.
- Acesso a outro usuário devolve **404** (não revela que o recurso existe).
- Leitura entre usuários (`IgnoreQueryFilters`) só é permitida no dispatcher do CloudWorker, num
  repositório dedicado (`IBotQueueStoreAppService`), e nunca é exposta pela API.
- Jobs do CloudWorker DEVEM carregar o `UserId` e abrir um scope com esse usuário antes de qualquer
  acesso a dados.
- Dados sensíveis por usuário (sessão do LinkedIn, credenciais) usam criptografia com propósito ligado
  ao `UserId`.

### Variáveis de Ambiente

| Variável | Obrigatória | Descrição |
|---|---|---|
| `ASPNETCORE_ENVIRONMENT` / `DOTNET_ENVIRONMENT` | Sim | Development, Docker, Production |
| `SaasDatabase__ConnectionString` | Sim (SaaS) | Connection string PostgreSQL da base do SaaS |
| `Jwt__Secret` | Sim (SaaS) | Secret de assinatura do JWT (≥ 32 bytes; só em secrets, nunca no Git) |
| `Jwt__Issuer` / `Jwt__Audience` | Não | Padrão: `linkedinbot` |
| `Jwt__ExpirationDays` | Não | Expiração do token em dias (padrão `90`) |
| `DataConnection__Provider` / `DataConnection__ConnectionString` | Não (bot local) | Persistência do histórico do bot local |
| `OpenAI__ApiKey` / `OpenAI__Endpoint` / `OpenAI__Model` | Sim | Provedor de IA (OpenAI ou compatível) |
| `Browser__Headless` | Sim no Worker/CloudWorker | `true` em hosts sem tela |
| `Browser__Channel` | Não | Canal do Chromium; ignorado com Firefox |
| `Browser__Engine` | Não | `firefox` (padrão; Console e Worker) ou `chromium` (usa `Browser__Channel`) |
| `Browser__UserDataDir` | Não | Pasta do perfil do navegador; uma por engine (padrão `./user-data/firefox`) |
| `LinkedIn__VerificationCodeFromConsole` | Não | Pede no terminal o código enviado por e-mail (`true` no Worker no Docker) |
| `JobSearch__InteractivePrompt` | Não | `false` no Worker (não pausa em formulário desconhecido) |

### Tratamento de Erros

- Erros de negócio são lançados como exceções derivadas de `AppException` (em `DTO/Exceptions`) e
  mapeados para status HTTP por um ponto único (a base `LinkedinBotControllerBase.Execute`):
  `BadRequest` → 400, `Unauthorized` → 401, `Forbidden` → 403, `NotFound` → 404, `Conflict` → 409,
  `PayloadTooLarge` → 413, `UnsupportedMediaType` → 415, `Unprocessable` → 422,
  `ServiceUnavailable` → 503. O corpo é `{ "message": "..." }`.
- Erros de validação retornam `ValidationProblemDetails` (400).
- Erro inesperado (qualquer exceção que não seja `AppException`) DEVE ser logado em `Error` e devolver
  **500 com mensagem genérica**. **NUNCA** devolver `ex.Message`, stack trace ou detalhes internos ao
  cliente — inclusive em campos persistidos e expostos pela API (ex.: motivo de falha de uma vaga).
- O tratamento do 500 genérico fica num único lugar (exception handler do host), não em
  `try/catch` espalhados pelos controllers.

### Testes

- **SaaS** (`Domain.Saas`, `Infra.Saas`, `Api`, `CloudWorker`): testes xUnit **obrigatórios**,
  escritos pelo `qa-developer` — unitários em `LinkedinBot.Tests` (skill `dotnet-test`) e de API em
  `LinkedinBot.ApiTests` (skill `dotnet-test-api`). Projetos de teste DEVEM estar no `LinkedinBot.sln`.
- **Bot local** (`Domain`, `Infra*`, `Console`, `Worker`): sem suíte automatizada obrigatória.
  Mudança no navegador ou no fluxo de candidatura DEVE ser exercitada numa execução real do host
  afetado (`dotnet run --project LinkedinBot.Console` ou `.Worker`) antes do merge, e os logs são o
  registro dessa verificação.

### Checklist do Backend

- [ ] Utilizou a skill `dotnet-architecture` para novas entidades
- [ ] Nenhuma referência de projeto viola o fluxo de camadas (Princípio I); `DTO` sem dependências
- [ ] Toda abstração nova pertence à camada que a consome e é registrada só em `Application` (Princípio II)
- [ ] Toda configuração nova é tipada, está na seção certa e foi espelhada no `.example` (Princípio III)
- [ ] Seletores novos estão em `Selectors.cs` (Princípio IV)
- [ ] Tabelas e colunas novas seguem snake_case, PK bigint, sem Cascade
- [ ] Migration gerada para todo provider EF afetado
- [ ] Autenticação feita com a skill `dotnet-auth` (sem NAuth)
- [ ] Entidade nova de usuário tem `user_id` + filtro global; usuário só da claim/contexto do job
- [ ] Erros: `AppException` para negócio; 500 genérico sem `ex.Message`
- [ ] Controllers com dados sensíveis possuem `[Authorize]`
- [ ] Testes criados/atualizados pelo `qa-developer` (SaaS) ou execução real do host (bot local)
- [ ] `CLAUDE.md` atualizado se arquitetura, configuração, DI ou comandos mudaram

---

## Extensão do Chrome (`extension/`)

Responsável: `react-developer` (código e testes); empacotamento automático: `devops-engineer`.

A extensão ajuda o usuário a se candidatar, no próprio navegador, às vagas que o bot na nuvem deixou como
`ManualPending`. Ela é um cliente da API do SaaS, sem regras de negócio próprias.

### Stack da Extensão

| Tecnologia | Versão | Finalidade |
|---|---|---|
| Chrome Extensions | Manifest V3 | Plataforma (Google Chrome para computador) |
| TypeScript | 5.x, `strict` | Única linguagem do código da extensão |
| npm | — | Dependências, com `package-lock.json` versionado e instalação por `npm ci` |

- Se a interface usar uma biblioteca, ela DEVE ser **React**, para seguir as skills do projeto.
- O empacotador e a ferramenta de testes são escolhidos no plano da funcionalidade que criar a extensão.

### Princípio VI — Extensão com Privilégio Mínimo (INEGOCIÁVEL)

- **Isolamento**: a extensão só conversa com o backend pela API HTTP. Ela NÃO acessa banco nem projetos
  .NET, e nenhum projeto .NET depende dela. O bot local funciona sem a extensão.
- **Regras de negócio** (compatibilidade, fluxo de status, respostas da IA) ficam na API, nunca na extensão.
- **Permissões**: o manifest DEVE pedir só o que a entrega atual usa. Toda permissão ou host novo DEVE ser
  justificado no `plan.md`. `<all_urls>` ou equivalente NÃO é permitido sem emenda.
- **Código**: tudo o que executa DEVE estar no pacote. Código remoto e `eval` são proibidos.
- **Token**: guardado em `chrome.storage` local ou de sessão, inacessível a content scripts. NUNCA em
  `chrome.storage.sync`, `localStorage`, cookies ou URLs, e enviado somente à API do LinkedinBot.
- **Senha**: NUNCA é guardada; só existe durante a tentativa de login.
- **Logs**: senha, token, conteúdo do currículo e respostas de formulário NUNCA são registrados.
- **Conexão**: HTTPS obrigatório com a API; HTTP só com `localhost`/`127.0.0.1` em desenvolvimento.
- **Candidaturas NUNCA são enviadas pela extensão**: ela preenche, o humano revisa e envia.

**Por quê**: a extensão roda no navegador pessoal do usuário, ao lado das suas outras contas. Uma permissão
ou um vazamento ali atinge mais do que o LinkedinBot.

### Convenções da Extensão

| Elemento | Convenção | Exemplo |
|---|---|---|
| Classes, tipos e interfaces | PascalCase, sem prefixo `I` | `AuthResult`, `AuthService` |
| Funções e variáveis | camelCase, sem sufixo `Async` | `login()`, `expiresAt` |
| Constantes | UPPER_CASE | `REQUEST_TIMEOUT_MS` |
| Textos ao usuário | pt-BR | `Entrar` |

- `any` é proibido; dado vindo da API ou do armazenamento DEVE ser validado antes do uso.
- O endereço da API é definido no build. O pacote NÃO contém segredos; configuração local fica fora do Git e
  é espelhada num arquivo `.example`.
- `node_modules/` e a saída do build NÃO são versionados.
- A versão da extensão é a do GitVersion, a mesma do sistema.

### Testes da Extensão

- Testes automatizados são **obrigatórios** para autenticação, armazenamento do token, chamadas à API e
  tratamento de erros. Eles ficam em `extension/` e NÃO acessam a rede nem contas reais.
- São escritos pelo `react-developer`, porque o `qa-developer` só tem skills de teste .NET. Uma mudança na
  API feita para a extensão continua com testes do `qa-developer`.
- Mudança no manifest ou na interface DEVE ser exercitada com a extensão carregada no Chrome antes do merge.

### Checklist da Extensão

- [ ] Permissões e hosts do manifest são os mínimos e estão justificados no plano
- [ ] Nenhum código remoto; token e senha seguem o Princípio VI e não aparecem em logs
- [ ] Nenhuma regra de negócio foi duplicada da API
- [ ] Tipos, testes e build passam a partir de `npm ci`
- [ ] Extensão exercitada no Chrome
- [ ] `CLAUDE.md` atualizado se comandos, configuração ou estrutura mudaram

---

## Nota de Migração (obrigatória para emenda MAJOR)

O bot local (Console/Worker, PR #26) já está em conformidade. A camada SaaS em revisão nos PRs
#28–#36 (`release/convertendo-para-saas`) **NÃO** está, e DEVE ser ajustada antes do merge desses PRs:

1. **DTO** depende de `Microsoft.Extensions.Identity.Stores` (`User : IdentityUser<Guid>`) — mover a
   entidade de Identity para fora de `DTO` (ex.: `Infra.Saas`) e remover o pacote.
2. **Autenticação** usa Identity + access token de 15 min + refresh token rotativo + escopos —
   substituir pelo padrão `dotnet-auth` (JWT de 90 dias com `Jwt:Secret`, register/login/me).
3. **Isolamento por usuário** (`UserId` + filtro global na base única) **está em conformidade** —
   manter. Ajustar só: renomear a coluna para `user_id` (item 4) e remover menções a "tenant" no
   código e no `CLAUDE.md`.
4. **Banco** usa colunas PascalCase, chaves `Guid` e `OnDelete(Cascade)` — refazer o modelo e a
   migration `InitialSaas` com snake_case, PK bigint `{entidade}_id`, `ClientSetNull`.
5. **Erros**: o mapeamento `AppException` → status do `LinkedinBotControllerBase` **está em
   conformidade** — manter. Falta o exception handler com 500 genérico, e o motivo de falha das vagas
   (`Reason`) não pode guardar `ex.Message` cru, porque é exposto por `GET /api/jobs`.
6. **Versões**: subir EF Core para 9.x em todos os projetos EF (Postgres, Sqlite, Saas, Application,
   hosts) e Swashbuckle para 8.x, com migrations revisadas.
7. **Testes**: criar `LinkedinBot.Tests` e `LinkedinBot.ApiTests` cobrindo `Domain.Saas` e a API.
8. **Composição**: confirmar que `ApiSetup`/`CloudWorkerSetup` só configuram o pipeline do host e que
   todo serviço é registrado em `Application`.

---

## Governance

- Esta constitution prevalece sobre qualquer outra prática ou preferência individual. Onde
  `CLAUDE.md`, `README.md` ou uma skill conflitar com ela, esta vence e o outro documento DEVE ser
  corrigido. O `CLAUDE.md` é o guia operacional do dia a dia e DEVE permanecer consistente com ela.
- Emendas só via `/speckit.constitution` (ou `/generate-constitution`), com incremento de versão
  semântico: MAJOR (remoção/redefinição de princípio), MINOR (princípio ou seção nova), PATCH
  (clarificação/redação). Emenda que muda camadas ou o composition root exige nota de migração.
- A versão da constitution é independente da versão da aplicação (GitVersion).
- Todo plano (`/speckit.plan`) e toda revisão de código DEVEM verificar conformidade com estes
  princípios; desvios precisam de justificativa explícita na tabela Complexity Tracking do `plan.md`.
  Desvio não documentado é defeito bloqueante.

**Version**: 3.1.0 | **Ratified**: 2026-02-11 | **Last Amended**: 2026-12-29
