# Tasks: Issue 15: estrutura da extensão do Chrome e login

**Input**: Design documents from `/specs/011-issue-15-extension-login/`
**Prerequisites**: plan.md, spec.md, research.md, data-model.md, contracts/auth-api.md, contracts/extension-package.md, quickstart.md

**Tests**: obrigatórios (constitution v3.1.0 e FR-023). Automatizados em `extension/tests/`; 1 teste de API em `LinkedinBot.ApiTests`; conferência manual no Chrome.

**Organization**: uma fase por user story. 🔒 = precisa de autorização explícita do usuário (commit, push, PR). **Nunca fazer merge.**

## Format: `[ID] [P?] [Story] Description`

- **[P]**: pode ser editada em paralelo (arquivos diferentes, sem dependência pendente)
- **[Story]**: US1, US2, US3
- Tabelas, estados, mensagens e comandos exatos estão em `data-model.md` e `contracts/`; as decisões (R1 a R8), em `research.md`
- Todo caminho é relativo à raiz do worktree `/home/hiram/repos/LinkedinBot-011-issue-15-extension-login`

---

## Phase 1: Setup

- [X] T001 Confirmar a base: branch `011-issue-15-extension-login`, com alterações só em `specs/011-issue-15-extension-login/`, `.specify/`, `.claude/agents/` e `CLAUDE.md`. Rodar o build de `LinkedinBot.sln` e `dotnet test LinkedinBot.Tests` no modo econômico de `specs/009-issue-13-apply-type/quickstart.md` e anotar em `specs/011-issue-15-extension-login/quickstart.md` o total de testes, pulados e avisos (referência do SC-008)
- [X] T002 [P] Ler `.claude/agents/react-developer.md`, `.claude/skills/react-architecture/SKILL.md` e, em `plan.md`, "Divergências da skill" e "Regras de implementação" antes de escrever código
- [X] T003 Criar o projeto npm em `extension/package.json` (privado, `type: module`, `engines.node` `^22.22.2`) e `extension/package-lock.json`, com as dependências de R4 em `research.md` (`typescript` fixado em 5.9.3) e os scripts `lint`, `typecheck`, `test`, `check` e `build` de `contracts/extension-package.md`; os de pacote entram em T029
- [X] T004 [P] Criar `extension/.gitignore` com `node_modules/`, `dist/`, `artifacts/` e `.env`, e `extension/.env.example` com `EXTENSION_API_URL` e `EXTENSION_VERSION` comentadas em pt-BR
- [X] T005 Criar `extension/tsconfig.json` (`strict`, `noUncheckedIndexedAccess`, `noEmit`, JSX do React) e `extension/eslint.config.js` (typescript-eslint, `no-explicit-any` e `no-console` como erro), cobrindo `src/`, `build/` e `tests/` (depende de T003)

---

## Phase 2: Foundational (bloqueia todas as user stories)

**Purpose**: um popup vazio, instalável no Chrome, com o manifest final.

- [X] T006 Criar `extension/build/config.ts`: função pura que recebe o ambiente e o modo (`dev` ou `release`) e devolve origem da API, `version` e `version_name`, ou lança erro que cita a variável e o motivo. Seguir as tabelas "Variáveis" de `contracts/extension-package.md` e R6: `v` opcional, sufixo só em `version_name`, inteiros até 65535 e não todos zero (depende de T005)
- [X] T007 Criar `extension/build/manifest.ts`: função pura que monta o manifest exato de `contracts/extension-package.md`, com `(dev)` no nome no modo `dev`. Nenhuma permissão além de `storage` e da origem da API (depende de T006)
- [X] T008 Criar `extension/vite.config.ts`: entrada `popup.html`, saída em `dist/`, sem mapa de código nem polyfill de `modulepreload`; ler `extension/.env` e o ambiente (que vence), emitir `manifest.json` com T007, expor a origem da API ao código como constante de build e configurar o Vitest com jsdom e `extension/tests/setup.ts` (depende de T007)
- [X] T009 [P] Criar `extension/tests/config.test.ts`: cada linha da tabela de endereços nos dois modos, endereço com caminho, parâmetro, usuário ou senha, variáveis ausentes, versões com e sem `v`, com sufixo, acima de 65535 e `0.0.0` (depende de T006)
- [X] T010 [P] Criar `extension/tests/manifest.test.ts`: `permissions` igual a `["storage"]`, um único host, `minimum_chrome_version` `140`, CSP exata com `connect-src` só da API, sem `background` nem `content_scripts`, nome nos dois modos (depende de T007)
- [X] T011 [P] Criar `extension/src/types/auth.ts`: `UserInfo`, `AuthResult`, `StoredSession`, `AuthState`, `AuthErrorCode`, `AuthError` e as validações `parseAuthResult`, `parseUserInfo` e `parseStoredSession`, que recebem `unknown` e devolvem o tipo ou `null` conforme `data-model.md` (depende de T005)
- [X] T012 [P] Criar `extension/src/messages.ts` com todos os textos em pt-BR: uma mensagem por `AuthErrorCode`, `expired`, campos vazios, aviso de falha de conexão, rótulos e o texto do FR-005a (depende de T011)
- [X] T013 Criar `extension/popup.html` (`lang="pt-BR"`), `extension/src/main.tsx`, `extension/src/App.tsx` provisório e `extension/src/popup.css`, sem script nem estilo inline, por causa da CSP (depende de T008)

