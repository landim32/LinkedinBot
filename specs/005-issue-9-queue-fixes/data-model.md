# Data Model: Issue 9: correção dos 2 bugs bloqueantes da fila

Nenhuma tabela, coluna, índice ou migration nova. O que muda é só configuração derivada e estado em
memória.

## BotQueueSettings (DTO, seção `BotQueue`), sem chaves novas

| Membro novo | Tipo | Valor | Uso |
|---|---|---|---|
| `JOB_INVISIBILITY_MARGIN_MINUTES` | `const int` | `1` | Folga da reserva do job além da trava do usuário |
| `JobInvisibilityTimeout()` | `TimeSpan` | `UserLockTimeout() + 1 min` (padrão 36 min) | `InvisibilityTimeout` do storage: o job só volta à fila depois que a trava expira |
| `USER_LOCK_MARGIN_MINUTES` | `const int` | `5` | Folga da trava além do tempo máximo da run |
| `UserLockTimeout()` | `TimeSpan` | `RunTimeoutMinutes + 5 min` (padrão 35 min) | `DistributedLockTimeout` do storage |

Regras validadas na subida, em `SaasInitializer.ValidateCloudBotStorageOptions`:
- a reserva renovada (`UseSlidingInvisibilityTimeout`) está ligada;
- `InvisibilityTimeout` ≥ `JobInvisibilityTimeout()`;
- `DistributedLockTimeout` ≥ `UserLockTimeout()`.

## BotRun (`saas.bot_runs`): sem mudança de esquema

Estado no change tracker do `SaasDbContext` do dispatch:

| Operação | Sucesso | Violação de unicidade | Qualquer outra falha |
|---|---|---|---|
| `TryAddRunAsync` | `Unchanged` (gravada) | `Detached`, `BotRunId = 0`, retorna `false` | **`Detached`, `BotRunId = 0`, relança** (antes ficava `Added`) |
| `DeleteRunAsync` | removida | n/a | **`Detached`, relança** (antes ficava `Deleted`) |

Os estados da run (`Queued`, `Running`, `Retrying`, `Succeeded`, `Failed`, `DeadLetter`, `Skipped`)
não mudam.
