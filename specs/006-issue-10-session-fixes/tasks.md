# Tasks: Issue 10: correção dos 2 bloqueantes do isolamento do navegador por usuário

**Input**: Design documents from `/specs/006-issue-10-session-fixes/`
**Prerequisites**: plan.md, spec.md, research.md, data-model.md, quickstart.md

**Tests**: obrigatórios (FR-009 e constitution, seção Testes).

**Organization**: tarefas agrupadas por história. Caminhos relativos à raiz do worktree
`/home/hiram/repos/LinkedinBot-006-issue-10-session-fixes`.

## Format: `[ID] [P?] [Story] Description`

- **[P]**: pode rodar em paralelo (arquivos diferentes, sem dependência pendente)
- **[Story]**: história da spec (US1, US2, US3)
- **🔒**: só com autorização explícita do usuário na hora

**Agentes**: `dotnet-developer` (código), `qa-developer` (testes), `analyst` (`specs/`).
**Skills**: ler `.claude/skills/dotnet-architecture/SKILL.md` antes do código e `.claude/skills/dotnet-test/SKILL.md` antes dos testes.

---

## Phase 1: Setup

- [X] T001 Confirmar a base: branch `006-issue-10-session-fixes` com `2669a37` sobre `ca88c38`, só `specs/006-issue-10-session-fixes/` fora do Git, e `LinkedinBot.sln` com build de 0 avisos e 427 testes passando (comandos do `specs/006-issue-10-session-fixes/quickstart.md`, seção 1)

---

## Phase 2: Foundational (bloqueia US1 e US2)

**Purpose**: a gravação condicional à versão da sessão, usada pelas duas histórias.

- [X] T002 Criar `LinkedinBot.Domain.Saas/Models/LinkedInSessionVersion.cs`: `public sealed record LinkedInSessionVersion(long LinkedInSessionId, DateTime UpdatedAt)`, com comentário XML dizendo que identifica a sessão como o usuário a deixou e que a recriptografia não a altera
- [X] T003 [P] Declarar `Task<bool> TryUpdateStorageStateAsync(LinkedInSessionVersion version, string encryptedStorageState, DateTime? expiresAt, int cookieCount)` em `LinkedinBot.Domain.Saas/Repositories/Interfaces/ILinkedInSessionRepository.cs` (comentário: nunca insere; `false` se a sessão sumiu ou mudou) (depende de T002)
- [X] T004 [P] Declarar `Task<LinkedInSessionVersion?> GetVersionAsync()` e `Task<bool> TryRefreshStorageStateAsync(LinkedInSessionVersion version, Stream content, CancellationToken cancellationToken = default)` em `LinkedinBot.Domain.Saas/Services/Interfaces/ILinkedInSessionService.cs` (depende de T002)
- [X] T005 Implementar `TryUpdateStorageStateAsync` em `LinkedinBot.Infra.Saas/Repositories/SaasLinkedInSessionRepository.cs` com um único `ExecuteUpdateAsync` sobre `_context.LinkedInSessions` (mantém o filtro global de usuário), `Where` por `LinkedInSessionId` e `UpdatedAt`, gravando só `EncryptedStorageState`, `StorageStateExpiresAt`, `CookieCount` e `UpdatedAt = DateTime.UtcNow`; devolver `linhas == 1`. Não usar `GetAsync` nem `Update` (a entidade rastreada tem valores antigos) (depende de T003)
- [X] T006 Implementar `GetVersionAsync` e `TryRefreshStorageStateAsync` em `LinkedinBot.Domain.Saas/Services/LinkedInSessionService.cs`, reaproveitando `RequireUser`, `ReadLimitedAsync`, `FilterStorageState` e `_protector.Protect` com `PURPOSE_STORAGE_STATE`; logar em `Information` se guardou ou descartou, só com o `UserId`. `SaveStorageStateAsync` não muda (depende de T003, T004)

**Checkpoint**: a solução compila e o comportamento atual continua igual, porque ninguém chama os métodos novos ainda.

---

## Phase 3: User Story 1 - Desconectar o LinkedIn é definitivo (Priority: P1) 🎯 MVP

**Goal**: uma run nunca recria uma sessão que o usuário removeu.

**Independent Test**: desconectar durante a run; ao fim dela o usuário continua sem sessão.

### Implementation for User Story 1

