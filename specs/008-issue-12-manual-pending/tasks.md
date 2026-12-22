# Tasks: Issue 12: formulário não reconhecido vira pendência manual com motivo e perguntas

**Input**: Design documents from `/specs/008-issue-12-manual-pending/`
**Prerequisites**: plan.md, spec.md, research.md, data-model.md, contracts/jobs-api.md, quickstart.md

**Tests**: obrigatórios (constitution v3.0.2 e FR-018). Unitários e de navegador em `LinkedinBot.Tests`; contrato em `LinkedinBot.ApiTests`.

**Situação em 2026-12-22**: todos os testes automatizados foram executados no Docker (ver `quickstart.md`). T043 está incompleta: o Worker rodou com a conta real, mas nenhuma vaga chegou ao formulário; no CloudWorker, com o envio bloqueado, um formulário real foi preenchido até o botão de envio, e faltam o descarte e a gravação de `ManualPending` (ver `quickstart.md`).

**Organization**: uma fase por user story. 🔒 = precisa de autorização explícita do usuário (execução com conta real, commit, push, PR). **Nunca fazer merge.**

## Format: `[ID] [P?] [Story] Description`

- **[P]**: pode rodar em paralelo (arquivos diferentes, sem dependência pendente)
- **[Story]**: US1, US2, US3
- Valores, nomes e textos exatos estão em `data-model.md`; as decisões (R1 a R11), em `research.md`

---

## Phase 1: Setup

- [X] T001 Confirmar a base: branch `issue-12-v2` em `5e4ba96`, só `specs/008-issue-12-manual-pending/` fora do Git. Rodar build de `LinkedinBot.sln` e `dotnet test LinkedinBot.Tests` no modo econômico de `specs/008-issue-12-manual-pending/quickstart.md`, anotando total de testes e de avisos como referência para o SC-007
- [X] T002 [P] Ler as skills `.claude/skills/dotnet-architecture/SKILL.md`, `.claude/skills/dotnet-test/SKILL.md` e `.claude/skills/dotnet-test-api/SKILL.md` antes de alterar código (padrão do projeto)
- [X] T003 [P] Instalar `dotnet-ef` 9.x numa pasta temporária com `--tool-path` (R11), sem tocar na versão global 8.0.11, conforme `specs/008-issue-12-manual-pending/quickstart.md`

---

## Phase 2: Foundational (bloqueia todas as user stories)

**Purpose**: tipos, contrato e esquema do banco. Uma única migration atende às três histórias.

