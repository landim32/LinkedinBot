# Feature Specification: Issue 9: correção dos 2 bugs bloqueantes da fila do bot na nuvem (PR #34)

**Feature Branch**: `005-issue-9-queue-fixes` (criado a partir de `origin/issue-9` = `60eb082`, que é a `release/convertendo-para-saas` atual + o commit da issue 9)
**Created**: 2026-12-18
**Status**: Draft
**Input**: User description: "resolva a issue 9 baseada na release/convertendo-para-saas"

## Contexto

A issue #9 (fila de execução por usuário com Hangfire) já está implementada na PR #34
(`issue-9` → `release/convertendo-para-saas`). O branch dela está em dia com a release: um commit à frente
e nenhum atrás. A revisão mais recente (`CHANGES_REQUESTED`, head `60eb082`) e a revisão de conformidade
com a constitution v3.0.x aprovam todo o resto e deixam **dois bugs bloqueantes**. Resolver a issue 9
significa corrigir esses dois bugs para que a PR #34 possa ser mergeada.

1. **A mesma run pode rodar duas vezes em paralelo.** O armazenamento da fila usa os tempos padrão: um
   job em execução volta a ficar visível na fila depois de 30 min, e a trava por usuário expira depois de
   10 min. Isso conflita com o tempo máximo de uma run (`BotQueue:RunTimeoutMinutes`, padrão 30). Uma run
   longa pode ser pega por outro worker e a trava "expirada" do usuário é descartada. O resultado são dois
   ciclos simultâneos para o mesmo usuário, na mesma sessão do LinkedIn.
2. **Uma falha ao gravar uma run quebra o resto do lote do dispatch.** O dispatcher grava as runs de
   vários usuários na mesma unidade de trabalho. Quando a gravação de uma run falha por qualquer motivo
   que não seja "usuário já tem run ativa", por exemplo uma busca apagada entre a listagem e a gravação, a
   run com falha continua pendente. A partir daí, todas as gravações seguintes do lote falham. A remoção
   de uma run que não pôde ser enfileirada tem o mesmo problema.

Referências no código (commit `60eb082`):
- `LinkedinBot.Application/SaasInitializer.cs:141-143`: opções do armazenamento da fila;
- `LinkedinBot.Infra.Saas/Jobs/BotRunJob.cs`: trava por usuário;
- `LinkedinBot.Infra.Saas/Repositories/SaasBotQueueStoreRepository.cs:50-81`: `TryAddRunAsync` e `DeleteRunAsync`;
- `LinkedinBot.Domain.Saas/Services/BotDispatchService.cs:75,119`: chamadas no dispatch.

Esta especificação cobre **somente** esses dois bugs (regra do projeto: correções de revisão contêm só os
pontos citados).

## Clarifications

### Session 2026-12-18

- Q: Como impedir que a run volte para a fila no meio da execução? → A: Reserva renovada: o worker renova a reserva do job enquanto ele roda; se o worker morrer, o job volta à fila depois que a trava do usuário expirar (ver a última pergunta). A trava do usuário passa a valer mais que o tempo máximo da run, com folga.
- Q: O que a spec cobre? → A: Só os 2 bugs bloqueantes da revisão da PR #34, partindo de `origin/issue-9` (já em cima da release). A issue 9 não é refeita do zero.
- Q: Quanto a trava do usuário deve durar além do tempo máximo da run? → A: Tempo máximo da run + 5 min fixos (padrão: 30 + 5 = 35 min).
- Q: Quanto tempo um job deve levar para voltar à fila depois que o worker cai? → A: Tempo máximo da run + 6 min (padrão 36 min), 1 min depois de a trava expirar. Substitui a resposta inicial (1 min), que faria as 3 tentativas baterem na trava e mandaria a run para dead-letter em uns 8 min.

## User Scenarios & Testing *(mandatory)*

### User Story 1 - Uma run longa nunca roda em dobro (Priority: P1)

