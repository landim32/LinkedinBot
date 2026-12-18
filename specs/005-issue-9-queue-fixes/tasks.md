---
description: "Tarefas: correção dos 2 bugs bloqueantes da PR #34 (issue 9)"
---

# Tasks: Issue 9: correção dos 2 bugs bloqueantes da fila do bot na nuvem (PR #34)

**Input**: Documentos de design em `/home/hiram/repos/LinkedinBot-005-issue-9-queue-fixes/specs/005-issue-9-queue-fixes/`
**Prerequisites**: plan.md, spec.md, research.md, data-model.md, quickstart.md

**Tests**: obrigatórios. A mudança é na camada SaaS (constitution) e a spec pede testes no FR-009. Eles são
escritos pelo `qa-developer` em `LinkedinBot.Tests` (skill `dotnet-test`, padrão Arrange/Act/Assert).

**Escopo**: só os 2 pontos da revisão (FR-010). Nenhuma chave de configuração nova, nenhuma migration,
nenhum merge.

## Format: `[ID] [P?] [Story] Description`

- **[P]**: pode rodar em paralelo (arquivos diferentes, sem dependência pendente)
- **[Story]**: história da spec (US1 = run em dobro, US2 = dispatch envenenado)

Todos os caminhos são relativos a `/home/hiram/repos/LinkedinBot-005-issue-9-queue-fixes/`.

---

## Phase 1: Setup

- [x] T001 Confirmar a base: `git log -1 --oneline` deve mostrar `60eb082` como pai do trabalho no branch `005-issue-9-queue-fixes`. Depois, rodar a suíte atual no modo econômico (`export MSBUILDDISABLENODEREUSE=1; dotnet build -m:1 && dotnet test LinkedinBot.Tests -m:1 --no-build`) e anotar a contagem de testes que já existem (esperado: 348, todos passando). Ao terminar, matar `VBCSCompiler`/`MSBuild` órfãos.

---

## Phase 2: Foundational

Sem tarefas bloqueantes compartilhadas: US1 e US2 mexem em arquivos diferentes e não dependem uma da outra.

---

## Phase 3: User Story 1 - Uma run longa nunca roda em dobro (Priority: P1) 🎯 MVP

**Goal**:
- A reserva do job é renovada enquanto ele roda e o job volta à fila `RunTimeoutMinutes` + 6 min depois da queda do worker, com a trava já expirada.
- A trava do usuário dura `RunTimeoutMinutes` + 5 min.
- Uma configuração que quebre essas regras impede o CloudWorker de subir.

**Independent Test**: `dotnet test LinkedinBot.Tests --filter "FullyQualifiedName~SaasInitializerCloudBotTest"` passa com os testes novos das opções e da validação.

### Tests for User Story 1 ⚠️

- [x] T002 [P] [US1] Em `LinkedinBot.Tests/DTO/Models/BotQueueSettingsTest.cs`, adicionar testes de `UserLockTimeout()`:
  - padrão (`RunTimeoutMinutes = 30`) → 35 min;
  - `RunTimeoutMinutes = 60` → 65 min;
  - `JobInvisibilityTimeout()` → 36 min no padrão e 66 min com 60.
- [x] T003 [P] [US1] Em `LinkedinBot.Tests/Application/SaasInitializerCloudBotTest.cs`, adicionar testes de `SaasInitializer.CloudBotStorageOptions(settings)`:
  - `UseSlidingInvisibilityTimeout == true`;
  - `InvisibilityTimeout == settings.JobInvisibilityTimeout()` (36 min no padrão);
  - `DistributedLockTimeout == settings.UserLockTimeout()` (35 min no padrão, 65 min com `RunTimeoutMinutes = 60`);
  - `SchemaName == settings.HangfireSchema`;
  - `PrepareSchemaIfNecessary == true`.
- [x] T004 [P] [US1] Em `LinkedinBot.Tests/Application/SaasInitializerCloudBotTest.cs`, adicionar testes de `SaasInitializer.ValidateCloudBotStorageOptions(options, settings)`:
  - lança `InvalidOperationException` quando `UseSlidingInvisibilityTimeout = false`;
  - lança quando `DistributedLockTimeout` é `RunTimeoutMinutes` + 4 min, ou seja, menor que a folga;
  - lança quando `InvisibilityTimeout` é igual à trava;
  - não lança com as opções de `CloudBotStorageOptions(settings)`;
  - cada mensagem nomeia a opção inválida.

### Implementation for User Story 1

- [x] T005 [US1] Em `LinkedinBot.DTO/Models/BotQueueSettings.cs`, adicionar:
  - `public const int JOB_INVISIBILITY_MARGIN_MINUTES = 1;` e `JobInvisibilityTimeout()` = `UserLockTimeout()` + essa folga;
  - `public const int USER_LOCK_MARGIN_MINUTES = 5;`
  - `public TimeSpan UserLockTimeout() => TimeSpan.FromMinutes((double)RunTimeoutMinutes + USER_LOCK_MARGIN_MINUTES);`

  Cada um com `<summary>` explicando o uso: a reserva renovada do job e a trava por usuário que dura a run inteira. Nenhuma propriedade nova vinculável e nenhuma chave em `appsettings`.
