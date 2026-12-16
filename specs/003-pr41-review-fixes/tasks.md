---

description: "Tarefas das correções da revisão da PR #41 sobre a versão original"
---

# Tasks: Correções da revisão da PR #41 sobre a versão original

**Input**: Design documents from `/specs/003-pr41-review-fixes/`
**Prerequisites**: plan.md, spec.md, research.md, data-model.md, contracts/worker-docker.md, quickstart.md

**Tests**: a mudança é só no bot local (`Infra`, `Worker`) e no Docker; a constitution não exige testes
automatizados novos e a spec não pede. Valem build + os 269 testes existentes e a execução real do
Worker (só com autorização do usuário).

**Regras para todas as tarefas**:
- Branch `para-docker`, base `b46bec6`. Nunca fazer merge, nunca force-push.
- Só o que a tarefa diz (FR-010). Achados fora da revisão vão para a lista da T030, não para o código.
- Commits com prefixo `fix:`, mensagem em inglês, terminando com
  `Co-Authored-By: Claude Sonnet 5.5 <noreply@anthropic.com>`; um agente por commit.
- Não tocar nos arquivos pessoais do usuário: `.env`, `docker-compose.override.yml`,
  `docker-compose.override.yml.bak-*`, `docker-debug/`, `LinkedinBot.Worker/appsettings.json`,
  `LinkedinBot.Worker/resume.md`.
- Builds com `MSBUILDDISABLENODEREUSE=1`; ao fim, `dotnet build-server shutdown` e matar
  MSBuild/VBCSCompiler órfãos que esta sessão iniciou.

## Format: `[ID] [P?] [Story] Description`

- **[P]**: pode rodar em paralelo (arquivos diferentes, sem dependência pendente)
- **[Story]**: história da spec (US1–US8); itens da revisão entre parênteses

---

## Phase 1: Setup

- [X] T001 Confirmar que o branch atual é `para-docker` e que `git rev-parse HEAD` começa com `b46bec6` (repo `/home/hiram/repos/LinkedinBot`); se não, parar e avisar o usuário
- [X] T002 Commit do `analyst` com os documentos da spec em `specs/003-pr41-review-fixes/` (spec.md, plan.md, research.md, data-model.md, quickstart.md, contracts/, checklists/, tasks.md): `fix: add the spec for the PR #41 review fixes`

---

## Phase 2: Foundational

Nenhuma tarefa bloqueante: as histórias mexem em arquivos já existentes.

---

## Phase 3: User Story 1 - Logs do login sem identificadores do desafio (P1, item 1) 🎯 MVP

**Goal**: endereço sem query string e sem fragmento no log do screenshot e na exceção depois do código.

**Independent Test**: quickstart §2 — nenhum `page.Url` direto em log ou exceção do `LinkedInAuthAppService`.

- [X] T003 [US1] Em `LinkedinBot.Infra/AppServices/LinkedInAuthAppService.cs`, criar no fim da classe `private static string UrlWithoutQuery(string? url)`: vazio/nulo → `""`; `Uri.TryCreate(url, UriKind.Absolute, out var uri)` → `uri.GetLeftPart(UriPartial.Path)`; senão, cortar no primeiro `?` ou `#` (`url.Split('?', '#')[0]`). Comentário XML: "Page URL without query string or fragment: LinkedIn puts challenge identifiers there (constitution, Principle V)."
- [X] T004 [US1] No mesmo arquivo, trocar `{page.Url}` por `{UrlWithoutQuery(page.Url)}` na exceção `"Login failed after the verification code. Current page: ..."` (~linha 171) e `page.Url` por `UrlWithoutQuery(page.Url)` no `_logger.LogWarning("Login screenshot saved: {Screenshot} | URL: {Url}", ...)` de `SaveDebugScreenshotAsync` (~linha 266). Não mexer em outros usos de `page.Url` (ex.: `WaitForURLAsync`, comparações)
- [X] T005 [US1] `dotnet build LinkedinBot.sln` (0 avisos, 0 erros) e commit do `dotnet-developer`: `fix: log the login page URL without its query string`

**Checkpoint**: item 1 resolvido.

---

## Phase 4: User Story 2 - Docker do Worker coerente com a documentação (P1, item 5) — compose

**Goal**: `docker compose up` sobe o Worker com Firefox, perfil persistente, terminal interativo e código pelo console. (A documentação deste item fica na Phase 9, depois das US4/US6, porque cita `./docker-debug` e `.env.example`.)

**Independent Test**: quickstart §4 — `docker compose -f docker-compose.yml config` mostra as 3 variáveis e `stdin_open`/`tty`.

