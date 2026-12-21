# Implementation Plan: Issue 11: correção das ressalvas da revisão da PR #36

**Branch**: `007-issue-11-status-fixes` | **Date**: 2026-12-21 | **Spec**: [spec.md](spec.md)
**Input**: Feature specification from `/specs/007-issue-11-status-fixes/spec.md`

## Summary

Três ressalvas da PR #36, sobre o head `7c8d175`:

1. **#47 – Candidatura duplicada.** Depois de um apply com sucesso, o ciclo grava `Applied` antes de
   respeitar o cancelamento. A gravação é repetida até 3 vezes (≈3 s); se ainda falhar, vai um `Error` para
   o log, sem contar tentativa, e a busca (que já descarta "Candidatura enviada") evita a duplicata.
2. **#48 – Transição inválida.** `InvalidJobTransitionException` (Domain.Saas) no lugar das
   `InvalidOperationException` do `JobTrackingService`; o ciclo a captura à parte: log `Error`, vaga intacta,
   sem tentativa, segue para a próxima.
3. **#49 – Rollback da migration.** Documentado no `README.md` e no comentário do `Down`. O SQL não muda.

## Technical Context

**Language/Version**: C# / .NET 8.0
**Primary Dependencies**: EF Core 9.x, Microsoft.Playwright 1.49.0, Hangfire 1.8.x. Nenhum pacote novo
**Storage**: PostgreSQL, schema `saas`. Sem mudança de schema nem migration nova (só comentário na existente)
**Testing**: xUnit + Moq em `LinkedinBot.Tests` (`InMemoryUserJobRepository`); ApiTests não são afetados
**Target Platform**: Linux (CloudWorker em Docker)
**Project Type**: backend .NET (camada SaaS)
**Performance Goals**: nenhuma meta nova; no pior caso, +≈3 s num run quando o banco falha após um apply
**Constraints**: nenhuma candidatura duplicada; nada de dados pessoais em log; API, banco e bot local intactos
**Scale/Scope**: 1 tipo novo, 1 serviço de domínio e 1 AppService alterados, 1 comentário de migration, docs, testes

## Constitution Check

*GATE: v3.0.2. Avaliado antes da Fase 0 e de novo depois da Fase 1, com o mesmo resultado.*

- [x] **I. Camadas**: PASS. Exceção em `Domain.Saas/Models`, regra no `JobTrackingService` (Domain.Saas), captura e repetição no ciclo (`Infra.Saas`). Nenhuma referência nova; `Domain.Saas` continua só com o que já tinha.
- [x] **II. Composição**: PASS. Nenhum serviço novo; o DI não muda.
- [x] **III. Configuração**: N/A. As 3 tentativas e os atrasos são constantes, sem configuração nova.
- [x] **IV. Integração LinkedIn**: PASS. Seletores e fluxo de apply não mudam; candidaturas externas continuam sem envio. A decisão de status continua no Domain; o ciclo só reporta e repete a gravação.
- [x] **V. Observabilidade**: PASS. Transição inválida e gravação esgotada em `Error` (falha que aborta a vaga), só com `UserJobId` e nomes de status.
- [x] **Skills**: PASS. `dotnet-architecture` (camadas) e `dotnet-test` (testes). Sem entidade nova, sem autenticação.
- [x] **Isolamento e erros**: PASS. Nada muda no acesso a dados. `Reason` continua só com `REASON_*`; a exceção nova nunca chega à API.
- [x] **Banco**: N/A. Sem tabela, coluna ou migration nova; o `Down` só ganha comentário.
- [ ] **Testes**: PENDENTE, não é violação. Testes do `qa-developer` são entrega deste plano e condição de merge.
- [x] **Docs**: PASS. `README.md` (rollback) e a linha "Job status flow (#11)" do `CLAUDE.md` no mesmo commit.

## Design

| Camada | Arquivo | Mudança | Issue |
|---|---|---|---|
| Domain.Saas | `Models/InvalidJobTransitionException.cs` (novo) | `InvalidOperationException` com `UserJobId`, `From`, `To` | #48 |
| Domain.Saas | `Services/JobTrackingService.cs` | `EnsureCanTransition` e as pré-condições de `RecordDecisionAsync`/`RecordApplicationAsync` lançam a exceção nova | #48 |
| Domain.Saas | `Services/Interfaces/IJobTrackingService.cs` | XML doc: quais métodos lançam `InvalidJobTransitionException` | #48 |
| Infra.Saas | `AppServices/CloudBotCycleAppService.cs` | `ProcessJobAsync`: grava antes do cancelamento quando `success`; `RecordApplicationWithRetryAsync` (3×, 1 s/2 s, `RetryDelay` injetável); `RunAsync`: `catch (InvalidJobTransitionException)` antes do genérico | #47, #48 |
| Infra.Saas | `Data/Migrations/20261211180412_AddJobStatusFlow.cs` | Só o comentário do `Down` | #49 |
| Docs | `README.md` | Subseção de rollback em "Jobs (status flow)" | #49 |
| Docs | `CLAUDE.md` | Linha "Job status flow (#11)": apply gravado antes do cancelamento, repetição, transição inválida | #47, #48 |

