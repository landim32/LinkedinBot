# Data Model: Issue 11 – ressalvas da PR #36

**Nenhuma mudança de schema.** Tabelas, colunas, enums e migrations ficam como na PR #36. Muda só o
comportamento sobre o modelo existente.

## UserJob (`saas.user_jobs`) – sem alteração

Campos relevantes para estas correções:

| Campo | Uso aqui |
|---|---|
| `status` (`JobStatus`) | `AutoApply → Applied` passa a ser gravado mesmo com o run cancelado após o envio |
| `processing_attempts` | **Não** muda em transição inválida nem quando a gravação do apply falha 3 vezes |
| `applied_at` | Preenchido junto com `Applied` |

## JobStatusTransition (`saas.job_status_transitions`) – sem alteração

Uma linha `AutoApply → Applied` (motivo `REASON_APPLIED`) é gravada no cenário do #47.

## Regras de estado (sem mudança no `JobStatusFlow`)

```text
Found → Analyzed → Incompatible | AutoApply | ManualPending → Applied | Failed
```

| Situação no ciclo | Antes | Depois |
|---|---|---|
| Apply com sucesso + cancelamento antes da gravação | fica `AutoApply` (risco de duplicata) | `Applied`, depois o run é cancelado |
| Apply sem sucesso + cancelamento | fica `AutoApply` | igual |
| Apply sem sucesso, sem cancelamento | `ManualPending` | igual |
| Apply com sucesso + gravação falha 3× | conta tentativa (`catch` genérico) | log `Error`, fica `AutoApply`, sem tentativa |
| Transição inválida | conta tentativa; na 3ª vira `Failed` | log `Error`, status e tentativas intactos |
| Falha comum da vaga | conta tentativa; na 3ª vira `Failed` | igual |

## Tipo novo (não persistido)

### InvalidJobTransitionException (`LinkedinBot.Domain.Saas/Models/`)

| Propriedade | Tipo | Descrição |
|---|---|---|
| `UserJobId` | `long` | Vaga afetada |
| `From` | `JobStatus` | Status atual da vaga |
| `To` | `JobStatus` | Status pedido |

Deriva de `InvalidOperationException`. Mensagem: `Job {id}: invalid status change {From} → {To}.`
Sem título, empresa, URL ou qualquer dado do usuário.
