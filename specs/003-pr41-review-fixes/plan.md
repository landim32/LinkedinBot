# Implementation Plan: Correções da revisão da PR #41 sobre a versão original

**Branch**: `para-docker` (a partir de `b46bec6`) | **Date**: 2026-12-16 | **Spec**: [spec.md](spec.md)
**Input**: Feature specification from `/specs/003-pr41-review-fixes/spec.md`

## Summary

Resolver, sobre a versão revisada da PR #41 (`b46bec6`), só os 9 pontos da revisão de 2026-12-15:
endereço sem query string nos logs do login (1); mensagens de terminal pelo `ConsoleLineReader` (2);
separação de commits por agente (3); emenda da tabela de variáveis da constitution via
`/speckit.constitution` (4); compose do Worker com Firefox, perfil persistente, terminal interativo e
código pelo console, documentação coerente (5); `environment` do Worker em mapa com `${VAR:-padrão}` e
`.env.example` (6); `.gitignore` com `.env`, `docker-compose.override.yml` e `docker-debug/` (7);
screenshots em `./docker-debug` (8); override de exemplo com os caminhos do Worker (9). Detalhes em
[research.md](research.md).

## Technical Context

**Language/Version**: C# / .NET 8.0
**Primary Dependencies**: Microsoft.Playwright 1.49.0, Serilog 8.x; Docker Compose (imagem
`mcr.microsoft.com/playwright/dotnet:v1.49.0-noble`, já traz o Firefox)
**Storage**: N/A (nenhuma mudança de banco)
**Testing**: xUnit (`LinkedinBot.Tests`, 269 testes na revisão); `docker compose config`; execução real do
Worker no Docker só com autorização do usuário
**Target Platform**: Linux (container do Worker) e execução local (`dotnet run`)
**Project Type**: bot local (.NET Worker) + infraestrutura Docker
**Performance Goals**: N/A
**Constraints**: só os pontos da revisão (FR-010); não fazer merge; builds com
`MSBUILDDISABLENODEREUSE=1` (notebook de 7,4 GB); não mexer nos arquivos pessoais do usuário
(`.env`, `docker-compose.override.yml`, `docker-debug/`, `*.bak-*`)
**Scale/Scope**: ~8 arquivos: 3 `.cs`, `docker-compose.yml`, `.gitignore`, `.env.example` (novo),
`README.md`, `CLAUDE.md`, mais a constitution via comando

## Constitution Check

*GATE: Must pass before Phase 0 research. Re-check after Phase 1 design.*

- [x] **I. Camadas** — PASS. Mudanças em `Infra` (`LinkedInAuthAppService`, `ConsoleLineReader`) e
      `Worker` (texto de log); nenhuma referência nova entre projetos.
- [x] **II. Composição** — PASS/N/A. Nenhuma abstração ou registro de DI novo (`ConsoleLineReader` continua
      estático e `internal`).
- [x] **III. Configuração** — PASS. Nenhuma propriedade `IOptions` nova; só valores no compose para
      propriedades que já existem (`Browser:Engine`, `Browser:UserDataDir`,
      `LinkedIn:VerificationCodeFromConsole`). `.env.example` sem secrets.
- [x] **IV. Integração LinkedIn** — PASS. Nenhum seletor novo; o fluxo de falha continua pausando o Worker.
- [x] **V. Observabilidade** — PASS, e é o objetivo do item 1: endereço sem query string. Níveis de log
      iguais.
- [x] **Skills** — PASS. `docker-compose-config` (itens 6/7) e `dotnet-env` (compose/`.env`) seguidas;
      `dotnet-architecture`/`dotnet-auth` N/A.
- [x] **Isolamento e erros** — N/A (nada do SaaS).
- [x] **Banco** — N/A.
- [x] **Testes** — PASS com ressalva: bot local não exige suíte; a execução real do Worker no Docker é
      exigida e fica condicionada à autorização do usuário (login na conta real). Build e os 269 testes
      continuam obrigatórios.
- [x] **Docs** — PASS. `CLAUDE.md` (seção Docker) atualizado no item 5.
- [x] **Agentes** — PASS. Cada commit fica no escopo de um agente (ver "Commits").
- [x] **Emendas** — PASS. Item 4 só via `/speckit.constitution`.

**Re-check pós-design**: sem mudanças; todos os gates continuam PASS. Nada em Complexity Tracking.

## Project Structure

### Documentation (this feature)

```text
specs/003-pr41-review-fixes/
├── spec.md
├── plan.md              # este arquivo
├── research.md          # decisões R1–R8
├── data-model.md        # variáveis do worker e mensagens de terminal
├── quickstart.md        # roteiro de verificação
├── contracts/
│   └── worker-docker.md # o que o compose/.env/override entregam
├── checklists/
│   └── requirements.md
└── tasks.md             # /speckit.tasks
```

### Source Code (repository root)

```text
LinkedinBot.Infra/AppServices/
├── LinkedInAuthAppService.cs   # itens 1 e 2
└── ConsoleLineReader.cs        # item 2 (Prompt/Tell)
LinkedinBot.Worker/
└── LinkedInBotWorker.cs        # item 8 (mensagem com ./debug e ./docker-debug)
docker-compose.yml              # itens 5, 6, 8 (só o serviço worker)
.env.example                    # item 6 (novo)
.gitignore                      # item 7
README.md                       # itens 5 e 9
CLAUDE.md                       # item 5
.specify/memory/constitution.md # item 4 (via /speckit.constitution)
```

**Structure Decision**: estrutura existente; nenhum projeto ou pasta nova.

## Commits (ordem; prefixo `fix:`; um agente por commit; mesma ordem do tasks.md)

| # | Agente | Item | Arquivos |
|---|---|---|---|
| 1 | `dotnet-developer` | 1 | `LinkedInAuthAppService.cs` |
| 2 | `devops-engineer` | 5 | `docker-compose.yml` (stdin/tty + 3 variáveis, ainda em lista) |
| 3 | `devops-engineer` | 7 | `.gitignore` |
| 4 | `devops-engineer` | 8 | `docker-compose.yml` (bind `./docker-debug`) |
| 5 | `dotnet-developer` | 8 | `LinkedInBotWorker.cs` (mensagem de pausa) |
| 6 | `dotnet-developer` | 2 | `ConsoleLineReader.cs`, `LinkedInAuthAppService.cs` |
| 7 | `devops-engineer` | 6 | `docker-compose.yml` (mapa + `${VAR:-padrão}`), `.env.example` |
| 8 | `analyst` | 5, 9 | `README.md` (Docker Setup + override de exemplo) |
| 9 | `analyst`* | 5 | `CLAUDE.md` (seção Docker) |
| 10 | — (`/speckit.constitution`) | 4 | `.specify/memory/constitution.md` |

\* `CLAUDE.md` não está na tabela de pastas de nenhum agente; como é documentação, fica com o `analyst`,
num commit próprio, separado do `README.md`.

Os arquivos `specs/003-pr41-review-fixes/` entram num commit do `analyst` antes do commit 1.

## Fora do escopo (vai só no relatório final como sugestão)

- Senha do Postgres e connection strings escritas no compose; blocos `postgres`, `api` e `linkedinbot`.
- `.dockerignore`, `*.env`/`!.env.example`, query string no log de busca, texto do Ctrl+C.
- Alerta do GitGuardian (commit `ad392b3`, posterior à revisão).
- Mistura de idiomas nas mensagens do terminal.

## Complexity Tracking

Nenhuma violação.
