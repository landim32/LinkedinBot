# Tasks: Issue 13: classificar candidatura simplificada x candidatura externa

**Input**: Design documents from `/specs/009-issue-13-apply-type/`
**Prerequisites**: plan.md, spec.md, research.md, data-model.md, contracts/jobs-api.md, quickstart.md

**Tests**: obrigatórios (constitution v3.0.2 e FR-018). Unitários e de navegador em `LinkedinBot.Tests`; contrato em `LinkedinBot.ApiTests`.

**Organization**: uma fase por user story. 🔒 = precisa de autorização explícita do usuário (conta real, commit, push, PR). **Nunca fazer merge.**

## Format: `[ID] [P?] [Story] Description`

- **[P]**: pode ser editada em paralelo (arquivos diferentes, sem dependência pendente)
- **[Story]**: US1, US2, US3
- Regras e tabelas exatas estão em `plan.md` e `data-model.md`; as decisões (R1 a R6), em `research.md`

---

## Phase 1: Setup

- [X] T001 Confirmar a base: branch `009-issue-13-apply-type` na ponta de `origin/release/convertendo-para-saas`, só `specs/009-issue-13-apply-type/` fora do Git. Rodar build de `LinkedinBot.sln` e `dotnet test LinkedinBot.Tests` no modo econômico de `specs/009-issue-13-apply-type/quickstart.md` e anotar nele o total de testes, pulados e avisos (referência do SC-007)
- [X] T002 [P] Ler as skills `.claude/skills/dotnet-architecture/SKILL.md`, `.claude/skills/dotnet-test/SKILL.md` e `.claude/skills/dotnet-test-api/SKILL.md` antes de alterar código
- [X] T003 [P] Instalar `dotnet-ef` 9.x numa pasta temporária com `--tool-path`, sem tocar na versão global, como em `specs/008-issue-12-manual-pending/quickstart.md`

---

## Phase 2: Foundational (bloqueia todas as user stories)

**Purpose**: representar os três tipos sem mudar nenhum comportamento.

- [X] T004 Em `LinkedinBot.DTO/Models/JobListing.cs`, criar `enum ApplyKind { None = 0, EasyApply = 1, External = 2 }` e `ApplyKind Kind` (padrão `None`); `IsEasyApply` passa a `Kind == ApplyKind.EasyApply`, sem setter. No mesmo passo, trocar as atribuições a `IsEasyApply` em `LinkedinBot.Infra/AppServices/LinkedInSearchAppService.cs` (temporário: `true` → `EasyApply`, `false` → `External`), `LinkedinBot.Tests/Domain/Services/CloudJobRoutingServiceTest.cs`, `LinkedinBot.Tests/Infra/AppServices/CloudBotCycleAppServiceTest.cs` e `LinkedinBot.Tests/Infra/AppServices/LinkedInApplyAppServiceTest.cs`

**Checkpoint**: build sem avisos novos e os testes de T001 passando com o mesmo resultado.

---

## Phase 3: User Story 1 - Cada vaga compatível segue o caminho certo (Priority: P1) 🎯 MVP

**Goal**: simplificada → `AutoApply`; externa → `ManualPending`; não identificada → tentativa e, na 3ª, `ManualPending` com código próprio.

**Independent Test**: ciclo com vagas compatíveis dos três tipos; conferir status, motivo e código de cada uma.

### Implementation for User Story 1