### Fluxo de `ProcessJobAsync` depois da mudança

```text
success = ApplyToJobAsync(...)
if (!success) { ct.ThrowIfCancellationRequested(); RecordApplicationAsync(job, false) }   // como hoje
else          { RecordApplicationWithRetryAsync(job) ; ct.ThrowIfCancellationRequested() } // #47
Task.Delay(Pause, ct)
```

`RecordApplicationWithRetryAsync`: tenta até 3×; `InvalidJobTransitionException` não é repetida (sobe);
outras exceções esperam 1 s e 2 s (`CancellationToken.None`); na 3ª falha, `LogError` com `UserJobId` e
retorna sem lançar.

### Testes (FR-014)

| Arquivo | Testes novos/alterados |
|---|---|
| `Tests/Infra/AppServices/CloudBotCycleAppServiceTest.cs` | apply com sucesso + cancelamento → `Applied` e run cancelado; gravação falha 1× → `Applied`; falha 3× → `AutoApply`, tentativas 0, próxima vaga processada, sem exceção; transição inválida (tracking que lança) → tentativas inalteradas, próxima vaga processada; 3 runs com transição inválida → não `Failed` |
| `Tests/Domain/Services/JobTrackingServiceTest.cs` | `Assert.IsType<InvalidOperationException>` → `InvalidJobTransitionException`, conferindo `UserJobId`, `From`, `To` e que a mensagem não traz título/empresa/URL |
| `Tests/Helpers/InMemoryUserJobRepository.cs` | Falhar só as N próximas gravações (`FailTimes`) e restaurar o status/motivo da vaga quando a gravação falha, como o `SaasUserJobRepository` |

O teste "contexto fechado no meio do formulário → `AutoApply`" já existe e continua valendo (FR-004).

## Project Structure

### Documentation (this feature)

```text
specs/007-issue-11-status-fixes/
├── spec.md
├── plan.md              # este arquivo
├── research.md
├── data-model.md
├── quickstart.md
├── checklists/requirements.md
└── tasks.md             # /speckit.tasks
```

Sem `contracts/`: nenhuma interface externa (API, configuração ou banco) muda.

### Source Code (repository root)

```text
LinkedinBot.Domain.Saas/
├── Models/InvalidJobTransitionException.cs        # novo
└── Services/JobTrackingService.cs (+ Interfaces/IJobTrackingService.cs)
LinkedinBot.Infra.Saas/
├── AppServices/CloudBotCycleAppService.cs
└── Data/Migrations/20261211180412_AddJobStatusFlow.cs   # só comentário
LinkedinBot.Tests/
├── Helpers/InMemoryUserJobRepository.cs
├── Domain/Services/JobTrackingServiceTest.cs
└── Infra/AppServices/CloudBotCycleAppServiceTest.cs
README.md
CLAUDE.md
```

**Structure Decision**: backend .NET na raiz, como manda a constitution; só arquivos existentes da camada
SaaS mais um tipo novo em `Domain.Saas/Models`.

## Entrega

- Agentes: `dotnet-developer` (Domain.Saas, Infra.Saas), `qa-developer` (LinkedinBot.Tests), `analyst`
  (README, CLAUDE.md, specs).
- Commits `fix:` por issue (ex.: `fix(jobs): record the application before honoring cancellation (#47)`),
  no branch desta spec, depois levados ao `issue-11` da PR #36 só quando o usuário pedir. Sem merge.
- Builds no modo econômico (`MSBUILDDISABLENODEREUSE=1`, `-m:1`, `dotnet build-server shutdown` ao fim).

## Agent context

O script `update-agent-context` do Spec Kit é PowerShell e não há `pwsh` nesta máquina. Não há tecnologia
nova a registrar; a atualização do `CLAUDE.md` é feita à mão na implementação (tabela Design).

## Complexity Tracking

Nenhuma violação da constitution a justificar.
