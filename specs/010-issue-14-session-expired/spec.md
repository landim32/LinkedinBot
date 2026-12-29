# Feature Specification: Issue 14: detectar sessão do LinkedIn expirada e notificar

**Feature Branch**: `010-issue-14-session-expired` (criado a partir de `c49b365`, a entrega da issue #13, PR #65 ainda aberto)
**Created**: 2026-12-28
**Status**: Draft
**Input**: User description: "resolva a issue 14" (*Detectar sessão do LinkedIn expirada e notificar*)

## Contexto

A issue #14 pede três coisas para o bot na nuvem:

1. detectar logout ou checkpoint de verificação;
2. pausar o bot do usuário;
3. notificar por e-mail e no painel para reconectar.

Situação em `c49b365`:

| Pedido da issue | Hoje | O que falta |
|---|---|---|
| Detectar | O login só é conferido no início da execução, e qualquer falha (sessão expirada, verificação, senha recusada, lentidão) tem o mesmo motivo genérico | Distinguir os casos e perceber a queda da sessão no meio da execução |
| Pausar | Só o usuário pausa. Com a sessão caída, o bot tenta de novo a cada intervalo da busca, sem fim | Pausar automaticamente e saber que a pausa não foi do usuário |
| Notificar no painel | O motivo aparece só no histórico de execuções | Um aviso próprio, consultável pelo painel, enquanto for preciso reconectar |
| Notificar por e-mail | O sistema não envia e-mails | **Fora do escopo** (decisão do usuário, 2026-12-28) |

O painel web ainda não existe (#21). Aqui, "no painel" significa que os dados do aviso ficam disponíveis
para ele; a tela é da #21.

## Clarifications

### Session 2026-12-28

- Q: O que acontece com o bot quando o usuário reconecta o LinkedIn? → A: Retoma sozinho, exceto se o próprio usuário também o tiver pausado; a próxima execução confere o acesso e, se ele continuar perdido, pausa e avisa de novo.
- Q: O aviso por e-mail, pedido na issue, deve existir? → A: Não. Removido do escopo por decisão do usuário (2026-12-28); o aviso é só o do painel (`accessLost`).
- Q: O que fazer quando o acesso não é confirmado em várias execuções seguidas? → A: Pausar e avisar o usuário (no painel) após 3 execuções seguidas, com o motivo "acesso não confirmado".

## User Scenarios & Testing *(mandatory)*

### User Story 1 - O bot para quando perde o acesso ao LinkedIn (Priority: P1)

Quando o LinkedIn encerra a sessão, pede uma verificação ou recusa o login, o bot daquele usuário para e
fica pausado, em vez de insistir a cada intervalo.

**Why this priority**: Insistir no login com a sessão caída pode levar o LinkedIn a restringir a conta do
usuário. As outras histórias dependem desta.

**Independent Test**: Simular cada tipo de perda de acesso, no início e no meio de uma execução, e verificar
que o bot fica pausado com o motivo certo e que nenhuma execução nova começa.

**Acceptance Scenarios**:

1. **Given** uma sessão expirada e nenhuma credencial guardada, **When** a execução começa, **Then** ela termina sem processar vagas e o bot fica pausado com o motivo "sessão expirada".
2. **Given** uma sessão expirada e credenciais guardadas, **When** o bot consegue entrar de novo com elas, **Then** a execução segue normalmente, sem pausa nem aviso.
3. **Given** que o LinkedIn pede uma verificação de segurança, **When** o bot a encontra, **Then** ele não tenta resolvê-la e fica pausado com o motivo "verificação necessária".
4. **Given** credenciais guardadas que o LinkedIn recusa, **When** o bot tenta entrar, **Then** ele tenta uma única vez e fica pausado com o motivo "login recusado".
5. **Given** uma execução com vagas já processadas, **When** a sessão cai no meio, **Then** a execução para, o que foi concluído continua registrado e as demais vagas mantêm o status, sem tentativa contada.
6. **Given** um usuário pausado por perda de acesso, **When** chega a hora de suas buscas, **Then** nenhuma execução começa, e os outros usuários não são afetados.

---

### User Story 2 - O usuário vê no painel que precisa reconectar e retoma o bot (Priority: P2)

Ao consultar o bot, o usuário vê que ele parou por falta de acesso ao LinkedIn, desde quando e por quê. Ao
reconectar, o bot volta a funcionar sozinho.

**Why this priority**: Sem isso o usuário não sabe diferenciar essa pausa da que ele mesmo fez nem como sair dela.

**Independent Test**: Com o bot pausado por perda de acesso, consultar a situação, enviar uma sessão nova e
verificar que o aviso some e que as buscas voltam a ser agendadas.

**Acceptance Scenarios**:

1. **Given** um bot pausado por perda de acesso, **When** o usuário consulta a situação, **Then** vê que precisa reconectar, o motivo e a data da detecção.
2. **Given** um bot pausado pelo próprio usuário, **When** ele consulta a situação, **Then** não há aviso de reconexão.
3. **Given** um bot pausado por perda de acesso, **When** o usuário salva uma sessão ou credenciais novas, **Then** o aviso some e o bot é retomado automaticamente.
4. **Given** um usuário que também pausou o bot por conta própria, **When** ele reconecta, **Then** o aviso some, mas o bot continua pausado até que ele o retome.
5. **Given** um bot pausado por perda de acesso, **When** o usuário o retoma sem reconectar (por exemplo, depois de concluir a verificação no próprio navegador), **Then** a próxima execução confere o acesso e, se ele continuar perdido, o bot é pausado e o usuário avisado de novo.

---

### Edge Cases

- **Lentidão, queda de rede ou página do LinkedIn que não carrega**: não é perda de acesso. A execução termina sem processar vagas, e o bot não é pausado nem o usuário avisado.
- **O acesso não pôde ser confirmado em 3 execuções seguidas**: o bot é pausado com o motivo "acesso não confirmado" e o usuário é avisado. Uma execução com acesso confirmado zera a contagem.
- **Uma queda curta de rede com várias buscas vencidas**: depois de um acesso não confirmado, a próxima execução do usuário espera 30 minutos, para que a queda não some 3 execuções seguidas em poucos minutos. Acesso confirmado, reconexão ou retomada encerram a espera (decisão da revisão do PR #66, 2026-12-29).
- **O usuário reconecta enquanto uma execução com a sessão antiga ainda roda**: a queda da sessão antiga não pausa o bot nem gera aviso.
- **O usuário pausa o bot durante a execução que perde o acesso**: valem as duas coisas: o aviso de reconexão é criado e a pausa do usuário é mantida.
- **A sessão cai logo após o envio de uma candidatura**: a candidatura continua registrada, como hoje.
- **A sessão cai na coleta das vagas externas**: a execução também para e o bot é pausado, embora outras falhas dessa coleta não interrompam a execução.
- **Uma vaga específica não abre, mas a sessão continua válida**: é erro da vaga, tratado como hoje.
- **O usuário desconecta o LinkedIn enquanto há aviso**: o aviso permanece até que ele conecte de novo ou retome o bot.
- **O usuário apaga só as credenciais ou salva uma sessão inválida**: não conta como reconexão.

## Requirements *(mandatory)*

### Functional Requirements

**Detecção**

- **FR-001**: O bot na nuvem DEVE conferir o acesso ao LinkedIn no início de cada execução e reconhecer a perda de acesso também durante a execução, nas duas coletas, na abertura das vagas e na candidatura.
- **FR-002**: Toda perda de acesso DEVE ter um destes motivos: sessão expirada, verificação necessária, login recusado ou acesso não confirmado.
- **FR-003**: Se a sessão expirou e há credenciais guardadas, o bot DEVE tentar entrar com elas uma única vez por execução, no início; a perda só é declarada se essa tentativa falhar. Se a sessão cair no meio da execução, o bot NÃO DEVE tentar entrar de novo.
- **FR-004**: O bot NÃO DEVE tentar resolver verificações de segurança nem esperar que alguém as conclua na nuvem.
- **FR-005**: Falhas de rede, lentidão ou página não carregada NÃO DEVEM ser tratadas como perda de acesso; se o acesso não puder ser confirmado em 3 execuções seguidas, o bot DEVE ser pausado com o motivo "acesso não confirmado". Depois de cada acesso não confirmado, nenhuma execução do usuário DEVE começar por 30 minutos, salvo reconexão ou retomada (decisão da revisão do PR #66, 2026-12-29).

**Pausa**

- **FR-006**: Ao detectar a perda de acesso, o sistema DEVE encerrar a execução, sem repeti-la, e pausar o bot daquele usuário, e só dele.
- **FR-007**: As vagas não concluídas DEVEM manter o status e a contagem de tentativas; as já concluídas DEVEM continuar registradas.
- **FR-008**: O sistema DEVE distinguir a pausa por perda de acesso da pausa feita pelo usuário, e uma NÃO DEVE apagar a outra.
- **FR-009**: Enquanto durar a pausa, nenhuma execução do usuário DEVE começar, inclusive as que já estavam na fila.
- **FR-010**: A perda de acesso de uma sessão que o usuário já substituiu NÃO DEVE pausar o bot nem gerar aviso.

**Reconexão**

- **FR-011**: Salvar uma sessão ou credenciais válidas DEVE remover o aviso e a pausa por perda de acesso; a pausa feita pelo usuário DEVE continuar. O acesso é conferido na próxima execução; se continuar perdido, valem uma nova pausa e um novo aviso.
- **FR-012**: Os cookies renovados pelo próprio bot NÃO DEVEM contar como reconexão.
- **FR-013**: O usuário DEVE poder retomar o bot sem reconectar; isso remove o aviso e as duas pausas, e a próxima execução confere o acesso de novo.

**Notificação**

- **FR-014**: A consulta da situação do bot DEVE informar se é preciso reconectar, o motivo e a data da detecção, somente ao dono.
- **FR-015**: O histórico DEVE mostrar, na execução interrompida, o motivo específico da perda de acesso.
- **FR-019**: O aviso e os logs NUNCA DEVEM conter senha, cookies, códigos de verificação ou endereços de verificação do LinkedIn, e os logs NÃO DEVEM conter o e-mail do usuário.

**Garantias**

- **FR-020**: O comportamento do bot local (Console e Worker) NÃO DEVE mudar, inclusive a espera pela verificação e o código digitado no terminal.
- **FR-021**: Usuários e pausas anteriores a esta mudança DEVEM continuar funcionando; as pausas existentes são tratadas como feitas pelo usuário.
- **FR-022**: Cada comportamento novo DEVE vir com testes automatizados que falhariam sem ele.

### Key Entities

- **Situação do bot do usuário**: passa a guardar, além da pausa do usuário, a necessidade de reconexão, com motivo, data da detecção, a contagem de execuções seguidas sem confirmação do acesso e até quando esperar depois de uma delas.
- **Motivo da perda de acesso**: sessão expirada, verificação necessária, login recusado ou acesso não confirmado.
- **Execução do bot**: registro existente, que passa a mostrar o motivo específico.

## Success Criteria *(mandatory)*

### Measurable Outcomes

- **SC-001**: Em 100% dos casos simulados de sessão expirada, verificação e login recusado, o bot fica pausado com o motivo correto na mesma execução em que o problema aparece.
- **SC-002**: Depois da pausa, há 0 novas tentativas de acesso ao LinkedIn até o usuário reconectar ou retomar o bot.
- **SC-003**: Nenhuma falha isolada de rede ou lentidão simulada pausa o bot ou gera aviso.
- **SC-004**: 0 vagas perdem status ou ganham tentativa por causa da queda da sessão.
- **SC-006**: Depois de reconectar, as buscas vencidas voltam a ser agendadas em até 2 minutos, sem outra ação do usuário.
- **SC-007**: 0 ocorrências de senha, cookies ou códigos de verificação em avisos e logs.
- **SC-008**: Os testes automatizados que passavam antes continuam passando, e a compilação não ganha avisos novos.

## Assumptions

- A entrega parte da #13 porque as duas mexem no mesmo ciclo do bot. O PR desta só deve ser integrado depois do PR #65.
- Reconectar usa os meios que já existem (envio da sessão ou das credenciais); não há fluxo novo de conexão.
- Uma execução interrompida por perda de acesso aparece como "não executada", como já ocorre hoje com falha de login, mesmo que tenha concluído algumas vagas.
- A mudança exige dados novos na situação do bot e, portanto, uma migração do banco do SaaS.
- Fora do escopo: telas do painel (#21), aviso na extensão (#15 a #20), avisos por outros canais, lembretes periódicos, aviso antecipado de sessão perto de expirar, e qualquer envio de e-mail.