- [X] T006 [US2] Em `docker-compose.yml`, serviço `worker`: acrescentar `stdin_open: true` e `tty: true` (depois de `restart`, com comentário `# Lets "docker attach linkedinbot-worker" type LinkedIn's e-mail verification code`) e, no `environment` (ainda em lista), acrescentar `- Browser__Engine=firefox`, `- Browser__UserDataDir=/app/user-data/firefox` e `- LinkedIn__VerificationCodeFromConsole=true`, com comentário curto: Firefox porque o LinkedIn recusou o código vindo do Chromium headless; perfil separado por engine. Não mexer nos serviços `postgres`, `api`, `linkedinbot`
- [X] T007 [US2] `docker compose -f docker-compose.yml config --quiet` e commit do `devops-engineer`: `fix: run the Docker Worker with Firefox and the console verification code by default`

**Checkpoint**: compose do item 5 pronto.

---

## Phase 5: User Story 3 - Arquivos pessoais fora do Git (P1, item 7)

**Goal**: `.env`, `docker-compose.override.yml` e `docker-debug/` ignorados em qualquer clone.

**Independent Test**: quickstart §5 — `git check-ignore -v --no-index` aponta para `.gitignore`.

- [X] T008 [P] [US3] Em `.gitignore`, acrescentar ao fim a seção `## Docker local files (personal paths, secrets, login screenshots with the e-mail)` com `.env`, `docker-compose.override.yml` e `docker-debug/`. Nada mais (não acrescentar `*.env` nem mudar `.dockerignore`)
- [X] T009 [US3] Conferir `git check-ignore -v --no-index .env docker-compose.override.yml docker-debug/x.png` e que `git status` não lista `.env`; commit do `devops-engineer`: `fix: ignore the Docker .env, override and debug folder`

**Checkpoint**: item 7 resolvido.

---

## Phase 6: User Story 4 - Screenshots do login sobrevivem ao container (P1, item 8)

**Goal**: screenshots em `./docker-debug` no computador; o log aponta para lá.

**Independent Test**: quickstart §4 — bind `./docker-debug:/app/debug` no `worker`; mensagem de pausa cita `./docker-debug`.

- [X] T010 [US4] Em `docker-compose.yml`, serviço `worker`, `volumes`: acrescentar `- ./docker-debug:/app/debug` com comentário `# Login screenshots (they show the e-mail; folder is gitignored)`
- [X] T011 [US4] `docker compose -f docker-compose.yml config --quiet` e commit do `devops-engineer`: `fix: keep the Worker login screenshots in ./docker-debug`
- [X] T012 [P] [US4] Em `LinkedinBot.Worker/LinkedInBotWorker.cs`, `PauseAfterLoginFailureAsync`: trocar `"Check the screenshots in ./debug, then run: docker compose restart worker"` por `"Check the screenshots in ./debug (Docker: ./docker-debug), then restart it (Docker: docker compose restart worker)"`. Nível `Error` igual
- [X] T013 [US4] `dotnet build LinkedinBot.sln` e commit do `dotnet-developer`: `fix: point the Worker pause message to the Docker screenshots folder`

**Checkpoint**: item 8 resolvido.

---

## Phase 7: User Story 5 - Mensagens de terminal da Infra organizadas (P2, item 2)

**Goal**: o serviço de login não escreve mais direto no terminal; textos iguais.

**Independent Test**: quickstart §3.

- [X] T014 [US5] Em `LinkedinBot.Infra/AppServices/ConsoleLineReader.cs`, acrescentar `public static void Prompt(string text) => Console.Write(text);` e `public static void Tell(string text) => Console.WriteLine(text);`, com comentário XML na classe ou nos métodos: "Talks to the person at the terminal (questions and answers in pt-BR). It is deliberately not logged through Serilog: these are prompts, not log events." Atualizar o `<summary>` da classe para dizer que ela lê e escreve no terminal
- [X] T015 [US5] Em `LinkedinBot.Infra/AppServices/LinkedInAuthAppService.cs`, trocar as 4 chamadas pelos métodos novos, com o mesmo texto (data-model.md): `Console.Write("\nCódigo de verificação do LinkedIn: ")` → `ConsoleLineReader.Prompt(...)`; as três `Console.WriteLine(...)` → `ConsoleLineReader.Tell(...)`. Conferir `grep -n "Console\.Write" LinkedinBot.Infra/AppServices/LinkedInAuthAppService.cs` vazio
- [X] T016 [US5] `dotnet build LinkedinBot.sln` e commit do `dotnet-developer`: `fix: write the login terminal prompts through ConsoleLineReader`

**Checkpoint**: item 2 resolvido.

---

## Phase 8: User Story 6 - Variáveis do Worker no formato da skill de compose (P2, item 6)

