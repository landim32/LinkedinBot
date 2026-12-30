# Contract: API do bot

`GET /api/bot`, `POST /api/bot/pause` e `POST /api/bot/resume` ganham um campo. Nada é removido; autenticação e erros
não mudam. O usuário vem só do token.

| Campo | Tipo | Descrição |
|---|---|---|
| `paused`, `pausedAt` (existentes) | sem mudança | Só a pausa feita pelo usuário |
| `accessLost` | `object \| null` | Preenchido quando o bot parou por perda de acesso ao LinkedIn |
| `accessLost.reason` | `string` | `SessionExpired`, `VerificationRequired`, `LoginRefused` ou `Unconfirmed` |
| `accessLost.detectedAt` | `string` (UTC) | Quando foi detectado |

```json
{
  "paused": false,
  "pausedAt": null,
  "accessLost": { "reason": "VerificationRequired", "detectedAt": "2026-12-28T17:42:10" },
  "searches": [],
  "recentRuns": []
}
```

Para o painel (#21): o bot está parado se `paused` **ou** `accessLost != null`.

| Ação | Efeito em `accessLost` | Efeito em `paused` |
|---|---|---|
| `POST /api/bot/pause` | Nenhum | `true` |
| `POST /api/bot/resume` | `null` | `false` |
| `PUT /api/linkedin-session/storage-state` ou `/credentials` com sucesso | `null` | Nenhum |
| `DELETE /api/linkedin-session` ou `/credentials` | Nenhum | Nenhum |

`recentRuns[].reason` passa a trazer o motivo específico (textos em [data-model.md](../data-model.md)).
