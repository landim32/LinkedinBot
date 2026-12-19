# Implementation Plan: Issue 10: correção dos 2 bloqueantes do isolamento do navegador por usuário

**Branch**: `006-issue-10-session-fixes` | **Date**: 2026-12-18 | **Spec**: [spec.md](spec.md)
**Input**: Feature specification from `/specs/006-issue-10-session-fixes/spec.md`

## Summary

Dois bloqueantes da revisão da PR #35:

1. **Sessão regravada no fim da run.** A run passa a guardar a *versão* da sessão (id + `UpdatedAt`) antes
   de ler os cookies. No fim, grava os cookies renovados com um `UPDATE` condicional a essa versão, num
   único comando no banco. Se o usuário desconectou, reconectou ou mudou algo, nenhuma linha é alterada e
   os cookies são descartados.
2. **Execução real do bot local.** Worker no Docker com a imagem deste branch, limite de 1 candidatura,
   sem reinício automático, e o resultado registrado na PR. O roteiro está em [quickstart.md](quickstart.md).

## Technical Context

**Language/Version**: C# / .NET 8.0
**Primary Dependencies**: EF Core 9.x (`ExecuteUpdateAsync`), Microsoft.Playwright 1.49.0, Hangfire 1.8.x. Nenhum pacote novo
**Storage**: PostgreSQL, schema `saas`, tabela `linkedin_sessions`. Sem mudança de schema nem migration
**Testing**: xUnit + Moq em `LinkedinBot.Tests` (SQLite em memória via `SaasTestDatabase`); execução real do Worker
**Target Platform**: Linux (CloudWorker e Worker em Docker)
**Project Type**: backend .NET (SaaS + bot local)
**Performance Goals**: nenhuma meta nova; 1 consulta a mais no início da run, e 1 comando no lugar de leitura + gravação no fim
**Constraints**: a alteração do usuário sempre prevalece; nada da sessão em log; contratos da API e do bot local intactos
**Scale/Scope**: 1 tipo novo, 2 métodos no serviço, 1 no repositório, 1 chamador alterado

## Constitution Check

*GATE: v3.0.2. Avaliado antes da Fase 0 e de novo depois da Fase 1, com o mesmo resultado.*

- [x] **I. Camadas**: PASS. Tipo e contratos em `Domain.Saas`, SQL em `Infra.Saas`, chamada em `Infra.Saas/AppServices`. Nenhuma referência nova.
- [x] **II. Composição**: PASS. Só métodos em serviços já registrados; o DI não muda.
- [x] **III. Configuração**: N/A. Nenhuma configuração nova.
- [x] **IV. Integração LinkedIn**: PASS. Seletores e fluxo não mudam. A sessão continua criptografada e isolada por usuário.
- [x] **V. Observabilidade**: PASS. O descarte é logado em `Information`, só com o `UserId`.
- [x] **Skills**: PASS. `dotnet-architecture` (serviço e repositório) e `dotnet-test` (testes). Autenticação não é tocada.
- [x] **Isolamento e erros**: PASS. O `UPDATE` passa pelo filtro global de `user_id`; sem `IgnoreQueryFilters`.
- [x] **Banco**: N/A. Sem tabela, coluna ou migration.
- [ ] **Testes**: PENDENTE, não é violação. Testes unitários do `qa-developer` e a execução real do Worker são entregas deste plano e condição para o merge.
- [x] **Docs**: PASS. A linha "Cloud bot cycle (#10)" do `CLAUDE.md` é atualizada no mesmo commit.

## Design

