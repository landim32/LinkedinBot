# Quickstart: Issue 15

Requisitos: Node 22.22.2 ou mais novo da linha 22, Google Chrome 140 ou mais novo, e a API local com o Postgres do SaaS (ver `README.md`).

## Automático

Em `extension/`:

```bash
npm ci
npm run check
npm run package:dev
```

Na raiz, com a API no ar:

```bash
dotnet test LinkedinBot.ApiTests --filter AuthControllerTests
```

## Instalar no Chrome

1. Subir a API: `dotnet run --project LinkedinBot.Api` (`http://localhost:5223`). Com Docker, a porta é 8080: usar `EXTENSION_API_URL=http://localhost:8080`.
2. Criar uma conta pelo Swagger (`POST /api/auth/register`), se não houver.
3. `npm run build` em `extension/`.
4. Em `chrome://extensions`, ligar o **Modo do desenvolvedor**, clicar em **Carregar sem compactação** e escolher `extension/dist`.

## Conferência manual

| # | Ação | Esperado |
|---|---|---|
| 1 | Ver o cartão da extensão em `chrome://extensions` | Sem erros nem avisos; acesso só a `localhost` |
| 2 | Abrir e entrar só com o teclado | Texto sobre o cadastro na tela de entrada; depois, nome e e-mail da conta |
| 3 | Senha errada | Mensagem genérica, e-mail mantido |
| 4 | Parar a API e tentar entrar | Mensagem de conexão |
| 5 | Fechar e reabrir o popup, e depois o Chrome | Continua conectado |
| 6 | Conectado, com a API parada, abrir a extensão | Conta visível, com aviso de conexão |
| 7 | Conectado, trocar `Jwt:Secret`, reiniciar a API e abrir | Tela de entrada com "Sua sessão terminou" |
| 8 | Duas janelas com `popup.html` aberto em aba; sair em uma | A outra volta à tela de entrada |
| 9 | Inspecionar o popup: `await chrome.storage.local.get(null)` | Conectado: sem a senha. Depois de sair: `{}` |
| 10 | Console do popup durante todos os passos | Nenhuma senha ou token |

Para o passo 8, abrir `chrome-extension://<id>/popup.html` em cada janela.

## Recusas do pacote

```bash
EXTENSION_VERSION=0.5.0 npm run package                                             # falha: sem endereço
EXTENSION_VERSION=0.5.0 EXTENSION_API_URL=http://api.exemplo.com npm run package    # falha: sem HTTPS
EXTENSION_VERSION=0.5.0 EXTENSION_API_URL=https://api.exemplo.com npm run package   # gera o zip
```

## Resultados (2026-12-29)

### Referência e verificação final (SC-008)

| | Antes (T001, base `871aeb4`) | Depois (T037) |
|---|---|---|
| `dotnet build LinkedinBot.sln` | 0 avisos, 0 erros | 0 avisos, 0 erros |
| `dotnet test LinkedinBot.Tests` | 685 aprovados, 0 pulados | 685 aprovados, 0 pulados |
| `ApiTests` de `AuthController` | — | 8 aprovados, com o novo |
| `npm run check` | — | lint e tipos sem erro, 86 testes aprovados |

### Pacote (T034)

- Sem endereço e com `http://api.exemplo.com`: código 1, nenhum arquivo.
- Com `https://api.exemplo.com`: zip só com `manifest.json`, `popup.html` e 2 arquivos em `assets/`.
- Cópia só dos arquivos versionáveis: `npm ci && npm run package:dev` gerou o zip.
- Com um teste quebrado de propósito, `npm run check` falhou; restaurado, voltou a passar.
- Workflows: só a sintaxe YAML foi conferida (não há `actionlint` nesta máquina). Nenhum rodou no GitHub.

### Conferência no Chrome (T038)

Google Chrome 159.0.8154.107, perfil temporário, API local e Postgres descartável. Os passos foram executados por um
script (Playwright), com a extensão carregada de `extension/dist` e o popup aberto **em aba**.

| # | Resultado |
|---|---|
| 1 | OK: sem erros nem avisos; acesso só a `http://localhost:5223` |
| 2 a 9 | OK |
| 10 | OK: no console, só os avisos de rede do próprio Chrome (401, 429, conexão recusada); sem senha ou token |
| Extra | OK: com `RateLimit:AuthPerMinute=1`, apareceu a mensagem de muitas tentativas |

**Teste do usuário (2026-12-29)**: no Chrome dele, com a extensão aberta pelo ícone da barra, o usuário seguiu o
roteiro de instalação e uso (senha errada, entrar, reabrir o popup e o Chrome, API parada e sair) e relatou que
funcionou como descrito.

**Não conferido**: o job `extension-package`, que só roda depois de chegar à `main`.

### Release com a issue #14 (2026-12-31, `217514d`, PR #66)

As mudanças desta entrega aplicam sem conflito sobre a release nova (só `README.md` e `CLAUDE.md` foram alterados
dos dois lados). No código combinado: build com 0 avisos, 789 testes aprovados e 8 testes de API do
`AuthController` aprovados.

### PR (T040)

PR #67 para `release/convertendo-para-saas`, sem merge. O workflow `extension.yml` passou no GitHub.
