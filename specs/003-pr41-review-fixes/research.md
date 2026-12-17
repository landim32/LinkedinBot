# Research: Correções da revisão da PR #41

Todas as decisões abaixo partem do código em `b46bec6` (versão revisada) e das respostas registradas em
`spec.md → Clarifications`. Não havia `NEEDS CLARIFICATION` técnico em aberto.

## R1 — Como tirar a query string do endereço (item 1)

- **Decision**: método privado estático `UrlWithoutQuery(string? url)` em `LinkedInAuthAppService`:
  `Uri.TryCreate(url, UriKind.Absolute, out var uri)` → `uri.GetLeftPart(UriPartial.Path)`; se não for
  um endereço absoluto válido, corta no primeiro `?` ou `#`; vazio/nulo vira `""`. Usado nos dois pontos
  citados: a exceção depois do código de verificação (linha 171) e o log do screenshot (linha 266).
- **Rationale**: é a sugestão literal da revisão (`GetLeftPart(UriPartial.Path)`), não lança exceção com
  página fechada ou endereço estranho (edge case da spec) e fica no único serviço que usa.
- **Alternatives considered**: classe utilitária pública (`LogSanitizer`) em outro arquivo, como na
  versão posterior da PR — rejeitada porque a revisão só cita o serviço de login (FR-010); aplicar também
  ao log de busca — fora da revisão, vai como sugestão no relatório.

## R2 — Mensagens de terminal pelo `ConsoleLineReader` (item 2)

- **Decision**: `ConsoleLineReader` (estático, `internal`) ganha `Prompt(string text)` (escreve sem
  quebra de linha, para a pergunta) e `Tell(string text)` (escreve com quebra), com comentário dizendo
  que a saída fica fora do Serilog de propósito: é conversa com quem usa, não log. O
  `LinkedInAuthAppService` troca as 4 chamadas `Console.Write*` por esses métodos, com os mesmos textos.
- **Rationale**: opção A da clarificação; mantém leitura e escrita do terminal num só lugar sem criar
  interface (não pedida).
- **Alternatives considered**: interface `IConsoleIO` injetada (testável) — rejeitada, vai além da
  revisão; só comentário — rejeitada na clarificação.

## R3 — Configuração do Worker no compose (itens 5 e 6)

- **Decision**: no serviço `worker` do `docker-compose.yml`:
  - `stdin_open: true` e `tty: true`;
  - `environment` em formato de mapa (o compose não aceita misturar lista e mapa no mesmo bloco);
  - variáveis novas com nome `.env` no padrão da skill (`Section.Property` → `SECTION_PROPERTY`) e padrão
    seguro: `Browser__Engine: ${BROWSER_ENGINE:-firefox}`,
    `Browser__UserDataDir: ${BROWSER_USER_DATA_DIR:-/app/user-data/firefox}`,
    `LinkedIn__VerificationCodeFromConsole: ${LINKEDIN_VERIFICATION_CODE_FROM_CONSOLE:-true}`;
  - variáveis antigas com o mesmo valor (`Browser__Headless: "true"`, `Browser__Channel: chromium`,
    `DataConnection__Provider: postgres`, `DataConnection__ConnectionString: ...` igual,
    `JobSearch__InteractivePrompt: "false"`).
  - `.env.example` novo (raiz), só com as 3 variáveis novas e comentários. O `.env` continua opcional:
    sem ele os padrões valem.
- **Rationale**: item 5 pede o comportamento no compose base; item 6 pede o formato da skill
  `docker-compose-config`; a clarificação 3 manda manter os valores antigos. `Browser__UserDataDir` fica
  dentro do volume `worker-userdata` (`/app/user-data`), que já existe, com uma subpasta por engine (perfis
  do Chromium e do Firefox não são compatíveis).
- **Alternatives considered**: `${VAR}` sem padrão — rejeitada, obrigaria um `.env` para subir;
  senha do Postgres vinda do `.env` — fora da revisão (clarificação 3), fica como sugestão.

## R4 — Screenshots no Docker (item 8)

- **Decision**: bind mount `./docker-debug:/app/debug` no `worker`; o diretório de trabalho do container é
  `/app`, e o serviço de login grava em `Path.Combine("debug", ...)`, então nada muda no código de gravação.
  A mensagem de pausa do Worker passa a dizer: screenshots em `./debug` (execução local) ou
  `./docker-debug` (Docker).
- **Rationale**: clarificação 2. O Worker também roda fora do Docker (`dotnet run`), onde a pasta é `./debug`.
- **Alternatives considered**: volume nomeado — rejeitado na clarificação.

## R5 — `.gitignore` (item 7)

- **Decision**: acrescentar `.env`, `docker-compose.override.yml` e `docker-debug/` numa seção
  "Docker local files".
- **Rationale**: exatamente os três que a revisão cita. `.env.example` não é afetado pela regra `.env`.
- **Alternatives considered**: `*.env` + `!.env.example` (sugestão genérica da skill) e mudanças no
  `.dockerignore` — fora da revisão, vão como sugestão.
- **Observação**: na máquina do usuário esses três já estão em `.git/info/exclude`; o `.gitignore` protege
  os outros clones.

## R6 — Documentação (itens 5 e 9)

- **Decision**: `README.md` (seção Docker Setup) e `CLAUDE.md` (seção Docker) passam a dizer que o compose
  já sobe o Worker com Firefox, perfil em `/app/user-data/firefox`, terminal interativo e código pelo
  console; explicam o `docker attach`, o `.env.example` e a pasta `./docker-debug`. O README ganha um
  exemplo de `docker-compose.override.yml` só com caminhos pessoais e, quando monta configuração e
  currículo, usando `./LinkedinBot.Worker/appsettings.json` e `./LinkedinBot.Worker/resume.md` (item 9; o
  override "recomendado" citado pela revisão estava na descrição da PR, não no repositório). O exemplo de
  `appsettings` do Worker no README troca `Channel: chromium` por `Engine: firefox` + `UserDataDir`.
- **Rationale**: FR-003 e FR-008.
- **Alternatives considered**: documentar só no README — rejeitada, o `CLAUDE.md` hoje descreve
  `Browser__Channel=chromium` e ficaria incoerente.

## R7 — Emenda da constitution (item 4)

- **Decision**: depois dos commits dos itens 5 e 6, rodar `/speckit.constitution` pedindo para a tabela
  "Variáveis de Ambiente" incluir as variáveis do Worker no compose que faltam: `Browser__Channel`,
  `Browser__Engine`, `Browser__UserDataDir`, `LinkedIn__VerificationCodeFromConsole`,
  `JobSearch__InteractivePrompt`. Versão 3.0.0 → 3.0.1 (PATCH: só completa uma tabela).
- **Rationale**: FR-011 exige todas as variáveis do Worker no compose; emenda só pelo comando (Governance).
- **Alternatives considered**: editar o arquivo à mão — proibido, foi o que se reverteu antes.

## R8 — Verificação

- **Decision**: `dotnet build LinkedinBot.sln` (0 avisos, 0 erros) e `dotnet test LinkedinBot.Tests`
  (269/269), com `MSBUILDDISABLENODEREUSE=1` e limpeza de processos órfãos ao fim (máquina com 7,4 GB);
  `docker compose config --quiet`; `git check-ignore` dos três arquivos. Execução real do Worker no Docker
  (constitution, "Testes → Bot local") **só com autorização do usuário**, porque faz login na conta real; se
  o login não chegar ao feed, parar o Worker na hora.
- **Rationale**: SC-006 e regra de testes do bot local.
