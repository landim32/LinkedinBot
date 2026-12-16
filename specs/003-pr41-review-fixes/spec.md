# Feature Specification: Correções da revisão da PR #41 sobre a versão original

**Feature Branch**: `para-docker` (criado a partir de `b46bec6`, o commit revisado)
**Created**: 2026-12-16
**Status**: Draft
**Input**: User description: "Na PR #41, corrija a versão original de acordo com a revisão"

## Contexto

A PR #41 (`fix/login-selectors` → `release/convertendo-para-saas`) adapta o bot local ao novo login
e ao novo Easy Apply do LinkedIn e passa a recomendar rodar o Worker no Docker com Firefox. A
revisão (comentário de 2026-12-15 21:22 UTC) foi feita sobre os três primeiros commits da PR, cujo
último é `b46bec6`. Ela aprovou o código quanto à constitution, mas citou 9 pontos. Os itens
1, 5, 7 e 8 devem ser resolvidos antes do merge; os itens 2, 4, 6 e 9 foram marcados como melhorias
que podem ficar para depois; o item 3 é observação de processo.

As correções feitas depois na própria PR misturaram ajustes da revisão com mudanças que a revisão não
pediu, e o histórico ficou difícil de acompanhar. Esta especificação recomeça da versão revisada
(`b46bec6`) e cobre **somente** os pontos que a revisão cita. Um ajuste para cada ponto.

## Clarifications

### Session 2026-12-16

- Q: O item 4 da revisão (tabela de variáveis da constitution) entra nesta correção? → A: Sim. A emenda é feita com `/speckit.constitution`, num commit próprio neste branch.
- Q: Onde guardar os screenshots do login no Docker (item 8)? → A: Na pasta `./docker-debug` do projeto, ligada ao `/app/debug` do container; o log aponta para `./docker-debug`.
- Q: Formato das variáveis do Worker no compose (item 6)? → A: O bloco `environment` do Worker inteiro vira mapa; as variáveis novas vêm do `.env` (`${VAR:-padrão}`) e as antigas, inclusive a connection string, mantêm o valor atual.
- Q: Como tratar as mensagens de terminal do login (item 2)? → A: Centralizar: o `ConsoleLineReader` (classe estática da Infra) ganha um método para mostrar mensagens, e o serviço de login deixa de usar `Console.Write`; textos inalterados.

## User Scenarios & Testing *(mandatory)*

### User Story 1 - Logs do login sem identificadores do desafio (Priority: P1) — revisão item 1

Quem opera o bot lê os logs e os screenshots de diagnóstico do login. Na página de verificação
(checkpoint), o endereço tem identificadores do desafio de segurança, e eles não podem ir para o log
nem para a mensagem de erro.

**Why this priority**: o Princípio V da constitution proíbe registrar tokens. É bloqueante para o merge.

**Independent Test**: provocar uma falha de login numa página com parâmetros no endereço e conferir
que o log e a mensagem de erro mostram só o caminho da página, sem nada depois de `?`.

**Acceptance Scenarios**:

1. **Given** o login parou numa página `/checkpoint/...?<parâmetros>`, **When** o bot salva o
   screenshot de diagnóstico, **Then** o log mostra o caminho do screenshot e o endereço sem os parâmetros.
2. **Given** o código de verificação foi digitado e o login não terminou, **When** o bot registra a
   falha, **Then** a mensagem de erro mostra o endereço sem os parâmetros.

---

### User Story 2 - Docker do Worker coerente com a documentação (Priority: P1) — revisão item 5

Quem sobe o bot com `docker compose up` deve ter, sem arquivos extras, o Worker com Firefox, o perfil
do navegador num lugar persistente e a pergunta do código de verificação no terminal, como a
documentação descreve. O arquivo de override pessoal fica só com os caminhos pessoais.

**Why this priority**: hoje a documentação diz que o Worker usa Firefox, mas o compose do repositório
diz outra coisa. É bloqueante para o merge.

**Independent Test**: ler o compose do repositório, sem override, e conferir que o Worker usa Firefox,
o perfil persistente, terminal interativo e a leitura do código pelo console.

**Acceptance Scenarios**:

1. **Given** um clone novo do repositório, **When** a pessoa sobe o Worker sem override, **Then** o
   navegador é o Firefox, o perfil fica no volume persistente e o código de verificação é pedido no terminal.
2. **Given** a documentação do Docker, **When** é comparada com o compose, **Then** as duas descrevem
   o mesmo comportamento, e o override de exemplo traz só caminhos pessoais.

---

### User Story 3 - Arquivos pessoais fora do Git (Priority: P1) — revisão item 7

O override de Docker com caminhos pessoais, a pasta de screenshots do Docker (que mostram o e-mail) e
o arquivo `.env` não podem ser enviados ao repositório por engano.

**Why this priority**: risco de vazar dados pessoais. É bloqueante para o merge.

**Independent Test**: criar os três arquivos/pastas num clone e conferir que o Git não os lista como
novos arquivos a versionar.

**Acceptance Scenarios**:

