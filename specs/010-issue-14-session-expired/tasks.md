# Tasks: Issue 14: detectar sessão do LinkedIn expirada e notificar

**Input**: Design documents from `/specs/010-issue-14-session-expired/`
**Prerequisites**: plan.md, spec.md, research.md, data-model.md, contracts/bot-api.md, quickstart.md

**Tests**: obrigatórios (constitution v3.0.2 e FR-022). Unitários e de navegador em `LinkedinBot.Tests`; contrato em `LinkedinBot.ApiTests`.

**Organization**: uma fase por user story. 🔒 = precisa de autorização explícita do usuário (conta real, commit, push, PR). **Nunca fazer merge.**

## Format: `[ID] [P?] [Story] Description`

- **[P]**: pode ser editada em paralelo (arquivos diferentes, sem dependência pendente)
- **[Story]**: US1, US2
- Regras e tabelas exatas estão em `plan.md`, `data-model.md` e `contracts/`; as decisões (R1 a R8), em `research.md`

---

## Phase 1: Setup

- [X] T001 Confirmar a base: branch `010-issue-14-session-expired` a partir de `c49b365`, só `specs/010-issue-14-session-expired/` fora do Git; ver se o PR #65 mudou desde então e, se mudou, avisar o usuário antes de seguir. Rodar build de `LinkedinBot.sln` e `dotnet test LinkedinBot.Tests` no modo econômico de `specs/010-issue-14-session-expired/quickstart.md` e anotar nele testes, pulados e avisos (referência do SC-008)
- [X] T002 [P] Ler as skills `dotnet-architecture`, `dotnet-env`, `dotnet-test` e `dotnet-test-api` em `.claude/skills/<nome>/SKILL.md` antes de alterar código
- [X] T003 [P] Instalar `dotnet-ef` 9.x numa pasta temporária com `--tool-path`, sem tocar na versão global, como em `specs/008-issue-12-manual-pending/quickstart.md`

---

## Phase 2: Foundational (bloqueia todas as user stories)

**Purpose**: guardar a perda de acesso no banco, sem mudar nenhum comportamento.

- [X] T004 [P] Criar `LinkedinBot.DTO/Models/LinkedInAccess.cs`: enum `LinkedInAccess` com os 5 valores de `data-model.md`
- [X] T005 Em `LinkedinBot.Domain.Saas/Models/BotState.cs`, acrescentar os campos de `data-model.md` e `IsStopped` calculada; em `Models/BotRun.cs`, acrescentar os 5 motivos novos, mantendo `REASON_LINKEDIN_LOGIN_FAILED` até T018 (depende de T004)
- [X] T006 Em `LinkedinBot.Infra.Saas/Data/SaasDbContext.cs`, mapear as colunas (`IsStopped` ignorada; os `DEFAULT 0` com `ValueGeneratedNever`, como `paused`) e gerar a migration `AddAccessLost` em `Data/Migrations/`. Revisar o SQL: só as colunas, `Down` simétrico; `has-pending-model-changes` não acusa nada (depende de T003, T005)
- [X] T007 Em `LinkedinBot.Infra.Saas/Repositories/SaasBotStateRepository.cs`, `UpdateAsync` passa a gravar só as colunas alteradas de uma entidade rastreada, como `UpdateRunAsync` em `SaasBotQueueStoreRepository.cs` (depende de T006)
- [X] T008 [P] Em `LinkedinBot.Tests/Infra/Data/SaasDbContextTest.cs`, conferir nomes, tipos, nulidade e padrões das colunas; em `LinkedinBot.Tests/Infra/Repositories/SaasBotStateRepositoryTest.cs`, que uma pausa do usuário não apaga uma perda gravada por outro contexto depois da leitura (depende de T007)

**Checkpoint**: build sem avisos novos e os testes de T001 passando com o mesmo resultado.

---

## Phase 3: User Story 1 - O bot para quando perde o acesso ao LinkedIn (Priority: P1) 🎯 MVP

**Goal**: detectar a perda no início e no meio da execução, pausar com o motivo certo e não começar outra execução.

**Independent Test**: simular cada tipo de perda, no início e no meio; conferir motivo, pausa, vagas sem tentativa contada e nenhuma execução nova.

