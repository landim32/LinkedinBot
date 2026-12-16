# Data Model: Correções da revisão da PR #41

Não há entidades, tabelas nem migrations novas. O único "modelo" que muda é a configuração do Worker no
Docker.

## Variáveis do serviço `worker` (`docker-compose.yml`)

| Chave no container | Valor no compose | Origem | Situação |
|---|---|---|---|
| `Browser__Headless` | `"true"` | fixo | já existia (só muda o formato) |
| `Browser__Channel` | `chromium` | fixo | já existia; ignorado quando `Engine=firefox` |
| `Browser__Engine` | `${BROWSER_ENGINE:-firefox}` | `.env` | novo (item 5/6) |
| `Browser__UserDataDir` | `${BROWSER_USER_DATA_DIR:-/app/user-data/firefox}` | `.env` | novo (item 5/6) |
| `LinkedIn__VerificationCodeFromConsole` | `${LINKEDIN_VERIFICATION_CODE_FROM_CONSOLE:-true}` | `.env` | novo (item 5/6) |
| `DataConnection__Provider` | `postgres` | fixo | já existia |
| `DataConnection__ConnectionString` | igual ao atual | fixo | já existia (fora da revisão) |
| `JobSearch__InteractivePrompt` | `"false"` | fixo | já existia |

Regras:
- Valores `true`/`false` ficam entre aspas no mapa YAML, para chegarem como texto.
- `LinkedIn:VerificationCodeTimeoutMinutes` não entra no compose: o padrão (15) basta.

## Outros itens do serviço `worker`

| Item | Valor | Origem |
|---|---|---|
| `stdin_open` / `tty` | `true` | item 5 |
| volume | `./docker-debug:/app/debug` | item 8 |

## Mensagens de terminal do login (inalteradas, item 2)

| Momento | Método | Texto |
|---|---|---|
| Pedido do código | `ConsoleLineReader.Prompt` | `\nCódigo de verificação do LinkedIn: ` |
| Código com menos de 4 dígitos | `ConsoleLineReader.Tell` | `Código inválido: digite só os números do e-mail.` |
| Código aceito | `ConsoleLineReader.Tell` | `Código aceito. Login concluído.` |
| Código recusado | `ConsoleLineReader.Tell` | `O LinkedIn não aceitou o código. Confira o e-mail mais recente e digite de novo.` |