1. **Given** existem `docker-compose.override.yml`, `docker-debug/` e `.env` na raiz, **When** a
   pessoa confere o estado do repositório, **Then** nenhum deles aparece para ser versionado.

---

### User Story 4 - Screenshots do login sobrevivem ao container (Priority: P1) — revisão item 8

Quando o login falha no Docker, o Worker manda conferir os screenshots. Eles precisam continuar
disponíveis depois que o container é recriado, mesmo sem override.

**Why this priority**: sem isso a orientação do log não tem como ser seguida. É bloqueante para o merge.

**Independent Test**: provocar uma falha de login no Docker, recriar o container do Worker e conferir
que os screenshots continuam acessíveis.

**Acceptance Scenarios**:

1. **Given** o Worker salvou screenshots de diagnóstico, **When** o container é recriado, **Then** os
   screenshots continuam em `./docker-debug`, no computador de quem roda o bot.
2. **Given** a mensagem de falha de login do Worker, **When** a pessoa segue a orientação dela, **Then**
   encontra os screenshots em `./docker-debug`, sem precisar copiar nada do container.

---

### User Story 5 - Mensagens de terminal da Infra organizadas (Priority: P2) — revisão item 2

As perguntas que o login faz no terminal (código de verificação, código inválido, código aceito)
passam por fora do sistema de logs. Elas passam a sair pelo leitor de console que já existe, o mesmo
que recebe o que a pessoa digita.

**Why this priority**: melhoria, não bloqueia o merge.

**Independent Test**: conferir que o serviço de login não escreve mais direto no terminal
e que o fluxo do código de verificação continua
igual para quem usa.

**Acceptance Scenarios**:

1. **Given** o login pede o código de verificação, **When** a pessoa digita um código inválido, um
   recusado e um aceito, **Then** vê as mesmas mensagens de hoje, com o mesmo texto.

---

### User Story 6 - Variáveis do Worker no formato da skill de compose (Priority: P2) — revisão item 6

As variáveis que esta PR acrescenta ao Worker seguem o padrão da skill `docker-compose-config`:
formato de mapa `Seção__Propriedade: ${VARIAVEL}`, com os valores no `.env`, e um exemplo do `.env`
documentado.

**Why this priority**: melhoria, não bloqueia o merge. A revisão diz que o formato do restante do
compose (lista, senha do Postgres escrita no arquivo) é anterior à PR.

**Independent Test**: ler o bloco do Worker no compose e conferir o formato das variáveis novas e
a presença delas no exemplo de `.env`.

**Acceptance Scenarios**:

1. **Given** o compose do Worker, **When** se leem as variáveis introduzidas por esta PR, **Then**
   estão em formato de mapa com valor vindo do `.env` e um padrão seguro.
2. **Given** o bloco `environment` do Worker, **When** comparado ao da versão revisada, **Then** as
   variáveis antigas têm os mesmos valores, só em formato de mapa.

---

### User Story 7 - Override de exemplo monta os arquivos certos (Priority: P3) — revisão item 9

O override recomendado na documentação monta `./appsettings.json` e `./resume.md` da raiz, enquanto o
compose usa os do projeto Worker. O exemplo deve usar os mesmos caminhos do Worker.

**Why this priority**: só causa confusão; não muda o comportamento.

**Independent Test**: comparar os caminhos do override de exemplo com os do compose.

**Acceptance Scenarios**:

1. **Given** o override de exemplo da documentação, **When** comparado ao compose, **Then** monta os
   mesmos arquivos de configuração e currículo do Worker.

---

### User Story 8 - Constitution lista as variáveis do Worker no Docker (Priority: P3) — revisão item 4

A tabela de variáveis de ambiente da constitution precisa incluir as variáveis que o Worker passa a
usar no Docker (`Browser__Engine`, `LinkedIn__VerificationCodeFromConsole` e as outras que esta
correção colocar no compose).

**Why this priority**: melhoria, não bloqueia o merge; depende de os itens 5 e 6 definirem as variáveis.

**Independent Test**: comparar as variáveis do Worker no compose com a tabela da constitution.

**Acceptance Scenarios**:

1. **Given** a constitution emendada, **When** comparada ao compose do Worker, **Then** toda variável
   do Worker no compose aparece na tabela.
2. **Given** o histórico do branch, **When** se procura a emenda, **Then** ela está num commit próprio,
   gerado com `/speckit.constitution`, com a versão da constitution incrementada.

---

### Edge Cases

- Endereço de página sem parâmetros: o log continua mostrando o endereço como está.
- Endereço inválido ou vazio (página fechada): o registro não pode lançar erro por causa da limpeza do endereço.
- Quem já tem um `docker-compose.override.yml` antigo com `Browser__Channel=chromium`: o override
  continua vencendo o compose; a documentação avisa como migrar.
- Container rodando sem terminal interativo: a leitura do código de verificação deve falhar de forma
  segura, pausando o Worker em vez de travar (comportamento atual da PR).

## Requirements *(mandatory)*

### Functional Requirements