- [X] T005 [P] [US1] Em `LinkedinBot.Infra/Constants/Selectors.cs`, acrescentar o seletor de botões e links do painel e os textos iniciais aceitos ("Candidatura simplificada", "Usar a candidatura simplificada", "Candidatar-se"). Não alterar `EasyApplyButton`, usado pela candidatura
- [X] T006 [US1] Criar `LinkedinBot.Infra/AppServices/ApplyButtonClassifier.cs` (`internal static`): recebe os pares texto e `aria-label` e devolve `ApplyKind` pela tabela "Classificação" de `plan.md`. Comparar sem diferenciar maiúsculas e com espaços normalizados (depende de T004, T005)
- [X] T007 [US1] Em `LinkedinBot.Infra/AppServices/LinkedInSearchAppService.cs`, `ScrapeJobDetailsAsync` passa a ler texto e `aria-label` dos botões e links do painel e a preencher `Kind` com o classificador, no lugar do seletor atual. Esperar até 3 s por um candidato antes de concluir `None`. Tornar as pausas substituíveis nos testes com uma propriedade `internal`, como `Pause` em `CloudBotCycleAppService`, sem mudar os valores atuais (depende de T006)
- [X] T008 [P] [US1] Em `LinkedinBot.Domain.Saas/Models/PendingReasonCode.cs`, acrescentar `UnknownApplyKind = 7`; em `Models/UserJob.cs`, a constante `REASON_APPLY_KIND_UNKNOWN`, em inglês, pedindo que o usuário confira a vaga no LinkedIn; em `LinkedinBot.DTO/Jobs/JobDtos.cs`, citar o código novo no comentário de `PendingReasonCode`
- [X] T009 [US1] Em `LinkedinBot.Domain.Saas/Models/CloudJobDecision.cs`, acrescentar `CloudJobAction.Retry = 4`; em `Services/CloudJobRoutingService.cs` e `Services/Interfaces/ICloudJobRoutingService.cs`, decidir pela tabela "Encaminhamento" de `plan.md`, valendo para vagas em `Analyzed` e `AutoApply` (depende de T004, T008)
- [X] T010 [US1] Em `LinkedinBot.Domain.Saas/Services/JobTrackingService.cs` e `Services/Interfaces/IJobTrackingService.cs`: criar `RecordUnknownApplyKindAsync(UserJob job)`, que soma 1 em `ProcessingAttempts`, mantém o status nas duas primeiras e, em `MAX_PROCESSING_ATTEMPTS`, vai para `ManualPending` com motivo e código de T008 (fora de `Analyzed` e `AutoApply`, `InvalidJobTransitionException`). `RecordDecisionAsync` passa a aceitar também `AutoApply` quando a decisão é `ManualPending` (depende de T008, T009)
- [X] T011 [US1] Em `LinkedinBot.Infra.Saas/AppServices/CloudBotCycleAppService.cs`, chamar `Decide` para vagas em `Analyzed` e `AutoApply`: `Retry` → `RecordUnknownApplyKindAsync`, sem abrir a candidatura; `Skip` → grava a decisão; `Apply` só grava a decisão se a vaga ainda está em `Analyzed`. Não mudar o tratamento de `EasyApplyResult` (depende de T010)

### Tests for User Story 1