### Implementation for User Story 1

- [X] T009 [P] [US1] Em `LinkedinBot.Infra/Constants/Selectors.cs`, acrescentar os caminhos de login e de verificação do R1 e o padrão de texto de erro do login. Criar `LinkedinBot.Infra/AppServices/LinkedInPageClassifier.cs` (`public static`): endereço → feed, login, verificação ou outra. `/checkpoint/lg/` é login; outro `/checkpoint/`, verificação; host fora do LinkedIn, outra
- [X] T010 [P] [US1] Criar `LinkedinBot.Infra/AppServices/LogSafe.cs` (`public static`): `Of(Exception)` devolve a própria exceção se a mensagem não tiver endereço do LinkedIn com query ou fragmento; senão, uma exceção com o tipo original no texto, a mensagem sem essas partes e a pilha original. Tratar também as exceções internas. Incluir `UrlWithoutQuery(string?)`, movido de `LinkedInAuthAppService`
- [X] T011 [US1] Usar `LogSafe` em todo log de exceção de `LinkedinBot.Infra/AppServices/LinkedInSearchAppService.cs`, `LinkedInApplyAppService.cs` e `LinkedInAuthAppService.cs`. Na busca sem resultados, registrar o endereço sem query e só salvar tela e HTML com `Browser:SaveDiagnostics` ligado (`IOptions<BrowserSettings>` no construtor, como em `LinkedInApplyAppService`; padrão `true`) (depende de T010)
- [X] T012 [US1] Em `LinkedinBot.Infra.Interfaces/AppServices/ILinkedInAuthAppService.cs` e `LinkedinBot.Infra/AppServices/LinkedInAuthAppService.cs`, criar `TryLogInAsync` conforme "Login" de `plan.md` e R1/R2: HTTP 429 e 5xx, erro de rede e tempo esgotado → `Unconfirmed`; `ERR_TOO_MANY_REDIRECTS` → sessão expirada; um único envio do formulário; esperas substituíveis nos testes. `SubmitLoginFormAsync` ganha a opção de não salvar telas. `EnsureLoggedInAsync` não muda (depende de T004, T009, T011)
- [X] T013 [P] [US1] Criar `LinkedinBot.Infra.Saas/AppServices/AccessWatch.cs` (`internal`, `IDisposable`) e `LinkedInAccessLostException.cs` (`internal`): ouvir a navegação só da página principal; login ou verificação → anotar o motivo e fechar a página sem esperar dentro do evento. `CheckAsync` devolve o motivo ou `null`, nesta ordem: já anotado, endereço atual, ausência de `li_at` no contexto. Nunca lança: contexto fechado → `null` (depende de T004, T009)
- [X] T014 [US1] Em `LinkedinBot.Domain.Saas/Repositories/Interfaces/IBotStateRepository.cs` e `LinkedinBot.Infra.Saas/Repositories/SaasBotStateRepository.cs`, criar `TryRecordAccessLostAsync`, `RecordUnconfirmedAsync` e `ResetUnconfirmedAsync` com a transação de "Registro da perda" de `plan.md`: conferir a versão com `UPDATE` sem efeito, criar a linha se faltar, refazer uma vez em violação de unicidade, não sobrescrever perda já registrada. Só o usuário corrente; sem usuário, `UnauthorizedException` (depende de T007)
- [X] T015 [US1] Criar `LinkedinBot.Domain.Saas/Services/LinkedInAccessService.cs` e `Services/Interfaces/ILinkedInAccessService.cs`: recebe `LinkedInAccess` e a versão da sessão e devolve o motivo da execução (`null` se confirmado). Confirmado → zera a contagem; não confirmado → conta e, na 3ª (`MAX_UNCONFIRMED_RUNS`), registra a perda; demais → registra. Log em `Warning` com `UserId` e motivo (depende de T005, T014)
- [X] T016 [US1] Em `LinkedinBot.Infra.Interfaces/AppServices/ICloudBotRunAppService.cs` e `LinkedinBot.Infra.Saas/AppServices/CloudBotCycleAppService.cs`, trocar a conferência de login por `TryLogInAsync`, respeitando o cancelamento antes de usar o resultado; o ciclo passa a devolver o `LinkedInAccess` final e se o acesso chegou a ser confirmado (depende de T012)
- [X] T017 [US1] Em `LinkedinBot.Infra.Saas/AppServices/CloudBotCycleAppService.cs`, usar `AccessWatch` depois do acesso confirmado e aplicar cada linha da tabela "Durante a execução" de `plan.md`. `LinkedInAccessLostException` atravessa o tratamento por vaga e o da segunda coleta. Candidatura enviada ou sem confirmação é gravada antes de parar. Exceções no log via `LogSafe` (depende de T013, T016)
- [X] T018 [US1] Em `LinkedinBot.Infra.Saas/AppServices/CloudBotRunAppService.cs`, informar o resultado a `ILinkedInAccessService` com a versão lida no início e devolver `Skip` com o motivo; zerar a contagem assim que o acesso for confirmado, mesmo que caia depois; não guardar cookies na perda. Em `LinkedinBot.Domain.Saas/Services/BotRunService.cs`, pular a execução se houver perda registrada, com o motivo específico. Esse serviço registra a exceção da execução e não pode usar `LogSafe` (`Domain.Saas` não referencia `Infra`): `CloudBotRunAppService` passa a exceção por `LogSafe` antes de deixá-la sair, sem alterar as de cancelamento. Remover `REASON_LINKEDIN_LOGIN_FAILED` de `Models/BotRun.cs` (depende de T015, T017)
- [X] T019 [P] [US1] Em `LinkedinBot.Infra.Saas/Repositories/SaasBotQueueStoreRepository.cs`, `ListDueAsync` exclui usuários com `Paused` ou `AccessLostAt` preenchida (depende de T006)
- [X] T020 [US1] Em `LinkedinBot.Application/SaasInitializer.cs`, registrar `ILinkedInAccessService` como Scoped em `RegisterCloudBot()` (depende de T015)

