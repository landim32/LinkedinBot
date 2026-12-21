# Quickstart: validar as correções da PR #36

Tudo é verificável com a suíte unitária; não há mudança de API, banco nem bot local.
Builds no modo econômico (notebook com pouca memória):

```bash
cd /home/hiram/repos/LinkedinBot-007-issue-11-status-fixes
export MSBUILDDISABLENODEREUSE=1
dotnet build LinkedinBot.sln -m:1          # 0 avisos, 0 erros
dotnet test LinkedinBot.Tests -m:1         # todos passando (535 antes + os novos)
dotnet build-server shutdown               # encerra MSBuild/VBCSCompiler ao fim
```

## Cenários (testes em `LinkedinBot.Tests`)

| # | Cenário | Esperado | Spec |
|---|---|---|---|
| 1 | Apply com sucesso e o run cancelado no mesmo instante | Vaga `Applied`, transição `AutoApply → Applied`, run termina com `OperationCanceledException` | US1-1, US1-4, FR-001–003 |
| 2 | Apply sem sucesso e o run cancelado | Vaga continua `AutoApply` (teste já existente) | US1-3, FR-004 |
| 3 | Gravação do apply falha 1×, depois funciona | Vaga `Applied` | FR-004a, SC-001a |
| 4 | Gravação do apply falha 3× | Log `Error`, vaga `AutoApply`, `ProcessingAttempts` inalterado, próxima vaga processada | FR-004a |
| 5 | `RecordDecisionAsync`/`RecordApplicationAsync`/`EnsureCanTransition` com transição proibida | `InvalidJobTransitionException` com id, from e to; vaga intacta | FR-006 |
| 6 | Transição inválida durante o ciclo | Log `Error` identificável, tentativas inalteradas, próxima vaga processada | US2-1–2, FR-007–009 |
| 7 | Transição inválida em 3 runs seguidos | Vaga não vira `Failed` | US2-3, SC-003 |
| 8 | Falha comum da vaga | Conta tentativa; `Failed` na 3ª (testes já existentes) | US2-4, FR-010 |

## Rollback documentado (#49)

1. Abrir o `README.md` → "SaaS API" → "Jobs (status flow)" → "Rolling back the job status flow migration".
2. Conferir: comando de rollback, tabela de mapeamento, o que é apagado e o backup recomendado.
3. Abrir `LinkedinBot.Infra.Saas/Data/Migrations/20261211180412_AddJobStatusFlow.cs`, método `Down`: o
   comentário avisa que é destrutivo e aponta para o README.
4. `dotnet ef migrations has-pending-model-changes --project LinkedinBot.Infra.Saas --startup-project LinkedinBot.Infra.Saas --context SaasDbContext`
   → sem mudanças pendentes.

## Verificação feita (2026-12-21)

| Teste | Resultado |
|---|---|
| `dotnet build` / `LinkedinBot.Tests` | 0 avisos, 0 erros; **543/543**. O commit da #47 sozinho: 538/538. Os testes novos da #47 e da #48 falhavam antes da correção |
| `has-pending-model-changes` (`SaasDbContext`) | Sem mudanças |
| Rollback de `AddJobStatusFlow` (Postgres descartável, 1 vaga em cada status) | Os 7 status voltaram como na tabela do README; `job_status_transitions` e as 4 colunas novas apagadas; nenhum `analyzed_at` nulo |
| `LinkedinBot.ApiTests` (API local + Postgres descartável) | **45/53**. As mesmas falhas em `7c8d175`, sem estas mudanças: 6 em `JobsControllerTests` (a API responde 400; o teste recebe 404 porque põe o `?` no caminho), `PauseAndResume` (precisão do `PausedAt`), `Resume…Delete` (406 em vez de 404) |
| Docker do SaaS (`--profile api`, projeto isolado) | Imagens da API e do CloudWorker construídas; API `Healthy` com as migrations aplicadas. O `cloudworker` não subiu: o `docker-compose.yml` tem `Password=linkedinbot` fixo nas connection strings dele (vem da `release`, não corrigido aqui) |
| Worker local no Docker (imagem de teste com trava antes do envio, fora do repositório) | Login com a sessão salva, busca, análise pela IA, dispensa de vagas e histórico no Postgres funcionaram. A IA recusou as 33 vagas analisadas; a execução com o filtro desligado foi parada antes da análise. O formulário de Easy Apply não foi exercitado; nenhuma candidatura enviada |
