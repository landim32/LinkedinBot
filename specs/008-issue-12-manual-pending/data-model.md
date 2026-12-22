# Data Model: Issue 12

Migration `AddManualPendingDetails` (schema `saas`). Só acrescenta; as linhas existentes não mudam.
Desfazer a migration apaga os códigos e as perguntas guardados, mas não o status nem o motivo.

## `user_jobs` (`UserJob`): colunas novas

| Coluna | Tipo | Propriedade | Regra |
|---|---|---|---|
| `pending_reason_code` | `integer NULL` | `PendingReasonCode?` | Preenchida ao ir para `ManualPending` pelo bot na nuvem |
| `pending_step` | `integer NULL` | `int?` | A partir de 1; só em `UnrecognizedStep`, `AnswersRejected` e `StepLimitReached` |
| `discard_unconfirmed` | `boolean NOT NULL DEFAULT false` | `bool` | `true` quando pode haver rascunho no LinkedIn |

Os valores são mantidos quando a vaga vai de `ManualPending` para `Applied`.

## `PendingReasonCode`

| Valor | Nome | Motivo (texto fixo) |
|---|---|---|
| 1 | `ExternalApplication` | `Not an Easy Apply job: external applications are sent by the user.` (atual) |
| 2 | `UnrecognizedStep` | `The bot did not recognize step {n} of the Easy Apply form: apply manually.` |
| 3 | `AnswersRejected` | `The Easy Apply form did not accept the bot's answers at step {n}: apply manually.` |
| 4 | `StepLimitReached` | `The Easy Apply form has more steps than the bot's limit (stopped at step {n}): apply manually.` |
| 5 | `RepeatedTechnicalError` | `The bot could not complete the application after several technical errors: apply manually.` |
| 6 | `SubmissionUnconfirmed` | `The bot could not confirm that the application was sent: check it on LinkedIn before applying.` |

Com `discard_unconfirmed`, o texto termina com `A draft may have been left on LinkedIn.`

Em `SubmissionUnconfirmed`, `discard_unconfirmed` fica `false`: o motivo já pede a conferência.

`REASON_APPLY_FAILED` deixa de ser gravado, mas pode existir em vagas antigas.

## `job_unanswered_questions` (`JobUnansweredQuestion`): tabela nova

| Coluna | Tipo | Regra |
|---|---|---|
| `job_unanswered_question_id` | `bigint` identity | PK `job_unanswered_questions_pkey` |
| `user_id` | `bigint NOT NULL` | FK `fk_user_job_unanswered_question`, `ClientSetNull`; filtro global |
| `user_job_id` | `bigint NOT NULL` | FK `fk_user_job_job_unanswered_question`, `ClientSetNull` |
| `position` | `integer NOT NULL` | Ordem na etapa, a partir de 1 |
| `question` | `varchar(500) NOT NULL` | Texto da pergunta |
| `field_type` | `integer NOT NULL` | `FormFieldType` |
| `options` | `varchar(24576) NULL` | JSON com até 20 opções de até 200 caracteres; nulo sem opções |

Índices: `ix_job_unanswered_questions_user_job_id_position` (único) e `ix_job_unanswered_questions_user_id`.

24576 comporta o pior caso (20 × 200 caracteres, cada um escapado em até 6), então o JSON nunca é cortado.

`FormFieldType`: `Text` 1, `Number` 2, `LongText` 3, `Select` 4, `SingleChoice` 5, `Unknown` 6.

## `EasyApplyResult` (DTO, não persistido)

| Campo | Tipo | Observação |
|---|---|---|
| `Outcome` | `EasyApplyOutcome` | `Applied`, `UnrecognizedStep`, `AnswersRejected`, `StepLimitReached`, `TechnicalError`, `SubmissionUnconfirmed` |
| `Step` | `int?` | A partir de 1 |
| `Questions` | lista de `FormQuestion(Text, Type, Options)` | Nunca contém respostas |
| `DiscardConfirmed` | `bool` | Só tem sentido quando o bot desistiu |

## Transições

```text
AutoApply ── Applied ─────────────────────────────→ Applied
AutoApply ── etapa / respostas / limite / envio ──→ ManualPending
AutoApply ── erro técnico, 1ª e 2ª falha ─────────→ AutoApply (processing_attempts + 1)
AutoApply ── erro técnico, 3ª falha ──────────────→ ManualPending
Found | Analyzed ── 3ª falha ─────────────────────→ Failed (como hoje)
```

Vaga, transição e perguntas são gravadas juntas. O `JobStatusFlow` não muda.
