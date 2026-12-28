# Feature Specification: Issue 13: classificar candidatura simplificada x candidatura externa

**Feature Branch**: `009-issue-13-apply-type` (atualizado para `9108158`, `release/convertendo-para-saas` com as issues #3 a #12)
**Created**: 2026-12-22
**Status**: Draft
**Input**: User description: "resolva a issue 13 com base na release" (*Classificar Easy Apply x candidatura externa*)

## Contexto

A issue #13 pede três coisas para o bot na nuvem:

1. detectar se a vaga tem candidatura simplificada ou leva a um site externo;
2. mandar as externas compatíveis direto para `ManualPendente`, com a URL de candidatura;
3. mandar as simplificadas compatíveis para `AutoAplicar`.

Parte disso já chegou com as issues #10, #11 e #12. Situação na release (`9108158`):

| Pedido da issue | Hoje | O que falta |
|---|---|---|
| Detectar o tipo | Só existe "simplificada: sim ou não". Sem o botão esperado, a vaga é tratada como externa, mesmo encerrada ou mal carregada. O critério também aceita uma marca que o LinkedIn já usou nos dois tipos de botão | Reconhecer três casos: simplificada, externa e não identificada |
| Externas em `ManualPendente` | O encaminhamento existe, com código de motivo próprio, mas a busca na nuvem só traz vagas de candidatura simplificada, então quase nunca é usado | Fazer as externas chegarem à classificação |
| URL de candidatura | Não é obtida nem guardada | Obter, guardar e mostrar ao usuário |
| Simplificadas em `AutoAplicar` | Já funciona | Garantir com testes que continue assim |

A `main` tem um modo de candidatura externa para o bot local (PR #26) que não está na release. Ele serve só
de referência.

## Clarifications

### Session 2026-12-22

- Q: Como as vagas externas entram na busca na nuvem? → A: Em toda execução há duas coletas: primeiro a das simplificadas, como hoje, e depois a das externas, com limite próprio.
- Q: Qual é o limite da coleta de externas em cada execução? → A: Até 10 externas novas, em no máximo 3 páginas de resultados; as já conhecidas não contam, e os dois valores são configuráveis pelo operador.

## User Scenarios & Testing *(mandatory)*

### User Story 1 - Cada vaga compatível segue o caminho certo (Priority: P1)

O bot na nuvem identifica como se candidatar a cada vaga. As compatíveis com candidatura simplificada ficam
para o bot, e as compatíveis externas ficam para o usuário. Uma vaga cujo tipo não foi identificado não é
tratada como externa.

**Why this priority**: É o núcleo da issue. Um erro aqui faz o bot tentar uma candidatura impossível ou
entrega ao usuário uma vaga que o bot resolveria.

**Independent Test**: Rodar o ciclo com vagas compatíveis dos três tipos e verificar o status e o motivo de cada uma.

**Acceptance Scenarios**:

1. **Given** uma vaga compatível com candidatura simplificada, **When** o bot a classifica, **Then** ela vai para `AutoAplicar`.
2. **Given** uma vaga compatível cujo botão leva a um site externo, **When** o bot a classifica, **Then** ela vai direto para `ManualPendente`, com o motivo e o código de candidatura externa, sem passar por `AutoAplicar`.
3. **Given** uma vaga incompatível de qualquer tipo, **When** o bot a processa, **Then** ela vai para `Incompatível`, como hoje.
4. **Given** uma vaga compatível cujo tipo não foi identificado, **When** isso ocorre pela 1ª ou 2ª vez, **Then** ela mantém o status, com a tentativa contada, e a próxima execução tenta de novo.
5. **Given** uma vaga com duas tentativas contadas, **When** o tipo não é identificado pela 3ª vez, **Then** ela vai para `ManualPendente` com motivo e código próprios, diferentes dos de vaga externa.

---

### User Story 2 - O usuário recebe o endereço da candidatura externa (Priority: P2)

Ao abrir uma vaga externa pendente, o usuário encontra o endereço do site onde deve se candidatar.

**Why this priority**: Torna a pendência acionável e fornece o dado que a extensão (#16) vai abrir. Depende da US1.

**Independent Test**: Processar uma vaga externa compatível e verificar que a listagem e o detalhe trazem o
endereço de destino; repetir com um destino que o LinkedIn não informa.

**Acceptance Scenarios**:

1. **Given** uma vaga externa compatível, **When** o bot a encaminha, **Then** a listagem e o detalhe mostram a URL de candidatura.
2. **Given** uma vaga externa compatível cujo endereço não pôde ser obtido, **When** o bot a encaminha, **Then** ela vai para `ManualPendente` do mesmo jeito, sem URL de candidatura, e o usuário ainda tem o link da vaga no LinkedIn.
3. **Given** uma vaga externa, **When** o bot obtém o endereço, **Then** nenhum campo é preenchido e nada é enviado no site de destino.
4. **Given** uma vaga externa incompatível, **When** o bot a processa, **Then** o site externo não é aberto.

---

### User Story 3 - Vagas externas aparecem nas buscas do usuário (Priority: P3)

Depois de tratar as vagas de candidatura simplificada, cada execução na nuvem faz uma segunda coleta, e o
usuário passa a receber também as externas compatíveis com seu perfil.

**Why this priority**: Sem isso as US1 e US2 funcionam, mas quase nunca são acionadas. Vem por último porque
só é seguro ampliar a busca com a classificação correta.

**Independent Test**: Rodar uma busca com vagas dos dois tipos e verificar que as externas são registradas e
analisadas, e que as simplificadas recebem o mesmo número de candidaturas de antes.

**Acceptance Scenarios**:

1. **Given** uma busca com vagas dos dois tipos, **When** o bot roda, **Then** as simplificadas são processadas primeiro e as externas são registradas e analisadas em seguida.
2. **Given** uma execução que encaminha vagas externas, **When** ela termina, **Then** essas vagas não contaram no limite de candidaturas da execução.
3. **Given** a coleta das externas falha, **When** a execução termina, **Then** as candidaturas já feitas continuam registradas.
4. **Given** 10 externas já pendentes no topo dos resultados, **When** o bot roda de novo, **Then** elas não são analisadas outra vez e as externas novas das 3 primeiras páginas são coletadas, até o limite.

---

### Edge Cases

- **Vaga encerrada ou sem botão de candidatura**: é "não identificada", nunca externa.
- **Execução cancelada antes de guardar o encaminhamento**: a vaga continua em `Analisada`; a próxima execução a encaminha sem nova análise da IA.
- **A coleta das externas também traz vagas simplificadas**: elas são ignoradas nessa coleta e não ocupam o limite das externas.
- **Não há 10 externas novas nas 3 páginas**: a execução segue com as que encontrou, mesmo que nenhuma, sem erro.
- **O tempo da execução está acabando durante a coleta das externas**: a coleta para antes do tempo máximo, a execução termina normalmente e o restante fica para a próxima.
- **Vaga nova não identificada na coleta das externas**: é ignorada e não é registrada nem analisada.
- **Vaga já em `AutoAplicar` que agora aparece como externa**: vai para `ManualPendente` com motivo e URL, sem tentativa de candidatura.
- **O destino passa por redirecionamentos**: vale o primeiro endereço fora do LinkedIn; os seguintes acontecem quando o usuário o abre. Se não sair do LinkedIn, a URL é tratada como não obtida.
- **O endereço não aparece ou demora**: há um tempo máximo de espera, e a execução segue.
- **Endereço longo demais ou que não seja de uma página web**: não é guardado, nem cortado.
- **Vagas `ManualPendente` anteriores a esta mudança**: continuam visíveis, sem URL de candidatura, e não são reprocessadas.

## Requirements *(mandatory)*

### Functional Requirements

- **FR-001**: O bot na nuvem DEVE classificar cada vaga lida na busca como simplificada, externa ou não identificada.
- **FR-002**: A classificação DEVE se basear no que o botão de candidatura informa ao usuário, e não apenas na presença de um botão ou em uma marca comum aos dois tipos.
- **FR-003**: Uma vaga SÓ DEVE ser classificada como externa se houver um botão de candidatura que não seja o da simplificada.
- **FR-004**: Vagas simplificadas compatíveis DEVEM ir para `AutoAplicar`.
- **FR-005**: Vagas externas compatíveis DEVEM ir de `Analisada` direto para `ManualPendente`, com o motivo de candidatura externa registrado na vaga e na transição e o código já existente para esse caso.
- **FR-006**: Uma vaga compatível não identificada DEVE contar uma tentativa e manter o status; na 3ª tentativa, DEVE ir para `ManualPendente` com motivo e código próprios. A contagem é a mesma já usada para os outros erros da vaga.
- **FR-007**: Uma vaga em `AutoAplicar` que passe a ser externa DEVE ir para `ManualPendente` com o mesmo motivo, código e URL das demais externas, sem tentativa de candidatura.
- **FR-008**: O sistema DEVE obter e guardar a URL de candidatura das vagas externas compatíveis, e só delas.
- **FR-009**: Uma falha ao obter a URL NÃO DEVE impedir o encaminhamento da vaga nem interromper a execução.
- **FR-010**: A URL guardada DEVE ser um endereço web (http ou https) fora do LinkedIn, com até 2048 caracteres.
- **FR-011**: O bot NUNCA DEVE preencher ou enviar nada no site externo, DEVE obter o endereço sem carregar esse site sempre que possível e DEVE fechar qualquer página que a candidatura abrir.
- **FR-012**: A listagem e o detalhe da vaga DEVEM mostrar a URL de candidatura, somente ao dono da vaga.
- **FR-013**: A URL de candidatura NÃO DEVE ser registrada em log.
- **FR-014**: Toda execução na nuvem DEVE fazer duas coletas: primeiro a das vagas simplificadas, com o filtro e o limite de hoje, e depois a das externas, com limite próprio.
- **FR-014a**: A coleta das externas SÓ DEVE começar depois de processadas as vagas da primeira coleta, e uma falha nela NÃO DEVE desfazer nem marcar como falho o que a primeira já concluiu.
- **FR-014b**: A coleta das externas DEVE parar ao reunir 10 vagas externas novas ou ao percorrer 3 páginas de resultados, o que vier primeiro. Os dois valores DEVEM ser configuráveis pelo operador, e um valor menor que 1 DEVE ser recusado na subida.
- **FR-014c**: Uma vaga já registrada para o usuário NÃO DEVE contar como nova. Se ela já foi encaminhada ou concluída, é ignorada; se ficou no meio do processamento, continua de onde parou.
- **FR-015**: Vagas externas NÃO DEVEM contar no limite de candidaturas da execução nem receber nova tentativa automática depois de encaminhadas.
- **FR-016**: O resultado do bot local (Console e Worker) NÃO DEVE mudar: mesmo filtro de busca e nenhuma candidatura a vagas externas.
- **FR-017**: Vagas gravadas antes desta mudança DEVEM continuar sendo listadas e abertas sem erro.
- **FR-018**: Cada comportamento novo DEVE vir com testes automatizados que falhariam sem ele.

### Key Entities

- **Vaga coletada**: passa a ter o tipo de candidatura (simplificada, externa ou não identificada).
- **Vaga do usuário**: passa a ter a URL de candidatura externa, opcional e distinta do link da vaga no LinkedIn.
- **Código do motivo da pendência**: lista existente da #12, com um valor novo para tipo não identificado.
- **Transição de status**: registro existente de cada mudança, com o motivo do encaminhamento.

## Success Criteria *(mandatory)*

### Measurable Outcomes

- **SC-001**: Em 100% dos casos simulados, vagas compatíveis dos três tipos terminam no status e com o motivo e o código previstos.
- **SC-002**: Nenhuma vaga sem botão de candidatura é apresentada ao usuário como externa.
- **SC-003**: Em 100% dos casos simulados em que o LinkedIn informa o destino, a vaga externa compatível mostra a URL de candidatura.
- **SC-004**: 0 tentativas de candidatura automática em vagas externas e 0 dados enviados a sites externos.
- **SC-005**: Uma falha ao obter o endereço externo não impede o processamento de nenhuma das vagas seguintes.
- **SC-006**: Numa busca com resultados dos dois tipos, as externas compatíveis aparecem na lista de pendências do usuário ao fim da execução.
- **SC-006a**: Nenhuma execução analisa mais externas novas que o limite configurado, e vagas já encaminhadas geram 0 novas análises da IA.
- **SC-007**: Os testes automatizados que passavam antes continuam passando, e a compilação não ganha avisos novos.

## Assumptions

- O fluxo de status da #11 já permite as transições usadas aqui e não muda.
- Acionar o botão de candidatura externa só para obter o endereço é aceitável, porque o LinkedIn nem sempre mostra o destino na página da vaga. O LinkedIn pode registrar esse clique.
- Os textos dos motivos ficam em inglês, como os atuais.
- A #12 já está na release: esta entrega usa os códigos de motivo dela e não muda o tratamento dos formulários.
- A mudança exige um dado novo na vaga e, portanto, uma migração do banco do SaaS.
- A segunda coleta aumenta a duração da execução e o número de análises da IA; o limite próprio controla esse custo.
- Fora do escopo: preencher sites externos, trazer o modo externo da `main`, telas do painel (#21) e da extensão (#15, #16, #18 e #19).
