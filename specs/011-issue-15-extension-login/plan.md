# Implementation Plan: Issue 15: estrutura da extensão do Chrome e login

**Branch**: `011-issue-15-extension-login` | **Date**: 2026-12-29 (base: release `871aeb4`) | **Spec**: [spec.md](spec.md)
**Input**: Feature specification from `/specs/011-issue-15-extension-login/spec.md`

## Summary

Criar a extensão do Chrome em `extension/`, com login na conta do LinkedinBot:

1. **Extensão**: um popup em React com duas telas, entrada e conta conectada. Sem service worker nem content scripts.
2. **Acesso**: o token fica em `chrome.storage.local`, restrito às páginas da extensão, até vencer, ser recusado ou o usuário sair.
3. **API**: nenhuma mudança. A permissão do manifest dispensa CORS, o que foi confirmado em teste.
4. **Pacote**: um comando gera o zip; uma pipeline verifica cada pull request e outra anexa o pacote à release, quando houver endereço de produção.

## Technical Context

**Language/Version**: TypeScript 5.9.3 (`strict`), Node 22
**Primary Dependencies**: React 19; desenvolvimento: Vite 8, Vitest 5, Testing Library, jsdom, ESLint 10 com typescript-eslint, `@types/chrome`, `fflate`
**Storage**: `chrome.storage.local`, 1 chave. Nenhuma mudança de banco
**Testing**: Vitest em `extension/`; conferência manual no Chrome; 1 teste novo em `LinkedinBot.ApiTests`
**Target Platform**: Google Chrome 140+ para computador, Manifest V3
**Project Type**: extensão de navegador, cliente da API existente
**Performance Goals**: login em menos de 1 minuto (SC-001); até 15 s de espera por chamada
**Constraints**: só a permissão `storage` e o endereço da API; sem código remoto; senha nunca guardada; nada sensível em log
**Scale/Scope**: 2 telas, 2 endpoints consumidos, 1 workflow novo e 1 alterado

## Constitution Check

*GATE: v3.1.0. Avaliado antes da Fase 0 e de novo depois da Fase 1, com o mesmo resultado.*

- [x] **I. Camadas**: N/A. Nenhum projeto .NET de produção muda.
- [x] **II. Composição**: N/A. Nenhum serviço .NET novo.
- [x] **III. Configuração**: PASS. Nada novo no backend. As duas variáveis da extensão são espelhadas em `extension/.env.example`, sem secrets.
- [x] **IV. Integração LinkedIn**: N/A. A extensão não acessa o LinkedIn nesta entrega.
- [x] **V. Observabilidade**: PASS. A extensão não escreve no console (`no-console` no lint).
- [x] **VI. Extensão**: PASS. Só API HTTP; permissões justificadas abaixo; tudo no pacote; `chrome.storage` local inacessível a content scripts; senha só durante o login; HTTPS obrigatório fora do ambiente local.
- [x] **Skills**: PASS. `react-architecture` para types, service, context e hook, com as divergências abaixo. `dotnet-auth` não se aplica, porque a autenticação da API não muda.
- [x] **Isolamento e erros**: PASS. O usuário vem do token; a extensão não mostra o texto de erro da API.
- [x] **Banco**: N/A.
- [ ] **Testes**: PENDENTE, não é violação. Os testes da extensão e a conferência no Chrome são entrega deste plano ([quickstart.md](quickstart.md)).
- [x] **Docs**: PASS. `CLAUDE.md` e `README.md` no mesmo trabalho.

### Permissões do manifest

| Permissão | Por quê |
|---|---|
| `storage` | Guardar o acesso entre aberturas do Chrome (FR-013) |
| `host_permissions`: endereço da API | Login e confirmação do acesso; dispensa CORS na API (FR-016) |

### Divergências da skill `react-architecture`

| A skill pede | Aqui | Motivo |
|---|---|---|
| Token por `getHeaders(true)`, do armazenamento da página | O service recebe o token por parâmetro | Princípio VI: só `chrome.storage` |
| `sucesso`, `mensagem` e `erros` na resposta | Status HTTP | É o contrato desta API |
| `sonner` para avisos | Mensagem no formulário, com `role="alert"` | Um popup de duas telas não precisa de outra dependência |

## Design

