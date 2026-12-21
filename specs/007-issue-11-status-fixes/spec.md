# Feature Specification: Issue 11: correção das ressalvas da revisão da PR #36 (fluxo de status da vaga)

**Feature Branch**: `007-issue-11-status-fixes` (criado a partir de `7c8d175`, head da PR #36 já rebaseado sobre a `release/convertendo-para-saas` com a #35 mergeada)
**Created**: 2026-12-21
**Status**: Draft
**Input**: User description: "resolva a issue 11 na PR 36" (antes: "resolva a issue 11 baseada no convertendo pra saas")

## Contexto

A issue #11 pede o fluxo de status da vaga (`Encontrada → Analisada → Incompatível | AutoAplicar |
ManualPendente → Aplicada | Falhou`), o registro de motivo, score e data de cada transição e a listagem
filtrada por status. A PR #36 já implementa tudo isso e foi aprovada com ressalvas, sem bloqueantes. A
última revisão (head `8c2cb1f`, conteúdo igual ao atual `7c8d175`) transformou as ressalvas em issues:

1. **#47 – Candidatura duplicada.** Se a execução for cancelada (timeout ou watchdog) logo depois de uma
   candidatura enviada com sucesso e antes de o resultado ser gravado, a vaga continua em `AutoAplicar` e a
   execução seguinte se candidata de novo. A revisão recomenda **corrigir antes do merge**.
2. **#48 – Transição inválida vira falha comum.** Uma mudança de status proibida pelo fluxo é bug de código,
   mas hoje é tratada como erro da vaga: conta uma tentativa e, na terceira, a vaga vira `Falhou` sem nenhum
   sinal de que existe um bug.
3. **#49 – Rollback da migração perde o status.** Ao desfazer a migração do fluxo de status, `Encontrada`,
   `Analisada` e `AutoAplicar` voltam todas como `Skipped`, sem aviso fora do comentário no código.

Referências no código (branch `issue-11`):
- `LinkedinBot.Infra.Saas/AppServices/CloudBotCycleAppService.cs:131-134` (`ProcessJobAsync`) e o `catch` em `:93-99`;
- `LinkedinBot.Domain.Saas/Services/JobTrackingService.cs` (`RecordDecisionAsync`, `RecordApplicationAsync`, `EnsureCanTransition`);
- `LinkedinBot.Infra.Saas/Data/Migrations/20261211180412_AddJobStatusFlow.cs` (`Down`).

Esta especificação cobre **somente** esses três pontos (regra do projeto: correções de revisão contêm só os
pontos citados). Fica **fora**: a #50 (`Domain.Saas` depende de FluentValidation), porque o problema vem de
PRs anteriores e depende de uma decisão do mantenedor (emendar a constitution ou mover os validators).

## Clarifications

### Session 2026-12-21

- Q: Quais ressalvas da PR #36 entram nesta correção? → A: Só #47, #48 e #49; a #50 fica para uma PR separada.
- Q: E se a gravação falhar depois de uma candidatura enviada? → A: Repetir a gravação algumas vezes, por poucos segundos; se ainda falhar, log de erro e a busca (que já descarta vagas "Candidatura enviada") evita a duplicata.
- Q: O que fazer numa transição inválida (#48)? → A: Log de erro, a vaga fica como está, sem contar tentativa, e a execução segue para a próxima vaga (sem abortar e sem marcar o run).

## User Scenarios & Testing *(mandatory)*

### User Story 1 - Uma vaga nunca recebe duas candidaturas do bot (Priority: P1)

Um usuário do SaaS tem uma vaga compatível com candidatura simplificada. O bot envia a candidatura e, no
mesmo instante, a execução é interrompida (tempo máximo atingido ou navegador travado). Mesmo assim, a vaga
aparece como `Aplicada` na listagem do usuário, e nenhuma execução seguinte se candidata a ela de novo.

**Why this priority**: Uma candidatura duplicada chega ao recrutador e prejudica a imagem do usuário. Não dá
para desfazer depois de enviada. É o único ponto que a revisão pede antes do merge.

**Independent Test**: Simular uma execução em que a candidatura é enviada com sucesso e o cancelamento chega
antes de o resultado ser gravado. A vaga deve terminar como `Aplicada`, com a transição registrada, e a
execução seguinte não deve tentar se candidatar a ela.

**Acceptance Scenarios**:

1. **Given** uma vaga em `AutoAplicar`, **When** o bot envia a candidatura com sucesso e a execução é cancelada logo em seguida, **Then** a vaga fica `Aplicada`, com data de candidatura e uma transição `AutoAplicar → Aplicada` registrada.
2. **Given** o cenário anterior, **When** a próxima execução encontra a mesma vaga na busca, **Then** ela não tenta se candidatar de novo.
3. **Given** uma vaga em `AutoAplicar`, **When** o bot não consegue concluir o formulário porque a execução foi cancelada no meio dele, **Then** a vaga continua em `AutoAplicar` para a próxima execução, como hoje.
4. **Given** uma vaga em `AutoAplicar`, **When** o bot envia a candidatura e a execução é cancelada, **Then** a execução continua terminando como cancelada (o cancelamento é respeitado logo depois da gravação).

---

### User Story 2 - Um bug no fluxo de status aparece, em vez de virar falha da vaga (Priority: P2)

Quando o código tenta uma mudança de status que o fluxo proíbe, quem opera o sistema vê nos logs um erro
identificável como bug do fluxo de status. A vaga não perde tentativas por isso e não vira `Falhou` em
silêncio; as outras vagas da execução continuam sendo processadas.

**Why this priority**: Não afeta o usuário enquanto não houver bug, mas, se houver, hoje ele fica escondido
atrás de vagas marcadas como `Falhou`. Não é urgente para o merge.

**Independent Test**: Forçar uma transição proibida durante o processamento de uma vaga. O log deve trazer um
erro que identifica a transição inválida, o contador de tentativas da vaga não deve mudar e a execução deve
seguir para a próxima vaga.

**Acceptance Scenarios**:

1. **Given** uma vaga em processamento, **When** o código tenta uma transição proibida pelo fluxo, **Then** um erro identificável como transição inválida é registrado no log, com o identificador da vaga e os status de origem e destino.
2. **Given** o cenário anterior, **When** o erro é tratado, **Then** a vaga mantém o status e o número de tentativas que tinha antes.
3. **Given** o cenário anterior repetido em três execuções, **When** a terceira termina, **Then** a vaga não vira `Falhou` por causa dessas transições inválidas.
4. **Given** uma falha comum da vaga (página fora do ar, erro temporário), **When** ela acontece, **Then** o comportamento é o de hoje: conta uma tentativa e, na terceira, a vaga vira `Falhou`.

---

### User Story 3 - Quem faz o rollback sabe o que vai perder (Priority: P3)

Quem precisa desfazer a migração do fluxo de status em produção encontra, no procedimento documentado e na
própria migração, o aviso de que o rollback é destrutivo: quais status viram `Skipped`, que o histórico de
transições é apagado e como guardar esses dados antes.

**Why this priority**: Rollback é raro e o comportamento já está no comentário do código. O risco é alguém
executá-lo sem saber da perda.

**Independent Test**: Ler a documentação de deploy/rollback do SaaS e a migração. As duas devem descrever a
perda e o mapeamento de cada status.

**Acceptance Scenarios**:

1. **Given** a documentação do projeto, **When** alguém procura como desfazer a migração do fluxo de status, **Then** encontra o aviso de perda, o mapeamento de cada status novo para o antigo e a orientação de guardar uma cópia das vagas e transições antes.
2. **Given** o rollback executado num banco com vagas em `Encontrada`, `Analisada` e `AutoAplicar`, **When** termina, **Then** o resultado é exatamente o documentado.

---

### Edge Cases

- A gravação do resultado da candidatura falha (banco indisponível) depois de um envio com sucesso: a
  gravação é repetida algumas vezes, por poucos segundos. Se ainda falhar, um erro identificável vai para o
  log (sem dados pessoais), a execução não cai por isso e a vaga não conta tentativa. Ela fica em
  `AutoAplicar`, mas não recebe nova candidatura: a busca já descarta vagas que o LinkedIn mostra como
  "Candidatura enviada".
- O cancelamento chega durante a gravação do resultado: a gravação não é abandonada no meio; a vaga termina
  `Aplicada` ou, se a gravação falhar, o caso anterior se aplica.
- O bot não consegue preencher o formulário sem cancelamento: a vaga vai para `ManualPendente`, como hoje.
- A transição inválida acontece numa vaga que já tinha tentativas acumuladas: o número não muda.
- Uma transição inválida e uma falha comum na mesma vaga, em execuções diferentes: só a falha comum conta.
- Rollback num banco sem vagas: nada é perdido e o aviso continua valendo.

## Requirements *(mandatory)*

### Functional Requirements

- **FR-001**: Depois de uma candidatura enviada com sucesso, o sistema DEVE gravar a vaga como `Aplicada` (com a transição e a data) mesmo que a execução tenha sido cancelada nesse intervalo.
- **FR-002**: A gravação do resultado de uma candidatura enviada NÃO DEVE ser interrompida pelo cancelamento da execução.
- **FR-003**: Depois de gravar o resultado, o sistema DEVE respeitar o cancelamento pendente e encerrar a execução como cancelada.
- **FR-004**: Quando a candidatura não foi concluída e a execução foi cancelada, a vaga DEVE continuar em `AutoAplicar` para a próxima execução.
- **FR-004a**: Se a gravação do resultado de uma candidatura enviada falhar, o sistema DEVE repetir a gravação algumas vezes, por no máximo poucos segundos no total; se todas falharem, DEVE registrar um erro identificável no log, sem derrubar a execução e sem contar tentativa da vaga.
- **FR-005**: O bot NUNCA DEVE enviar uma segunda candidatura para uma vaga que já foi enviada com sucesso por ele.
- **FR-006**: Uma tentativa de transição proibida pelo fluxo DEVE ser distinguível de uma falha comum da vaga.
- **FR-007**: Uma transição inválida DEVE gerar um registro de log de nível erro com o identificador da vaga e os status de origem e destino, sem dados pessoais nem conteúdo da vaga.
- **FR-008**: Uma transição inválida NÃO DEVE contar como tentativa da vaga nem levá-la a `Falhou`.
- **FR-009**: Uma transição inválida numa vaga NÃO DEVE interromper o processamento das demais vagas da execução nem mudar o resultado do run.
- **FR-010**: Falhas comuns da vaga DEVEM continuar contando tentativas e levando a `Falhou` no limite atual (3).
- **FR-011**: A documentação do projeto DEVE descrever o rollback da migração do fluxo de status como destrutivo: o mapeamento de cada status novo para o antigo, a perda do histórico de transições e a recomendação de guardar uma cópia dos dados antes.
- **FR-012**: A migração DEVE trazer o mesmo aviso junto ao rollback, apontando para a documentação.
- **FR-013**: O comportamento do rollback NÃO DEVE mudar (o modelo antigo não tem equivalente para `Encontrada`, `Analisada` e `AutoAplicar`).
- **FR-014**: Cada correção DEVE vir com testes automatizados que falhariam sem ela (FR-001 a FR-005 e FR-006 a FR-010).

### Key Entities

- **Vaga do usuário**: vaga encontrada para um usuário, com status atual, número de tentativas, motivo e datas (encontrada, analisada, aplicada).
- **Transição de status**: registro de cada mudança de status da vaga, com origem, destino, motivo, score e data.
- **Execução do bot**: uma passagem do bot na nuvem por uma busca do usuário, que pode terminar concluída, cancelada ou com falha.

## Success Criteria *(mandatory)*

### Measurable Outcomes

- **SC-001**: Em 100% dos casos simulados de cancelamento logo após uma candidatura enviada, a vaga termina `Aplicada` e a execução seguinte faz 0 novas candidaturas para ela.
- **SC-001a**: Uma falha temporária do banco que dure menos que o intervalo de repetição não impede que a vaga termine `Aplicada`.
- **SC-002**: Em 100% dos casos simulados de transição inválida, o número de tentativas da vaga não muda e há exatamente 1 registro de erro identificável por ocorrência.
- **SC-003**: Uma vaga sujeita só a transições inválidas em 3 execuções seguidas termina com o mesmo status que tinha no início.
- **SC-004**: Alguém que nunca viu a migração encontra o aviso de rollback destrutivo e o mapeamento de status em menos de 2 minutos a partir do README.
- **SC-005**: Todos os testes automatizados existentes continuam passando, e a compilação não ganha avisos novos.

## Assumptions

- O escopo são as ressalvas do diff da PR #36 que viraram as issues #47, #48 e #49. A #50 fica fora, por vir de PRs anteriores e depender de decisão do mantenedor.
- Para a #49, a opção escolhida é **documentar** o rollback destrutivo: o modelo antigo só tem `Applied`, `Skipped`, `Failed` e `Incompatible`, então não existe mapeamento fiel para `Encontrada`, `Analisada` e `AutoAplicar`.
- Para a #48 (confirmado na clarificação), a transição inválida é registrada como erro e a execução segue para a próxima vaga, sem abortar a execução e sem mudar o resultado do run, para que um bug numa vaga não impeça as candidaturas das outras.
- A correção é entregue no branch da PR #36 (`issue-11`), seguindo a constitution vigente (commits `fix:`) e as skills `dotnet-architecture` e `dotnet-test`.
- Não há mudança de banco, de endpoints nem de configuração; o bot local não é afetado (as mudanças ficam no ciclo do bot na nuvem, no serviço de transições e na documentação).
- Os testes de API não precisam ser executados para estas correções, pois nenhum endpoint muda.
