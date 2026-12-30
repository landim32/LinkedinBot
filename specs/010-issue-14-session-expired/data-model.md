# Data Model: Issue 14

## `LinkedInAccess` (DTO, enum)

| Valor | Significado | Guardado em `access_lost_reason` |
|---|---|---|
| `Confirmed` (0) | O bot está logado | Não |
| `SessionExpired` (1) | Sessão encerrada | Sim |
| `VerificationRequired` (2) | O LinkedIn pede verificação | Sim |
| `LoginRefused` (3) | Credenciais recusadas | Sim |
| `Unconfirmed` (4) | Não foi possível saber | Só na 3ª execução seguida |

## `BotState` / `saas.bot_states`

| Propriedade | Coluna | Tipo | Regra |
|---|---|---|---|
| `Paused`, `PausedAt` (existentes) | `paused`, `paused_at` | sem mudança | Só a pausa do usuário |
| `AccessLostAt` | `access_lost_at` | `timestamp`, anulável | Preenchida = pausado por perda de acesso |
| `AccessLostReason` | `access_lost_reason` | `integer`, anulável | Preenchida junto com `access_lost_at` |
| `UnconfirmedRuns` | `unconfirmed_runs` | `integer`, `DEFAULT 0` | Execuções seguidas sem confirmação |
| `AccessRetryAt` | `access_retry_at` | `timestamp`, anulável | Nenhuma execução começa antes dessa hora; nula = sem espera |

`IsStopped` (calculada): `Paused || AccessLostAt != null`.

Migration `AddAccessLost`, depois de `AddExternalApplyUrl`: `Up` só adiciona colunas, e as pausas existentes continuam
como pausas do usuário. `Down` remove as colunas: quem estava pausado só por perda de acesso volta a rodar.
Sem índice novo: há no máximo uma linha por usuário.

Migration `AddAccessRetryAt`, depois de `AddAccessLost`: só a coluna `access_retry_at`. `Down` a remove, e as esperas em
andamento acabam.

Sem linha em `bot_states` = em funcionamento, como hoje. Registrar uma perda ou uma execução sem confirmação cria a linha.

### Mudanças

| Evento | Pausa do usuário | Perda de acesso | `unconfirmed_runs` | `access_retry_at` |
|---|---|---|---|---|
| Acesso confirmado | - | - | 0 | Limpa |
| `Unconfirmed`, 1ª ou 2ª seguida | - | - | +1 | Agora + 30 min |
| `Unconfirmed`, 3ª seguida | - | Registra | 0 | Limpa |
| `SessionExpired`, `VerificationRequired`, `LoginRefused` | - | Registra | 0 | Limpa |
| Perda com a sessão já trocada ou removida | - | Descartada | - | - |
| Usuário pausa | Liga | - | - | - |
| Usuário retoma | Desliga | Limpa | 0 | Limpa |
| Usuário salva sessão ou credenciais | - | Limpa | 0 | Limpa |
| Cookies renovados pelo bot | - | - | - | - |
| Usuário apaga credenciais ou desconecta | - | - | - | - |

Uma perda já registrada não é registrada de novo: mantém data e motivo.

## Motivos em `bot_runs.reason`

| Constante | Texto |
|---|---|
| `REASON_SESSION_EXPIRED` | The LinkedIn session expired: reconnect LinkedIn. |
| `REASON_VERIFICATION_REQUIRED` | LinkedIn asked for a security verification: complete it in your browser and reconnect. |
| `REASON_LOGIN_REFUSED` | LinkedIn refused the stored credentials: reconnect LinkedIn. |
| `REASON_ACCESS_UNCONFIRMED` | LinkedIn access could not be confirmed. It is checked again on the next run. |
| `REASON_ACCESS_UNCONFIRMED_PAUSED` | LinkedIn access could not be confirmed in 3 runs in a row: resume the bot or reconnect LinkedIn. |

Substituem `REASON_LINKEDIN_LOGIN_FAILED`. Execuções antigas mantêm o texto já gravado.