- [X] T007 [US1] Em `LinkedinBot.Infra.Saas/AppServices/CloudBotRunAppService.cs`, chamar `_sessions.GetVersionAsync()` em `RunAsync` **antes** de `GetStorageStateAsync`/`GetCredentialsAsync` e passar a versão a `KeepRefreshedSessionAsync`, que troca `SaveStorageStateAsync` por `TryRefreshStorageStateAsync`; com versão nula, não grava. Os `catch` e o resultado da run não mudam (depende de T005, T006)

### Tests for User Story 1

- [X] T008 [P] [US1] Em `LinkedinBot.Tests/Infra/Repositories/SaasLinkedInSessionRepositoryTest.cs`, testar com **dois contextos** (run e usuário): a run lê a sessão, o usuário a apaga, `TryUpdateStorageStateAsync` devolve `false` e não existe linha depois. Testar também que a versão de outro usuário devolve `false` e não altera a sessão dele (depende de T005)
- [X] T009 [P] [US1] Em `LinkedinBot.Tests/Domain/Services/LinkedInSessionServiceTest.cs`, testar que `GetVersionAsync` devolve `null` sem sessão e que `TryRefreshStorageStateAsync` devolve `false` quando o repositório recusa, sem chamar `InsertAsync` nem `UpdateAsync` (depende de T006)
- [X] T010 [US1] Em `LinkedinBot.Tests/Infra/AppServices/CloudBotRunAppServiceTest.cs`, configurar `GetVersionAsync` no construtor, trocar as verificações de `SaveStorageStateAsync` por `TryRefreshStorageStateAsync` e testar: versão lida antes dos cookies (`MockSequence` ou registro da ordem) e repassada no fim; versão nula não grava; recusa (`false`) mantém `SkipReason` nulo; `SaveStorageStateAsync` nunca é chamado pela run; run com login falho, expirada ou fechada pelo watchdog não grava (depende de T007)

**Checkpoint**: o primeiro bloqueante da revisão está resolvido para a desconexão.

---

## Phase 4: User Story 2 - A sessão nova do usuário nunca é sobrescrita (Priority: P1)

**Goal**: vale sempre o que o usuário gravou por último; sem alteração, os cookies renovados são guardados.

**Independent Test**: trocar a sessão durante a run e conferir que a nova permanece; repetir sem mexer e conferir que os cookies foram renovados.

**Nota**: o código é o mesmo da Phase 2 e da T007. Esta fase comprova os cenários próprios da história.

### Tests for User Story 2

- [X] T011 [US2] Em `LinkedinBot.Tests/Infra/Repositories/SaasLinkedInSessionRepositoryTest.cs`, com dois contextos, testar que `TryUpdateStorageStateAsync` devolve `false` e mantém todos os dados do usuário quando ele, depois da leitura da run: envia cookies novos; apaga e reconecta (id novo); troca as credenciais; apaga só as credenciais. Testar o caso sem alteração: devolve `true`, grava cookies, validade, contagem e `UpdatedAt`, e mantém `EncryptedEmail`, `EncryptedPassword` e `CreatedAt` (depende de T008, mesmo arquivo)
- [X] T012 [US2] Em `LinkedinBot.Tests/Domain/Services/LinkedInSessionServiceTest.cs`, testar que `TryRefreshStorageStateAsync` envia ao repositório só dados do LinkedIn, criptografados, com validade e contagem; que a recriptografia por rotação de chave não muda o valor de `GetVersionAsync`; que cookies sem `li_at` ou expirados continuam recusados; e que nenhum log contém cookie, e-mail ou senha (depende de T009, mesmo arquivo)

**Checkpoint**: todos os cenários do FR-009 cobertos.

---

## Phase 5: Documentação, validação e commit do SaaS