- [X] T012 [P] [US1] Criar `LinkedinBot.Tests/Infra/AppServices/ApplyButtonClassifierTest.cs`: cada linha da tabela, texto vazio com `aria-label`, "Candidatar-se" com "candidatura simplificada" no `aria-label`, cartão de vaga semelhante ignorado, sem candidatos, maiúsculas e espaços (depende de T006)
- [X] T013 [P] [US1] Criar `LinkedinBot.Tests/Helpers/JobSearchPage.cs` (Chromium headless; responde `https://www.linkedin.com/jobs/search/` por interceptação, com cartões, painel e paginação conforme `Selectors.cs`, e aborta o resto da rede) e `LinkedinBot.Tests/Infra/AppServices/LinkedInSearchAppServiceTest.cs` com `BrowserFact`: os três tipos, só `.jobs-apply-button` → `None`, vaga encerrada → `None`, e `f_AL=true` na busca atual (depende de T007)
- [X] T014 [P] [US1] Em `LinkedinBot.Tests/Domain/Services/CloudJobRoutingServiceTest.cs`, cobrir a tabela de encaminhamento completa, incluindo incompatível de cada tipo e vaga em `AutoApply` (depende de T009)
- [X] T015 [P] [US1] Em `LinkedinBot.Tests/Domain/Services/JobTrackingServiceTest.cs`, cobrir as três tentativas, o contador compartilhado com outros erros, `AutoApply → ManualPending` com código, e as transições recusadas (depende de T010)
- [X] T016 [US1] Em `LinkedinBot.Tests/Infra/AppServices/CloudBotCycleAppServiceTest.cs`, cobrir os três tipos na mesma execução, `AutoApply` que virou externa ou não identificada sem chamada a `TryApplyAsync`, e três execuções seguidas sem identificar, com uma única análise da IA (depende de T011)
- [X] T017 [US1] 🔒 Conferir texto e `aria-label` do botão em uma vaga externa, uma simplificada e uma encerrada reais, sem candidatura, conforme `specs/009-issue-13-apply-type/quickstart.md`. Anotar o resultado nele e, se preciso, ajustar só `LinkedinBot.Infra/Constants/Selectors.cs` e as páginas de teste. Não bloqueia as fases seguintes, mas bloqueia o merge (depende de T013)

**Checkpoint**: os três tipos terminam no status certo. Entrega possível sem URL nem segunda coleta.

---

## Phase 4: User Story 2 - O usuário recebe o endereço da candidatura externa (Priority: P2)

**Goal**: a vaga externa compatível guarda e mostra `externalApplyUrl`, sem carregar o site do empregador.

**Independent Test**: processar uma vaga externa compatível e ver o endereço na listagem e no detalhe; repetir sem destino e ver `null` com o mesmo status.

### Implementation for User Story 2

- [X] T018 [P] [US2] Criar `LinkedinBot.Domain.Saas/Models/ExternalApplyUrl.cs`: classe estática com `MAX_LENGTH` 2048, `Normalize(string?)` com as regras de `data-model.md` e a verificação de host do LinkedIn (`linkedin.com`, subdomínios e `lnkd.in`), reutilizável por T022
- [X] T019 [US2] Em `LinkedinBot.Domain.Saas/Models/UserJob.cs`, acrescentar `string? ExternalApplyUrl`; em `LinkedinBot.Infra.Saas/Data/SaasDbContext.cs`, mapear `external_apply_url` com `HasMaxLength(2048)`, anulável (depende de T018)
- [X] T020 [US2] Gerar a migration `AddExternalApplyUrl` em `LinkedinBot.Infra.Saas/Data/Migrations/` com o `dotnet-ef` de T003. Revisar o SQL (só a coluna, `Down` simétrico) e confirmar que `has-pending-model-changes` não acusa nada (depende de T003, T019)
- [X] T021 [US2] Em `CloudJobDecision` (`LinkedinBot.Domain.Saas/Models/CloudJobDecision.cs`), acrescentar a propriedade opcional `ExternalApplyUrl`, fora do construtor; em `Services/JobTrackingService.cs`, `RecordDecisionAsync` grava `ExternalApplyUrl.Normalize(...)` só quando o código é `ExternalApplication` (depende de T010, T019)
- [X] T022 [US2] Criar `LinkedinBot.Infra.Interfaces/AppServices/IExternalApplyUrlAppService.cs` e `LinkedinBot.Infra.Saas/AppServices/ExternalApplyUrlAppService.cs` com o fluxo "Obtenção da URL" de `plan.md` e R2: ler o link antes de clicar; rota e evento de requisição no contexto; navegação principal reconhecida também quando `Frame` lança exceção; limite total de 15 s. No `finally`, remover rota e evento e fechar só as abas abertas aqui. Falha → `null`; cancelamento é propagado. Log só com o tipo da exceção, nunca a mensagem ou a URL. Seletores em `LinkedinBot.Infra/Constants/Selectors.cs` (depende de T005, T018)
- [X] T023 [US2] Em `LinkedinBot.Application/SaasInitializer.cs`, registrar `IExternalApplyUrlAppService` como Transient em `RegisterCloudBot()` (depende de T022)
- [X] T024 [US2] Em `LinkedinBot.Infra.Saas/AppServices/CloudBotCycleAppService.cs`, na ação `Skip`, obter a URL, respeitar o cancelamento e só então gravar a decisão com ela. Vaga incompatível nunca chama o serviço (depende de T011, T021, T022)
- [X] T025 [P] [US2] Em `LinkedinBot.DTO/Jobs/JobDtos.cs`, acrescentar `string? ExternalApplyUrl` a `UserJobInfo`; preencher em `Fill` de `LinkedinBot.Domain.Saas/Services/JobService.cs` (depende de T019)

