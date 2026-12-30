# Quickstart: validar a issue 14

Na raiz do worktree, com builds no modo econômico:

```bash
export MSBUILDDISABLENODEREUSE=1
dotnet build -m:1
dotnet test LinkedinBot.Tests -m:1
dotnet ef migrations has-pending-model-changes --project LinkedinBot.Infra.Saas --startup-project LinkedinBot.Infra.Saas --context SaasDbContext
dotnet build-server shutdown
```

Os testes com páginas usam o Chromium do Playwright, com o LinkedIn imitado localmente e sem rede.

## Conferir com Postgres

1. Subir um Postgres descartável e a API; rodar `LinkedinBot.ApiTests`.
2. Preencher `access_lost_at` e `access_lost_reason` de um usuário de teste direto no banco. `GET /api/bot` mostra `accessLost`.
3. Salvar uma sessão: `accessLost` volta a `null`. Repetir com `paused = true`: a pausa do usuário continua.
4. Repetir o teste de corrida do R4 no Postgres, porque o SQLite dos testes não trava linhas do mesmo jeito.

## Conferir no LinkedIn real (combinar antes com o usuário)

1. **Sem risco de candidatura**: abrir `/feed` e uma vaga num navegador sem login e anotar endereço final e cookies.
2. **Sessão expirada**: guardar no bot uma sessão de teste, encerrá-la no navegador e esperar a execução.
3. **Bot local**: a constitution exige uma execução real, porque a busca e o login compartilhados mudam. Ela **pode enviar candidaturas**.
4. Não provocar senha errada nem verificação sem aval: podem restringir a conta. Se o login não chegar ao feed, parar na hora e analisar.

## Resultados

| Verificação | Resultado |
|---|---|
| Referência antes da mudança (2026-12-28) | build 0 avisos, 0 erros; 677 testes, 0 pulados |
| Build e `LinkedinBot.Tests` depois | 0 avisos, 0 erros; 765 testes, 0 falhas, 0 pulados (inclui os de navegador) |
| `has-pending-model-changes` | sem mudanças pendentes |
| `LinkedinBot.ApiTests` com Postgres descartável | 55 passaram |
| `accessLost` gravado direto no banco | aparece no `GET /api/bot`; some ao salvar sessão (com `paused` mantido) e ao retomar |
| Corrida do R4 no Postgres, 300 repetições (teste temporário, não versionado) | 191 gravadas e depois limpas, 109 descartadas; nenhuma perda ficou presa |
| LinkedIn real, Worker local | **não feitos** (T055 e T057) |

Os resultados acima são anteriores às correções da revisão do PR #66 (T059, migration `AddAccessRetryAt`).
Depois delas (T060, 2026-12-29): build com 0 avisos e 0 erros; 789 testes unitários e 55 de API com Postgres
descartável, 0 falhas; sem mudanças de modelo pendentes; `resume` limpa `access_retry_at` no Postgres. A corrida do R4
não foi repetida.
