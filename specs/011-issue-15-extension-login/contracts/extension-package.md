# Contrato: manifest e pacote

## Comandos (em `extension/`)

| Comando | Resultado |
|---|---|
| `npm ci` | Instala as dependências do lock |
| `npm run check` | Lint, verificação de tipos e testes |
| `npm run build` | `dist/` de desenvolvimento, para carregar no Chrome |
| `npm run package:dev` | Build de desenvolvimento e `artifacts/linkedinbot-extension-{versão}-dev.zip` |
| `npm run package` | Build para usuários e `artifacts/linkedinbot-extension-{versão}.zip` |

## Variáveis

| Variável | Desenvolvimento | Pacote para usuários |
|---|---|---|
| `EXTENSION_API_URL` | Opcional, padrão `http://localhost:5223` | Obrigatória |
| `EXTENSION_VERSION` | Opcional, padrão `0.0.1-dev` | Obrigatória, no formato da tag, com ou sem `v` |

Lidas do ambiente ou de `extension/.env` (fora do Git; modelo em `.env.example`). O ambiente vence.

`EXTENSION_API_URL` DEVE ser só a origem, sem caminho, parâmetros, usuário ou senha:

| Valor | Desenvolvimento | Pacote para usuários |
|---|---|---|
| `https://api.exemplo.com` | Aceita | Aceita |
| `http://localhost:5223`, `http://127.0.0.1:8080` | Aceita | Recusada |
| `http://api.exemplo.com` | Recusada | Recusada |
| Vazia | Usa o padrão | Recusada |

Um valor recusado encerra o comando com código 1 e uma mensagem que diz a variável e o motivo, sem gerar arquivo.

## Manifest gerado

```json
{
  "manifest_version": 3,
  "name": "LinkedinBot",
  "description": "Conecte-se à sua conta do LinkedinBot.",
  "version": "0.5.0",
  "version_name": "0.5.0",
  "minimum_chrome_version": "140",
  "action": { "default_popup": "popup.html", "default_title": "LinkedinBot" },
  "permissions": ["storage"],
  "host_permissions": ["https://api.exemplo.com/*"],
  "content_security_policy": {
    "extension_pages": "default-src 'none'; script-src 'self'; style-src 'self'; img-src 'self'; object-src 'none'; base-uri 'none'; form-action 'none'; connect-src https://api.exemplo.com"
  }
}
```

No build de desenvolvimento, o nome é `LinkedinBot (dev)`.

## Conteúdo do zip

Só `manifest.json`, `popup.html` e os arquivos em `assets/`, com o manifest na raiz. Um arquivo diferente
disso, como mapa de código, teste ou `.env`, faz o empacotamento falhar.

## Pipelines

| Workflow | Quando | O que faz |
|---|---|---|
| `extension.yml` (novo) | Pull request que toque `extension/**` ou o próprio workflow | `npm ci`, `check`, `package:dev` e zip disponível para baixar. Permissão só de leitura |
| `create-release.yml`, job novo `extension-package` | Depois do job que cria a release, só se ela foi criada | Usa o código da tag. Com `EXTENSION_API_URL`: `check`, `package` e zip anexado à release. Sem ela: aviso e fim, sem erro |
