# Quickstart: validar a issue 13

Na raiz do worktree, com builds no modo econômico:

```bash
export MSBUILDDISABLENODEREUSE=1
dotnet build -m:1
dotnet test LinkedinBot.Tests -m:1
dotnet ef migrations has-pending-model-changes --project LinkedinBot.Infra.Saas --startup-project LinkedinBot.Infra.Saas --context SaasDbContext
dotnet build-server shutdown
```

Os testes com páginas HTML usam o Chromium do Playwright e aparecem como pulados se ele não estiver instalado.

## Conferir no LinkedIn real (antes do merge)

Nenhuma candidatura é necessária para conferir os seletores.

1. Abrir uma vaga externa, uma simplificada e uma encerrada, e anotar texto e `aria-label` do botão de cada uma.
2. Comparar com `Selectors.cs` e ajustar só ali, se preciso.
3. Rodar o bot local (`dotnet run --project LinkedinBot.Worker`), exigência da constitution para mudanças na busca. Esta etapa **pode enviar candidaturas**: combinar antes com o usuário.
4. Se o login não chegar ao feed, parar o Worker na hora e analisar.

## Conferir na nuvem

1. Subir a API e o CloudWorker com o perfil `api` do docker compose (o `.env` precisa de `POSTGRES_PASSWORD`).
2. Esperar uma execução de uma busca com vagas dos dois tipos.
3. `GET /api/jobs?status=ManualPending`: as externas trazem `externalApplyUrl`.
4. Rodar outra vez: as pendentes não são analisadas de novo.
5. Conferir que nenhuma URL externa aparece nos logs do CloudWorker.

## Resultados (2026-12-23)

| Verificação | Resultado |
|---|---|
| Base, antes da mudança (T001) | build com 0 avisos; `LinkedinBot.Tests` 577 aprovados, 0 falhas, 0 pulados |
| Depois da mudança (T043) | build com 0 avisos; `LinkedinBot.Tests` 677 aprovados, 0 falhas, 0 pulados (os `BrowserFact` rodaram) |
| API com Postgres descartável (T044) | migrations aplicadas (`external_apply_url varchar(2048)`); `LinkedinBot.ApiTests` 55 aprovados, 0 falhas |
| Botões no LinkedIn real (T017) | conferidos, sem candidatura; `Selectors.cs` não precisou mudar (tabela abaixo) |
| Execução real do bot (T046) | não executado |

Botões lidos no LinkedIn real (Firefox, pt-BR):

| Vaga | Elemento | Texto | `aria-label` | Tipo |
|---|---|---|---|---|
| Externa (14 no painel da busca, 1 na página da vaga) | `<a target="_blank">` para `/safety/go/?url=...` | `Candidatar-se` | `Candidatar-se no site da empresa` | `External` |
| Simplificada (3 no painel, 1 na página da vaga) | `<button>` | `Candidatura simplificada` | `Usar a candidatura simplificada para esta vaga` | `EasyApply` |
| Encerrada (1, só na página da vaga) | nenhum botão de candidatura | - | - | `None` (pela regra) |

Texto e `aria-label` anotados em 3 externas do painel e na página da vaga; nas demais, só o tipo lido pelo bot.
Em 2 externas conferidas, o parâmetro `url` do link é aceito por `ExternalApplyUrl.Normalize`: o endereço sai do
próprio link, sem clique. A captura por clique não foi exercitada no LinkedIn real.