**Checkpoint**: em `extension/`, `npm ci && npm run check && npm run build` passa, e `extension/dist` instala no Chrome sem erros.

---

## Phase 3: User Story 1 - Entrar na conta pela extensão (Priority: P1) 🎯 MVP

**Goal**: o usuário informa e-mail e senha e vê a conta conectada. O acesso fica só na memória até a US2.

**Independent Test**: com `extension/dist` no Chrome e a API local, entrar com uma conta existente e ver nome e e-mail; repetir com senha errada e com a API parada.

### Implementation for User Story 1

- [X] T014 [US1] Criar `extension/src/services/authService.ts`: classe `AuthService` com `login(email, password)` e um método privado comum de chamada, com as opções de `fetch` e o limite de 15 s de `contracts/auth-api.md`. Traduzir cada resposta em `AuthError`, sem incluir o corpo da API, a senha ou o token; exportar a classe e a instância (depende de T011)
- [X] T015 [US1] Criar `extension/src/contexts/AuthContext.tsx` e `extension/src/hooks/useAuth.ts` com o estado `AuthState` e a ação `login`, que ignora um segundo envio enquanto o primeiro está em andamento (depende de T014)
- [X] T016 [P] [US1] Criar `extension/src/components/LoginForm.tsx`: `label` e `autocomplete` nos campos, botão desativado no envio, foco no primeiro campo com erro, erro com `role="alert"`, e-mail mantido e senha limpa depois de cada tentativa, texto do FR-005a (depende de T012, T015)
- [X] T017 [P] [US1] Criar `extension/src/components/AccountPanel.tsx` com nome e e-mail da conta (depende de T012, T015)
- [X] T018 [US1] Em `extension/src/App.tsx` e `extension/src/main.tsx`, montar o provider e escolher a tela pelo estado; completar `extension/src/popup.css`, com foco visível e contraste suficiente (depende de T016, T017)

### Tests for User Story 1

- [X] T019 [P] [US1] Criar `extension/tests/authService.test.ts`: cada linha de `POST /api/auth/login` do contrato, corpo inválido, falha de rede, redirecionamento, 15 s esgotados com relógio falso, opções do `fetch`, e-mail sem espaços e senha intacta, e nenhuma senha ou token nas mensagens de erro (depende de T014)
- [X] T020 [P] [US1] Criar `extension/tests/LoginForm.test.tsx`: campos vazios sem chamada e com foco, envio pelo Enter, clique repetido gera uma chamada, a mensagem de cada código, e-mail mantido, senha limpa e o texto do FR-005a (depende de T018)
- [X] T021 [P] [US1] Em `LinkedinBot.ApiTests/Controllers/AuthControllerTests.cs`, acrescentar um teste de login com `Origin: chrome-extension://...`: 200 e sem `Access-Control-Allow-Origin` (FR-016), seguindo `.claude/skills/dotnet-test-api/SKILL.md`. Se falhar, parar e avisar: a API não deve mudar

**Checkpoint**: US1 completa. Conferir no Chrome os passos 1 a 4 do `quickstart.md`.

---

## Phase 4: User Story 2 - Continuar conectado com segurança e sair quando quiser (Priority: P2)