| Camada | Arquivo | Mudança |
|---|---|---|
| Domain.Saas | `Models/LinkedInSessionVersion.cs` (novo) | `record LinkedInSessionVersion(long LinkedInSessionId, DateTime UpdatedAt)` |
| Domain.Saas | `Repositories/Interfaces/ILinkedInSessionRepository.cs` | `Task<bool> TryUpdateStorageStateAsync(LinkedInSessionVersion version, string encryptedStorageState, DateTime? expiresAt, int cookieCount)` |
| Domain.Saas | `Services/Interfaces/ILinkedInSessionService.cs` | `Task<LinkedInSessionVersion?> GetVersionAsync()` e `Task<bool> TryRefreshStorageStateAsync(LinkedInSessionVersion version, Stream content, CancellationToken ct = default)` |
| Domain.Saas | `Services/LinkedInSessionService.cs` | Implementa os dois, com a mesma leitura limitada, filtro e criptografia do `SaveStorageStateAsync` |
| Infra.Saas | `Repositories/SaasLinkedInSessionRepository.cs` | `ExecuteUpdateAsync` filtrado por id e `UpdatedAt`; devolve se alterou 1 linha |
| Infra.Saas | `AppServices/CloudBotRunAppService.cs` | Lê a versão **antes** dos cookies; `KeepRefreshedSessionAsync` usa `TryRefreshStorageStateAsync` |
| Docs | `CLAUDE.md` | Linha do ciclo da nuvem |

`SaveStorageStateAsync` e os demais métodos usados pela API não mudam (FR-008). Os `catch` do
`KeepRefreshedSessionAsync` também não: a ressalva sobre erro de banco está fora do escopo (FR-011).

### Testes (FR-009)

| Arquivo em `LinkedinBot.Tests` | Casos |
|---|---|
| `Infra/Repositories/SaasLinkedInSessionRepositoryTest.cs` | sem alteração → grava só cookies, validade, contagem e `UpdatedAt`, e mantém as credenciais; sessão apagada → `false` e continua sem linha; trocada, reconectada ou com credenciais alteradas/apagadas por **outro contexto** → `false` e mantém os dados do usuário; versão de outro usuário → `false` |
| `Domain/Services/LinkedInSessionServiceTest.cs` | versão nula sem sessão; a recriptografia não muda a versão; cookies filtrados e criptografados; recusa do repositório → `false`, sem inserir; log sem conteúdo da sessão |
| `Infra/AppServices/CloudBotRunAppServiceTest.cs` | versão lida antes dos cookies e repassada no fim; recusa não muda o resultado; `SaveStorageStateAsync` nunca é chamado pela run; run falha, expirada ou pulada não grava |

Os casos do repositório usam um contexto para a run e outro para o usuário. Isso reproduz a entidade
antiga rastreada pelo EF, que um teste com contexto único não pegaria. A alteração "no momento da
gravação" é coberta pela atomicidade do comando: o usuário altera depois da leitura da versão e
imediatamente antes do `UPDATE`.

## Project Structure

### Documentation (this feature)

```text
specs/006-issue-10-session-fixes/
├── spec.md
├── plan.md
├── research.md
├── data-model.md
├── quickstart.md
├── checklists/requirements.md
└── tasks.md              # criado pelo /speckit.tasks
```

Sem `contracts/`: nenhuma interface externa muda.

### Source Code (repository root)

```text
LinkedinBot.Domain.Saas/
├── Models/LinkedInSessionVersion.cs
├── Repositories/Interfaces/ILinkedInSessionRepository.cs
└── Services/{LinkedInSessionService.cs, Interfaces/ILinkedInSessionService.cs}
LinkedinBot.Infra.Saas/
├── AppServices/CloudBotRunAppService.cs
└── Repositories/SaasLinkedInSessionRepository.cs
LinkedinBot.Tests/
├── Domain/Services/LinkedInSessionServiceTest.cs
├── Infra/AppServices/CloudBotRunAppServiceTest.cs
└── Infra/Repositories/SaasLinkedInSessionRepositoryTest.cs
CLAUDE.md
```

**Structure Decision**: a estrutura atual do repositório, sem projetos nem pastas novas.

## Ordem de entrega

1. Código do SaaS (`dotnet-developer`), testes (`qa-developer`) e `CLAUDE.md`.
2. Build sem avisos e suíte completa, em modo econômico de memória.
3. Commit, separado por escopo como o revisor pediu na PR #34.
4. Execução real do Worker nesse commit, **com autorização do usuário na hora**.
5. Push na `issue-10` e registro na PR #35, também com autorização: exige `--force-with-lease`, porque o branch foi refeito.

A correção do item 1 não toca o bot local. Se algum arquivo do bot local mudar depois do passo 4, a execução real é repetida.

## Complexity Tracking

Nenhuma violação a justificar.
