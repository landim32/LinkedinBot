# Feature Specification: Issue 12: formulário não reconhecido vira pendência manual com motivo e perguntas

**Feature Branch**: `issue-12-v2` (criado a partir de `5e4ba96`, `release/convertendo-para-saas` com as issues #3 a #11)
**Created**: 2026-12-22
**Status**: Draft
**Input**: User description: "resolva a issue 12" (*Trocar pausa interativa por status ManualPendente*)

## Contexto

A issue #12 pede três coisas para o bot na nuvem, onde não há ninguém para responder a uma pausa:

1. marcar como `ManualPendente` a vaga cujo formulário o bot não reconhece;
2. guardar o motivo e as perguntas/campos não respondidos;
3. descartar a candidatura parcial com segurança e seguir para a próxima vaga.

Parte disso já chegou com as issues #10 e #11. Situação em `5e4ba96`:

| Pedido da issue | Hoje | O que falta |
|---|---|---|
| Marcar `ManualPendente` | O bot na nuvem não pausa, e a vaga já vai para `ManualPendente` | Garantir com testes que continue assim |
| Motivo | Um único motivo genérico para qualquer candidatura não concluída | Dizer o que aconteceu e em que etapa |
| Perguntas/campos | Nada é guardado | Guardar e mostrar ao usuário |
| Descartar a candidatura parcial | O bot tenta descartar, mas não verifica se conseguiu | Confirmar o descarte e avisar quando não houver confirmação |
| Seguir para a próxima vaga | Já segue | Garantir que nada da vaga anterior afete a próxima |

Existe uma tentativa anterior na branch local `issue-12` (spec `002-manual-pending-forms`), feita sobre uma
base antiga. Ela serve só de referência.

## Clarifications

### Session 2026-12-22

- Q: O que fazer com a vaga quando a candidatura falha por erro técnico, e não pelo formulário? → A: Ela continua em `AutoAplicar` e é tentada de novo nas próximas execuções; na 3ª falha vai para `ManualPendente`. Se o erro ocorrer no envio, não há nova tentativa.
- Q: Como o motivo da pendência é informado a quem consome os dados? → A: O texto atual mais um código fixo por causa, na listagem e no detalhe; vagas externas também ganham um código.

## User Scenarios & Testing *(mandatory)*

### User Story 1 - O usuário entende por que a vaga ficou para ele (Priority: P1)

O bot na nuvem começa a preencher a candidatura simplificada de uma vaga compatível e não consegue
terminar. A vaga aparece para o usuário como `ManualPendente`, com um motivo que diz o que impediu o bot e
em que etapa ele parou.

**Why this priority**: É o núcleo da issue. A vaga é compatível e o usuário precisa saber que cabe a ele
terminar, sem confundir esse caso com o de vaga externa.

**Independent Test**: Rodar o ciclo com uma vaga cujo formulário tem uma etapa não reconhecida e verificar
que ela termina `ManualPendente`, com motivo e etapa, na listagem e no histórico.

**Acceptance Scenarios**:

1. **Given** uma vaga em `AutoAplicar`, **When** o bot chega a uma etapa sem ação reconhecida, **Then** a vaga fica `ManualPendente` com o motivo "etapa não reconhecida" e o número da etapa, e a transição é registrada com o mesmo motivo.
2. **Given** uma vaga em `AutoAplicar`, **When** o formulário continua recusando as respostas depois da nova tentativa do bot, **Then** a vaga fica `ManualPendente` com o motivo "respostas recusadas" e o número da etapa.
3. **Given** uma vaga em `AutoAplicar`, **When** o bot atinge o limite de etapas sem chegar ao envio, **Then** a vaga fica `ManualPendente` com o motivo "limite de etapas atingido".
4. **Given** vagas pendentes por formulário e vagas pendentes por serem externas, **When** o usuário filtra por `ManualPendente`, **Then** as duas aparecem, cada uma com o código e o texto do seu motivo.
5. **Given** uma vaga `ManualPendente`, **When** o bot roda de novo, **Then** ele não tenta se candidatar a ela.
6. **Given** uma vaga em `AutoAplicar`, **When** a candidatura falha por erro técnico pela 1ª ou 2ª vez, **Then** a vaga continua em `AutoAplicar`, com a tentativa contada, e a próxima execução tenta de novo.
7. **Given** uma vaga com duas falhas contadas, **When** a candidatura falha por erro técnico pela 3ª vez, **Then** a vaga fica `ManualPendente` com o motivo "erro técnico".

---

### User Story 2 - O usuário sabe o que falta responder (Priority: P2)

No detalhe de uma vaga pendente por formulário, o usuário vê quais perguntas ou campos da etapa ficaram sem
resposta aceita e chega ao LinkedIn sabendo o que preencher.

**Why this priority**: Torna a pendência acionável e fornece os dados que a extensão (#16, #17 e #18) vai
usar. Depende da US1.

**Independent Test**: Provocar a parada numa etapa com perguntas conhecidas, umas respondidas e outras não,
e verificar que o detalhe da vaga lista só as não respondidas.

**Acceptance Scenarios**:

1. **Given** o bot parou numa etapa com campos vazios ou recusados, **When** o usuário abre o detalhe da vaga, **Then** vê o texto e o tipo de cada um deles e, nos campos de escolha, as opções oferecidas.
2. **Given** a etapa também tinha campos já preenchidos e aceitos, **When** o usuário abre o detalhe, **Then** esses campos não aparecem na lista.
3. **Given** o bot parou numa etapa sem perguntas identificáveis, **When** o usuário abre o detalhe, **Then** vê o motivo e a etapa, com a lista vazia e sem erro.
4. **Given** uma vaga de outro usuário, **When** alguém tenta abrir o detalhe, **Then** a vaga não é encontrada, como hoje.

---

### User Story 3 - A candidatura parcial é descartada e a execução continua (Priority: P3)

Ao desistir de um formulário, o bot descarta o que preencheu, confirma que o descarte aconteceu e segue para
a próxima vaga. Se não puder confirmar, avisa o usuário no motivo.

**Why this priority**: Protege a conta do usuário e o restante da execução. O descarte já é tentado hoje;
falta a confirmação.

**Independent Test**: Numa execução com três vagas, fazer a segunda parar no formulário, com e sem descarte
confirmado, e verificar que nada foi enviado por ela e que a terceira foi processada.

**Acceptance Scenarios**:

1. **Given** o bot desistiu no meio do formulário, **When** o descarte é confirmado, **Then** nada foi enviado ao recrutador e o motivo não traz aviso.
2. **Given** o bot desistiu no meio do formulário, **When** o descarte não pode ser confirmado, **Then** a vaga fica `ManualPendente`, o motivo avisa que pode haver um rascunho no LinkedIn e a execução continua.
3. **Given** três vagas compatíveis, **When** a segunda para no formulário, **Then** a terceira é processada normalmente, sem dados nem perguntas da segunda.

---

### Edge Cases

- **Execução cancelada no meio do formulário**: a vaga continua em `AutoAplicar` para a próxima execução, sem motivo nem perguntas gravados (regra da #47).
- **Candidatura já enviada**: a vaga é `Aplicada`, mesmo que algo falhe ao fechar a janela de sucesso.
- **O formulário nem abriu ou houve erro técnico durante o preenchimento**: a tentativa é contada e a vaga continua em `AutoAplicar`; na 3ª falha vai para `ManualPendente`, sem perguntas.
- **Erro no momento do envio, sem saber se a candidatura foi enviada**: a vaga vai direto para `ManualPendente`, sem nova tentativa, e o motivo pede que o usuário confira no LinkedIn.
- **Falha ao ler as perguntas**: a vaga ainda vai para `ManualPendente` com motivo e etapa; a lista fica vazia ou parcial.
- **Muitas perguntas, textos longos ou perguntas repetidas**: há limites de quantidade e de tamanho, e a mesma pergunta aparece uma vez só.
- **Vagas pendentes antes desta mudança**: continuam visíveis com o motivo antigo, sem código, sem etapa e com a lista vazia.
- **O usuário se candidata por conta própria**: a vaga pode ir de `ManualPendente` para `Aplicada`, como o fluxo já permite, e as perguntas continuam no detalhe como histórico.

## Requirements *(mandatory)*

### Functional Requirements

- **FR-001**: O bot na nuvem NUNCA DEVE esperar por interação humana durante uma candidatura.
- **FR-002**: Quando o bot não consegue concluir um formulário por um dos três primeiros casos do FR-003, a vaga DEVE passar de `AutoAplicar` para `ManualPendente`.
- **FR-003**: O motivo DEVE distinguir: etapa não reconhecida, respostas recusadas pelo formulário, limite de etapas atingido, erro técnico repetido e envio não confirmado.
- **FR-003a**: Um erro técnico antes do envio DEVE contar uma tentativa e manter a vaga em `AutoAplicar`; na 3ª tentativa com falha, a vaga DEVE ir para `ManualPendente`. A contagem é a mesma já usada para os outros erros da vaga.
- **FR-003b**: Se o erro ocorrer no envio e não for possível saber se a candidatura foi enviada, a vaga DEVE ir para `ManualPendente` sem nova tentativa, e o motivo DEVE pedir que o usuário confira no LinkedIn.
- **FR-004**: Nos três primeiros casos, o sistema DEVE guardar o número da etapa em que o bot parou.
- **FR-005**: O motivo DEVE ser um texto fixo do sistema, sem mensagem de erro interna, e DEVE constar na vaga e na transição de status.
- **FR-005a**: Toda vaga que for para `ManualPendente` pelo bot na nuvem DEVE ter, além do texto, um código de motivo fixo e único por causa: as cinco do FR-003 e a de vaga externa. O código DEVE aparecer na listagem e no detalhe da vaga, e NÃO DEVE mudar se o texto mudar.
- **FR-005b**: O aviso de descarte não confirmado (FR-012) NÃO DEVE mudar o código do motivo e DEVE poder ser identificado sem interpretar o texto.
- **FR-006**: O sistema DEVE guardar as perguntas/campos da etapa em que parou que estejam vazios ou recusados, com texto, tipo e, em campos de escolha, as opções oferecidas.
- **FR-007**: O sistema NÃO DEVE guardar nem registrar em log as respostas preenchidas, os valores dos campos ou dados do currículo. As perguntas e opções também NÃO DEVEM ir para o log por causa desta mudança.
- **FR-008**: As perguntas guardadas DEVEM respeitar os limites: até 20 por vaga, 500 caracteres por texto, 20 opções por pergunta e 200 caracteres por opção.
- **FR-009**: O detalhe da vaga DEVE mostrar a etapa e as perguntas não respondidas, somente ao dono da vaga.
- **FR-010**: As perguntas DEVEM ser lidas antes do descarte, e uma falha nessa leitura NÃO DEVE impedir o descarte nem a mudança de status.
- **FR-011**: Ao desistir de um formulário, o bot DEVE descartar a candidatura parcial sem enviá-la e verificar se o descarte aconteceu.
- **FR-012**: Se o descarte não for confirmado, o motivo DEVE avisar que pode haver um rascunho no LinkedIn.
- **FR-013**: Depois de registrar a pendência, o bot DEVE seguir para a próxima vaga da mesma execução.
- **FR-014**: Vagas `ManualPendente` NÃO DEVEM receber nova tentativa automática nem contar no limite de candidaturas da execução.
- **FR-015**: Se a execução for cancelada antes da conclusão do formulário, a vaga DEVE continuar em `AutoAplicar`.
- **FR-016**: O comportamento do bot local NÃO DEVE mudar: pausa no Console e vaga pulada no Worker.
- **FR-017**: Vagas gravadas antes desta mudança DEVEM continuar sendo listadas e abertas sem erro.
- **FR-018**: Cada comportamento novo DEVE vir com testes automatizados que falhariam sem ele.

### Key Entities

- **Vaga do usuário**: passa a ter o código do motivo da pendência e, quando ela vem do formulário, a etapa em que o bot parou, as perguntas não respondidas e a indicação de descarte não confirmado.
- **Pergunta não respondida**: texto da pergunta, tipo do campo (texto, número, texto longo, seleção, escolha única ou desconhecido) e opções oferecidas. Nunca contém resposta.
- **Transição de status**: registro existente de cada mudança, agora com o motivo específico.

## Success Criteria *(mandatory)*

### Measurable Outcomes

- **SC-001**: Em 100% dos casos simulados de formulário que o bot não consegue concluir (FR-002), a vaga termina `ManualPendente` com o texto e o código do motivo correspondentes à causa.
- **SC-001a**: Um erro técnico que ocorre até duas vezes não gera pendência para o usuário, e nenhum erro no envio gera uma segunda tentativa.
- **SC-002**: Em 100% dos casos simulados com perguntas identificáveis, o detalhe lista todas as não respondidas, até o limite, e nenhuma das já aceitas.
- **SC-003**: Nenhuma resposta preenchida pelo bot aparece nos dados guardados da pendência ou nos logs.
- **SC-004**: Nenhuma candidatura parcial é enviada, e 100% dos descartes não confirmados geram aviso ao usuário.
- **SC-005**: Uma vaga pendente não impede o processamento de nenhuma das vagas seguintes da mesma execução.
- **SC-006**: Execuções seguintes fazem 0 novas tentativas em vagas `ManualPendente`.
- **SC-007**: Os testes automatizados que passavam antes continuam passando, e a compilação não ganha avisos novos.

## Assumptions

- O fluxo de status da #11 já permite `AutoAplicar → ManualPendente` e não muda.
- Os erros técnicos dentro da candidatura deixam de ir para `ManualPendente` na primeira falha, como era na #11. Erros fora da candidatura (por exemplo, na análise) continuam levando a `Falhou` após 3 tentativas.
- Guardar as opções dos campos de escolha vai um pouco além do texto da issue; foi incluído porque a #17 prevê receber texto, tipo e opções.
- Os limites do FR-008 são valores iniciais.
- Os textos dos motivos ficam em inglês, como os atuais; o painel e a extensão traduzem a partir do código.
- O código de vaga externa só identifica o motivo; a classificação dessas vagas não muda (#13).
- A mudança exige novos dados na vaga e, portanto, uma migração do banco do SaaS.
- Os testes de API que já falham (#58 e #59) não são corrigidos aqui.
- Fora do escopo: classificar vagas externas e guardar a URL externa (#13), telas do painel (#21) e da extensão (#15, #16, #18 e #19), sugestão de respostas por IA (#17) e uma ação nova para o usuário marcar a vaga como aplicada.