- [X] T004 [P] Criar `LinkedinBot.DTO/Models/EasyApplyResult.cs`: enums `EasyApplyOutcome` (`Applied`, `UnrecognizedStep`, `AnswersRejected`, `StepLimitReached`, `TechnicalError`, `SubmissionUnconfirmed`) e `FormFieldType` (`Text` 1 a `Unknown` 6); `record FormQuestion(string Text, FormFieldType Type, IReadOnlyList<string> Options)`; `record EasyApplyResult` com `Outcome`, `int? Step`, `IReadOnlyList<FormQuestion> Questions` (padrão vazio) e `bool DiscardConfirmed`. Comentário XML: nunca contém respostas nem valores
- [X] T005 [P] Criar `LinkedinBot.Domain.Saas/Models/PendingReasonCode.cs` com os valores 1 a 6 de `data-model.md`
- [X] T006 Criar `LinkedinBot.Domain.Saas/Models/JobUnansweredQuestion.cs` (`JobUnansweredQuestionId`, `UserId`, `UserJobId`, `Position`, `Question`, `FieldType`, `Options`) com constantes `QUESTION_MAX_LENGTH` 500, `OPTIONS_MAX_LENGTH` 24576, `MAX_PER_JOB` 20, `MAX_OPTIONS` 20 e `OPTION_MAX_LENGTH` 200 (depende de T004)
- [X] T007 Em `LinkedinBot.Domain.Saas/Models/UserJob.cs`, acrescentar `PendingReasonCode? PendingReasonCode`, `int? PendingStep`, `bool DiscardUnconfirmed` e as constantes de texto dos motivos 2 a 6 e do aviso de rascunho. Manter `REASON_APPLY_FAILED` com comentário de que só existe em vagas antigas (depende de T005)
- [X] T008 Em `LinkedinBot.Infra.Saas/Data/SaasDbContext.cs`, mapear as três colunas de `user_jobs` e a tabela `job_unanswered_questions` como em `data-model.md`: nomes, limites, PK, FKs `ClientSetNull`, índices e filtro global por usuário; `discard_unconfirmed` com `HasDefaultValue(false).ValueGeneratedNever()` (depende de T006, T007)
- [X] T009 Gerar a migration `AddManualPendingDetails` em `LinkedinBot.Infra.Saas/Data/Migrations/` com o `dotnet-ef` de T003. Revisar o SQL (só acréscimos, `Down` simétrico) e confirmar que `has-pending-model-changes` não acusa nada (depende de T003, T008)
- [X] T010 [P] Em `LinkedinBot.Infra.Interfaces/AppServices/ILinkedInApplyAppService.cs`, declarar `Task<EasyApplyResult> TryApplyAsync(IPage page, JobListing job)`, com comentário XML dizendo que não pausa, não lança por falha do formulário e propaga `OperationCanceledException` (depende de T004)
- [X] T011 [P] Em `LinkedinBot.Infra/LinkedinBot.Infra.csproj`, adicionar `<InternalsVisibleTo Include="LinkedinBot.Tests" />`
- [X] T012 [P] Criar `LinkedinBot.Tests/Helpers/BrowserFactAttribute.cs` (um `FactAttribute` que define `Skip` com mensagem clara se o Chromium do Playwright não estiver instalado) e `LinkedinBot.Tests/Helpers/EasyApplyPage.cs` (abre um Chromium headless, bloqueia a rede e carrega HTML local que imita a janela do Easy Apply: etapas, validação, "Descartar" e contador de envios)
- [X] T013 Em `LinkedinBot.Tests/Infra/Data/SaasDbContextTest.cs`, conferir colunas, limites, constraints, índices e filtro global das novidades de T008 (depende de T008)

**Checkpoint**: o modelo e a migration estão coerentes. O build completo volta a passar em T015, quando `LinkedInApplyAppService` implementa o método novo.

---

## Phase 3: User Story 1 - O usuário entende por que a vaga ficou para ele (Priority: P1) 🎯 MVP

**Goal**: cada causa gera o status, o código, o texto e a etapa corretos; erro técnico é tentado de novo.

**Independent Test**: ciclo com uma vaga que para na etapa 2 → `ManualPending`, `UnrecognizedStep`, etapa 2, na listagem e no histórico.

### Implementation for User Story 1

- [X] T014 [US1] Em `LinkedinBot.Infra/AppServices/LinkedInApplyAppService.cs`, extrair o corpo de `ApplyToJobAsync` para um núcleo privado que devolve `EasyApplyResult`. `ApplyToJobAsync` devolve `result.Outcome == Applied`, com o mesmo callback, os mesmos logs e o mesmo comportamento de hoje (FR-016) (depende de T010)
- [X] T015 [US1] No mesmo arquivo, implementar `TryApplyAsync` sobre o núcleo, sem callback, com a tabela "Resultado do apply → vaga" de `plan.md`: etapa a partir de 1; botão ausente, janela que não abre ou exceção antes do envio → `TechnicalError`; exceção a partir do clique de envio → `SubmissionUnconfirmed`; formulário ainda aberto com erros de validação depois do envio → `AnswersRejected` (R4). Esta última verificação só vale para `TryApplyAsync` (depende de T014)
- [X] T016 [P] [US1] Em `LinkedinBot.Domain.Saas/Models/CloudJobDecision.cs`, acrescentar `PendingReasonCode? PendingReasonCode = null`; em `LinkedinBot.Domain.Saas/Services/CloudJobRoutingService.cs`, usar `ExternalApplication` nas vagas externas (depende de T005)
- [X] T017 [US1] Em `LinkedinBot.Domain.Saas/Services/JobTrackingService.cs` e `Services/Interfaces/IJobTrackingService.cs`: trocar `RecordApplicationAsync(UserJob, bool)` por `RecordApplicationAsync(UserJob, EasyApplyResult)`, gravando status, código, texto com a etapa e `PendingStep`; `TechnicalError` usa `RecordErrorAsync`; `RecordDecisionAsync` grava o código da decisão; `RecordErrorAsync` leva `AutoApply` a `ManualPending` com `RepeatedTechnicalError` na 3ª falha e mantém `Failed` para `Found` e `Analyzed` (R3). Manter `InvalidJobTransitionException` fora de `AutoApply` (depende de T007, T016)
- [X] T018 [US1] Em `LinkedinBot.Infra.Saas/AppServices/CloudBotCycleAppService.cs`, usar `TryApplyAsync` com o fluxo de `plan.md`: `Applied` e `SubmissionUnconfirmed` são gravados com `RecordApplicationWithRetryAsync(job, result)` antes de respeitar o cancelamento; os demais respeitam o cancelamento antes de gravar. Só `Applied` conta no limite da execução. Log `Information` com `UserJobId`, causa e etapa, sem perguntas (depende de T010, T017)
- [X] T019 [US1] Em `LinkedinBot.DTO/Jobs/JobDtos.cs`, acrescentar a `UserJobInfo` `string? PendingReasonCode`, `int? PendingStep` e `bool DiscardUnconfirmed`; preencher em `Fill` de `LinkedinBot.Domain.Saas/Services/JobService.cs` (depende de T007)