- [x] T006 [US1] Em `LinkedinBot.Application/SaasInitializer.cs`, criar `public static PostgreSqlStorageOptions CloudBotStorageOptions(BotQueueSettings settings)`. Ele retorna:
  - `SchemaName = settings.HangfireSchema`;
  - `PrepareSchemaIfNecessary = true`;
  - `UseSlidingInvisibilityTimeout = true`;
  - `InvisibilityTimeout = settings.JobInvisibilityTimeout()`;
  - `DistributedLockTimeout = settings.UserLockTimeout()`.

  Incluir um comentário explicando que:
  - o heartbeat do servidor renova `fetchedat`, mas não funciona com `IsLightweightServer`;
  - a trava não é renovada e por isso precisa cobrir a run inteira;
  - o `DistributedLockTimeout` é global e vale também para a trava do `[DisableConcurrentExecution]` do dispatcher.
- [x] T007 [US1] Em `LinkedinBot.Application/SaasInitializer.cs`, criar `public static void ValidateCloudBotStorageOptions(PostgreSqlStorageOptions options, BotQueueSettings settings)`. Ele lança `InvalidOperationException` com mensagem clara se:
  - `!options.UseSlidingInvisibilityTimeout`;
  - `options.InvisibilityTimeout < settings.JobInvisibilityTimeout()`;
  - `options.DistributedLockTimeout < settings.UserLockTimeout()`.

  Depende de T005 e T006.
- [x] T008 [US1] Em `LinkedinBot.Application/SaasInitializer.cs` (`RegisterCloudBot`), trocar `new PostgreSqlStorageOptions { SchemaName = settings.HangfireSchema, PrepareSchemaIfNecessary = true }` por `var storageOptions = CloudBotStorageOptions(settings); ValidateCloudBotStorageOptions(storageOptions, settings);`, executado antes de `services.AddHangfire(...)`, e passar `storageOptions` para `UsePostgreSqlStorage`. Depende de T007.
- [x] T009 [US1] Em `LinkedinBot.Infra.Saas/Jobs/BotRunJob.cs`, ajustar o `<summary>` da classe: a trava por usuário garante uma run por usuário porque dura `RunTimeoutMinutes` + 5 min (`BotQueueSettings.UserLockTimeout()`), e a reserva do job é renovada enquanto ele roda. Só comentário, sem mudança de código.

**Checkpoint**: os testes T002 a T004 passam. O CloudWorker monta o DI (o teste `RegisterCloudBot_ShouldRegisterTheQueueServicesJobsAndSettings`, que já existe, continua passando).

---

## Phase 4: User Story 2 - A falha de um usuário não atrapalha o dispatch dos outros (Priority: P1)

**Goal**: qualquer falha em `TryAddRunAsync` ou `DeleteRunAsync` deixa a `BotRun` `Detached`. O erro continua sendo relançado, e a violação de unicidade continua retornando `false`.

**Independent Test**: `dotnet test LinkedinBot.Tests --filter "FullyQualifiedName~SaasBotQueueStoreRepositoryTest"` passa com os testes novos.

### Tests for User Story 2 ⚠️

- [x] T010 [P] [US2] Em `LinkedinBot.Tests/Infra/Repositories/SaasBotQueueStoreRepositoryTest.cs`, adicionar `TryAddRunAsync_ShouldDetachTheRunAndRethrow_OnAnyOtherFailure_AndKeepTheContextUsable`:
  - Num único contexto (`_database.CreateContext(0)`) e repositório, chamar `TryAddRunAsync` com uma `BotRun` cujo `SearchPreferenceId` não existe (FK inválida).
  - Verificar que ele lança `DbUpdateException`, que a run fica `EntityState.Detached` e que `BotRunId == 0`.
  - Em seguida, no **mesmo** contexto, `TryAddRunAsync` de uma run válida de outro usuário retorna `true` e grava (conferir num contexto novo).
  - Se o SQLite do `SaasTestDatabase` não aplicar a FK, forçar a falha com `UserId` inexistente. Se isso também não falhar, ligar `PRAGMA foreign_keys = ON` no teste e registrar isso.
- [x] T011 [P] [US2] No mesmo arquivo, adicionar `DeleteRunAsync_ShouldDetachTheRunAndRethrow_OnFailure_AndKeepTheContextUsable`:
  - Chamar `DeleteRunAsync` com uma `BotRun` que não existe no banco (`BotRunId` = um id inexistente, não rastreada).
  - Verificar que ele lança `DbUpdateConcurrencyException` (ou `DbUpdateException`) e que a run fica `Detached`.
  - Depois, no mesmo contexto, `TryAddRunAsync` de uma run válida retorna `true`.