**Goal**: `environment` do `worker` em mapa; variáveis novas com `${VAR:-padrão}`; `.env.example`.

**Independent Test**: quickstart §4 — mesmos valores efetivos de antes; connection string igual à de `b46bec6`.

**Depende de**: T006 (variáveis novas no compose).

- [X] T017 [US6] Em `docker-compose.yml`, serviço `worker`, reescrever `environment` em mapa, na ordem e com os valores de data-model.md: `Browser__Headless: "true"`, `Browser__Channel: chromium`, `Browser__Engine: ${BROWSER_ENGINE:-firefox}`, `Browser__UserDataDir: ${BROWSER_USER_DATA_DIR:-/app/user-data/firefox}`, `LinkedIn__VerificationCodeFromConsole: ${LINKEDIN_VERIFICATION_CODE_FROM_CONSOLE:-true}`, `DataConnection__Provider: postgres`, `DataConnection__ConnectionString:` com o mesmo texto de hoje, `JobSearch__InteractivePrompt: "false"`. Manter os comentários da T006. Não mexer nos outros serviços
- [X] T018 [P] [US6] Criar `.env.example` na raiz com cabeçalho (`# Copy to .env (gitignored). Every value is optional: without .env the defaults in docker-compose.yml apply.`), uma seção `# Worker — browser and LinkedIn login` com `BROWSER_ENGINE=firefox`, `BROWSER_USER_DATA_DIR=/app/user-data/firefox` e `LINKEDIN_VERIFICATION_CODE_FROM_CONSOLE=true`, cada uma com um comentário de uma linha (contracts/worker-docker.md). Sem secrets; não incluir variáveis da API nem do Postgres
- [X] T019 [US6] `docker compose -f docker-compose.yml config` e comparar o bloco `worker.environment` com o da T007 (mesmos valores efetivos); commit do `devops-engineer`: `fix: write the Worker environment as a map with .env defaults`

**Checkpoint**: item 6 resolvido.

---

## Phase 9: Documentação — User Story 2 (item 5) e User Story 7 (P3, item 9)

**Goal**: README e CLAUDE.md descrevem o compose real; override de exemplo só com caminhos pessoais e caminhos do Worker.

**Independent Test**: quickstart §6.

**Depende de**: T007, T011, T019.

- [X] T020 [US2] Em `README.md`, seção "🐳 Docker Setup → Worker": no exemplo JSON do passo "1. Configure", trocar `"Channel": "chromium"` por `"Engine": "firefox"` e `"UserDataDir": "/app/user-data/firefox"`; depois do passo "2. Build and run", acrescentar um passo "Login verification code" explicando que o compose já sobe o Worker com Firefox, `stdin_open`/`tty` e `LinkedIn__VerificationCodeFromConsole=true`: quando o log pedir, `docker attach linkedinbot-worker`, digitar só o código, sair com Ctrl+P, Ctrl+Q; screenshots do login em `./docker-debug/` (gitignored); com falha de login o Worker pausa, retomar com `docker compose restart worker`
- [X] T021 [US2] Em `README.md`, mesma seção: acrescentar "Optional `.env`" apontando para `.env.example` (`cp .env.example .env`) com as 3 variáveis; na tabela "Persistent Data (Volumes)" acrescentar a linha `./docker-debug` (bind mount) — login screenshots; no bloco "Environment Variable Overrides", trocar `- Browser__Channel=chromium` por `- Browser__Engine=firefox` (o resto do bloco fica)
- [X] T022 [US7] Em `README.md`, mesma seção: acrescentar "Personal override (optional)" com o exemplo de `docker-compose.override.yml` de contracts/worker-docker.md (montando `./LinkedinBot.Worker/appsettings.json`, `./LinkedinBot.Worker/resume.md`, o PDF pessoal e `Resume__PdfPath` em formato de mapa) e a frase de que o arquivo é gitignored e deve ter só caminhos pessoais
- [X] T023 [US2] Commit do `analyst` (só `README.md`): `fix: document the Docker Worker defaults, .env and personal override`
- [X] T024 [US2] Em `CLAUDE.md`, seção "## Docker": trocar `Browser__Headless=true, Browser__Channel=chromium` por `Browser__Headless=true, Browser__Engine=firefox (Browser__UserDataDir=/app/user-data/firefox)`; reescrever o parágrafo do código de verificação para dizer que o compose já liga `stdin_open`/`tty` e `LinkedIn__VerificationCodeFromConsole=true` (valores do `.env`, ver `.env.example`), mantendo `docker attach`, Ctrl+P/Ctrl+Q, a pausa e o `docker compose restart worker`; acrescentar que os screenshots do login vão para `./docker-debug` e que `.env`, `docker-compose.override.yml` e `docker-debug/` são gitignored. Não mudar outras seções
- [X] T025 [US2] Commit do `analyst` (só `CLAUDE.md`): `fix: align CLAUDE.md with the Docker Worker compose`