### Tests for User Story 1

- [X] T021 [P] [US1] Criar `LinkedinBot.Tests/Infra/AppServices/LinkedInPageClassifierTest.cs` e `LogSafeTest.cs`: cada caminho do R1, subdomínio, host parecido (`notlinkedin.com`); query e fragmento removidos, exceção interna, mesma instância quando não há o que trocar (depende de T009, T010)
- [X] T022 [P] [US1] Criar `LinkedinBot.Tests/Helpers/LinkedInLoginPage.cs` (Chromium headless, LinkedIn imitado por interceptação, sem rede) e `LinkedinBot.Tests/Infra/AppServices/LinkedInAuthAppServiceTest.cs` com `BrowserFact`: feed; expirada sem credenciais; login aceito; verificação antes e depois do envio; recusado; campos ausentes; 503; laço de redirecionamentos; sem resposta. Conferir um único envio, só `li_at` apagado, nenhum arquivo em `debug/`, e-mail e senha fora dos logs (depende de T012)
- [X] T023 [P] [US1] Criar `LinkedinBot.Tests/Infra/AppServices/AccessWatchTest.cs` com `BrowserFact`: o redirecionamento fecha a página e encerra em poucos segundos uma chamada pendente (R3); iframe ignorado; página pública sem `li_at`; contexto fechado → `null`. **Escrever logo após T013**: se fechar a página dentro do evento não funcionar, rever o R3 antes de T017 (depende de T013)
- [X] T024 [P] [US1] Em `LinkedinBot.Tests/Infra/AppServices/LinkedInSearchAppServiceTest.cs`, busca vazia: sem arquivos com `SaveDiagnostics=false`, com arquivos no padrão, endereço sem query no log (depende de T011)
- [X] T025 [P] [US1] Em `LinkedinBot.Tests/Infra/Repositories/SaasBotStateRepositoryTest.cs`: perda com e sem linha existente; versão trocada ou sessão removida → descartada; pausa do usuário mantida; perda já registrada mantida; contagem e zeragem; outro usuário intacto. Em `SaasBotQueueStoreRepositoryTest.cs`: usuário com perda fora da lista, os demais dentro (depende de T014, T019)
- [X] T026 [P] [US1] Criar `LinkedinBot.Tests/Domain/Services/LinkedInAccessServiceTest.cs` (cada valor, 1ª a 3ª não confirmada, descarte, texto de cada motivo) e, em `BotRunServiceTest.cs`, execução na fila pulada por perda registrada, com o motivo certo e sem chamar o executor (depende de T015, T018)
- [X] T027 [US1] Em `LinkedinBot.Tests/Infra/AppServices/CloudBotCycleAppServiceTest.cs`, adaptar o login e a página simulada (cookies e endereço) e cobrir cada linha de "Durante a execução": status e tentativas inalterados, candidatura enviada gravada, parada na segunda coleta, erro comum da vaga tratado como hoje, um só login por execução (depende de T017)
- [X] T028 [US1] Em `LinkedinBot.Tests/Infra/AppServices/CloudBotRunAppServiceTest.cs`: resultado e versão informados, cookies não guardados na perda, contagem zerada, cancelamento e contexto fechado não viram perda, exceção sem endereço de verificação. Em `LinkedinBot.Tests/Application/SaasInitializerCloudBotTest.cs`, registro e lifetime (depende de T018, T020)