### Tests for User Story 1

- [X] T020 [US1] Em `LinkedinBot.Tests/Helpers/InMemoryUserJobRepository.cs`, incluir os três campos novos no snapshot `Saved`, para restaurá-los quando a gravação falha (depende de T007)
- [X] T021 [US1] Em `LinkedinBot.Tests/Domain/Services/JobTrackingServiceTest.cs`, adaptar os testes que usavam `bool` e cobrir cada resultado (status, código, texto, etapa e transição); 1ª, 2ª e 3ª falha técnica em `AutoApply`; contador compartilhado com falhas anteriores da análise; `Found` e `Analyzed` ainda viram `Failed` (depende de T017, T020)
- [X] T022 [P] [US1] Em `LinkedinBot.Tests/Domain/Services/CloudJobRoutingServiceTest.cs`, código `ExternalApplication` só nas externas; em `LinkedinBot.Tests/Domain/Services/JobServiceTest.cs`, campos novos na listagem e no detalhe, e vaga antiga com código nulo (depende de T016, T019)
- [X] T023 [US1] Em `LinkedinBot.Tests/Infra/AppServices/CloudBotCycleAppServiceTest.cs`, trocar os setups para `TryApplyAsync` e cobrir: motivo de vaga externa diferente do de formulário; cancelamento no meio do formulário mantém `AutoApply` sem motivo novo; `SubmissionUnconfirmed` gravado mesmo com cancelamento e com falha temporária do banco; página da vaga que não abre conta tentativa; vaga `ManualPending` não é tentada na execução seguinte; pendência não consome o limite (depende de T018, T020)
- [X] T024 [US1] Criar `LinkedinBot.Tests/Infra/AppServices/LinkedInApplyAppServiceTest.cs` com `BrowserFact`: cada causa e etapa; envio com sucesso; envio recusado; exceção no clique de envio; e `ApplyToJobAsync` devolvendo o mesmo `bool` de hoje, inclusive com o callback (depende de T012, T015)

**Checkpoint**: US1 completa. O usuário vê código, texto e etapa.

---

## Phase 4: User Story 2 - O usuário sabe o que falta responder (Priority: P2)

**Goal**: o detalhe lista as perguntas vazias ou recusadas da etapa, sem respostas.

**Independent Test**: etapa com um campo aceito e dois não respondidos → o detalhe lista só os dois, com tipo e opções.

### Implementation for User Story 2