- [x] T012 [P] [US2] No mesmo arquivo, conferir que `TryAddRunAsync_ShouldRefuseASecondActiveRunOfTheSameUser` (que já existe) continua verificando o retorno `false` e a run `Detached`. Se não verificar o `Detached`, acrescentar só essa asserção (FR-007).

### Implementation for User Story 2

- [x] T013 [US2] Em `LinkedinBot.Infra.Saas/Repositories/SaasBotQueueStoreRepository.cs`, criar `private void Detach(BotRun run) => _context.Entry(run).State = EntityState.Detached;`. Em `TryAddRunAsync`:
  - manter o `catch (DbUpdateException ex) when (SaasResumeRepository.IsUniqueViolation(ex))`, que chama `Detach(run); run.BotRunId = 0; return false;`;
  - acrescentar `catch { Detach(run); run.BotRunId = 0; throw; }`;
  - comentário: uma run que ficasse `Added` no contexto compartilhado do dispatch faria falhar todo `SaveChangesAsync` seguinte do lote.
- [x] T014 [US2] No mesmo arquivo, em `DeleteRunAsync`, envolver o `SaveChangesAsync` em `try { ... } catch { Detach(run); throw; }`, com o mesmo comentário. Depende de T013, porque é o mesmo arquivo.

**Checkpoint**: os testes T010 a T012 passam. `BotDispatchServiceTest`, que já existe, continua passando sem alteração.

---

## Phase 5: Polish & Cross-Cutting

- [x] T015 [P] Em `CLAUDE.md` (bullet "Cloud bot queue (#9)"), acrescentar uma frase:
  - o storage usa reserva renovada (`UseSlidingInvisibilityTimeout`, `InvisibilityTimeout` de `RunTimeoutMinutes` + 6 min), então o job só volta à fila depois que a trava expira;
  - a trava por usuário (`DistributedLockTimeout`) dura `RunTimeoutMinutes` + 5 min, e a subida falha se essas regras não valerem;
  - a falha ao gravar ou remover uma run desanexa a run, para não travar o resto do lote.
- [x] T016 [P] Em `README.md` (parágrafo de configurações `BotQueue`, perto da linha 760), acrescentar a mesma informação em uma frase: a trava por usuário dura `RunTimeoutMinutes` + 5 min e um job interrompido por queda volta à fila em `RunTimeoutMinutes` + 6 min.
- [x] T017 Rodar build e suíte completa no modo econômico (`quickstart.md` §1). Esperado: os 348 testes que já existem e os novos (T002–T004, T010–T012) passando, sem warnings novos. Ao final, matar os processos `VBCSCompiler`/`MSBuild` órfãos.
- [x] T018 Conferir o escopo: `git diff --stat 60eb082` deve mostrar só os arquivos do plano e de `specs/005-issue-9-queue-fixes/`. Sem chave nova nos `appsettings*.json`, sem migration e sem mexer na varredura por `QueuedAt`, na FK de busca, nos pacotes 8.0.11 ou em `UpdateRunAsync`.
- [ ] T019 Preparar o commit `fix(queue): ...` (padrão GitVersion `fix:`, com o rodapé de co-autoria) e o texto para a PR #34. O texto deve citar os 2 bloqueantes resolvidos e o efeito colateral da trava do dispatcher (35 min). **Commit, push para `issue-9` e comentário na PR só com autorização explícita do usuário. Nunca fazer merge.**

---

## Dependencies & Execution Order

- **Setup (T001)** → libera tudo.
- **US1 (T002–T009)** e **US2 (T010–T014)** são independentes entre si e podem ser feitas em qualquer ordem ou em paralelo.
  - US1: T005 → T006 → T007 → T008. T009 é independente. Os testes T002–T004 podem ser escritos antes (TDD) e falham até T005–T008.
  - US2: T013 → T014. Os testes T010–T012 podem ser escritos antes.
- **Polish (T015–T019)**: T015 e T016 a qualquer momento. T017 depois de US1 e US2. T018 depois de T017. T019 por último e só com autorização.

## Parallel Opportunities

- T002, T003/T004 (arquivos de teste diferentes de T010–T012) e T010/T011/T012 (mesmo arquivo, então em sequência se forem pelo mesmo agente).
- Fluxo da US1 (`dotnet-developer` em DTO/Application) em paralelo com o da US2 (`dotnet-developer` em Infra.Saas).
- T015 (`CLAUDE.md`) e T016 (`README.md`), pelo `analyst`, em paralelo com a implementação.

```text
# Exemplo de paralelismo
Agente A (dotnet-developer): T005 → T006 → T007 → T008 → T009
Agente B (dotnet-developer): T013 → T014
Agente C (qa-developer):     T002, T003, T004, T010, T011, T012
Agente D (analyst):          T015, T016
Depois: T017 → T018 → T019 (com autorização)
```

## Implementation Strategy

- **MVP**: US1 (T001–T009 + T017). É o bug mais grave (duas runs na mesma conta do LinkedIn).
- **Incremento 2**: US2 (T010–T014).
- **Entrega**: as duas juntas num único commit `fix:` na PR #34. A revisão pediu as duas antes do merge.