**Checkpoint**: itens 5 e 9 resolvidos.

---

## Phase 10: User Story 8 - Constitution lista as variáveis do Worker no Docker (P3, item 4)

**Goal**: tabela "Variáveis de Ambiente" com todas as variáveis do `worker` no compose; versão 3.0.1.

**Independent Test**: quickstart §7.

**Depende de**: T019 (lista final de variáveis).

- [X] T026 [US8] Rodar `/speckit.constitution` (nunca editar `.specify/memory/constitution.md` à mão) pedindo: PATCH 3.0.0 → 3.0.1; na tabela "Variáveis de Ambiente", acrescentar `Browser__Channel` (Não; canal do Chromium, ignorado com Firefox), `Browser__Engine` (Não; `chromium` padrão, `firefox` no Worker do Docker), `Browser__UserDataDir` (Não; perfil do navegador, um por engine), `LinkedIn__VerificationCodeFromConsole` (Não; pede o código por e-mail no terminal, `true` no Worker do Docker) e `JobSearch__InteractivePrompt` (Não; `false` no Worker); Sync Impact Report atualizado; `Last Amended` 2026-12-16; nenhuma outra mudança
- [X] T027 [US8] Conferir que toda chave do `worker.environment` do compose aparece na tabela; commit próprio: `fix: list the Docker Worker environment variables in the constitution (3.0.1)`

**Checkpoint**: item 4 resolvido.

---

## Phase 11: Polish & verificação

- [X] T028 Rodar o quickstart §1–§7 e §9: `dotnet build LinkedinBot.sln` (0/0), `dotnet test LinkedinBot.Tests` (269/269), compose, `check-ignore`, `git log --oneline b46bec6..HEAD` (um agente por commit, nada fora da revisão); depois `dotnet build-server shutdown` e matar órfãos MSBuild/VBCSCompiler desta sessão
- [ ] T029 Perguntar ao usuário se autoriza a execução real do Worker no Docker (quickstart §8, login na conta real). Só se autorizar: subir, acompanhar os logs e, se o login não chegar ao feed, `docker compose stop worker` na hora e analisar `./docker-debug/`
- [ ] T030 Relatório final ao usuário: commit de cada item (1–9); resultado de build/testes/compose/execução real; lista de sugestões fora da revisão (senha do Postgres e connection strings no compose, `.dockerignore`, `*.env`/`!.env.example`, query string no log de busca, texto do Ctrl+C, mistura de idiomas no terminal, alerta do GitGuardian em `ad392b3`); perguntar se deve fazer push do `para-docker` e como tratar a PR #41 (sem merge)

---

## Dependencies & Execution Order

- **Setup (T001–T002)** → tudo.
- **US1 (T003–T005)**, **US3 (T008–T009)**, **US5 (T014–T016)**: independentes entre si e das outras.
- **US2 compose (T006–T007)** → **US6 (T017–T019)** (a conversão para mapa inclui as variáveis novas).
- **US4 compose (T010–T011)**: depois de T007 (mesmo arquivo); T012–T013 independentes.
- **Documentação (T020–T025)**: depois de T007, T011 e T019.
- **US8 (T026–T027)**: depois de T019.
- **Polish (T028–T030)**: por último.

`docker-compose.yml` é tocado por T006, T010 e T017 (nessa ordem, commits separados);
`LinkedInAuthAppService.cs` por T003–T004 e T015 (commits separados); `README.md` por T020–T022 (um commit).

## Parallel Example

```text
# Arquivos diferentes, sem dependência entre si:
T008 [US3] .gitignore
T012 [US4] LinkedinBot.Worker/LinkedInBotWorker.cs
T018 [US6] .env.example
```
Os commits continuam em sequência, um por item e por agente.

## Implementation Strategy

1. **MVP**: Setup + US1 (item 1, bloqueante e o único de segurança no código).
2. Completar os outros bloqueantes da revisão: US2 (compose), US3, US4.
3. Melhorias: US5, US6, documentação (US2/US7), US8.
4. Verificação e relatório. Cada fase termina num commit que compila; dá para parar depois de qualquer checkpoint com os itens anteriores resolvidos.

## Notes

- Total: 30 tarefas. Não há tarefas de teste novas (não pedidas; bot local).
- [P] = arquivos diferentes, sem dependência pendente.
- Não fazer merge do `para-docker` nem da PR #41.