**Checkpoint**: a perda de acesso pausa o bot. Sem a US2, o usuário ainda não consegue sair da pausa: não entregar a US1 sozinha.

---

## Phase 4: User Story 2 - O usuário vê no painel que precisa reconectar e retoma o bot (Priority: P2)

**Goal**: `accessLost` em `/api/bot`; reconectar ou retomar tira o bot da pausa.

**Independent Test**: com a perda registrada, consultar, salvar uma sessão nova e ver `accessLost` nulo e as buscas de volta à fila; repetir com pausa do usuário e ver que ela continua.

### Implementation for User Story 2

- [X] T029 [P] [US2] Em `LinkedinBot.DTO/Bot/BotDtos.cs`, criar `AccessLostInfo` (`Reason`, `DetectedAt`) e `AccessLost` anulável em `BotStatusInfo`, conforme `contracts/bot-api.md`; documentar que `Paused` é só a pausa do usuário
- [X] T030 [US2] Em `IBotStateRepository.cs` (`LinkedinBot.Domain.Saas/Repositories/Interfaces/`) e `LinkedinBot.Infra.Saas/Repositories/SaasBotStateRepository.cs`, criar `ClearAccessLostAsync`: um `UPDATE` que limpa perda, aviso e contagem, sem tocar em `paused` e sem criar linha (depende de T014)
- [X] T031 [US2] Em `LinkedinBot.Domain.Saas/Services/BotService.cs`, preencher `AccessLost`; `ResumeAsync` limpa a pausa do usuário e a perda, mesmo quando só uma existe; `PauseAsync` não toca na perda. Atualizar os comentários de `LinkedinBot.Api/Controllers/BotController.cs` (depende de T029, T030)
- [X] T032 [US2] Em `LinkedinBot.Domain.Saas/Services/LinkedInSessionService.cs`, `SaveStorageStateAsync` e `SaveCredentialsAsync` chamam `ClearAccessLostAsync` **depois** de gravar a sessão (R4). `TryRefreshStorageStateAsync`, a troca de chave e as exclusões não chamam (depende de T030)

### Tests for User Story 2

- [X] T033 [P] [US2] Em `LinkedinBot.Tests/Domain/Services/BotServiceTest.cs`: sem perda, com perda, só pausa do usuário, as duas; retomar em cada caso; pausar com perda registrada (depende de T031)
- [X] T034 [P] [US2] Em `LinkedinBot.Tests/Domain/Services/LinkedInSessionServiceTest.cs`, adaptar o construtor e cobrir: limpa ao salvar sessão e credenciais, na ordem certa; não limpa com dados inválidos, renovação de cookies, troca de chave ou exclusão (depende de T032)
- [X] T035 [P] [US2] Em `LinkedinBot.Tests/Infra/Repositories/SaasBotStateRepositoryTest.cs`: limpeza mantém `paused`, não cria linha, não afeta outro usuário; sequência reconexão e depois perda da sessão antiga → sem pausa (depende de T030)
- [X] T036 [P] [US2] Em `LinkedinBot.ApiTests/Controllers/BotControllerTests.cs`, `accessLost` presente e nulo na consulta, na pausa e na retomada (depende de T031)

**Checkpoint**: US1 e US2 juntas são a primeira entrega útil.

---

## Phase 5: User Story 3 - REMOVIDA

