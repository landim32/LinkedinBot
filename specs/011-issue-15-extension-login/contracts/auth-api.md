# Contrato consumido: `api/auth`

A API **não muda**. Este é o trecho do contrato atual de que a extensão depende.

Em toda chamada: `Accept: application/json`, `credentials: 'omit'`, `redirect: 'error'`, `cache: 'no-store'` e
limite de 15 s.

## `POST /api/auth/login`

```json
{ "email": "ana@exemplo.com", "password": "..." }
```

O e-mail vai sem espaços nas pontas; a senha vai como foi digitada.

| Resposta | Corpo | Extensão |
|---|---|---|
| 200 | `{ "token": "...", "expiresAt": "2027-03-29T12:00:00Z", "user": { "userId": 1, "name": "Ana", "email": "ana@exemplo.com" } }` | Valida, guarda e conecta |
| 401 | `{ "message": "..." }` | `invalidCredentials` |
| 429 | — | `tooManyAttempts` |
| Outra, ou 200 com corpo inválido | — | `unexpected` |

## `GET /api/auth/me`

Cabeçalho `Authorization: Bearer {token}`.

| Resposta | Corpo | Extensão |
|---|---|---|
| 200 | `{ "userId": 1, "name": "Ana", "email": "ana@exemplo.com" }` | Atualiza os dados da conta |
| 401 | — | Apaga o acesso e pede novo login (inclui conta desativada) |
| Outra, ou sem resposta | — | Mantém o acesso e avisa |

## CORS

A API não devolve `Access-Control-Allow-Origin`, nem para `chrome-extension://...`. A extensão funciona pela
permissão do manifest (ver [research.md](../research.md), R1).