**Goal**: o acesso sobrevive ao fechar o Chrome, é apagado quando deixa de valer e o usuário pode sair.

**Independent Test**: entrar, reabrir o Chrome e continuar conectado; sair e ver o armazenamento vazio; usar um acesso recusado e voltar à tela de entrada.

### Implementation for User Story 2

- [X] T022 [US2] Criar `extension/src/services/sessionStore.ts`, único arquivo que usa `chrome.storage`: `load()` (valida; apaga o que for inválido), `save()` (`setAccessLevel` com `TRUSTED_CONTEXTS` **antes** de gravar; se falhar, não grava e lança erro), `clear()`, `clearIf(token)` e `subscribe()`, sobre a chave `session` (depende de T011)
- [X] T023 [US2] Em `extension/src/services/authService.ts`, acrescentar `getMe(token)`, que recebe o token por parâmetro e distingue 401 das outras falhas, conforme `contracts/auth-api.md` (depende de T014)
- [X] T024 [US2] Em `extension/src/contexts/AuthContext.tsx`, seguir o diagrama e as "Corridas" de `data-model.md`: abertura em `loading`, vencimento pelo relógio antes de `getMe`, gravar no login (falha ao gravar → `unexpected`), 401 com `clearIf`, `offline`, atualização dos dados da conta, `logout` sem chamar a API e releitura quando outra janela muda a chave (depende de T022, T023)
- [X] T025 [US2] Em `extension/src/components/AccountPanel.tsx`, acrescentar o botão Sair e o aviso de falha de conexão; em `extension/src/components/LoginForm.tsx`, o aviso de `expired` (depende de T024)

### Tests for User Story 2

- [X] T026 [P] [US2] Criar `extension/tests/setup.ts` com um `chrome.storage.local` falso (inclui `setAccessLevel` e `onChanged`) e `extension/tests/sessionStore.test.ts`: ordem restringir e gravar, restrição ausente ou com erro sem gravar, dado inválido apagado, `clearIf` com token igual e trocado, aviso de mudança e ausência da senha no que foi gravado (depende de T022)
- [X] T027 [P] [US2] Criar `extension/tests/AuthContext.test.tsx`: cada transição de `data-model.md`, resposta atrasada de um token antigo, sair sem conexão com armazenamento vazio, troca de conta sem dados da anterior e saída em outra janela. Em `extension/tests/authService.test.ts`, cobrir `GET /api/auth/me` (depende de T024)
- [X] T028 [P] [US2] Criar `extension/tests/AccountPanel.test.tsx`: nome, e-mail, Sair pelo teclado e aviso de conexão; em `extension/tests/LoginForm.test.tsx`, o aviso de `expired` (depende de T025)

**Checkpoint**: US1 e US2 completas. Conferir no Chrome os passos 5 a 10 do `quickstart.md`.

---

## Phase 5: User Story 3 - Obter um pacote pronto da extensão (Priority: P3)

**Goal**: um comando gera o zip, cada pull request é verificado e a release leva o pacote quando houver endereço.

**Independent Test**: gerar o pacote de uma cópia limpa e instalá-lo; ver as recusas do `quickstart.md`; quebrar um teste e ver o `check` falhar.

### Implementation for User Story 3

- [X] T029 [US3] Criar `extension/build/package.ts` e os scripts `package` e `package:dev` em `extension/package.json`: validar a configuração **antes** do build, limpar `dist/`, recusar qualquer arquivo fora de `manifest.json`, `popup.html` e `assets/` ou qualquer mapa de código, e gerar com `fflate` o zip em `extension/artifacts/` com o nome do contrato e o manifest na raiz. Erro → código 1 e nenhum zip (depende de T008)
- [X] T030 [P] [US3] Criar `.github/workflows/extension.yml`: pull requests que toquem `extension/**` ou o próprio arquivo, `permissions: contents: read`, Node 22 com cache do lock, `npm ci`, `npm run check`, `npm run package:dev` e zip publicado como artefato só se tudo passar (depende de T029)
- [X] T031 [P] [US3] Em `.github/workflows/create-release.yml`, expor `should_release` e a tag como saídas do job atual, sem mudar seus passos, e criar o job `extension-package`, que depende dele e só roda se a release foi criada: checkout da tag, `EXTENSION_API_URL` de `vars`; vazia → `::warning::`, resumo e fim com sucesso; preenchida → `npm ci`, `check`, `package` com a versão da tag e `gh release upload --clobber`. Passar valores por `env`, nunca interpolados no script (depende de T029)
- [X] T032 [P] [US3] Acrescentar `extension/` ao `.dockerignore`

