# Quickstart: verificar as correções da revisão da PR #41

Rodar a partir da raiz do repositório, no branch `para-docker`.

## 1. Build e testes (SC-006)

```bash
export MSBUILDDISABLENODEREUSE=1
dotnet build LinkedinBot.sln            # esperado: 0 avisos, 0 erros
dotnet test LinkedinBot.Tests           # esperado: 269/269
dotnet build-server shutdown            # libera MSBuild/VBCSCompiler
```

## 2. Item 1 — endereço sem query string (SC-001)

```bash
grep -n "page.Url" LinkedinBot.Infra/AppServices/LinkedInAuthAppService.cs
```
Esperado: nenhum `page.Url` direto em log ou mensagem de exceção; só dentro de `UrlWithoutQuery(...)`.

## 3. Item 2 — sem `Console.Write` no serviço de login

```bash
grep -n "Console\.Write" LinkedinBot.Infra/AppServices/LinkedInAuthAppService.cs   # esperado: nada
grep -n "Prompt\|Tell" LinkedinBot.Infra/AppServices/ConsoleLineReader.cs           # esperado: os 2 métodos
```

## 4. Itens 5, 6 e 8 — compose (SC-002, SC-004)

```bash
docker compose -f docker-compose.yml config --quiet && echo ok
docker compose -f docker-compose.yml config | sed -n '/^  worker:/,/^  [a-z]*:$/p'
```
Esperado (sem override, sem `.env`): `Browser__Engine: firefox`,
`Browser__UserDataDir: /app/user-data/firefox`, `LinkedIn__VerificationCodeFromConsole: "true"`,
`stdin_open: true`, `tty: true`, bind de `docker-debug` em `/app/debug`, e a connection string igual à
de `b46bec6`.

## 5. Item 7 — arquivos pessoais ignorados (SC-003)

```bash
git check-ignore -v --no-index .env docker-compose.override.yml docker-debug/x.png
```
Esperado: as três linhas apontando para o `.gitignore` (não para `.git/info/exclude`).

## 6. Itens 5 e 9 — documentação

- `README.md` → "Docker Setup": Firefox, `docker attach`, `.env.example`, `./docker-debug`, override
  de exemplo com `./LinkedinBot.Worker/appsettings.json` e `./LinkedinBot.Worker/resume.md`.
- `CLAUDE.md` → "Docker": sem `Browser__Channel=chromium` como padrão do Worker.

## 7. Item 4 — constitution (FR-011)

- `.specify/memory/constitution.md` em 3.0.1, com Sync Impact Report, e a tabela "Variáveis de Ambiente"
  com todas as variáveis do `worker` no compose.

## 8. Execução real (constitution, bot local) — só com autorização do usuário

```bash
docker compose up -d --build worker
docker compose logs -f worker
```
Se o login não chegar ao feed: `docker compose stop worker` na hora e analisar os screenshots em
`./docker-debug/`.

## 9. Escopo (SC-005)

```bash
git log --oneline b46bec6..HEAD
```
Esperado: um commit `fix:` por item (1, 2, 4, 5, 6, 7, 8, 9), cada um tocando só arquivos do escopo do
agente responsável.