Um usuário do SaaS tem uma busca cuja execução demora perto do tempo máximo de uma run, ou mais que 10
minutos. Enquanto a run dele está em andamento, nenhum outro worker pode começar a mesma run nem uma
segunda run desse usuário. A sessão do LinkedIn do usuário é usada por um único ciclo de cada vez.

**Why this priority**: Dois ciclos simultâneos na mesma conta do LinkedIn podem gerar candidaturas
duplicadas e comportamento suspeito para o LinkedIn, que pode bloquear a conta. Quebra a garantia central
da fila ("uma run ativa por usuário").

**Independent Test**: Verificar, com as configurações em vigor, que a reserva do job é renovada enquanto
ele roda e que a trava do usuário dura mais que o tempo máximo de uma run. Verificar também que uma
configuração em que isso não vale impede o serviço de subir.

**Acceptance Scenarios**:

1. **Given** o tempo máximo de uma run configurado com o padrão (30 min), **When** uma run dura até esse limite, **Then** o job não volta a ficar disponível para outro worker e a trava do usuário continua válida até a run terminar.
2. **Given** o tempo máximo de uma run configurado com um valor acima de 30 min (ex.: 60 min), **When** uma run dura mais de 30 min, **Then** continua existindo um único ciclo para aquele usuário.
3. **Given** uma configuração em que a renovação da reserva do job está desligada ou a trava do usuário seria menor que o tempo máximo de uma run, **When** o CloudWorker sobe, **Then** ele recusa a subida com uma mensagem que nomeia a configuração inválida.

---

### User Story 2 - A falha de um usuário não atrapalha o dispatch dos outros (Priority: P1)

A cada ciclo, o dispatcher enfileira as buscas vencidas de vários usuários. Se a gravação da run de um
usuário falhar por qualquer motivo, só aquela busca fica de fora desse ciclo. As runs dos demais usuários
do mesmo lote são gravadas e enfileiradas normalmente.

**Why this priority**: Hoje, um único erro, por exemplo um usuário que apaga a busca no momento do
dispatch, deixa todos os outros usuários do lote sem execução naquele ciclo. Bugs assim se repetem a cada
minuto enquanto a condição existir.

**Independent Test**: Simular um lote com três buscas vencidas em que a gravação da segunda falha por um
erro que não é "run ativa duplicada". As outras duas runs precisam ser gravadas.

**Acceptance Scenarios**:

1. **Given** um lote com várias buscas vencidas, **When** a gravação da run de uma delas falha por violação de referência (busca apagada), **Then** as runs das demais buscas são gravadas e enfileiradas, e a busca com falha não deixa nada pendente.
2. **Given** um lote com várias buscas vencidas, **When** a gravação de uma run falha porque o usuário já tem uma run ativa, **Then** o comportamento atual continua: aquela busca é pulada e o restante do lote segue.
3. **Given** uma run gravada que não pôde ser enfileirada, **When** a remoção dessa run falha, **Then** a run não fica pendente e as gravações seguintes do lote funcionam.

---

### Edge Cases

- Uma run termina por tempo esgotado exatamente no limite configurado: a trava continua válida por mais
  5 min, tempo para fechar o navegador e gravar o resultado.
- O worker cai segurando a trava: o usuário fica bloqueado por no máximo o tempo máximo da run + 5 min;
  depois disso a trava expira e a próxima tentativa ou run segue normalmente.
- O CloudWorker para no meio de uma run, por exemplo num deploy ou numa queda. Como a reserva deixa de ser
  renovada, o job volta à fila em tempo máximo da run + 6 min, quando a trava do usuário já expirou, e a nova
  tentativa consegue rodar. Os mecanismos que já existem (tentativas e varredura de
  runs abandonadas) continuam valendo, e nenhuma run fica presa para sempre.
- A falha de gravação é um erro que não é de banco, por exemplo um cancelamento. A run com falha também não
  pode ficar pendente, e o erro continua sendo propagado como hoje.
- Uma falha de gravação seguida, no mesmo lote, de uma falha de "run ativa duplicada": as duas são tratadas
  de forma independente.

## Requirements *(mandatory)*

### Functional Requirements

