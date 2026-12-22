# Research: Issue 12

## R1. Como o serviço de apply informa a causa

- **Decision**: método novo `TryApplyAsync` com `EasyApplyResult`; `ApplyToJobAsync` continua `bool` sobre o mesmo núcleo.
- **Rationale**: as perguntas precisam ser lidas antes do descarte, dentro do serviço. O bot local não muda (FR-016).
- **Alternatives considered**: usar o callback `onUnrecognizedAction` (tentativa antiga): não cobre respostas recusadas nem erro técnico, e devolver `false` significa parar o bot. Mudar o retorno de `ApplyToJobAsync`: obrigaria a alterar Console e Worker. Lançar `UnrecognizedFormActionException`: hoje ninguém a lança, e exceção não serve bem para seis resultados esperados.

## R2. Onde se decide o status

- **Decision**: `JobTrackingService.RecordApplicationAsync(job, result)`.
- **Rationale**: Princípio IV; o ciclo só conduz o navegador e reporta.
- **Alternatives considered**: decidir no `CloudBotCycleAppService` (Infra): viola o princípio.

## R3. Erro técnico e contagem de tentativas

- **Decision**: `RecordErrorAsync` passa a levar uma vaga em `AutoApply` a `ManualPending` (`RepeatedTechnicalError`) na 3ª falha. Em `Found` e `Analyzed`, continua indo para `Failed`. `TechnicalError` usa esse mesmo caminho.
- **Rationale**: cobre também a página da vaga que não abre, que acontece no ciclo, fora do serviço de apply. Em `AutoApply` a vaga já é compatível e o usuário ainda pode se candidatar.
- **Consequência**: `AutoApply → Failed` continua permitido no fluxo, mas deixa de ser usado pelo bot.
- **Alternatives considered**: contador separado: contraria o FR-003a.

## R4. Erro no envio

- **Decision**: qualquer exceção a partir do clique em "Enviar candidatura" vira `SubmissionUnconfirmed`. Se o clique funciona, mas o formulário continua aberto com erros de validação, vira `AnswersRejected`.
- **Rationale**: na dúvida, não tentar de novo. No segundo caso há prova de que nada foi enviado; hoje ele seria gravado como `Applied`.
- **Bot local**: a verificação depois do envio só vale para `TryApplyAsync`.
- **Alternatives considered**: abrir a vaga de novo e procurar "Candidatura enviada": mais uma navegação e outro ponto de falha. Pode ser uma melhoria futura.

## R5. Confirmação do descarte

- **Decision**: confirmado só quando o bot clicou em "Descartar" e nenhuma janela ficou visível em até 3 s.
- **Rationale**: a janela pode fechar sem perguntar nada e deixar rascunho. Um aviso a mais é melhor que uma confirmação falsa.
- **Alternatives considered**: considerar confirmado quando a janela some: pode esconder um rascunho salvo.

## R6. Leitura das perguntas

- **Decision**: um script na página percorre os campos visíveis e editáveis da etapa e devolve texto, tipo e opções dos vazios ou recusados. O valor só é testado dentro do navegador.
- **Regras**:
  - Escolha única usa a mesma busca de pergunta e opções do preenchimento atual (layouts antigo e novo).
  - Campo recusado: `aria-invalid`, texto de erro via `aria-describedby` ou marcação de erro do layout antigo.
  - Checkbox obrigatório ou recusado, não marcado, entra como `Unknown`, pois o bot não o preenche.
  - Opção que pareça e-mail ou nome de arquivo é omitida: o LinkedIn lista e-mails e currículos do próprio usuário.
  - Campo sem texto identificável é ignorado.
- **Alternatives considered**: salvar o HTML da etapa: contém respostas e dados pessoais.

## R7. Como guardar as perguntas

- **Decision**: tabela `job_unanswered_questions`, uma linha por pergunta, com as opções em JSON.
- **Rationale**: no pior caso são mais de 80 mil caracteres por vaga. Numa coluna de `user_jobs`, isso seria lido a cada listagem de até 100 vagas, e um JSON cortado no limite ficaria ilegível.
- **Alternatives considered**: coluna JSON em `user_jobs` (tentativa antiga). Tabela de opções: normalização sem uso.

## R8. Textos seguros para o banco

- **Decision**: juntar espaços, remover caracteres de controle e cortar no limite sem partir pares substitutos (emoji). Repetidas são eliminadas por texto e tipo.
- **Rationale**: o texto vem de terceiros. O PostgreSQL recusa `\0` e texto Unicode inválido, e uma falha ao gravar perderia a pendência inteira.

## R9. Código do motivo

- **Decision**: enum `PendingReasonCode` em `integer` anulável no banco e nome em texto na API, como `status`.
- **Aviso de descarte**: campo booleano próprio (FR-005b), mais a frase no fim do motivo (FR-012).
- **Vagas antigas**: ficam sem código. Deduzir pelo texto seria possível, mas a spec define que continuem como estão.

## R10. Como testar o navegador

- **Decision**: testes com Chromium headless e HTML local, sem rede. Se o navegador não estiver instalado, aparecem como pulados.
- **Rationale**: o script da página é a parte mais frágil e não pode ser testado com mocks. Os workflows atuais não rodam testes, então nada quebra no CI.
- **Limite**: HTML local não prova que o LinkedIn real se comporta igual. A execução real continua obrigatória.

## R11. Ferramenta de migration

- **Decision**: gerar com `dotnet-ef` 9.x instalado numa pasta temporária (`--tool-path`).
- **Rationale**: a versão global desta máquina é a 8.0.11 e o projeto exige 9.x. Assim a instalação global não muda.