- **FR-001** (item 1): Os logs e as mensagens de erro do login MUST registrar o endereço da página sem
  a parte de parâmetros (tudo a partir de `?`), inclusive no screenshot de diagnóstico e na falha
  depois do código de verificação.
- **FR-002** (item 5): O compose do repositório MUST configurar o Worker com Firefox, perfil do
  navegador no volume persistente, terminal interativo e leitura do código de verificação pelo console,
  sem depender de override.
- **FR-003** (item 5): A documentação do Docker (`README.md`, `CLAUDE.md`) MUST descrever o mesmo
  comportamento do compose, e o override de exemplo MUST conter só caminhos pessoais.
- **FR-004** (item 7): O `.gitignore` MUST ignorar `docker-compose.override.yml`, `docker-debug/` e `.env`.
- **FR-005** (item 8): O compose do repositório MUST ligar a pasta `./docker-debug` do projeto ao
  `/app/debug` do container do Worker, e a mensagem de falha de login MUST apontar para `./docker-debug`.
- **FR-006** (item 2): As mensagens de terminal do login (pedido do código, código inválido, código
  recusado, código aceito) MUST sair pelo leitor de console já existente (`ConsoleLineReader`), que ganha um
  método para mostrar mensagens; não se cria interface nova. O serviço de login MUST NOT escrever direto no terminal. O texto visto por quem usa MUST
  continuar o mesmo (a mistura de idiomas citada pela revisão não é corrigida aqui).
- **FR-007** (item 6): O bloco `environment` do Worker MUST ficar inteiro em formato de mapa. As
  variáveis introduzidas por esta PR MUST usar `Seção__Propriedade: ${VARIAVEL:-padrão}` com padrão
  seguro, e o exemplo de `.env` MUST listá-las. As variáveis que já existiam (inclusive a connection
  string) MUST manter exatamente o valor atual, só reescritas como mapa.
- **FR-008** (item 9): O override de exemplo MUST montar os mesmos caminhos de configuração e de
  currículo do Worker que o compose usa.
- **FR-011** (item 4): A tabela de variáveis de ambiente da constitution MUST listar todas as variáveis
  do Worker no compose. A emenda MUST ser feita com `/speckit.constitution` (nunca editando o arquivo à
  mão), num commit próprio, depois dos ajustes dos itens 5 e 6.
- **FR-009** (item 3): As mudanças MUST ser separadas por escopo de agente da constitution: código
  (`dotnet-developer`), documentação (`analyst`) e Docker/configuração (`devops-engineer`), com commits
  `fix:` separados.
- **FR-010** (escopo): Nenhuma mudança fora dos itens da revisão MUST entrar nesta correção. O que for
  encontrado fora dela vai só no relatório final, como sugestão.

### Key Entities

- **Ponto da revisão**: item numerado (1–9) do comentário de revisão da PR #41, com classificação
  (antes do merge / melhoria / processo) e o ajuste que o resolve.
- **Versão revisada**: o commit `b46bec6`, base de todas as correções.

## Success Criteria *(mandatory)*

### Measurable Outcomes

- **SC-001**: 0 ocorrências de parâmetros de endereço (texto depois de `?`) nos logs e mensagens de erro
  de uma falha de login provocada.
- **SC-002**: Com um clone novo e sem override, o Worker sobe com Firefox e pede o código no terminal
  na primeira tentativa.
- **SC-003**: 0 dos arquivos `docker-compose.override.yml`, `docker-debug/` e `.env` aparecem como
  arquivos a versionar.
- **SC-004**: 100% dos screenshots de diagnóstico continuam acessíveis depois de recriar o container.
- **SC-005**: Cada um dos itens 1, 2, 4, 5, 6, 7, 8 e 9 tem um commit que o resolve, e nenhum commit traz
  mudança fora deles.
- **SC-006**: A compilação continua sem avisos e erros, e todos os testes existentes passam (269 na revisão).

## Assumptions

- "Corrigir de acordo com a revisão" significa tratar todos os pontos citados, não só os bloqueantes;
  os bloqueantes (1, 5, 7, 8) vêm primeiro.
- O trabalho é feito no branch `para-docker`, que o usuário criou a partir de `b46bec6`. O script de
  criação de branch do spec-kit não foi executado (exige PowerShell, que não está instalado, e o branch
  já existia).
- **Item 4 (tabela de variáveis da constitution)** entra nesta correção, sempre via `/speckit.constitution`
  (a emenda manual feita antes na PR foi revertida por não usar o comando).
- **Item 6** muda o formato do bloco do Worker inteiro (o compose não aceita misturar lista e mapa), mas
  só as variáveis novas passam a vir do `.env`. A senha do Postgres e a connection string escritas no
  compose são anteriores à PR, segundo a revisão: mantêm o valor e ficam como sugestão no relatório final.
  Os blocos do Postgres, da API e do Console não mudam.
- O alerta do GitGuardian (2026-12-16) apontou um commit posterior à revisão e não faz parte dela; fica
  só como observação no relatório final.
- A imagem Docker atual do Playwright já traz o Firefox, então o `Dockerfile` não muda.
- Vale a regra de não fazer merge: a correção termina em branch/PR, sem merge.