- [X] T013 [P] Atualizar `CLAUDE.md`: na linha "Cloud bot cycle (#10)", dizer que os cookies renovados só são guardados se a sessão ainda for a mesma do início da run (id + `updated_at`, num `UPDATE` condicional), e que a run nunca cria uma sessão nem altera credenciais; na linha "LinkedIn session", citar `GetVersionAsync()` / `TryRefreshStorageStateAsync()` (depende de T007)
- [X] T014 Rodar o build e a suíte completa de `LinkedinBot.sln` em modo econômico de memória (`specs/006-issue-10-session-fixes/quickstart.md`, seção 1): 0 avisos, 0 erros, nenhum teste falhando (depende de T010, T011, T012, T013)
- [X] T015 Conferir com `git diff --stat 2669a37` que só mudaram os arquivos listados em `specs/006-issue-10-session-fixes/plan.md` e que nenhum arquivo do bot local foi tocado (FR-011) (depende de T014)
- [X] T016 🔒 Commitar com prefixo `fix:`, um commit por escopo: código e `CLAUDE.md`; `LinkedinBot.Tests/`; `specs/006-issue-10-session-fixes/` (depende de T015)

---

## Phase 6: User Story 3 - O bot local continua funcionando (Priority: P2)

**Goal**: cumprir a execução real do bot local exigida pela constitution.

**Independent Test**: o log do Worker mostra feed, busca, análise, formulário e o envio de exatamente 1 candidatura.

**Nota**: não depende do código da US1 e da US2, mas deve rodar no commit final. Passo a passo no `specs/006-issue-10-session-fixes/quickstart.md`, seção 2.

- [X] T017 [US3] Construir a imagem `linkedinbot-worker:issue-10` com o `Dockerfile` do worktree (`--build-arg PROJECT=LinkedinBot.Worker`) (depende de T016)
- [X] T018 🔒 [US3] Pedir ao usuário a busca a usar e a autorização para enviar 1 candidatura real, e criar fora do repositório o override com a imagem, `restart: "no"`, `JobSearch__MaxApplicationsPerRun: "1"` e `JobSearch__Keywords`, para uso com o `docker-compose.yml` do checkout principal (depende de T017)
- [X] T019 🔒 [US3] Subir só o Worker com os três arquivos de compose (`docker-compose.yml`, `docker-compose.override.yml` e o temporário; `--no-deps --no-build`), conferir imagem e política de reinício, acompanhar o log e parar o container no primeiro envio. Se o login não chegar ao feed, parar na hora e analisar, sem nova tentativa (depende de T018)
- [X] T020 [US3] Revisar o log da execução: etapas alcançadas, exatamente 1 envio e nenhum dado pessoal vindo do fluxo de candidatura. Registrar data, commit, host, navegador e resultado em `specs/006-issue-10-session-fixes/quickstart.md`, numa seção "Execução real" (depende de T019)

**Checkpoint**: o segundo bloqueante da revisão está resolvido.

---

## Phase 7: Entrega na PR #35

- [X] T021 🔒 Conferir que `origin/issue-10` ainda está em `51d3b37`, commitar o registro de `specs/006-issue-10-session-fixes/quickstart.md` e enviar o branch para `issue-10` com `--force-with-lease=issue-10:51d3b37` (depende de T020)
- [X] T022 🔒 Responder na PR #35 aos dois bloqueantes, com o resumo da correção, os testes e o registro da execução real de `specs/006-issue-10-session-fixes/quickstart.md`, sem dados pessoais. Listar as ressalvas que ficaram de fora e lembrar que a #34 entra antes. **Não fazer merge** (depende de T021)

---

## Dependencies & Execution Order

```text
T001 → T002 → T003, T004 → T005, T006 → T007 (US1)
T005 → T008 → T011        T006 → T009 → T012        T007 → T010, T013
T010 + T011 + T012 + T013 → T014 → T015 → T016 → T017 … T020 (US3) → T021 → T022
```

- **US1**: depende só da Phase 2.
- **US2**: usa o mesmo código da US1. Os testes vêm depois dos da US1, porque estão nos mesmos arquivos.
- **US3**: independente no conteúdo, mas roda por último para valer no commit final.

## Parallel Example

```text
Depois de T002:         T003 e T004 (interfaces diferentes)
Depois de T005 e T006:  T007, T008 e T009 (arquivos diferentes)
Depois de T007:         T010 e T013, enquanto T011 e T012 seguem nos arquivos deles
```

Compilar e testar sempre um processo por vez, por causa da memória do notebook.

## Implementation Strategy

- **MVP**: T001 a T010. A desconexão passa a ser definitiva. O código já protege também a US2, mas os cenários dela só são comprovados com T011 e T012.
- **Entrega do SaaS**: T011 a T016.
- **Liberação do merge**: T017 a T022, com as autorizações do usuário. O merge fica com o revisor.
