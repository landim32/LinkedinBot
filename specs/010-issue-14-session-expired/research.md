# Research: Issue 14

Baseado na leitura do código em `c49b365`. Nada foi conferido no LinkedIn real nem
o que depende disso está marcado como **A conferir**.

## R1. Como reconhecer a perda de acesso

- **Decision**: dois sinais. (1) O caminho do endereço da página principal; (2) a ausência do cookie de login (`li_at`) no contexto do navegador.

| Sinal | Resultado |
|---|---|
| `/feed` com `li_at` | Acesso confirmado |
| `/login`, `/uas/login`, `/authwall`, `/signup`, `/checkpoint/lg/...` | Página de login |
| Outro `/checkpoint/...`, ou texto de `Selectors.VerificationPagePattern` | Verificação |
| Qualquer outra página, sem `li_at` | Sessão expirada |
| Erro de rede, tempo esgotado, HTTP 429 ou 5xx, página desconhecida com `li_at` | Não confirmado |

- **Rationale**: o endereço sozinho não basta: uma vaga aberta sem login pode aparecer como página pública, no mesmo endereço. O cookie sozinho também não: numa verificação ele pode continuar lá.
- **Alternatives considered**: voltar ao feed antes de cada vaga (dobra a navegação); procurar elementos da página (quebra com o layout).
- **A conferir**: se o LinkedIn remove o `li_at` ao encerrar a sessão, e os caminhos acima. Um `li_at` inválido pode causar laço de redirecionamentos (`ERR_TOO_MANY_REDIRECTS`), que é tratado como sessão expirada.

## R2. Login na nuvem

- **Decision**: método novo `TryLogInAsync` em `ILinkedInAuthAppService`, que devolve um resultado e aproveita o preenchimento do formulário de `EnsureLoggedInAsync`. Uma tentativa, até 15 s de espera, sem captura de tela.
- **Rationale**: `EnsureLoggedInAsync` espera 120 s pela verificação (contra o FR-004), só informa falha por exceção genérica e grava captura de tela com o e-mail do usuário. O bot local continua usando esse método, sem mudança. É o mesmo desenho de `TryApplyAsync` (#12).
- **Login recusado x lentidão**: só é "recusado" com sinal claro (mensagem de erro **visível** do formulário ou `/checkpoint/lg/login-submit` ao fim da espera). Sem sinal, ou com resposta 429/5xx ao envio (mesmo nesse endereço), é "não confirmado". Uma navegação durante a leitura da página não encerra a espera. O risco é uma senha errada não reconhecida ser tentada em até 3 execuções antes da pausa.
- **Formulário que não aparece**: verificação necessária se a página for de verificação; senão, "não confirmado". Não prova que a sessão expirou.
- **Espera após "não confirmado"** (revisão do PR #66, 2026-12-29): o dispatcher espera 30 minutos (`LinkedInAccessService.UNCONFIRMED_RETRY_DELAY`) antes de outra execução do usuário. Sem ela, uma queda curta com várias buscas vencidas somaria 3 execuções seguidas em minutos, e a senha seria reenviada logo em seguida.
- **Alternatives considered**: interpretar as exceções do método atual (frágil e mantém os 120 s).
- **A conferir**: o texto do erro de senha no layout atual. Provocar esse erro usa uma tentativa de login real, só com o aval do usuário.

## R3. Queda no meio da execução

- **Decision**: depois do login confirmado, um observador (`AccessWatch`) acompanha a navegação da página principal. Se ela for para login ou verificação, ele anota o motivo e **fecha a página**. O ciclo também confere os dois sinais do R1 em pontos fixos.
- **Rationale**: com a sessão caída, a coleta tentaria cada cartão até o tempo máximo de cada ação (30 s), e uma página cheia poderia estourar o limite da execução. Fechar a página faz as chamadas pendentes falharem na hora. Os pontos fixos cobrem a página pública, que não redireciona.
- **Alternatives considered**: só conferir em pontos fixos (lento); conferir dentro dos serviços do bot local (muda código compartilhado).
- **A conferir** nos primeiros testes: que fechar a página dentro do evento encerra as chamadas pendentes sem travar.

## R4. Guardar a pausa sem corrida com a reconexão

- **Decision**: numa transação, um `UPDATE` sem efeito em `linkedin_sessions`, condicionado à versão com que a execução começou; se nenhuma linha for atingida, a perda é descartada. Senão, grava a pausa e confirma. A reconexão grava a sessão primeiro e limpa a pausa depois.
- **Rationale**: o `UPDATE` trava a linha da sessão. Se o usuário reconectar ao mesmo tempo, ou a versão já mudou (perda descartada), ou a gravação dele espera e a limpeza vem depois da pausa. Usa a versão que já existe desde a #10.
- **Alternatives considered**: ler e comparar (deixa a corrida aberta); transação serializável (exige repetição).

## R5. Pausa do usuário x pausa por perda de acesso

- **Decision**: colunas próprias em `bot_states`; `paused` continua sendo só a pausa do usuário. `UpdateAsync` passa a gravar só as colunas alteradas.
- **Rationale**: as pausas existentes ficam corretas sem conversão (FR-021). Hoje `UpdateAsync` grava a linha inteira, e uma pausa do usuário poderia apagar uma perda de acesso registrada no mesmo instante.
- **Alternatives considered**: um motivo único em `paused` (uma pausa apagaria a outra, contra o FR-008).

## R6 e R7. E-mail

Removidos: o aviso por e-mail saiu do escopo por decisão do usuário (2026-12-28).

## R8. Endereços de verificação nos logs

- **Decision**: `LogSafe.Of(ex)` troca, na mensagem da exceção, a query e o fragmento dos endereços do LinkedIn e tudo abaixo de `/checkpoint/` (o identificador do desafio vai no caminho), e devolve a própria exceção quando não há nada a trocar. Vale também para a exceção interna de uma execução cancelada por tempo. A busca passa a registrar o endereço sem query e a respeitar `Browser:SaveDiagnostics`.
- **Rationale**: as mensagens do Playwright podem trazer o endereço para onde a página foi, e o da verificação identifica o desafio. Hoje a busca sem resultados registra `page.Url` inteiro e salva tela e HTML mesmo na nuvem; com a sessão caída, seria a página de verificação.
- **Efeito no bot local**: `SaveDiagnostics` tem padrão `true`, então os arquivos continuam sendo salvos; muda só o corte da query no log.
- **Alternatives considered**: não registrar a exceção (perde diagnóstico).