- [X] T025 [US2] Em `LinkedinBot.Infra/Constants/Selectors.cs`, acrescentar os seletores de checkbox e do contêiner de campo com erro do layout antigo; criar `LinkedinBot.Infra/AppServices/EasyApplyFormReader.cs` (`internal static`, `ReadAsync(ILocator modal)`, limite de 5 s) com as regras de R6: nenhum valor sai da página, opções que pareçam e-mail ou arquivo são omitidas e falha devolve lista vazia (depende de T004)
- [X] T026 [US2] Em `LinkedinBot.Infra/AppServices/LinkedInApplyAppService.cs`, ler as perguntas antes de fechar a janela em `UnrecognizedStep`, `AnswersRejected` e `StepLimitReached`, só no caminho de `TryApplyAsync` (FR-010) (depende de T015, T025)
- [X] T027 [US2] Em `LinkedinBot.Domain.Saas/Repositories/Interfaces/IUserJobRepository.cs`, `UpdateAsync` ganha `IReadOnlyList<JobUnansweredQuestion>? questions = null` e entra `ListUnansweredQuestionsAsync(long userJobId)`, ordenado por posição. Implementar em `LinkedinBot.Infra.Saas/Repositories/SaasUserJobRepository.cs` (mesmo `SaveChanges`; em falha, desanexar as perguntas) e em `LinkedinBot.Tests/Helpers/InMemoryUserJobRepository.cs` (depende de T008, T020)
- [X] T028 [US2] Em `LinkedinBot.Domain.Saas/Services/JobTrackingService.cs`, converter `FormQuestion` em `JobUnansweredQuestion` com as regras de R8: juntar espaços, remover controles, cortar sem partir emoji, eliminar repetidas e vazias, limitar perguntas e opções. Criar objetos novos a cada chamada, para a gravação repetida funcionar (depende de T017, T027)
- [X] T029 [US2] Em `LinkedinBot.DTO/Jobs/JobDtos.cs`, criar `UnansweredQuestionInfo` (`Question`, `FieldType`, `Options`) e a lista `UnansweredQuestions` em `UserJobDetailInfo`; preencher em `GetAsync` de `LinkedinBot.Domain.Saas/Services/JobService.cs`, sem carregar perguntas na listagem (depende de T019, T027)

### Tests for User Story 2

- [X] T030 [US2] Em `LinkedinBot.Tests/Domain/Services/JobTrackingServiceTest.cs`, cobrir limites, repetidas, vazias, `\0`, emoji no ponto de corte e pior caso das opções dentro do limite da coluna; em `LinkedinBot.Tests/Domain/Services/JobServiceTest.cs`, ordem, tipos, opções e lista vazia (depende de T028, T029)
- [X] T031 [P] [US2] Em `LinkedinBot.Tests/Infra/Repositories/SaasUserJobRepositoryTest.cs`, cobrir gravação conjunta, perguntas de outro usuário invisíveis e falha que não deixa resíduo no contexto nem impede a gravação seguinte (depende de T027)
- [X] T032 [US2] Em `LinkedinBot.Tests/Infra/AppServices/LinkedInApplyAppServiceTest.cs`, com `BrowserFact`: cada tipo de campo; campos aceitos fora da lista; layouts antigo e novo de escolha única; etapa sem perguntas; opções com e-mail e arquivo omitidas; e um valor sentinela preenchido que não aparece no resultado nem nos logs (SC-003) (depende de T024, T026)
- [X] T033 [P] [US2] Em `LinkedinBot.ApiTests/Controllers/JobsControllerTests.cs`, conferir o contrato até onde der sem semear dados. Não corrigir #58 nem #59 (depende de T029)

**Checkpoint**: US2 completa. O detalhe mostra o que falta responder.

---

## Phase 5: User Story 3 - A candidatura parcial é descartada e a execução continua (Priority: P3)

**Goal**: descarte verificado, com aviso quando não houver confirmação, e a próxima vaga sem interferência.

**Independent Test**: três vagas, a segunda para no formulário sem descarte confirmado → aviso na segunda, terceira processada, nenhum envio da segunda.

### Implementation for User Story 3

- [X] T034 [US3] Em `LinkedinBot.Infra/AppServices/LinkedInApplyAppService.cs`, `DismissModalAsync` devolve `bool`: `true` só se clicou em "Descartar" e nenhuma janela ficou visível em até 3 s (R5). O núcleo repassa em `DiscardConfirmed`; o caminho do bot local ignora o retorno e não espera a mais (depende de T026)
- [X] T035 [US3] Em `LinkedinBot.Domain.Saas/Services/JobTrackingService.cs`, gravar `DiscardUnconfirmed` e acrescentar o aviso de rascunho ao texto quando a desistência vier sem confirmação, sem mudar o código. Não se aplica a `Applied` nem a `SubmissionUnconfirmed`; em `RepeatedTechnicalError`, vale o resultado da última tentativa, quando houver (depende de T028)