### Tests for User Story 2

- [X] T026 [P] [US2] Criar `LinkedinBot.Tests/Domain/Models/ExternalApplyUrlTest.cs`: http e https aceitos; LinkedIn, subdomínio, `lnkd.in`, outro esquema, endereço relativo, usuário e senha, 2049 caracteres, vazio e `null` recusados; host parecido, como `notlinkedin.com`, aceito (depende de T018)
- [X] T027 [P] [US2] Criar `LinkedinBot.Tests/Infra/AppServices/ExternalApplyUrlAppServiceTest.cs` com `BrowserFact` e servidores locais: link direto e parâmetro de redirecionamento sem clique; nova aba, redirecionamento, mesma aba e aba em branco; iframe de terceiro ignorado; sem botão; tempo esgotado; cancelamento; site externo com zero requisições na navegação direta; abas fechadas e página da vaga utilizável depois; URL ausente dos logs (depende de T022)
- [X] T028 [P] [US2] Em `LinkedinBot.Tests/Infra/Data/SaasDbContextTest.cs` e `LinkedinBot.Tests/Infra/Repositories/SaasUserJobRepositoryTest.cs`, conferir nome, limite e nulidade da coluna, a gravação junto com a transição e a restauração quando a gravação falha (depende de T021)
- [X] T029 [P] [US2] Em `LinkedinBot.Tests/Domain/Services/JobTrackingServiceTest.cs` e `JobServiceTest.cs`: URL gravada só em externas, URL inválida → `null` com o mesmo status, campo na listagem e no detalhe, vaga antiga sem URL (depende de T021, T025)
- [X] T030 [US2] Em `LinkedinBot.Tests/Infra/AppServices/CloudBotCycleAppServiceTest.cs` e `CloudBotRunAppServiceTest.cs`, adaptar os construtores; cobrir URL obtida, URL `null`, incompatível sem chamada, e cancelamento durante a obtenção: a vaga fica em `Analyzed` e a execução seguinte a encaminha sem nova IA (depende de T024)
- [X] T031 [P] [US2] Em `LinkedinBot.Tests/Application/SaasInitializerCloudBotTest.cs`, conferir registro e lifetime do serviço; em `LinkedinBot.ApiTests/Controllers/JobsControllerTests.cs`, o contrato até onde der sem semear dados (depende de T023, T025). Na API não foi acrescentado teste: não há como semear vagas, e o teste de formato existente já desserializa o DTO

**Checkpoint**: vagas externas encaminhadas trazem o endereço ou `null`.

---

## Phase 5: User Story 3 - Vagas externas aparecem nas buscas do usuário (Priority: P3)

**Goal**: segunda coleta sem o filtro, com até 10 externas novas em até 3 páginas, sem afetar a primeira.

**Independent Test**: busca com vagas dos dois tipos: as simplificadas recebem as mesmas candidaturas de antes, e as externas compatíveis terminam em `ManualPending`.

### Implementation for User Story 3

