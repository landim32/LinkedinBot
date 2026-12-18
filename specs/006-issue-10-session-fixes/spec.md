# Feature Specification: Issue 10: correção dos 2 bloqueantes do isolamento do navegador por usuário

**Feature Branch**: `006-issue-10-session-fixes` (criado a partir de `ca88c38`, topo aprovado da PR #34, com o commit `51d3b37` da PR #35 por cima)
**Created**: 2026-12-18
**Status**: Draft
**Input**: User description: "Implemente a issue10 baseado na release/convertendo-para-saas", depois restrito pelo usuário aos dois bloqueantes da revisão da PR #35

## Contexto

A issue #10 pede navegador isolado por usuário, limite de concorrência por worker, escalonamento
horizontal e timeout com limpeza de navegadores travados. A PR #35 já implementa esses pontos, mas está
com `CHANGES_REQUESTED`. A última revisão (2026-12-17, head `51d3b37`) aponta dois bloqueantes:

1. **A sessão do LinkedIn volta depois que o usuário a desconecta.** No fim de uma run, o bot grava os
   cookies renovados sem conferir se a sessão ainda é a mesma do início. Se o usuário desconectou o
   LinkedIn durante a run, a sessão é recriada. Se enviou uma sessão nova, ela é sobrescrita pela antiga.
2. **Falta a execução real do bot local.** A PR altera partes usadas pelo bot local, e a constitution
   exige exercitar essa mudança num host real antes do merge.

Referências no código:
- `LinkedinBot.Infra.Saas/AppServices/CloudBotRunAppService.cs`: `KeepRefreshedSessionAsync`;
- `LinkedinBot.Domain.Saas/Services/LinkedInSessionService.cs`: `SaveStorageStateAsync` e `GetOrNewAsync`;
- bot local: `JobAnalyzerService.cs`, `LinkedInApplyAppService.cs` e `AppSettings.cs`.

Esta especificação cobre **somente** esses dois pontos (regra do projeto: correções de revisão contêm só
os pontos citados).

## Clarifications

### Session 2026-12-18

- Q: O que a execução real do bot local pode enviar em nome do usuário? → A: No máximo 1 candidatura real: limite 1, busca escolhida pelo usuário, e o bot é parado assim que a primeira for enviada.
- Q: Em qual host a execução real deve ser feita? → A: Worker no Docker, com Firefox sem janela e a imagem reconstruída com o código deste branch.

## User Scenarios & Testing *(mandatory)*

### User Story 1 - Desconectar o LinkedIn é definitivo (Priority: P1)

Um usuário do SaaS desconecta a conta do LinkedIn enquanto o bot está no meio de uma run. Quando a run
termina, a conta continua desconectada: nenhum cookie antigo é gravado de volta, e o bot não faz novas
execuções com uma sessão que o usuário removeu.

**Why this priority**: Desconectar é a forma de o usuário revogar o acesso do bot à conta dele. Desfazer
isso sem aviso é uma falha de segurança e de confiança.

**Independent Test**: Iniciar uma run, desconectar a sessão antes do fim e deixar a run terminar. A
consulta da sessão do usuário deve continuar respondendo que não há sessão.

**Acceptance Scenarios**:

1. **Given** uma run em andamento com a sessão do usuário, **When** o usuário desconecta o LinkedIn e a run termina com sucesso, **Then** o usuário continua sem sessão guardada.
2. **Given** o cenário anterior, **When** o próximo ciclo de agendamento acontece, **Then** nenhuma run nova é criada para esse usuário até ele conectar o LinkedIn de novo.

---

### User Story 2 - A sessão nova do usuário nunca é sobrescrita (Priority: P1)

Um usuário troca a sessão do LinkedIn, ou altera as credenciais guardadas, enquanto o bot está no meio de
uma run. Quando a run termina, vale o que o usuário gravou por último. Se ninguém mexeu na sessão durante
a run, os cookies renovados são guardados como hoje, para a sessão durar mais.

**Why this priority**: Pelo mesmo caminho do primeiro defeito, uma sessão recém-enviada é perdida e
trocada por uma antiga, talvez já expirada ou de outra conta.

**Independent Test**: Iniciar uma run, enviar uma sessão nova antes do fim e deixar a run terminar. A
sessão guardada deve ser a nova. Repetir sem mexer na sessão: os cookies renovados devem ser guardados.

**Acceptance Scenarios**:

1. **Given** uma run em andamento, **When** o usuário envia uma sessão nova e a run termina, **Then** a sessão guardada é a nova, sem nenhum dado da antiga.
2. **Given** uma run em andamento, **When** o usuário desconecta e conecta de novo antes do fim, **Then** a sessão guardada é a da reconexão.
3. **Given** uma run em andamento, **When** o usuário altera ou apaga só as credenciais guardadas, **Then** essa alteração é mantida e os cookies da run são descartados.
4. **Given** uma run em andamento, **When** ninguém altera a sessão e a run termina com sucesso, **Then** os cookies renovados são guardados, criptografados, e as credenciais do usuário não mudam.

---

### User Story 3 - O bot local continua funcionando (Priority: P2)

Quem usa o bot local, sem o SaaS, atualiza para esta versão e não percebe diferença: login, busca, análise
e candidatura seguem como antes. Isso é comprovado por uma execução real, registrada na PR.

**Why this priority**: É condição da constitution para o merge, porque o bot local não tem suíte
automatizada. Não corrige um defeito conhecido, por isso vem depois.

**Independent Test**: Rodar o Worker no Docker com o navegador padrão (Firefox, sem janela) e conferir nos logs que ele
percorreu o ciclo, do login ao envio de uma única candidatura.

**Acceptance Scenarios**:

1. **Given** o Worker no Docker, com a imagem reconstruída a partir deste branch e o navegador padrão, **When** ele executa um ciclo completo, **Then** ele chega ao feed, busca vagas, analisa ao menos uma, percorre um formulário de candidatura simplificada e envia exatamente 1 candidatura, sendo parado em seguida.
2. **Given** essa execução, **When** os logs são revisados, **Then** eles não contêm respostas de formulário, valores pré-preenchidos, credenciais nem conteúdo do currículo vindos do fluxo de candidatura.
3. **Given** a execução concluída, **When** o revisor abre a PR, **Then** ele encontra data, commit, host, navegador, resultado e um trecho de log sem dados pessoais.

---

### Edge Cases

- O usuário altera a sessão no instante em que a run está gravando os cookies: a alteração do usuário
  prevalece, qualquer que seja a ordem das gravações.
- A run terminou com sucesso, mas os cookies foram descartados: a run continua registrada como concluída,
  sem nova tentativa e sem novas candidaturas por causa disso.
- O sistema recriptografa a sessão por rotação de chave no começo da run: isso não é uma alteração do
  usuário, e os cookies renovados são guardados normalmente.
- O usuário tem só credenciais guardadas, sem cookies: se nada mudou durante a run, os cookies obtidos no
  login são guardados, como hoje.
- A run falha, expira ou é pulada: nenhum cookie é gravado, como hoje.
- O LinkedIn pede o código de verificação na execução real: o usuário digita o código no terminal do Worker,
  e a execução continua.
- O login do bot local não chega ao feed: a execução é interrompida e analisada, sem insistir em novos
  logins, e não vale como comprovação.
- Nenhuma candidatura é enviada num ciclo da execução real (sem vaga compatível, sem candidatura
  simplificada ou formulário não reconhecido): o bot segue para o próximo ciclo ou para outra busca
  escolhida pelo usuário, até enviar 1. O limite continua sendo 1 no total, e não 1 por ciclo.

## Requirements *(mandatory)*

### Functional Requirements

- **FR-001**: No fim de uma run, o sistema DEVE guardar os cookies renovados somente se a sessão usada no início ainda existir e não tiver sido alterada pelo usuário desde então.
- **FR-002**: Uma run NUNCA DEVE criar uma sessão do LinkedIn para um usuário que não tem uma no momento da gravação.
- **FR-003**: Uma run NUNCA DEVE sobrescrever uma sessão ou credenciais que o usuário gravou, trocou ou apagou depois do início da run.
- **FR-004**: A conferência e a gravação DEVEM ser seguras contra alterações simultâneas: se o usuário altera a sessão entre uma e outra, a alteração dele prevalece. A conferência DEVE usar o estado atual da sessão, e não uma cópia lida no início da run.
- **FR-005**: Descartar os cookies renovados por causa de uma alteração do usuário NÃO DEVE mudar o resultado da run.
- **FR-006**: O descarte DEVE ser registrado em log sem cookies, e-mail, senha ou qualquer conteúdo da sessão.
- **FR-007**: A recriptografia por rotação de chave NÃO DEVE contar como alteração do usuário.
- **FR-008**: O envio de sessão e de credenciais pelo próprio usuário DEVE continuar igual, incluindo a criação da primeira sessão.
- **FR-009**: DEVE haver testes automatizados para sessão desconectada, trocada, reconectada, com credenciais alteradas, inalterada e alterada no momento da gravação.
- **FR-010**: O bot local DEVE ser executado de verdade antes do merge, no Worker em Docker, com o navegador padrão sem janela e a imagem reconstruída no commit final das mudanças que o afetam, e o resultado DEVE ser registrado na PR sem dados pessoais. Essa execução DEVE enviar no máximo 1 candidatura no total, numa busca escolhida pelo usuário, e o bot DEVE ser parado assim que ela for enviada.
- **FR-011**: Nenhuma outra mudança de comportamento entra nesta correção. Ficam de fora as ressalvas não bloqueantes da revisão: repetição do erro ao gravar uma vaga, erro de banco no fim da run, indisponibilidade da IA marcando vagas como falhas, pastas temporárias órfãs, descarte de recursos internos e sandbox do navegador no compose.

### Key Entities

- **Sessão do LinkedIn**: acesso do usuário ao LinkedIn guardado pelo SaaS, uma por usuário: cookies, validade, credenciais opcionais e momento da última alteração. Pertence ao usuário, e só ele a cria ou remove.
- **Run do bot**: uma execução para um usuário e uma busca. Usa a sessão como estava no início e pode devolver cookies renovados no fim.
- **Registro da execução real**: evidência na PR com data, commit, host, navegador, resultado e log sem dados pessoais.

## Success Criteria *(mandatory)*

### Measurable Outcomes

- **SC-001**: Em 100% dos casos em que o usuário desconecta o LinkedIn durante uma run, ele continua desconectado depois que ela termina.
- **SC-002**: Em 100% dos casos em que o usuário altera a sessão ou as credenciais durante uma run, vale o que ele gravou por último.
- **SC-003**: Em 100% das runs concluídas sem alteração da sessão e com cookies válidos, os cookies renovados ficam guardados para a próxima run.
- **SC-004**: 0 runs concluídas passam a constar como falha por causa do descarte de cookies.
- **SC-005**: Todos os testes existentes continuam passando (427 na base deste branch), e os cenários do FR-009 estão cobertos.
- **SC-006**: A PR contém o registro de ao menos 1 execução real do bot local, do login ao envio de exatamente 1 candidatura, sem dados pessoais.

## Assumptions

- Qualquer alteração do usuário na sessão, mesmo só nas credenciais, faz a run descartar os cookies. Perder uma renovação custa pouco; desfazer uma decisão do usuário, não.
- Desconectar o LinkedIn não interrompe a run em andamento. Isso seria um comportamento novo, fora dos pontos da revisão.
- O isolamento por contexto, com um navegador compartilhado por worker, já foi aceito pelo revisor e não é rediscutido.
- A execução real usa a conta do LinkedIn do usuário e envia 1 candidatura de verdade. Por isso, só acontece com autorização explícita dele no momento de rodar.
- O Console não é exercitado: ele usa o mesmo código de análise e candidatura que o Worker.
- A PR #34 está aprovada, mas ainda não foi mergeada na `release/convertendo-para-saas`. Ela precisa entrar antes da PR #35, e os merges são feitos pelo revisor.
- O destino previsto da entrega é a própria PR #35 (`issue-10`). Como o branch foi refeito sobre `ca88c38`, atualizar a PR exige reescrever o histórico remoto, o que depende de autorização do usuário. A PR #36 é ajustada depois, fora deste escopo.