### Tests for User Story 3

- [X] T036 [US3] Em `LinkedinBot.Tests/Domain/Services/JobTrackingServiceTest.cs`, cobrir aviso presente e ausente, código inalterado e as exceções de T035 (depende de T030, T035)
- [X] T037 [US3] Em `LinkedinBot.Tests/Infra/AppServices/LinkedInApplyAppServiceTest.cs`, com `BrowserFact`: descarte confirmado, janela que não fecha, janela que fecha sem perguntar, e contador de envios em zero em todas as desistências (depende de T032, T034)
- [X] T038 [US3] Em `LinkedinBot.Tests/Infra/AppServices/CloudBotCycleAppServiceTest.cs`, três vagas com a segunda pendente sem descarte confirmado: a terceira é processada e não recebe dados da segunda (depende de T023, T035)

**Checkpoint**: as três histórias completas.

---

## Phase 6: Polish & Cross-Cutting

- [X] T039 [P] Atualizar `CLAUDE.md` (`TryApplyAsync`, `EasyApplyFormReader`, tabela nova, códigos, regra da 3ª falha em `AutoApply`, testes com navegador)
- [X] T040 [P] Atualizar `README.md`, seção "Jobs (status flow)": códigos, campos novos, perguntas e a nova regra de `Failed`
- [X] T041 Rodar build e `LinkedinBot.Tests` completos no modo econômico e comparar com T001: nenhum teste a menos, nenhum aviso novo e testes `BrowserFact` executados, não pulados. Encerrar só os processos de build iniciados aqui. Registrar em `specs/008-issue-12-manual-pending/quickstart.md` (depende de T013, T021 a T024, T030 a T033, T036 a T038)
- [X] T042 Revisar o diff completo contra a constitution e a spec: nada em `LinkedinBot.Console` nem `LinkedinBot.Worker`, nenhum seletor inline novo e nenhuma pergunta, resposta ou valor em log novo (depende de T039, T040, T041)
- [ ] T043 🔒 Execução real do Worker local e do CloudWorker, seção 4 de `specs/008-issue-12-manual-pending/quickstart.md`, com limite de 1 candidatura. Pode enviar uma candidatura de verdade. Se o login não chegar ao feed, parar na hora (depende de T042)
- [X] T044 🔒 Commit com prefixo `fix:` citando `#12`, push de `issue-12-v2` e PR para `release/convertendo-para-saas`, incluindo `specs/008-issue-12-manual-pending/`. Sem merge (depende de T042; antes do merge, T043)

---

## Dependencies & Execution Order

```text
Setup (T001–T003) → Foundational (T004–T013) → US1 → US2 → US3 → Polish
```

- **US1** depende só da base e já pode ser entregue sozinha.
- **US2** usa o resultado e a gravação da US1.
- **US3** usa a desistência da US1 e, por mexer no mesmo ponto do código, vem depois da US2. Ela não precisa das perguntas para funcionar.
- As três alteram `LinkedInApplyAppService.cs` e `JobTrackingService.cs`; não devem ser feitas ao mesmo tempo.

### Parallel Opportunities

- **Setup**: T002 e T003.
- **Foundational**: T004, T005, T011 e T012; depois T010 junto com T006 e T007.
- **US1**: T016 junto com T014; T022 junto com T021 ou T024.
- **US2**: T025 junto com T027; T031 e T033 junto com T030.
- **US3**: T034 junto com T035; T037 junto com T036 ou T038.
- **Polish**: T039 e T040.

O paralelismo vale para a edição. Nesta máquina, builds e testes devem rodar um por vez (pouca memória).

## Implementation Strategy

1. **MVP**: Setup, Foundational e US1. Validar com o teste independente da US1.
2. **Incremento 2**: US2, com as perguntas no detalhe.
3. **Incremento 3**: US3, com o descarte verificado.
4. **Fechamento**: documentação, validação completa e as etapas 🔒.

A issue só está resolvida com as três histórias: motivo, perguntas e descarte são os três itens dela.
