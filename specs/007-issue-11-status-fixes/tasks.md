# Tasks: Issue 11: correção das ressalvas da revisão da PR #36

**Input**: Design documents from `/specs/007-issue-11-status-fixes/`
**Prerequisites**: plan.md, spec.md, research.md, data-model.md, quickstart.md

**Tests**: obrigatórios (constitution v3.0.2: toda mudança no SaaS tem testes do `qa-developer` em
`LinkedinBot.Tests`; FR-014). Nenhum teste de API, porque nenhum endpoint muda.

**Organization**: uma fase por user story da spec (US1 = #47, US2 = #48, US3 = #49). 🔒 = precisa de
autorização explícita do usuário (commit, push, comentário na PR). **Nunca fazer merge.**

## Format: `[ID] [P?] [Story] Description`

- **[P]**: pode rodar em paralelo (arquivos diferentes, sem dependência pendente)
- **[Story]**: US1, US2, US3

---

## Phase 1: Setup

- [X] T001 Confirmar a base: branch `007-issue-11-status-fixes` em `7c8d175` (= `origin/issue-11`), só `specs/007-issue-11-status-fixes/` fora do Git, e `LinkedinBot.sln` com build de 0 avisos e `LinkedinBot.Tests` com 535 testes passando, no modo econômico de `specs/007-issue-11-status-fixes/quickstart.md`
- [X] T002 Ler as skills `.claude/skills/dotnet-architecture/SKILL.md` e `.claude/skills/dotnet-test/SKILL.md` antes de alterar código (padrão do projeto)

---

## Phase 2: Foundational (bloqueia US1 e US2)

**Purpose**: o helper de testes precisa simular a gravação que falha como o repositório real (restaurando a vaga), e falhar só um número definido de vezes.

- [X] T003 Em `LinkedinBot.Tests/Helpers/InMemoryUserJobRepository.cs`: adicionar `public int FailTimes { get; set; }` (falha as próximas N gravações e depois volta a funcionar; `FailWith` continua falhando sempre, como hoje) e `public int UpdateCalls { get; private set; }`. Em `UpdateAsync`, guardar um snapshot de `Status`, `Reason`, `UpdatedAt`, `AppliedAt`, `ProcessingAttempts`, `ShouldApply`, `ConfidenceScore`, `AnalyzedAt` **do último estado salvo** de cada vaga (mantido num dicionário por `UserJobId`, atualizado em `InsertAsync` e em cada `UpdateAsync` bem-sucedido) e, quando a gravação falhar, restaurar a vaga para ele antes de lançar, como faz `SaasUserJobRepository.UpdateAsync`. Os testes existentes devem continuar passando sem mudança

**Checkpoint**: `dotnet test LinkedinBot.Tests` continua com 535 aprovados.

---

## Phase 3: User Story 1 - Uma vaga nunca recebe duas candidaturas do bot (Priority: P1) 🎯 MVP

**Goal**: depois de um apply com sucesso, a vaga é gravada `Applied` mesmo com o run cancelado; falha temporária na gravação é repetida (#47).

**Independent Test**: apply com sucesso + cancelamento → vaga `Applied`, transição `AutoApply → Applied`, run termina cancelado.

### Implementation for User Story 1

- [X] T004 [US1] Em `LinkedinBot.Infra.Saas/AppServices/CloudBotCycleAppService.cs`, `ProcessJobAsync`: depois de `ApplyToJobAsync`, se `success == false` manter `cancellationToken.ThrowIfCancellationRequested()` seguido de `RecordApplicationAsync(job, false)` (como hoje); se `success == true`, chamar `await RecordApplicationWithRetryAsync(job)` **antes** de `cancellationToken.ThrowIfCancellationRequested()`. Atualizar o comentário do trecho (o envio é irreversível; a gravação vem antes do cancelamento) (depende de T003)
- [X] T005 [US1] No mesmo arquivo, criar `private async Task RecordApplicationWithRetryAsync(UserJob job)`: constante `internal const int APPLICATION_RECORD_ATTEMPTS = 3`; propriedade `internal Func<int, TimeSpan> RetryDelay { get; set; } = attempt => TimeSpan.FromSeconds(attempt);` (1 s, 2 s); laço que chama `_tracking.RecordApplicationAsync(job, true)` e, em exceção (o filtro de `InvalidJobTransitionException` entra em T010), espera `Task.Delay(RetryDelay(attempt), CancellationToken.None)` e tenta de novo; na última falha, `_logger.LogError(ex, "Could not record the application of job {UserJobId} after {Attempts} attempts; the search skips it as already applied.", job.UserJobId, APPLICATION_RECORD_ATTEMPTS)` e retorna sem lançar e sem `RecordErrorAsync` (depende de T004)

### Tests for User Story 1

- [X] T006 [US1] Em `LinkedinBot.Tests/Infra/AppServices/CloudBotCycleAppServiceTest.cs`, em `CreateSut()`, setar `RetryDelay = _ => TimeSpan.Zero`. Adicionar `RunAsync_ShouldRecordTheApplication_WhenTheRunIsCancelledRightAfterASuccessfulApply`: `ApplyToJobAsync` com `Callback(closed.Cancel).ReturnsAsync(true)`; esperar `OperationCanceledException`, vaga `Applied`, `AppliedAt` preenchido e `StatusesOf(url)` terminando em `Applied` (depende de T005)
- [X] T007 [US1] No mesmo arquivo: `RunAsync_ShouldRetryRecordingTheApplication_WhenTheDatabaseFailsOnce` (`_jobs.FailTimes = 1` no callback do apply → vaga `Applied`) e `RunAsync_ShouldLogAndGoOn_WhenRecordingTheApplicationFailsEveryTime` (`FailTimes = 3` no callback do apply de uma vaga, uma segunda vaga processada normalmente → sem exceção, primeira vaga `AutoApply` com `ProcessingAttempts == 0`, segunda processada, `UpdateCalls` confirma 3 tentativas). Conferir que o teste existente `RunAsync_ShouldLeaveTheJobInAutoApply_WhenTheContextClosesDuringTheForm` continua passando (FR-004) (depende de T006, mesmo arquivo)

**Checkpoint**: US1 completa e testável sozinha; #47 resolvida.

---

## Phase 4: User Story 2 - Um bug no fluxo de status aparece, em vez de virar falha da vaga (Priority: P2)

**Goal**: transição inválida gera `Error` identificável, sem consumir tentativas (#48).

**Independent Test**: tracking que lança `InvalidJobTransitionException` → log `Error`, tentativas inalteradas, próxima vaga processada.

### Implementation for User Story 2

- [X] T008 [P] [US2] Criar `LinkedinBot.Domain.Saas/Models/InvalidJobTransitionException.cs`: `public sealed class InvalidJobTransitionException : InvalidOperationException` com `long UserJobId`, `JobStatus From`, `JobStatus To` e mensagem `$"Job {userJobId}: invalid status change {from} → {to}."` (sem título, empresa nem URL); comentário XML dizendo que é bug de código, nunca resposta da API
- [X] T009 [US2] Em `LinkedinBot.Domain.Saas/Services/JobTrackingService.cs`, lançar `InvalidJobTransitionException` em `EnsureCanTransition` (from = `job.Status`, to), na pré-condição de `RecordDecisionAsync` (to = `decision.Status`) e na de `RecordApplicationAsync` (to = `applied ? Applied : ManualPending`). Em `LinkedinBot.Domain.Saas/Services/Interfaces/IJobTrackingService.cs`, documentar com `<exception cref="InvalidJobTransitionException">` os métodos que lançam (depende de T008)
- [X] T010 [US2] Em `LinkedinBot.Infra.Saas/AppServices/CloudBotCycleAppService.cs`, `RunAsync`: antes do `catch` genérico, `catch (InvalidJobTransitionException ex) when (!cancellationToken.IsCancellationRequested)` com `_logger.LogError(ex, "Invalid status change of job {UserJobId}: {From} → {To}. This is a bug; the job keeps its status and attempts.", ex.UserJobId, ex.From, ex.To)` e **sem** `RecordErrorAsync`. Em `RecordApplicationWithRetryAsync` (T005), não repetir essa exceção: `catch (Exception ex) when (ex is not InvalidJobTransitionException)` (depende de T005, T009)

### Tests for User Story 2

- [X] T011 [P] [US2] Em `LinkedinBot.Tests/Domain/Services/JobTrackingServiceTest.cs`, trocar `Assert.IsType<InvalidOperationException>` por `InvalidJobTransitionException` e conferir `UserJobId`, `From` e `To`. Adicionar casos para `RecordApplicationAsync` com vaga fora de `AutoApply` e `RecordAnalysisAsync` com vaga fora de `Found`, conferindo que a vaga e `ProcessingAttempts` não mudam, nenhuma transição é gravada e a mensagem não contém título, empresa nem URL (depende de T009)
- [X] T012 [US2] Em `LinkedinBot.Tests/Infra/AppServices/CloudBotCycleAppServiceTest.cs`, permitir em `CreateSut(IJobTrackingService? tracking = null)` um tracking alternativo (um decorator de teste sobre o `JobTrackingService` real que lança `InvalidJobTransitionException` em `RecordAnalysisAsync` para uma URL escolhida). Testes: `RunAsync_ShouldLogAnError_AndKeepTheAttempts_WhenAStatusChangeIsInvalid` (vaga continua `Found`, `ProcessingAttempts == 0`, a segunda vaga é processada, sem exceção; logger `Mock<ILogger<CloudBotCycleAppService>>` verificando 1 log `Error` com a exceção) e `RunAsync_ShouldNeverFailTheJob_WhenTheStatusChangeIsInvalidOnThreeRuns` (3 chamadas de `RunAsync` → vaga não `Failed`). Conferir que `RunAsync_ShouldFailTheJobWithAFixedReason_OnTheLastAttempt` continua passando (FR-010) (depende de T010, T007 — mesmo arquivo)

**Checkpoint**: US2 completa; #48 resolvida.

---

## Phase 5: User Story 3 - Quem faz o rollback sabe o que vai perder (Priority: P3)

**Goal**: rollback destrutivo documentado (#49). Independente de US1 e US2.

**Independent Test**: README e `Down` descrevem a perda e o mapeamento (quickstart, seção "Rollback documentado").

- [X] T013 [P] [US3] Em `README.md`, seção "Jobs (status flow)" (depois das tabelas de endpoints), adicionar a subseção `#### Rolling back the job status flow migration` com: aviso de que é destrutivo; backup antes (`pg_dump --table=saas.user_jobs --table=saas.job_status_transitions ...`); comando `dotnet ef database update AddBotQueue --project LinkedinBot.Infra.Saas --startup-project LinkedinBot.Infra.Saas --context SaasDbContext`; a tabela de mapeamento de `specs/007-issue-11-status-fixes/research.md`; e o que é apagado (`saas.job_status_transitions`, `found_at`, `processing_attempts`, `search_preference_id`, `should_apply`)
- [X] T014 [P] [US3] Em `LinkedinBot.Infra.Saas/Data/Migrations/20261211180412_AddJobStatusFlow.cs`, só no comentário do `Down`: dizer que o rollback é destrutivo (status não decididos viram `Skipped`, transições e colunas novas são apagadas) e apontar para a subseção do `README.md`. **Não alterar o SQL nem o Designer**

**Checkpoint**: US3 completa; #49 resolvida.

---

## Phase 6: Polish, validação e commit

- [X] T015 [P] Atualizar `CLAUDE.md`, linha "Job status flow (#11)": apply com sucesso gravado antes de atender o cancelamento, com até 3 tentativas (falha final só em log, a busca evita a duplicata); `InvalidJobTransitionException` logada em `Error` sem consumir tentativas; rollback destrutivo documentado no README (depende de T010, T013)
- [X] T016 Rodar build e testes no modo econômico (`specs/007-issue-11-status-fixes/quickstart.md`): 0 avisos, 0 erros, todos os testes de `LinkedinBot.Tests` passando; `dotnet ef migrations has-pending-model-changes` para o `SaasDbContext` sem mudanças; `dotnet build-server shutdown` ao fim (depende de T007, T011, T012, T014, T015)
- [X] T017 Conferir com `git diff --stat 7c8d175` que só mudaram os arquivos listados em `specs/007-issue-11-status-fixes/plan.md` e que nenhum arquivo do bot local foi tocado; procurar no diff por título/empresa/URL em mensagens de log ou exceção (depende de T016)
- [X] T018 🔒 Commitar com prefixo `fix:`, um commit por issue: `fix(jobs): record the application before honoring cancellation (#47)` (código + testes de US1 + helper), `fix(jobs): log invalid status changes without using job attempts (#48)` (código + testes de US2), `fix(docs): document the destructive rollback of AddJobStatusFlow (#49)` (README + comentário da migration), mais `CLAUDE.md` no commit da sua issue e `fix(specs): add the spec, plan and tasks of the issue 11 review fixes` (depende de T017)

---

## Phase 7: Entrega na PR #36

- [X] T019 🔒 Conferir que `origin/issue-11` ainda está em `7c8d175` e enviar o branch para `issue-11` com `git push origin 007-issue-11-status-fixes:issue-11 --force-with-lease=issue-11:7c8d175` (fast-forward) (depende de T018)
- [X] T020 🔒 Comentar na PR #36 as três correções (#47, #48, #49) com os commits, os testes e o resultado do build, sem dados pessoais; dizer que a #50 ficou fora por decisão e que o push invalida a aprovação atual pelo ruleset. **Não fazer merge** (depende de T019)

---

## Dependencies & Execution Order

- **Setup (T001–T002)** → **Foundational (T003)** → US1 e US2.
- **US1 (T004–T007)**: depende de T003.
- **US2 (T008–T012)**: T008/T009/T011 independem de US1; T010 e T012 tocam os mesmos arquivos de US1 e vêm depois de T005/T007.
- **US3 (T013–T014)**: independente de tudo; pode ser feita a qualquer momento.
- **Polish (T015–T018)** depois de todas as stories; **Entrega (T019–T020)** só com autorização.

## Parallel Example

```text
# Depois de T003, em paralelo:
T004–T005 (US1, CloudBotCycleAppService)  |  T008 → T009 → T011 (US2, Domain.Saas e JobTrackingServiceTest)  |  T013, T014 (US3, docs)
# Depois:
T006 → T007 → T010 → T012 (mesmo par de arquivos do ciclo, em sequência)
```

## Implementation Strategy

1. **MVP = US1 (#47)**: é o único ponto que a revisão pede antes do merge. Setup + T003 + T004–T007 já
   entregam valor sozinhos.
2. US2 (#48) em seguida, reaproveitando o mesmo arquivo do ciclo.
3. US3 (#49) é só documentação e pode entrar em qualquer ponto.
4. Validar (T016–T017), commitar (T018) e só então, com autorização, enviar para a PR #36.