### Tests for User Story 3

- [X] T033 [US3] Criar `extension/tests/package.test.ts`: conteúdo exato do zip, manifest na raiz, recusa de mapa de código, `.env` e arquivo de teste, nome por modo e nenhum zip quando a configuração é inválida (depende de T029)
- [X] T034 [US3] Validar sem publicar: as três linhas de "Recusas do pacote" do `quickstart.md`; `npm ci && npm run package:dev` numa cópia limpa em pasta temporária; `check` falhando com um teste quebrado de propósito e depois restaurado; e a sintaxe dos dois workflows em `.github/workflows/`. Registrar o resultado em `specs/011-issue-15-extension-login/quickstart.md` (depende de T030, T031, T033)

**Checkpoint**: as três user stories completas.

---

## Phase 6: Polish & Cross-Cutting Concerns

- [X] T035 [P] Em `README.md`, criar uma seção da extensão (requisitos, instalação, uso, `EXTENSION_API_URL` e pacote) e citar o workflow novo em "GitHub Actions"
- [X] T036 [P] Em `CLAUDE.md`, trocar "ainda não implementada" e acrescentar uma seção própria com comandos, estrutura e decisões R1, R2, R3 e R7, sem mexer nas seções existentes, que a issue #14 também altera
- [X] T037 Rodar `npm ci && npm run check` em `extension/`, o build de `LinkedinBot.sln`, `dotnet test LinkedinBot.Tests` e, com a API e o Postgres no ar, `dotnet test LinkedinBot.ApiTests --filter AuthControllerTests`; comparar com T001 e anotar em `specs/011-issue-15-extension-login/quickstart.md` (SC-008)
- [X] T038 Fazer os 10 passos de "Conferência manual" de `specs/011-issue-15-extension-login/quickstart.md` no Chrome e registrar o resultado de cada um; o que não puder ser feito fica marcado como não feito. Bloqueia o merge
- [X] T039 Revisar o diff contra a spec e o Princípio VI: nenhum segredo, `console`, permissão a mais ou `innerHTML` em `extension/`, e nenhum projeto .NET de produção alterado
- [X] T040 🔒 Commit com prefixo `fix:` (skill `.claude/skills/gitversion/SKILL.md`), push e PR de `011-issue-15-extension-login` para `release/convertendo-para-saas`. Conferir a execução de `.github/workflows/extension.yml` no PR. **Não fazer merge**

---

## Dependencies & Execution Order

```text
Setup (T001–T005) → Foundational (T006–T013) ─┬─► US1 (T014–T021) → US2 (T022–T028) ─┐
                                              └─► US3 (T029–T034) ───────────────────┴─► Polish (T035–T040)
```

- **US1**: depende só da fase 2.
- **US2**: depende da US1, porque completa o mesmo contexto e as mesmas telas. `sessionStore.ts` (T022) pode começar antes.
- **US3**: depende só da fase 2 e pode andar junto com a US1.
- `extension/tests/setup.ts` é criado vazio em T008 e completado em T026.

### Paralelismo

| Momento | Juntas |
|---|---|
| Setup | T002, T004 |
| Foundational | T009, T010 e T011, depois de T007 |
| US1 | T016 e T017; depois T019, T020 e T021 |
| US2 | T026 e T027; T028 depois de T025 |
| US3 | T030, T031 e T032 |
| Polish | T035 e T036 |

O notebook tem pouca memória: editar em paralelo é seguro, mas builds e testes .NET rodam um de cada vez.

## Implementation Strategy

1. **MVP**: fases 1 a 3. O login já pode ser demonstrado, mas some ao fechar o popup.
2. **US2**: torna a extensão utilizável no dia a dia. É o mínimo recomendado para um PR.
3. **US3**: pacote e pipelines.
4. **Polish**: documentação, conferência no Chrome e PR.

## Limites conhecidos

- O job `extension-package` só roda de verdade depois de chegar à `main`; T034 confere só a sintaxe e os comandos.
- Um pacote para usuários depende do endereço de produção (#24).
