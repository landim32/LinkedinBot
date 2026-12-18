# Implementation Plan: Issue 9: correção dos 2 bugs bloqueantes da fila do bot na nuvem (PR #34)

**Branch**: `005-issue-9-queue-fixes` (a partir de `origin/issue-9` = `60eb082`) | **Date**: 2026-12-18 | **Spec**: [spec.md](spec.md)
**Input**: Feature specification from `/specs/005-issue-9-queue-fixes/spec.md`

## Summary

Este plano corrige só os 2 bloqueantes da revisão da PR #34.

1. **A run pode rodar em dobro.**
   - `RegisterCloudBot()` passa a montar as `PostgreSqlStorageOptions` com:
     - `UseSlidingInvisibilityTimeout = true`;
     - `InvisibilityTimeout = RunTimeoutMinutes + 6 min` (1 min a mais que a trava);
     - `DistributedLockTimeout = RunTimeoutMinutes + 5 min`.
   - A subida é recusada se essas regras não valerem.
2. **Uma falha envenena o dispatch.**
   - `SaasBotQueueStoreRepository.TryAddRunAsync` e `DeleteRunAsync` passam a desanexar a `BotRun` em
     todo caminho de falha.
   - A exceção continua sendo relançada, e o caso de unicidade continua retornando `false`.

Também entram testes unitários das duas correções e uma frase de documentação. Detalhes em [research.md](research.md).

## Technical Context

**Language/Version**: C# / .NET 8.0
**Primary Dependencies**: Hangfire.Core/NetCore 1.8.17, Hangfire.PostgreSql 1.20.10, EF Core 9.x (Npgsql)
**Storage**: PostgreSQL (schemas `saas` e `hangfire`). Sem mudança de esquema nem migration.
**Testing**: xUnit + Moq em `LinkedinBot.Tests` (348 testes no commit revisado), com SQLite em memória para os repositórios
**Target Platform**: Linux (container do CloudWorker)
**Project Type**: web-service (camada SaaS: CloudWorker + Application + Infra.Saas)
**Performance Goals**: o job volta à fila em `RunTimeoutMinutes` + 6 min depois da queda do worker (SC-005)
**Constraints**:
- só os 2 pontos da revisão (FR-010);
- nenhuma chave de configuração nova;
- não fazer merge;
- builds com `MSBUILDDISABLENODEREUSE=1` (notebook de 7,4 GB).

**Scale/Scope**: cerca de 7 arquivos:
- `BotQueueSettings.cs`;
- `SaasInitializer.cs`;
- `SaasBotQueueStoreRepository.cs`;
- `BotRunJob.cs` (comentário);
- 2 arquivos de teste;
- `CLAUDE.md` e `README.md`.

## Constitution Check

*GATE: Must pass before Phase 0 research. Re-check after Phase 1 design.*

Derivado de `.specify/memory/constitution.md` v3.0.2.

- [x] **I. Camadas**: PASS.
  - Constantes e cálculo ficam em `DTO` (`BotQueueSettings`, sem pacotes).
  - As opções do storage ficam em `Application` (composição, já referencia o Hangfire.PostgreSql).
  - O repositório fica em `Infra.Saas`.
  - Nenhuma referência nova entre projetos.
- [x] **II. Composição**: PASS. Nenhuma abstração ou registro de DI novo. As opções continuam montadas só em `SaasInitializer.RegisterCloudBot()`.
- [x] **III. Configuração**: PASS.
  - Nenhuma chave nova: os valores derivam do `BotQueue:RunTimeoutMinutes`, que já existe via `IOptions<BotQueueSettings>`.
  - A validação é feita na subida, com falha rápida.
  - O `.example` não muda.
- [x] **IV. Integração LinkedIn**: N/A. Não há seletor nem fluxo de navegador. A correção reforça a garantia de uma sessão do LinkedIn por vez.
- [x] **V. Observabilidade**: PASS. Os logs existentes do dispatch (`LogError` por busca) continuam. Nada sensível é logado.
- [x] **Skills**: N/A. Não há entidade nova nem autenticação. A skill `dotnet-test` é usada pelo `qa-developer`.
- [x] **Isolamento e erros**: PASS.
  - O `IgnoreQueryFilters` continua só no repositório do dispatcher.
  - Os erros são relançados como antes.
  - Nada é exposto pela API.
- [x] **Banco**: N/A. Não há tabela, coluna nem migration.
- [x] **Testes**: PASS (planejado). Os testes unitários do SaaS são feitos pelo `qa-developer` (R5). O bot local não muda, então não há execução real a fazer.
- [x] **Docs**: PASS (planejado). Atualizar `CLAUDE.md` e `README.md` (R6).

**Post-design re-check**: todos os gates continuam PASS. O efeito colateral R2 (trava do dispatcher passa
a expirar em 35 min) está registrado e não fere a constitution.

## Project Structure

### Documentation (this feature)

```text
specs/005-issue-9-queue-fixes/
├── spec.md
├── plan.md              # este arquivo
├── research.md          # R1–R6
├── data-model.md        # opções derivadas + estado do change tracker
├── quickstart.md        # build/testes/entrega
├── checklists/requirements.md
└── tasks.md             # /speckit.tasks (ainda não criado)
```

Não há `contracts/`: a correção não muda nenhuma interface externa (API, payload de job ou configuração).

### Source Code (repository root)

```text
LinkedinBot.DTO/Models/BotQueueSettings.cs                 # + JOB_INVISIBILITY_MARGIN_MINUTES, USER_LOCK_MARGIN_MINUTES, UserLockTimeout(), JobInvisibilityTimeout()
LinkedinBot.Application/SaasInitializer.cs                 # + CloudBotStorageOptions(), ValidateCloudBotStorageOptions(); usados em RegisterCloudBot()
LinkedinBot.Infra.Saas/Repositories/SaasBotQueueStoreRepository.cs  # detach em todo caminho de falha (TryAddRunAsync, DeleteRunAsync)
LinkedinBot.Infra.Saas/Jobs/BotRunJob.cs                   # comentário: a garantia depende da trava = run + 5 min
LinkedinBot.Tests/Application/SaasInitializerCloudBotTest.cs        # testes das opções e da validação
LinkedinBot.Tests/Infra/Repositories/SaasBotQueueStoreRepositoryTest.cs  # testes de FK/remoção sem envenenar o contexto
CLAUDE.md, README.md                                       # uma frase sobre reserva renovada e trava
```

**Structure Decision**: usa a estrutura Clean Architecture que já existe. Cada mudança fica na camada
dona da responsabilidade e não entra projeto novo.

## Ordem de implementação (para /speckit.tasks)

1. `dotnet-developer`: `BotQueueSettings` (constantes e `UserLockTimeout()`).
2. `dotnet-developer`: `SaasInitializer` (`CloudBotStorageOptions` e `ValidateCloudBotStorageOptions`, chamados em `RegisterCloudBot`), mais o comentário de `BotRunJob`.
3. `dotnet-developer`: `SaasBotQueueStoreRepository` (`Detach` em todo caminho de falha).
4. `qa-developer`: testes R5.
5. `analyst`: `CLAUDE.md` e `README.md`.
6. Build e testes no modo econômico. Commit `fix:` e push para `issue-9` só com autorização.

US1 (itens 1, 2 e os testes de opções) e US2 (item 3 e os testes de repositório) são independentes.

## Complexity Tracking

Nenhuma violação a justificar.