- [X] T032 [P] [US3] Em `LinkedinBot.DTO/Models/CloudBrowserSettings.cs`, acrescentar `MaxExternalJobsPerRun` (10) e `MaxExternalPages` (3); recusar valores menores que 1 em `ValidateCloudBrowserSettings` de `LinkedinBot.Application/SaasInitializer.cs`; espelhar em `LinkedinBot.CloudWorker/appsettings.example.json`
- [X] T033 [US3] Em `LinkedinBot.Infra.Interfaces/AppServices/ILinkedInSearchAppService.cs` e `LinkedinBot.Infra/AppServices/LinkedInSearchAppService.cs`, criar `CollectAllKindsAsync` com a assinatura de `plan.md`: mesma busca sem `f_AL`, vagas devolvidas uma a uma, `shouldSkip` consultado antes do clique, limite de páginas e cancelamento. Compartilhar paginação e leitura com `CollectJobsAsync`, que não muda de comportamento. Sem vagas: só `Warning`, sem captura de tela nem HTML (depende de T007)
- [X] T034 [US3] Em `LinkedinBot.Infra.Saas/AppServices/CloudRunContext.cs`, expor `MaxExternalJobs`, `MaxExternalPages` e o prazo da segunda coleta; em `AppServices/CloudBotRunAppService.cs`, calcular o prazo na primeira linha de `RunAsync` (80% de `BotQueue:RunTimeoutMinutes`, via `IOptions<BotQueueSettings>` e `TimeProvider`), antes de `AcquireAsync` (R4) (depende de T032)
- [X] T035 [P] [US3] Em `LinkedinBot.Domain.Saas/Services/JobTrackingService.cs` e interface, criar `FindAsync(string jobUrl)`, com o mesmo corte de tamanho de `TrackFoundAsync`; em `Services/CloudJobRoutingService.cs` e interface, criar `BelongsToExternalPass(JobListing listing, UserJob? tracked)`: `External` sempre; `None` só se já registrada; `EasyApply` nunca (depende de T009, T010)
- [X] T036 [US3] Em `LinkedinBot.Infra.Saas/AppServices/CloudBotCycleAppService.cs`, extrair para um método comum o processamento com tratamento de erro por vaga, sem mudar o da primeira coleta. Depois dela, executar a segunda conforme `plan.md`: pular as vistas na primeira e as sem trabalho para o bot; contar só externas novas; coletar tudo antes de processar; verificar o prazo antes da coleta e antes de cada vaga; erro que não seja cancelamento → `Warning` só com o tipo, e a execução termina como `Done` (depende de T024, T033, T034, T035)

### Tests for User Story 3

- [X] T037 [P] [US3] Em `LinkedinBot.Tests/Infra/AppServices/LinkedInSearchAppServiceTest.cs`: segunda busca sem `f_AL`, limite de páginas, vaga pulada sem clique, interrupção pelo consumidor, busca vazia sem arquivos em `debug/` (depende de T013, T033)
- [X] T038 [P] [US3] Em `LinkedinBot.Tests/Application/SaasInitializerCloudBotTest.cs`, limites 0 recusados e padrões 10 e 3; em `LinkedinBot.Tests/Infra/AppServices/CloudRunContextTest.cs` e `CloudBotRunAppServiceTest.cs`, limites expostos e prazo contado antes de uma espera simulada pelo navegador com `ManualTimeProvider` (depende de T034)
- [X] T039 [P] [US3] Em `LinkedinBot.Tests/Domain/Services/CloudJobRoutingServiceTest.cs` e `JobTrackingServiceTest.cs`, cobrir `BelongsToExternalPass` e `FindAsync` (depende de T035)
- [X] T040 [US3] Em `LinkedinBot.Tests/Infra/AppServices/CloudBotCycleAppServiceTest.cs`: ordem das coletas; 10 externas pendentes no topo não impedem as novas nem geram nova IA; limite de novas; vaga deixada no meio é retomada sem contar; simplificada e `None` nova ignoradas; vaga da primeira coleta não conta duas tentativas; externas fora do limite de candidaturas; falha na segunda coleta mantém candidaturas e termina `Done`; prazo vencido antes e durante; cancelamento propagado (depende de T036)