O aviso por e-mail saiu do escopo por decisão do usuário (2026-12-28). T037 a T049 foram desfeitas, e T056 (e-mail real) cancelada.

---

## Phase 6: Polish & Cross-Cutting

- [X] T050 [P] Atualizar `CLAUDE.md`: perda de acesso, `TryLogInAsync`, `AccessWatch`, `LogSafe`, lifetimes, e as mudanças compatíveis nos serviços compartilhados
- [X] T051 [P] Atualizar `README.md`: `accessLost` e como reconectar
- [X] T052 Rodar build e `LinkedinBot.Tests` completos no modo econômico e comparar com T001: nenhum teste a menos, nenhum aviso novo, `BrowserFact` executados e não pulados. Encerrar só os processos de build iniciados aqui. Registrar em `specs/010-issue-14-session-expired/quickstart.md` (depende de T008, T021 a T028, T033 a T036)
- [X] T053 Com um Postgres descartável: aplicar as migrations, rodar `dotnet test LinkedinBot.ApiTests` e as conferências da seção "Conferir com Postgres" de `specs/010-issue-14-session-expired/quickstart.md`, incluindo a corrida do R4; registrar nele (depende de T052)
- [X] T054 Revisar o diff completo contra `.specify/memory/constitution.md` e `specs/010-issue-14-session-expired/spec.md`: nada em `LinkedinBot.Console` nem `LinkedinBot.Worker`, `EnsureLoggedInAsync` inalterado, nenhum seletor inline novo, nada sensível em logs (depende de T050, T051, T052)
- [ ] T055 🔒 Conferir no LinkedIn real os sinais do R1, sem candidatura (itens 1 e 2 de "Conferir no LinkedIn real" em `specs/010-issue-14-session-expired/quickstart.md`); se preciso, ajustar só `LinkedinBot.Infra/Constants/Selectors.cs` e as páginas de teste. Não provocar senha errada nem verificação (depende de T022, T023)
- [ ] T057 🔒 Execução real do Worker local, conforme `specs/010-issue-14-session-expired/quickstart.md`. **Pode enviar candidaturas de verdade**: combinar o limite antes. Se o login não chegar ao feed, parar na hora (depende de T054)
- [X] T058 🔒 Commit com prefixo `fix:` citando `#14`, push de `010-issue-14-session-expired` e PR para `release/convertendo-para-saas`, incluindo `specs/010-issue-14-session-expired/`. Atualizar antes a partir da versão final do PR #65 e avisar no PR que ele vem primeiro. Sem merge (depende de T053, T054; antes do merge, T055 e T057)
- [X] T059 Correções da revisão do PR #66 (2026-12-29), que prevalecem sobre T010, T012, T015, T017, T018 e T019: resultados do login (R2), `LogSafe` abaixo de `/checkpoint/` (R8), espera de 30 min após acesso não confirmado (`access_retry_at`, migration `AddAccessRetryAt`) e conferência do acesso antes de cada vaga e antes de concluir
- [X] T060 Adaptar e ampliar os testes para T059 e repetir T052 e T053, registrando em `specs/010-issue-14-session-expired/quickstart.md` (depende de T059)

---

## Dependencies & Execution Order

```text
Setup (T001–T003) → Foundational (T004–T008) → US1 → US2 → Polish
```

- **US1** depende só da base.
- **US2** pode ser testada sozinha com a perda gravada direto no banco, mas usa o repositório da US1 (T014).
- **T023 antes de T017**: confirma o ponto do desenho que ainda não foi testado (R3).

### Parallel Opportunities

- **Setup**: T002 e T003.
- **US1**: T009 com T010; T013 com T011 e T014; T019; depois T021, T022, T024, T025 e T026.
- **US2**: T029 com T030; depois T033 a T036.
- **Polish**: T050 e T051.

O paralelismo vale para a edição. Nesta máquina, builds e testes devem rodar um por vez (pouca memória).

## Implementation Strategy

1. **MVP**: Setup, Foundational, US1 e US2. A US1 sozinha deixaria o usuário preso na pausa.
2. **Fechamento**: documentação, validação completa e as etapas 🔒.

O escopo atual é a detecção, a pausa e o aviso no painel (US1 e US2).