- **FR-001**: Enquanto o worker que executa uma run estiver vivo, ele DEVE renovar a reserva do job, que NÃO DEVE voltar a ficar disponível para outro worker, qualquer que seja o tempo máximo configurado da run. Se o worker morrer, o job DEVE voltar à fila só depois que a trava do usuário expirar (tempo máximo da run + 6 min), para que a nova tentativa consiga a trava.
- **FR-002**: A trava por usuário DEVE permanecer válida durante todo o tempo máximo configurado de uma run mais 5 minutos fixos (padrão: 35 min).
- **FR-003**: O CloudWorker DEVE recusar a subida quando a renovação da reserva do job estiver desligada, quando o job puder voltar à fila antes de a trava do usuário expirar ou quando a validade da trava do usuário for menor que o tempo máximo de uma run + 5 min.
- **FR-004**: A validade da trava do usuário DEVE ser derivada automaticamente do tempo máximo da run configurado (tempo máximo + 5 min), sem exigir que o operador ajuste dois valores à mão.
- **FR-005**: Quando a gravação de uma run falhar por qualquer motivo, a run com falha NÃO DEVE permanecer pendente na unidade de trabalho do dispatch.
- **FR-006**: Quando a remoção de uma run falhar, a run NÃO DEVE permanecer pendente na unidade de trabalho do dispatch.
- **FR-007**: O tratamento atual de "usuário já tem run ativa" (pular a busca e seguir o lote) DEVE continuar igual.
- **FR-008**: Erros que não são "run ativa duplicada" DEVEM continuar sendo propagados ao chamador como hoje. Só o estado pendente é limpo.
- **FR-009**: Cada correção DEVE ter teste automatizado: um teste das opções da fila e da validação na subida, e um teste de que a falha de gravação ou remoção não afeta as gravações seguintes.
- **FR-010**: Nenhuma outra mudança de comportamento entra nesta correção. Ficam de fora a varredura por `QueuedAt`, a FK ao apagar uma busca e a atualização dos pacotes 8.0.11.

### Key Entities

- **Run do bot (BotRun)**: uma execução do bot para um usuário e uma busca, com estado (na fila, em execução, concluída, com falha, abandonada) e horários.
- **Configuração da fila (BotQueue)**: tempo máximo de uma run, número de tentativas e intervalos entre elas. A validade da trava depende dela.

## Success Criteria *(mandatory)*

### Measurable Outcomes

- **SC-001**: Com qualquer tempo máximo de run aceito na subida, 0 casos de duas execuções simultâneas para o mesmo usuário.
- **SC-002**: 100% das configurações sem renovação da reserva, ou com a trava menor que o tempo máximo de uma run + 5 min, são recusadas na subida.
- **SC-003**: Num lote de N buscas vencidas com uma falha de gravação, N−1 runs são gravadas e enfileiradas no mesmo ciclo.
- **SC-004**: A suíte de testes existente continua passando (348 testes no commit revisado), e os testes novos cobrem os dois bugs.
- **SC-005**: Depois da queda de um worker, o job da run interrompida volta à fila em tempo máximo da run + 6 min (padrão 36 min), depois de a trava do usuário expirar.

## Assumptions

- A versão da biblioteca de fila em uso (Hangfire.PostgreSql 1.20.x) oferece a reserva renovada (`UseSlidingInvisibilityTimeout`) e permite configurar a validade da trava (`DistributedLockTimeout`). Um tempo fixo sem renovação foi descartado na clarificação.
- Os mecanismos que já existem para runs presas, que são as tentativas automáticas e a varredura de runs abandonadas, continuam como estão.
- A entrega é feita na própria PR #34: o branch `005-issue-9-queue-fixes` vai por push para `issue-9`. O merge é feito pelo revisor. As PRs #35 e #36 são rebaseadas depois, fora deste escopo.
- Não há mudança de banco nem de API, e nenhuma migration nova.
- Se a correção criar uma chave de configuração nova, ela é espelhada no `appsettings.example.json` do CloudWorker e documentada, como pede a constitution.
