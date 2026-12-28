# Contract: API de vagas

`GET /api/jobs` e `GET /api/jobs/{id}` ganham um campo, e `pendingReasonCode` ganha um valor. Nada é removido, e filtros, paginação, autenticação e
erros não mudam.

| Campo | Tipo | Descrição |
|---|---|---|
| `externalApplyUrl` | `string \| null` | Endereço da candidatura no site do empregador. `null` se a vaga não é externa ou se o endereço não foi obtido |

| `pendingReasonCode` | Descrição |
|---|---|
| `ExternalApplication` (existente) | Candidatura no site do empregador |
| `UnknownApplyKind` (novo) | O bot não identificou como se candidatar; conferir a vaga no LinkedIn |

```json
{
  "userJobId": 42,
  "jobUrl": "https://www.linkedin.com/jobs/view/123/",
  "status": "ManualPending",
  "reason": "Not an Easy Apply job: external applications are sent by the user.",
  "pendingReasonCode": "ExternalApplication",
  "externalApplyUrl": "https://carreiras.exemplo.com/vagas/987"
}
```

(Campos sem mudança omitidos.)

Para quem consome (#16 e #21): se `externalApplyUrl` for `null`, usar `jobUrl`. O endereço vem de terceiros:
abrir como link comum, em nova aba e com `rel="noopener noreferrer"`.
