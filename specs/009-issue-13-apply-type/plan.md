# Implementation Plan: Issue 13: classificar candidatura simplificada x candidatura externa

**Branch**: `009-issue-13-apply-type` | **Date**: 2026-12-22, revisado em 2026-12-23 (base: release `9108158`, com a #12) | **Spec**: [spec.md](spec.md)
**Input**: Feature specification from `/specs/009-issue-13-apply-type/spec.md`

## Summary

Hoje a busca só traz vagas de candidatura simplificada e trata como externa qualquer vaga sem o botão
esperado. O plano:

1. **Classificação**: `JobListing` ganha `Kind` (`EasyApply`, `External` ou `None`), decidido pelo texto do botão.
2. **Encaminhamento**: `CloudJobRoutingService` decide os três casos; "não identificada" conta tentativa e, na 3ª, vai para `ManualPending`.
3. **URL**: um serviço novo, só da nuvem, obtém o endereço externo sem carregar o site; ele é guardado em `user_jobs` e mostrado em `GET /api/jobs` e `GET /api/jobs/{id}`.
4. **Segunda coleta**: depois das simplificadas, o ciclo busca sem o filtro e processa até 10 externas novas, em até 3 páginas.

## Technical Context

**Language/Version**: C# / .NET 8.0
**Primary Dependencies**: EF Core 9.x, Microsoft.Playwright 1.49.0. Nenhum pacote novo
**Storage**: PostgreSQL, schema `saas`: 1 coluna e 1 migration (`AddExternalApplyUrl`). Bancos do bot local não mudam
**Testing**: xUnit + Moq em `LinkedinBot.Tests`; páginas HTML locais no Chromium do Playwright, puladas se ele não estiver instalado; `LinkedinBot.ApiTests` para o contrato
**Target Platform**: Linux (Api e CloudWorker em Docker)
**Project Type**: backend .NET (camada SaaS), com mudanças em um serviço compartilhado com o bot local
**Performance Goals**: a segunda coleta não começa novas vagas depois de 80% de `BotQueue:RunTimeoutMinutes`, contados desde o início da execução; até 15 s por URL
**Constraints**: nada enviado a sites externos; URL fora dos logs; bot local com o mesmo filtro e sem candidaturas externas
**Scale/Scope**: até 10 externas novas e 3 páginas por execução; 2 endpoints existentes ganham 1 campo

## Constitution Check

*GATE: v3.0.2. Avaliado antes da Fase 0 e de novo depois da Fase 1, com o mesmo resultado.*

- [x] **I. Camadas**: PASS. `ApplyKind` em `DTO`, contratos em `Infra.Interfaces`, leitura do botão em `Infra`, regras em `Domain.Saas`, URL e EF em `Infra.Saas`. O bot local não referencia o SaaS.
- [x] **II. Composição**: PASS. Um serviço novo (`ExternalApplyUrlAppService`), registrado como Transient em `RegisterCloudBot()`, como os demais AppServices do LinkedIn.
- [x] **III. Configuração**: PASS. `MaxExternalJobsPerRun` e `MaxExternalPages` em `CloudBrowserSettings`, validados na subida e espelhados no `.example`.
- [x] **IV. Integração LinkedIn**: PASS. Seletores e textos só em `Selectors.cs`; classificação pelo **texto** do botão, nunca só por `.jobs-apply-button`. O fluxo degrada (sem URL, a vaga segue). Nada é enviado a sites externos.
- [x] **V. Observabilidade**: PASS. Logs novos só com `UserJobId`, contagens e tipo da exceção. A mensagem do Playwright não é logada, porque pode conter a URL.
- [x] **Skills**: PASS. `dotnet-architecture`, `dotnet-test` e `dotnet-test-api`. Sem entidade nova nem autenticação.
- [x] **Isolamento e erros**: PASS. A coluna fica em `user_jobs`, que já tem `user_id` e filtro global; vaga de outro usuário continua 404. Motivos são textos fixos.
- [x] **Banco**: PASS. `external_apply_url varchar(2048)` anulável, com migration no único provider afetado.
- [ ] **Testes**: PENDENTE, não é violação. Testes do `qa-developer` são entrega deste plano. Como `LinkedInSearchAppService` é do bot local, falta também uma execução real do host antes do merge (ver [quickstart.md](quickstart.md)).
- [x] **Docs**: PASS. `CLAUDE.md` e `README.md` no mesmo trabalho.

## Design

| Camada | Arquivo | Mudança |
|---|---|---|
| DTO | `Models/JobListing.cs` | `ApplyKind` e `Kind`; `IsEasyApply` passa a ser calculado |
| DTO | `Models/CloudBrowserSettings.cs` | `MaxExternalJobsPerRun` (10) e `MaxExternalPages` (3) |
| DTO | `Jobs/JobDtos.cs` | `ExternalApplyUrl` em `UserJobInfo`; código novo na descrição de `PendingReasonCode` |
| Infra.Interfaces | `ILinkedInSearchAppService.cs` | + `CollectAllKindsAsync` (ver abaixo) |
| Infra.Interfaces | `IExternalApplyUrlAppService.cs` (novo) | `Task<string?> GetApplyUrlAsync(IPage page, JobListing job, CancellationToken ct)` |
| Infra | `Constants/Selectors.cs` | Botões de candidatura do painel; textos da simplificada e da externa |
| Infra | `AppServices/ApplyButtonClassifier.cs` (novo, `internal static`) | Texto e `aria-label` dos botões → `ApplyKind` |
| Infra | `AppServices/LinkedInSearchAppService.cs` | Usa o classificador; paginação comum às duas coletas; pausas substituíveis nos testes, como no ciclo |
| Domain.Saas | `Models/ExternalApplyUrl.cs` (novo) | Regra do FR-010: valida o endereço ou devolve `null` |
| Domain.Saas | `Models/UserJob.cs` | `ExternalApplyUrl` e `REASON_APPLY_KIND_UNKNOWN` |
| Domain.Saas | `Models/PendingReasonCode.cs` | + `UnknownApplyKind = 7` |
| Domain.Saas | `Models/CloudJobDecision.cs` | Ação `Retry`; propriedade opcional `ExternalApplyUrl` |
| Domain.Saas | `Services/CloudJobRoutingService.cs` + interface | Decide os três tipos; `BelongsToExternalPass` |
| Domain.Saas | `Services/JobTrackingService.cs` + interface | `FindAsync`; `RecordUnknownApplyKindAsync`; a decisão aceita `AutoApply → ManualPending` e grava código e URL |
| Domain.Saas | `Services/JobService.cs` | Preenche o campo novo |
| Infra.Saas | `AppServices/ExternalApplyUrlAppService.cs` (novo) | Obtém a URL (ver abaixo) |
| Infra.Saas | `AppServices/CloudRunContext.cs` | Expõe os dois limites novos e o prazo da segunda coleta |
| Infra.Saas | `AppServices/CloudBotRunAppService.cs` | Calcula o prazo ao iniciar, antes de esperar por um navegador livre |
| Infra.Saas | `AppServices/CloudBotCycleAppService.cs` | Segunda coleta; encaminhamento dos três tipos; o tratamento de erro por vaga passa a ser um método comum às duas coletas |
| Infra.Saas | `Data/SaasDbContext.cs` + migration `AddExternalApplyUrl` | Ver [data-model.md](data-model.md) |
| Application | `SaasInitializer.cs` | Registro do serviço e validação dos limites |
| CloudWorker | `appsettings.example.json` | Os dois limites novos (`devops-engineer`) |
| Docs | `CLAUDE.md`, `README.md` | Classificação, segunda coleta, campo e configuração |

`Console` e `Worker` não mudam.

### Classificação

São candidatos os botões e links do painel cujo texto ou `aria-label` **começa** com "Candidatura simplificada",
"Usar a candidatura simplificada" ou "Candidatar-se". Exigir o começo evita confundir com os cartões de vagas
semelhantes, que trazem "Candidatura simplificada" como selo no meio do texto.

| Candidatos | `Kind` |
|---|---|
| Algum contém "candidatura simplificada" no texto ou no `aria-label` | `EasyApply` |
| Há candidatos, e nenhum contém | `External` |
| Nenhum | `None` |

### Encaminhamento (`Decide`)

Vale para vagas em `Analyzed` e em `AutoApply`, com a vaga como foi vista nesta execução:

| Compatível | `Kind` | Ação | Resultado |
|---|---|---|---|
| Não | qualquer | `Dismiss` | `Incompatible` |
| Sim | `EasyApply` | `Apply` | `AutoApply` e candidatura |
| Sim | `External` | `Skip` | `ManualPending`, código `ExternalApplication`, com a URL se obtida |
| Sim | `None` | `Retry` | 1ª e 2ª vez: mesmo status, conta tentativa; 3ª: `ManualPending`, código `UnknownApplyKind`, `REASON_APPLY_KIND_UNKNOWN` |

Em `Skip`, a URL é obtida **antes** de gravar. Se a execução for cancelada nesse meio, a vaga continua como
estava e a próxima execução a retoma sem nova análise da IA.

O resultado da candidatura (`EasyApplyResult`, da #12) e seus motivos não mudam.

### Obtenção da URL

```text
abrir a página da vaga → localizar o botão externo
1. o link já traz o destino (direto ou no parâmetro de redirecionamento do LinkedIn)? usar
2. senão, clicar e capturar a primeira navegação principal para fora do LinkedIn:
   - navegação direta: é abortada, e o site não recebe nada
   - redirecionada pelo LinkedIn: o endereço é lido do evento, e a página é fechada
   - aviso de segurança do LinkedIn: "Continuar candidatura"
sempre: remover a interceptação e fechar as abas abertas; até 15 s; falha → null
```

### Segunda coleta

```csharp
IAsyncEnumerable<JobListing> CollectAllKindsAsync(
    IPage page, int maxPages, Func<string, Task<bool>> shouldSkip, CancellationToken cancellationToken);
```

```text
primeira coleta e processamento: como hoje
se o prazo não passou (80% do limite, contados desde o início da execução):
    para cada vaga da busca sem o filtro, até MaxExternalPages:
        pular sem clicar: vista na primeira coleta, ou registrada e sem trabalho para o bot
        aceitar: External, ou None já registrada (BelongsToExternalPass)
        parar ao juntar MaxExternalJobsPerRun externas novas
    registrar e processar cada uma, enquanto houver tempo
erro que não seja cancelamento → Warning; a execução termina como concluída
```

A coleta termina antes do processamento, porque processar muda a página. Vagas já vistas na primeira coleta
são puladas para que uma falha não conte duas tentativas na mesma execução.

Se a segunda busca não mostrar nenhuma vaga, o bot só registra um aviso no log. Ele não salva a captura de tela
e o HTML que a primeira coleta salva hoje, porque a página é da conta do usuário.

### Testes (FR-018)

| Arquivo | Cobertura |
|---|---|
| `Tests/Infra/AppServices/ApplyButtonClassifierTest.cs` (novo) | Cada linha da tabela; só a classe comum → `None`; cartão de vaga semelhante ignorado; maiúsculas e espaços |
| `Tests/Infra/AppServices/LinkedInSearchAppServiceTest.cs` (novo) | Páginas locais servidas no endereço do LinkedIn por interceptação, sem rede: os três tipos; filtro presente na primeira coleta e ausente na segunda; limite de páginas; vaga pulada não recebe clique; segunda busca vazia não grava arquivos |
| `Tests/Infra/AppServices/ExternalApplyUrlAppServiceTest.cs` (novo) | Link direto, parâmetro, nova aba, redirecionamento, mesma aba; iframe de terceiro ignorado; tempo esgotado; abas fechadas; URL ausente dos logs |
| `Tests/Domain/Models/ExternalApplyUrlTest.cs` (novo) | http/https, LinkedIn, `lnkd.in`, usuário e senha no endereço, tamanho, texto inválido |
| `Tests/Domain/Services/*` | Tabela de encaminhamento; 3 tentativas; contador compartilhado; `AutoApply → ManualPending`; campo na API; vaga antiga sem URL |
| `Tests/Helpers/` | `BrowserFact` (da #12) reaproveitado; página local nova para a busca e a candidatura externa |
| `Tests/Infra/AppServices/CloudBotCycleAppServiceTest.cs` | Ordem das coletas; limites; conhecidas sem nova IA; cancelamento durante a URL; falha na segunda coleta e prazo vencido antes e durante ela |
| `Tests/Infra/AppServices/CloudBotRunAppServiceTest.cs`, `CloudRunContextTest.cs` | Prazo contado antes da espera pelo navegador; limites novos |
| Testes que usam `IsEasyApply = ...` (`CloudJobRoutingServiceTest`, `CloudBotCycleAppServiceTest`, `LinkedInApplyAppServiceTest`) | Passam a usar `Kind` |
| `Tests/Application/*`, `Tests/Infra/Data`, `Tests/Infra/Repositories` | Validação dos limites, registro do serviço, coluna e gravação |
| `ApiTests/Controllers/JobsControllerTests.cs` | Campo no contrato, até onde der sem semear dados |

## Project Structure

### Documentation (this feature)

```text
specs/009-issue-13-apply-type/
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
LinkedinBot.Domain.Saas/       Models/, Services/
LinkedinBot.Infra.Saas/        AppServices/, Data/ (+ Migrations/)
LinkedinBot.Application/       SaasInitializer.cs
LinkedinBot.CloudWorker/       appsettings.example.json
LinkedinBot.Tests/             Application/, Domain/, Infra/, Helpers/
LinkedinBot.ApiTests/          Controllers/
```

**Structure Decision**: a estrutura atual do repositório; nenhum projeto novo.

## Riscos

| Risco | Tratamento |
|---|---|
| O botão externo no layout atual do LinkedIn não foi visto; "Candidatar-se" vem do código da `main` | Conferir numa página real antes de fechar os seletores. Se o texto não bater, a vaga fica `None`, nunca externa por engano |
| Conflito com a `main`, que tem outro `ApplyKind` | Mesmos nomes de tipo e valores da `main` |

## Complexity Tracking

Nenhuma violação da constitution a justificar.
