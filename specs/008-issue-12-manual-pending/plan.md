# Implementation Plan: Issue 12: formulário não reconhecido vira pendência manual com motivo e perguntas

**Branch**: `issue-12-v2` | **Date**: 2026-12-22 | **Spec**: [spec.md](spec.md)
**Input**: Feature specification from `/specs/008-issue-12-manual-pending/spec.md`

## Summary

Hoje `ILinkedInApplyAppService.ApplyToJobAsync` devolve só `bool`, e o ciclo da nuvem grava qualquer `false`
como `ManualPending` com um motivo único. O plano:

1. **Resultado detalhado**: método novo `TryApplyAsync`, que devolve um `EasyApplyResult` (causa, etapa, perguntas, descarte). `ApplyToJobAsync` continua igual para o bot local.
2. **Decisão no Domain**: `JobTrackingService` transforma o resultado em status, código, texto e tentativas.
3. **Dados**: três colunas em `user_jobs` e a tabela `job_unanswered_questions`, expostas em `GET /api/jobs` e `GET /api/jobs/{id}`.
4. **Descarte**: só é confirmado se o bot clicou em "Descartar" e a janela fechou.

## Technical Context

**Language/Version**: C# / .NET 8.0
**Primary Dependencies**: EF Core 9.x, Microsoft.Playwright 1.49.0. Nenhum pacote novo
**Storage**: PostgreSQL, schema `saas`: 1 migration (`AddManualPendingDetails`). Sqlite, Postgres e Json do bot local não mudam
**Testing**: xUnit + Moq em `LinkedinBot.Tests`; testes com páginas HTML locais no Chromium do Playwright, pulados se ele não estiver instalado; `LinkedinBot.ApiTests` para o contrato
**Target Platform**: Linux (Api e CloudWorker em Docker)
**Project Type**: backend .NET (camada SaaS) com um método novo num serviço compartilhado com o bot local
**Performance Goals**: até ~5 s a mais, só nas vagas em que o bot desiste (leitura das perguntas e confirmação do descarte)
**Constraints**: nenhuma candidatura duplicada; nenhuma resposta ou valor de campo guardado ou logado; bot local com o mesmo comportamento
**Scale/Scope**: até 20 perguntas por vaga; 2 endpoints existentes ganham campos

## Constitution Check

*GATE: v3.0.2. Avaliado antes da Fase 0 e de novo depois da Fase 1, com o mesmo resultado.*

- [x] **I. Camadas**: PASS. `EasyApplyResult` em `DTO` (sem dependências), contrato em `Infra.Interfaces`, navegador em `Infra`, regra em `Domain.Saas`, EF em `Infra.Saas`. O bot local não referencia o SaaS.
- [x] **II. Composição**: PASS. Nenhum serviço novo; o DI não muda.
- [x] **III. Configuração**: N/A. Limites são constantes, como os demais limites das entidades.
- [x] **IV. Integração LinkedIn**: PASS. Seletores novos só em `Selectors.cs`. O navegador reporta o que houve e o Domain decide. Externas continuam sem envio.
- [x] **V. Observabilidade**: PASS. Logs novos só com `UserJobId`, causa, etapa e quantidade de perguntas.
- [x] **Skills**: PASS. `dotnet-architecture` (entidade nova), `dotnet-test` e `dotnet-test-api`.
- [x] **Isolamento e erros**: PASS. `job_unanswered_questions` tem `user_id` e filtro global. Vaga de outro usuário continua 404. Motivos são textos fixos.
- [x] **Banco**: PASS. snake_case, PK bigint, `ClientSetNull`, `varchar` com limite, enums `integer`. O código do motivo é anulável, porque só existe em pendências; por isso não tem `DEFAULT 1`.
- [ ] **Testes**: PENDENTE, não é violação. Testes do `qa-developer` são entrega deste plano. Como `LinkedInApplyAppService` é do bot local, falta também uma execução real do host antes do merge (ver [quickstart.md](quickstart.md)).
- [x] **Docs**: PASS. `CLAUDE.md` e `README.md` no mesmo trabalho.

## Design

| Camada | Arquivo | Mudança |
|---|---|---|
| DTO | `Models/EasyApplyResult.cs` (novo) | `EasyApplyResult`, `EasyApplyOutcome`, `FormQuestion`, `FormFieldType` |
| DTO | `Jobs/JobDtos.cs` | `PendingReasonCode`, `PendingStep`, `DiscardUnconfirmed` em `UserJobInfo`; `UnansweredQuestions` em `UserJobDetailInfo` |
| Infra.Interfaces | `ILinkedInApplyAppService.cs` | + `Task<EasyApplyResult> TryApplyAsync(IPage page, JobListing job)` |
| Infra | `Constants/Selectors.cs` | Checkbox e contêiner de campo com erro |
| Infra | `AppServices/EasyApplyFormReader.cs` (novo, `internal static`) | Lê os campos vazios ou recusados; nunca devolve valores |
| Infra | `AppServices/LinkedInApplyAppService.cs` | Núcleo comum aos dois métodos; causa, etapa e perguntas; descarte com confirmação |
| Infra | `LinkedinBot.Infra.csproj` | `InternalsVisibleTo` para `LinkedinBot.Tests` |
| Domain.Saas | `Models/PendingReasonCode.cs`, `Models/JobUnansweredQuestion.cs` (novos) | Código do motivo e entidade |
| Domain.Saas | `Models/UserJob.cs`, `Models/CloudJobDecision.cs` | Campos da pendência, textos dos motivos, código na decisão |
| Domain.Saas | `Services/CloudJobRoutingService.cs` | Código `ExternalApplication` nas vagas externas |
| Domain.Saas | `Services/JobTrackingService.cs` + interface | `RecordApplicationAsync(job, EasyApplyResult)`; 3ª falha em `AutoApply` vira `ManualPending`; normaliza e limita perguntas |
| Domain.Saas | `Repositories/Interfaces/IUserJobRepository.cs` | `UpdateAsync(..., questions)` e `ListUnansweredQuestionsAsync` |
| Domain.Saas | `Services/JobService.cs` | Preenche os campos novos |
| Infra.Saas | `Data/SaasDbContext.cs` + migration `AddManualPendingDetails` | Ver [data-model.md](data-model.md) |
| Infra.Saas | `Repositories/SaasUserJobRepository.cs` | Vaga, transição e perguntas no mesmo `SaveChanges`; se falhar, nada fica pendente no contexto |
| Infra.Saas | `AppServices/CloudBotCycleAppService.cs` | Usa `TryApplyAsync` e reporta o resultado |
| Docs | `CLAUDE.md`, `README.md` | Fluxo, códigos e campos novos |

