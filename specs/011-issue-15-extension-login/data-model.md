# Data Model: Issue 15

Nenhuma tabela, coluna ou migration. Os dados abaixo existem só na extensão.

## Acesso guardado (`StoredSession`)

Uma única chave, `session`, em `chrome.storage.local`, restrito a contextos confiáveis.

| Campo | Tipo | Regra |
|---|---|---|
| `token` | string | Não vazio |
| `expiresAt` | string ISO 8601 UTC | Data válida; vencido quando `expiresAt <= agora` |
| `user.userId` | number | Inteiro positivo |
| `user.name` | string | Texto |
| `user.email` | string | Não vazio |

- O valor é validado a cada leitura. Se for inválido, é apagado e tratado como ausente.
- Gravar substitui tudo, então nunca há dados de duas contas.
- A senha não faz parte de nenhum tipo guardado.

## Estado da tela (`AuthState`)

| Estado | Dados | Tela |
|---|---|---|
| `loading` | — | Carregando |
| `signedOut` | `notice?`: `expired` | Entrada, com aviso se o acesso venceu |
| `signedIn` | `user`, `offline: boolean` | Conta conectada, com aviso se a API não respondeu |

```text
abrir ─► loading ─┬─ sem acesso guardado ou ilegível ──────────► signedOut
                  ├─ vencido pelo relógio (sem chamar a API) ──► signedOut (expired)
                  └─ GET me ─┬─ 200 ───────────────────────────► signedIn (usuário atualizado)
                             ├─ 401 ───────────────────────────► signedOut (expired)
                             └─ rede, tempo esgotado ou outro ─► signedIn (offline)

signedOut ─ login 200 e gravação ok ─► signedIn
signedIn  ─ sair ────────────────────► signedOut
qualquer  ─ `session` mudou em outra janela ─► relê o acesso guardado
```

**Corridas**

- Um 401 só apaga o acesso se o token guardado ainda for o que foi recusado. Assim, a resposta atrasada de um token antigo não derruba um login novo feito em outra janela.
- A resposta de `me` também só atualiza os dados se o token guardado for o mesmo.

## Erros (`AuthErrorCode`)

| Código | Origem | Mensagem |
|---|---|---|
| `invalidCredentials` | Login 401 | E-mail ou senha inválidos. |
| `tooManyAttempts` | 429 | Muitas tentativas. Aguarde um minuto e tente de novo. |
| `connection` | Falha de rede, redirecionamento ou mais de 15 s | Não foi possível conectar ao LinkedinBot. Verifique sua conexão e tente de novo. |
| `unexpected` | Qualquer outra resposta, corpo inválido ou falha ao guardar | Algo deu errado. Tente de novo mais tarde. |

O texto devolvido pela API nunca é mostrado. Aviso de `expired`: "Sua sessão terminou. Entre de novo."

Texto fixo da tela de entrada (FR-005a): "Ainda não tem conta? O cadastro pela extensão ainda não está disponível."