**Checkpoint**: as três histórias completas.

---

## Phase 6: Polish & Cross-Cutting

- [X] T041 [P] Atualizar `CLAUDE.md`: três tipos, regra da não identificada, segunda coleta e prazo, captura da URL, serviço e lifetime, limites, e a mudança compatível em `LinkedInSearchAppService`
- [X] T042 [P] Atualizar `README.md`: seção "Jobs (status flow)" com `externalApplyUrl` e `UnknownApplyKind`, e a lista de configurações `CloudBrowser`
- [X] T043 Rodar build e `LinkedinBot.Tests` completos no modo econômico e comparar com T001: nenhum teste a menos, nenhum aviso novo, testes `BrowserFact` executados e não pulados. Encerrar só os processos de build iniciados aqui. Registrar em `specs/009-issue-13-apply-type/quickstart.md` (depende de T012 a T016, T026 a T031, T037 a T040)
- [X] T044 Subir a API com um Postgres descartável, aplicar as migrations e rodar `dotnet test LinkedinBot.ApiTests`; registrar o resultado em `specs/009-issue-13-apply-type/quickstart.md` (depende de T043)
- [X] T045 Revisar o diff completo contra `.specify/memory/constitution.md` e `specs/009-issue-13-apply-type/spec.md`: nada em `LinkedinBot.Console` nem `LinkedinBot.Worker`, nenhum seletor inline novo, nenhuma URL externa em log (depende de T041, T042, T043)
- [ ] T046 🔒 Execução real do Worker local e do CloudWorker, conforme `specs/009-issue-13-apply-type/quickstart.md`. **Pode enviar candidaturas de verdade**: combinar o limite antes. Se o login não chegar ao feed, parar na hora (depende de T017, T045)
- [X] T047 🔒 Commit com prefixo `fix:` citando `#13`, push de `009-issue-13-apply-type` e PR para `release/convertendo-para-saas`, incluindo `specs/009-issue-13-apply-type/`. Sem merge (depende de T045; antes do merge, T017 e T046)

---

## Dependencies & Execution Order

```text
Setup (T001–T003) → Foundational (T004) → US1 → US2 → US3 → Polish
```

- **US1** depende só da base e pode ser entregue sozinha.
- **US2** usa o encaminhamento da US1.
- **US3** depende da US1 para classificar. Vem depois da US2 porque altera o mesmo ponto do ciclo e para que as externas já cheguem com URL.
- As três alteram `CloudBotCycleAppService.cs` e `JobTrackingService.cs`; não devem ser feitas ao mesmo tempo.

### Parallel Opportunities

- **Setup**: T002 e T003.
- **US1**: T005 com T008; depois T012, T013, T014 e T015.
- **US2**: T025 com T021 ou T022; depois T026 a T029 e T031.
- **US3**: T032, T033 e T035; depois T037, T038 e T039.
- **Polish**: T041 e T042.

O paralelismo vale para a edição. Nesta máquina, builds e testes devem rodar um por vez (pouca memória).

### Exemplo: testes da US1

```text
T012  ApplyButtonClassifierTest.cs
T013  JobSearchPage.cs + LinkedInSearchAppServiceTest.cs
T014  CloudJobRoutingServiceTest.cs
T015  JobTrackingServiceTest.cs
```

## Implementation Strategy

1. **MVP**: Setup, Foundational e US1. Validar com o teste independente da US1.
2. **Incremento 2**: US2, com a URL.
3. **Incremento 3**: US3, que faz as externas chegarem ao usuário.
4. **Fechamento**: documentação, validação completa e as etapas 🔒.

A issue só está resolvida com as três histórias: sem a US3, as externas quase nunca aparecem na busca.
