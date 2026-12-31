# Research: Issue 15

Protótipo descartável testado em 2026-12-29 em Chromium 131, 140, 148 e 161, com servidores locais. As
versões dos pacotes foram consultadas no npm no mesmo dia.

## R1. A API precisa mudar para aceitar a extensão?

- **Decision**: não. A extensão declara o endereço da API em `host_permissions`, e a API continua sem CORS.
- **Rationale**: com a permissão, uma página da extensão chama outro endereço sem que o servidor autorize. No teste, um `POST` JSON com `Authorization` funcionou contra um servidor sem nenhum cabeçalho CORS, e nem houve `OPTIONS`. Sem CORS, os sites comuns continuam barrados (FR-016).
- **Alternatives considered**: liberar `chrome-extension://<id>` no CORS (desnecessário, e o id muda até a publicação na loja).
- **Consequência para a #18**: content scripts não têm esse privilégio. As chamadas à API devem continuar nas páginas da extensão ou num service worker.

## R2. Onde guardar o token

- **Decision**: `chrome.storage.local`, restrito com `setAccessLevel({ accessLevel: 'TRUSTED_CONTEXTS' })` antes de gravar, e `minimum_chrome_version` 140. Se a restrição falhar, o token não é gravado.
- **Rationale**: a decisão da spec é continuar conectado ao reabrir o Chrome, e só o armazenamento local sobrevive a isso. Por padrão ele é legível por content scripts, que a #18 vai criar.
- **Verificação**:

| Chrome | `storage.local.setAccessLevel` | Content script lê o dado | Depois de reiniciar |
|---|---|---|---|
| 131 | Não existe | Sim | Não testado |
| 140, 148 e 161 | Existe | Não, dá erro | Restrição mantida; dado mantido (conferido no 161) |

  A documentação não informa a versão exata em que a função surgiu. 140 é a menor versão **testada** com sucesso.
- **Alternatives considered**: `storage.session` (some ao fechar o Chrome); `storage.sync` e `localStorage` (proibidos pela constitution); cifrar com chave guardada ao lado (não protege de quem lê o disco).

## R3. Impedir o envio do token a outro destino

- **Decision**: CSP do manifest com `connect-src` só para a API, e `fetch` com `redirect: 'error'` e `credentials: 'omit'`.
- **Rationale**: a CSP padrão não limita conexões. No teste, a chamada a outra porta foi bloqueada. Recusar redirecionamento evita reenviar a senha a outro endereço.
- **Alternatives considered**: confiar só no código (um erro ou uma dependência comprometida passaria).

## R4. Ferramentas

- **Decision**: React 19, Vite 8, Vitest 5 com jsdom e Testing Library, ESLint 10 com typescript-eslint, `fflate` para o zip, Node 22 e **TypeScript 5.9.3**.
- **Rationale**: a fila (#16) e o preenchimento (#18) terão bem mais tela que o login, e React é a biblioteca prevista pela constitution e pelas skills. O Vite gera arquivos estáticos sem código remoto. TypeScript 7 já existe, mas a constitution fixa 5.x, e o typescript-eslint atual só aceita versões abaixo da 6.1.
- **Alternatives considered**: sem biblioteca (bastaria para duas telas, mas seria refeito na #16); plugins de extensão para Vite, como CRXJS (mais uma dependência para um manifest que cabe numa função); `zip` do sistema (não existe no Windows).

## R5. Popup, painel lateral ou service worker

- **Decision**: só o popup.
- **Rationale**: atende à spec sem permissão extra. O painel lateral pede `sidePanel` e é da #16. Nada aqui precisa rodar com a extensão fechada, então não há service worker.
- **Consequência**: o popup fecha ao perder o foco, o que cancela um login em andamento. Ao reabrir, aparece a tela de entrada, como a spec prevê.

## R6. Versão do pacote

- **Decision**: `version` recebe `MAJOR.MINOR.PATCH` da tag, e `version_name` recebe a versão completa. Sem versão informada, usa `0.0.1` e `0.0.1-dev`.
- **Rationale**: o Chrome só aceita de um a quatro inteiros até 65535, não todos zero; sufixos só cabem em `version_name`.

## R7. Release sem endereço de produção

- **Decision**: um job separado, depois de criada a release, lê a variável `EXTENSION_API_URL` do repositório. Vazia: o pacote é pulado com aviso visível. Preenchida e inválida: o job falha.
- **Rationale**: é o que pede o FR-019a. O endereço ainda não existe (#24), e a falta dele não pode bloquear as releases do backend. O comando de empacotar continua recusando endereço vazio (FR-020); quem pula é a pipeline.
- **Alternatives considered**: falhar sempre (toda release ficaria vermelha até o deploy); anexar um pacote apontando para `localhost` (inútil para usuários e fácil de confundir).

## R8. Testes no navegador

- **Decision**: testes automatizados com jsdom e um `chrome.storage` falso; manifest e isolamento conferidos à mão no Chrome pelo [quickstart](quickstart.md).
- **Rationale**: a constitution pede as duas coisas. Quase todos os casos da spec são de estado e de resposta da API.
- **Alternatives considered**: teste de ponta a ponta com Playwright na pipeline (o Chrome de marca não aceita mais carregar extensão por linha de comando, então exigiria baixar um Chromium a cada execução; vale rever na #18, que mexe em páginas).