| Arquivo em `extension/` | Responsabilidade |
|---|---|
| `package.json`, `package-lock.json`, `tsconfig.json`, `vite.config.ts`, `eslint.config.js`, `.env.example`, `.gitignore` | Projeto e ferramentas |
| `popup.html`, `src/main.tsx`, `src/App.tsx`, `src/popup.css` | Entrada do popup; escolhe a tela pelo estado |
| `build/config.ts` | Lê e valida endereço e versão |
| `build/manifest.ts` | Função pura que monta o manifest |
| `build/package.ts` | Confere o conteúdo de `dist/` e gera o zip |
| `src/types/auth.ts` | `UserInfo`, `AuthResult`, `StoredSession`, `AuthState`, `AuthErrorCode` e as validações dos dados externos |
| `src/services/authService.ts` | `login()` e `getMe()`; traduz status e falhas em `AuthError` |
| `src/services/sessionStore.ts` | `load()`, `save()`, `clear()`, `clearIf(token)`, `subscribe()`; único arquivo que usa `chrome.storage` |
| `src/contexts/AuthContext.tsx`, `src/hooks/useAuth.ts` | Estado e ações `login` e `logout` |
| `src/components/LoginForm.tsx`, `src/components/AccountPanel.tsx` | As duas telas |
| `src/messages.ts` | Textos em pt-BR |

Os campos, estados, corridas e mensagens estão em [data-model.md](data-model.md).

### Regras de implementação

- `save()` restringe o armazenamento **antes** de gravar. Se a restrição falhar, nada é gravado e o login termina em `unexpected`.
- A abertura confere primeiro o vencimento pelo relógio e só então chama `me`.
- Sair apaga o acesso sem chamar a API.
- O botão fica desativado durante o envio, e um segundo envio é ignorado também no código.
- A senha fica só no estado do formulário e é limpa depois de cada tentativa.
- O formulário usa `label`, `autocomplete` (`username` e `current-password`) e leva o foco ao primeiro campo com erro.

### Fora de `extension/`

| Arquivo | Mudança | Agente |
|---|---|---|
| `.github/workflows/extension.yml` (novo) | Verificação e pacote em pull requests | `devops-engineer` |
| `.github/workflows/create-release.yml` | Job `extension-package`, separado do que cria a release | `devops-engineer` |
| `LinkedinBot.ApiTests/Controllers/AuthControllerTests.cs` | Login com `Origin` de extensão funciona e a resposta não traz `Access-Control-Allow-Origin` | `qa-developer` |
| `.dockerignore` | Ignorar `extension/` nas imagens do backend | `devops-engineer` |
| `README.md` | Instalar, usar e empacotar | `analyst` |
| `CLAUDE.md` | Comandos, estrutura e decisões da extensão | `analyst` |

### Testes (FR-023)

| Arquivo em `extension/tests/` | Cobertura |
|---|---|
| `authService.test.ts` | Cada linha do contrato; tempo esgotado; opções do `fetch`; senha e token fora das mensagens |
| `sessionStore.test.ts` | Ordem restringir e gravar; restrição que falha; dado inválido apagado; `clearIf` com token trocado; aviso a outra janela |
| `AuthContext.test.tsx` | Cada transição do estado; corridas; sair sem conexão; troca de conta |
| `LoginForm.test.tsx`, `AccountPanel.test.tsx` | Campos vazios sem envio; envio repetido; mensagens; texto para quem não tem conta (FR-005a); e-mail mantido e senha limpa; uso por teclado |
| `config.test.ts`, `manifest.test.ts`, `package.test.ts` | Tabela de endereços; versões; permissões exatas; conteúdo permitido no zip |

## Project Structure

### Documentation (this feature)

```text
specs/011-issue-15-extension-login/
├── spec.md
├── plan.md
├── research.md
├── data-model.md
├── quickstart.md
├── contracts/auth-api.md
├── contracts/extension-package.md
├── checklists/requirements.md
└── tasks.md             # criado por /speckit.tasks
```

### Source Code (repository root)

```text
extension/
├── build/               # configuração, manifest e zip
├── src/                 # components/, contexts/, hooks/, services/, types/
├── tests/
├── dist/                # gerado, fora do Git
└── artifacts/           # gerado, fora do Git
.github/workflows/       # extension.yml (novo), create-release.yml
LinkedinBot.ApiTests/    # Controllers/AuthControllerTests.cs
```

**Structure Decision**: a pasta `extension/` prevista na constitution 3.1.0, com projeto npm próprio e fora do
`LinkedinBot.sln`.

## Riscos

| Risco | Tratamento |
|---|---|
| Não há endereço de produção | A release sai sem o pacote e com aviso, até `EXTENSION_API_URL` ser definida (R7) |
| O workflow de release só vale depois de chegar à `main` | Validar antes o comando `npm run package`; conferir o job na primeira release |
| O token vale 90 dias e não pode ser revogado | Risco aceito na spec; o vencimento e a recusa da API são respeitados |
| Conflito no `CLAUDE.md` e no `README.md` com a issue #14 | Seções próprias da extensão, sem mexer nas existentes |

## Complexity Tracking

Nenhuma violação da constitution a justificar.
