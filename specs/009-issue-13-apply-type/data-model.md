# Data Model: Issue 13

## `ApplyKind` (DTO, não persistido)

| Valor | Significado |
|---|---|
| `None` (0) | Sem botão de candidatura reconhecido |
| `EasyApply` (1) | Candidatura simplificada |
| `External` (2) | Candidatura no site do empregador |

`JobListing.Kind` tem padrão `None`. `JobListing.IsEasyApply` é `Kind == EasyApply`, sem setter.

## `UserJob` / `saas.user_jobs`

| Propriedade | Coluna | Tipo | Regra |
|---|---|---|---|
| `ExternalApplyUrl` | `external_apply_url` | `varchar(2048)`, anulável | Só em vagas externas compatíveis; `null` se não foi obtida |

Migration `AddExternalApplyUrl`, depois de `AddManualPendingDetails` (#12): `Up` adiciona a coluna, sem preencher vagas antigas; `Down` a remove, e as
URLs guardadas se perdem. Sem índice, porque a coluna não é filtrada.

### Validação (`ExternalApplyUrl.Normalize`)

Devolve o endereço absoluto ou `null`. É aceito só se:

- for `http` ou `https`;
- o host não for `linkedin.com`, subdomínio dele ou `lnkd.in`;
- não tiver usuário ou senha embutidos;
- tiver até 2048 caracteres (não é cortado).

## Motivos

| Constante | `PendingReasonCode` | Uso |
|---|---|---|
| `REASON_NOT_EASY_APPLY` (existente) | `ExternalApplication` = 1 (existente) | Vaga externa |
| `REASON_APPLY_KIND_UNKNOWN` (nova) | `UnknownApplyKind` = 7 (novo) | Tipo não identificado na 3ª tentativa |

O código é gravado em `pending_reason_code`, coluna da #12. O valor novo não exige mudança no banco.

## Transições

`JobStatusFlow` não muda.

| De | Para | Quando |
|---|---|---|
| `Analyzed` | `AutoApply` | Compatível, `EasyApply` |
| `Analyzed` | `ManualPending` | Compatível, `External`, ou `None` na 3ª tentativa |
| `AutoApply` | `ManualPending` | A vaga agora é `External`, ou `None` na 3ª tentativa |

`processing_attempts` é o mesmo contador dos outros erros da vaga.

## `CloudBrowserSettings`

| Campo | Padrão | Validação na subida |
|---|---|---|
| `MaxExternalJobsPerRun` | 10 | ≥ 1 |
| `MaxExternalPages` | 3 | ≥ 1 |