`Console` e `Worker` não mudam: continuam chamando `ApplyToJobAsync`.

### Resultado do apply → vaga

| `EasyApplyOutcome` | Quando | Status | Código |
|---|---|---|---|
| `Applied` | Envio clicado sem erro | `Applied` | — |
| `UnrecognizedStep` | Nenhum botão conhecido na etapa | `ManualPending` | `UnrecognizedStep` |
| `AnswersRejected` | Erros de validação persistem após a nova tentativa, ou o formulário recusa o envio | `ManualPending` | `AnswersRejected` |
| `StepLimitReached` | `MaxFormSteps` sem chegar ao envio | `ManualPending` | `StepLimitReached` |
| `TechnicalError` | Botão ou janela não apareceu, ou exceção antes do envio | 1ª e 2ª falha: `AutoApply`; 3ª: `ManualPending` | `RepeatedTechnicalError` |
| `SubmissionUnconfirmed` | Exceção a partir do clique de envio | `ManualPending` | `SubmissionUnconfirmed` |

### Fluxo de `ProcessJobAsync`

```text
result = TryApplyAsync(page, listing)
if (result.Outcome is Applied or SubmissionUnconfirmed)
    RecordApplicationWithRetryAsync(job, result)   // 3 tentativas, antes de respeitar o cancelamento (#47)
    ct.ThrowIfCancellationRequested()
else
    ct.ThrowIfCancellationRequested()              // continua em AutoApply
    RecordApplicationAsync(job, result)
```

`SubmissionUnconfirmed` usa a mesma gravação protegida de `Applied`: a candidatura pode ter sido enviada, e
perder o registro levaria a uma nova tentativa.

### Desistência no navegador

```text
perguntas = EasyApplyFormReader.ReadAsync(modal)   // limite de 5 s; falha → lista vazia
fechar a janela → clicar "Descartar"
descarte confirmado = clicou em "Descartar" E nenhuma janela visível em até 3 s
```

### Testes (FR-018)

| Arquivo | Cobertura |
|---|---|
| `Tests/Domain/Services/JobTrackingServiceTest.cs` | Cada linha da tabela de resultados; 3 falhas técnicas; contador compartilhado; aviso de descarte; limites, repetidas e textos inválidos |
| `Tests/Domain/Services/CloudJobRoutingServiceTest.cs`, `JobServiceTest.cs` | Código das externas; campos novos; vaga antiga sem código |
| `Tests/Infra/AppServices/CloudBotCycleAppServiceTest.cs` | Próxima vaga processada; cancelamento em cada caso; `SubmissionUnconfirmed` gravada mesmo com cancelamento; pendente não é tentada de novo |
| `Tests/Infra/Repositories/SaasUserJobRepositoryTest.cs`, `Tests/Infra/Data` | Gravação atômica, isolamento por usuário, falha sem resíduo, convenções do modelo |
| `Tests/Infra/AppServices/LinkedInApplyAppServiceTest.cs` (novo) | Páginas HTML locais: cada causa, etapa, perguntas, valores ausentes do resultado e dos logs novos, descarte confirmado ou não, nada enviado, e `ApplyToJobAsync` com o mesmo retorno de hoje |
| `ApiTests/Controllers/JobsControllerTests.cs` | Contrato, até onde der sem semear dados. #58 e #59 ficam fora |

## Project Structure

### Documentation (this feature)

```text
specs/008-issue-12-manual-pending/
├── spec.md
├── plan.md
├── research.md
├── data-model.md
├── quickstart.md
├── contracts/jobs-api.md
├── checklists/requirements.md
└── tasks.md             # criado por /speckit.tasks
```

### Source Code (repository root)

```text
LinkedinBot.DTO/               Models/, Jobs/
LinkedinBot.Infra.Interfaces/  AppServices/
LinkedinBot.Infra/             AppServices/, Constants/
LinkedinBot.Domain.Saas/       Models/, Services/, Repositories/Interfaces/
LinkedinBot.Infra.Saas/        AppServices/, Data/ (+ Migrations/), Repositories/
LinkedinBot.Tests/             Domain/, Infra/, Helpers/
LinkedinBot.ApiTests/          Controllers/
```

**Structure Decision**: a estrutura atual do repositório; nenhum projeto novo.

## Complexity Tracking

Nenhuma violação a justificar.
