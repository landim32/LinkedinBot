# Implementation Plan: Issue 14: detectar sessão do LinkedIn expirada e notificar

**Branch**: `010-issue-14-session-expired` | **Date**: 2026-12-28 (base: `c49b365`, issue #13, PR #65) | **Spec**: [spec.md](spec.md)
**Input**: Feature specification from `/specs/010-issue-14-session-expired/spec.md`

## Summary

Hoje toda falha de login na nuvem vira o mesmo motivo genérico, a queda no meio da execução não é percebida e o bot
tenta de novo a cada intervalo. O plano:

1. **Detecção**: um login próprio da nuvem, com resultado tipado, e um observador que encerra a execução quando a sessão cai.
2. **Pausa**: `bot_states` guarda a perda de acesso separada da pausa do usuário; dispatcher e execução respeitam as duas.
3. **Reconexão**: salvar sessão ou credenciais limpa a perda; retomar limpa as duas pausas.
4. **Aviso**: `accessLost` em `GET /api/bot`. Sem e-mail (removido do escopo em 2026-12-28).

## Technical Context

**Language/Version**: C# / .NET 8.0
**Primary Dependencies**: EF Core 9.x, Hangfire 1.8.x, Microsoft.Playwright 1.49.0. Nenhum pacote nem serviço externo novo.
**Storage**: PostgreSQL, schema `saas`: 4 colunas em `bot_states`, 2 migrations (`AddAccessLost` e `AddAccessRetryAt`). Bancos do bot local não mudam
**Testing**: xUnit + Moq em `LinkedinBot.Tests`; LinkedIn imitado no Chromium do Playwright; `LinkedinBot.ApiTests` para o contrato
**Target Platform**: Linux (Api e CloudWorker em Docker)
**Project Type**: backend .NET (camada SaaS), com mudanças em serviços compartilhados com o bot local
**Performance Goals**: buscas de volta em até 2 min após reconectar; espera de até 15 s após enviar o login
**Constraints**: uma tentativa de login por execução; nada sensível em logs e avisos; bot local sem mudança de comportamento
**Scale/Scope**: 3 endpoints ganham 1 campo; 1 job recorrente e 1 job por usuário novos

## Constitution Check

*GATE: v3.0.2. Avaliado antes da Fase 0 e de novo depois da Fase 1, com o mesmo resultado.*

- [x] **I. Camadas**: PASS. Enum e DTOs em `DTO`, sem pacotes; contratos em `Infra.Interfaces`; regras em `Domain.Saas`; login em `Infra`; EF em `Infra.Saas`. O bot local não referencia o SaaS.
- [x] **II. Composição**: PASS. Registros só em `SaasInitializer` (serviço de acesso Scoped). `AccessWatch` é um objeto da execução, não um serviço.
- [x] **III. Configuração**: PASS. Nenhuma configuração nova.
- [x] **IV. Integração LinkedIn**: PASS. Caminhos e textos novos em `Selectors.cs`. O fluxo degrada: na dúvida, "não confirmado".
- [x] **V. Observabilidade**: PASS. Logs com `UserId`, motivo, status HTTP e código `MS#####`. `LogSafe` tira endereços de verificação das exceções.
- [x] **Skills**: PASS. `dotnet-architecture`, `dotnet-test`, `dotnet-test-api`.
- [x] **Isolamento e erros**: PASS. `bot_states` já tem `user_id` e filtro. Motivos são textos fixos.
- [x] **Banco**: PASS. snake_case, enums `integer`, `timestamp` sem fuso; migration no único provider afetado.
- [ ] **Testes**: PENDENTE, não é violação. Os testes são entrega deste plano. Falta uma execução real do bot local antes do merge, porque a busca e o login compartilhados mudam.
- [x] **Docs**: PASS. `CLAUDE.md` e `README.md` no mesmo trabalho.

## Design

| Camada | Arquivo | Mudança |
|---|---|---|
| DTO | `Models/LinkedInAccess.cs` (novo) | Enum do [data-model.md](data-model.md) |
| DTO | `Bot/BotDtos.cs` | `AccessLost` em `BotStatusInfo` |
| Infra.Interfaces | `ILinkedInAuthAppService.cs` | + `Task<LinkedInAccess> TryLogInAsync(IPage page, CancellationToken ct)` |
| Infra | `Constants/Selectors.cs` | Caminhos de login e verificação; texto de erro do login |
| Infra | `AppServices/LinkedInPageClassifier.cs` (novo, `public static`) | Endereço → feed, login, verificação ou outra |
| Infra | `AppServices/LinkedInAuthAppService.cs` | `TryLogInAsync`; o preenchimento do formulário ganha a opção de não salvar telas |
| Infra | `AppServices/LogSafe.cs` (novo, `public static`) | Remove query, fragmento e tudo abaixo de `/checkpoint/` de endereços do LinkedIn nas exceções |
| Infra | `AppServices/LinkedInSearchAppService.cs`, `LinkedInApplyAppService.cs` | `LogSafe` ao registrar exceções; na busca, endereço sem query e respeito a `SaveDiagnostics` |
| Domain.Saas | `Models/BotState.cs`, `Models/BotRun.cs` | Campos e motivos |
| Domain.Saas | `Repositories/Interfaces/IBotStateRepository.cs` | `TryRecordAccessLostAsync`, `RecordUnconfirmedAsync`, `ResetUnconfirmedAsync`, `ClearAccessLostAsync` |
| Domain.Saas | `Services/LinkedInAccessService.cs` + interface (novo) | Recebe o resultado e a versão da sessão; decide contar (com espera de 30 min até a próxima execução), pausar ou descartar; devolve o motivo da execução |
| Domain.Saas | `Services/BotService.cs` | `AccessLost` na situação; retomar limpa as duas pausas |
| Domain.Saas | `Services/BotRunService.cs` | Também pula a execução com perda registrada, com o motivo específico |
| Domain.Saas | `Services/LinkedInSessionService.cs` | Salvar sessão ou credenciais limpa a perda, depois de gravar |
| Infra.Saas | `AppServices/AccessWatch.cs` (novo, `internal`) | Observa a página e confere o acesso |
| Infra.Saas | `AppServices/CloudBotCycleAppService.cs` | Login novo, conferências e parada (ver abaixo) |
| Infra.Saas | `AppServices/CloudBotRunAppService.cs` | Informa o resultado a `ILinkedInAccessService`, com a versão da sessão |
| Infra.Saas | `Repositories/SaasBotStateRepository.cs`, `SaasBotQueueStoreRepository.cs` | Operações acima; `UpdateAsync` grava só o que mudou; `ListDueAsync` exclui quem perdeu o acesso ou está na espera (`access_retry_at`) |
| Infra.Saas | `Data/SaasDbContext.cs` + migrations `AddAccessLost` e `AddAccessRetryAt` | Colunas |
| Application | `SaasInitializer.cs` | Registros (inclui `IUserRepository` no CloudWorker), validação e job recorrente |
| CloudWorker | `Program.cs` | `Warning` sem token; agenda o job novo |
| CloudWorker | `appsettings.example.json`, `docker-compose.yml`, `.env.example` | Seções e variáveis novas (`devops-engineer`) |
| Docs | `CLAUDE.md`, `README.md` | Perda de acesso |

`Console` e `Worker` não mudam. `EnsureLoggedInAsync` também não.

### Login (`TryLogInAsync`)

```text
abrir /feed → acesso confirmado, verificação ou não confirmado: devolver
login ou li_at ausente:
    sem credenciais → SessionExpired
    com credenciais → apagar só o cookie li_at, abrir /login, preencher e enviar UMA vez, esperar até 15 s:
        feed → Confirmed | verificação → VerificationRequired | erro visível do formulário → LoginRefused
        formulário não aparece → VerificationRequired se a página for de verificação; senão, Unconfirmed
        navegação durante a leitura → continuar esperando
        tempo esgotado em /checkpoint/lg/login-submit, sem resposta 429/5xx → LoginRefused
        outro caso, tempo esgotado ou resposta 429/5xx → Unconfirmed
```

O cancelamento da execução é conferido antes de usar o resultado: contexto fechado nunca vira perda de acesso.

### Durante a execução

`AccessWatch` começa depois do acesso confirmado. O ciclo pergunta a ele se o acesso foi perdido:

| Momento | Se o acesso caiu |
|---|---|
| Depois da coleta das simplificadas, com ou sem erro | Para antes de registrar as vagas coletadas |
| Antes de cada vaga e antes de concluir a execução | Para; as vagas restantes mantêm o status |
| Antes de registrar "tipo não identificado" e depois de obter a URL externa | Para sem gravar a decisão |
| Depois de abrir a vaga, antes da candidatura | Para; a vaga continua em `AutoApply` |
| Depois da candidatura: enviada ou sem confirmação | Grava o resultado primeiro, como hoje, e então para |
| Depois da candidatura: outro resultado | Para sem gravar nem contar tentativa |
| No tratamento de erro de uma vaga | Para em vez de contar a tentativa |
| Na coleta das externas, com ou sem erro, e antes de cada uma | Para; é a única falha dessa coleta que encerra a execução |

A parada usa uma exceção interna (`LinkedInAccessLostException`), que os tratamentos de erro por vaga e da segunda
coleta deixam passar. `RunAsync` a converte em resultado, então a fila não repete a execução. Os cookies não são guardados.

### Registro da perda

```text
transação:
    UPDATE linkedin_sessions SET updated_at = updated_at WHERE id e updated_at = versão da execução
    0 linhas → descartar (o usuário já trocou ou removeu a sessão)
    criar ou atualizar bot_states: perda, motivo, unconfirmed_runs = 0
```

Se a linha de `bot_states` for criada ao mesmo tempo por outra requisição, a transação é refeita uma vez. "Não
confirmado" usa a mesma transação para contar e gravar a espera (`access_retry_at`) e, na 3ª vez, registrar a perda. Se gravar a pausa falhar, a execução
falha e a fila a repete, como em qualquer erro de banco.

### Testes (FR-022)

| Arquivo | Cobertura |
|---|---|
| `Tests/Infra/AppServices/LinkedInPageClassifierTest.cs`, `LogSafeTest.cs` (novos) | Cada caminho; outros domínios; query removida; exceção intacta sem endereço |
| `Tests/Infra/AppServices/LinkedInAuthAppServiceTest.cs` (novo) + `Helpers/LinkedInLoginPage.cs` | Cada resultado do login; um só envio; sem captura de tela; `li_at` removido e demais cookies mantidos |
| `Tests/Infra/AppServices/AccessWatchTest.cs` (novo) | Redirecionamento fecha a página e solta a chamada pendente; iframe ignorado; página pública sem `li_at` |
| `Tests/Infra/AppServices/CloudBotCycleAppServiceTest.cs` | Cada linha da tabela "Durante a execução"; sem tentativa contada; candidatura enviada é gravada |
| `Tests/Infra/AppServices/CloudBotRunAppServiceTest.cs` | Resultado e versão informados; cookies não guardados; cancelamento não vira perda |
| `Tests/Infra/AppServices/LinkedInSearchAppServiceTest.cs` | Sem arquivos com `SaveDiagnostics=false`; endereço sem query no log |
| `Tests/Domain/Services/LinkedInAccessServiceTest.cs` (novo) | Contagem até 3; motivo de cada acesso |
| `Tests/Domain/Services/BotServiceTest.cs`, `BotRunServiceTest.cs`, `LinkedInSessionServiceTest.cs` | Tabela de mudanças do data-model; renovação de cookies não limpa |
| `Tests/Infra/Repositories/*`, `Infra/Data`, `Infra/Jobs`, `Application/*` | Transação e versão trocada; pausa do usuário não apaga a perda; filtros; colunas; configuração inválida |
| `ApiTests/Controllers/BotControllerTests.cs` | `accessLost` nulo no contrato; pausar e retomar como antes |

## Project Structure

### Documentation (this feature)

```text
specs/010-issue-14-session-expired/
├── spec.md
├── plan.md
├── research.md
├── data-model.md
├── quickstart.md
├── contracts/bot-api.md
├── checklists/requirements.md
└── tasks.md             # criado por /speckit.tasks
```

### Source Code (repository root)

```text
LinkedinBot.DTO/               Models/, Bot/, Exceptions/
LinkedinBot.Infra.Interfaces/  AppServices/
LinkedinBot.Infra/             AppServices/, Constants/
LinkedinBot.Domain.Saas/       Models/, Repositories/Interfaces/, Services/
LinkedinBot.Infra.Saas/        AppServices/, Data/ (+ Migrations/), Jobs/, Repositories/
LinkedinBot.Application/       SaasInitializer.cs
LinkedinBot.CloudWorker/       Program.cs, appsettings.example.json
LinkedinBot.Tests/             Application/, Domain/, Infra/, Helpers/
LinkedinBot.ApiTests/          Controllers/
```

**Structure Decision**: a estrutura atual do repositório; nenhum projeto novo.

## Riscos

| Risco | Tratamento |
|---|---|
| Sinais do LinkedIn (caminhos, `li_at`, erro de senha) não conferidos na página real | Na dúvida, "não confirmado", que pausa só na 3ª vez. Ajuste só em `Selectors.cs` |
| Uma mudança do LinkedIn deixa muitos usuários "não confirmados" e para muitos bots | Motivo próprio e texto que orienta só a retomar; o operador vê o volume nos logs |
| O PR #65 mudar na revisão | Os dois mexem no ciclo: atualizar este branch antes do PR |

## Complexity Tracking

Nenhuma violação da constitution a justificar.
