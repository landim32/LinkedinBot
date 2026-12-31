# Feature Specification: Issue 15: estrutura da extensão do Chrome e login

**Feature Branch**: `011-issue-15-extension-login` (a partir de `871aeb4`, `release/convertendo-para-saas` com as issues #3 a #13)
**Created**: 2026-12-29
**Status**: Draft
**Input**: User description: "trabalhe na issue 15" (*Estrutura da extensão (Chrome Manifest V3) e login*)

## Contexto

O bot na nuvem se candidata sozinho às vagas que consegue. As demais ficam como `ManualPendente` e serão
atendidas por uma extensão do Chrome, que ajuda o usuário a se candidatar no próprio navegador. A issue #15
cria a base dessa extensão e pede três coisas:

1. o projeto da extensão, em TypeScript e no formato Manifest V3;
2. o login com a API e o armazenamento seguro do token;
3. a geração do pacote da extensão, também de forma automática.

Situação na release (`871aeb4`):

| Pedido da issue | Hoje | O que falta |
|---|---|---|
| Projeto da extensão | Não existe; o repositório só tem o backend | Criar a extensão instalável |
| Login | O serviço já cadastra, autentica e informa o usuário logado. O acesso vale 90 dias por padrão e não pode ser revogado no servidor | A tela de entrada, a guarda do acesso e a saída |
| Empacotamento | Só há automação de versão e de release | Gerar e verificar o pacote |

As funções que dão uso à extensão vêm depois: fila de vagas (#16), respostas sugeridas (#17), preenchimento
(#18), marcar como aplicada (#19) e publicação na loja (#20).

## Clarifications

### Session 2026-12-29

- Q: Ao fechar e reabrir o Chrome, o usuário continua conectado? → A: Sim, até o acesso vencer, ser recusado pelo serviço ou o usuário sair.
- Q: O que a extensão mostra a quem ainda não tem conta? → A: Só a tela de entrada, com um texto curto dizendo que o cadastro pela extensão ainda não está disponível.
- Q: O que acontece com o pacote nas releases enquanto não há endereço de produção? → A: A release sai sem o pacote e com um aviso visível. Um endereço definido, mas inválido, faz a etapa do pacote falhar.

## User Scenarios & Testing *(mandatory)*

### User Story 1 - Entrar na conta pela extensão (Priority: P1)

O usuário instala a extensão, abre, informa e-mail e senha da sua conta do LinkedinBot e vê que está conectado.

**Why this priority**: É o núcleo da issue. Todas as funções seguintes da extensão dependem de saber quem é o usuário.

**Independent Test**: Instalar a extensão num Chrome limpo, entrar com uma conta existente e verificar que o
nome e o e-mail dela aparecem; repetir com senha errada e com o serviço desligado.

**Acceptance Scenarios**:

1. **Given** a extensão instalada e sem acesso guardado, **When** o usuário a abre, **Then** ela mostra a tela de entrada, com e-mail e senha.
2. **Given** a tela de entrada, **When** o usuário informa credenciais válidas, **Then** a extensão mostra o nome e o e-mail da conta conectada.
3. **Given** a tela de entrada, **When** as credenciais são inválidas, **Then** aparece uma única mensagem genérica, que não revela se o e-mail existe, e o e-mail digitado é mantido.
4. **Given** a tela de entrada, **When** o serviço não responde, **Then** a mensagem diz que não foi possível conectar, diferente da de credenciais inválidas, e o usuário pode tentar de novo.
5. **Given** a tela de entrada, **When** o e-mail ou a senha está vazio, **Then** a extensão aponta o campo e nada é enviado.
6. **Given** tentativas demais em pouco tempo, **When** o serviço recusa a entrada, **Then** a mensagem pede para aguardar antes de tentar de novo.
7. **Given** uma pessoa sem conta, **When** ela abre a extensão, **Then** a tela de entrada informa que o cadastro pela extensão ainda não está disponível.

---

### User Story 2 - Continuar conectado com segurança e sair quando quiser (Priority: P2)

O usuário não precisa entrar de novo a cada vez que abre a extensão. Quando o acesso deixa de valer, ela volta
à tela de entrada com uma explicação. O usuário pode sair a qualquer momento.

**Why this priority**: Atende ao "armazenamento seguro do token" e torna a extensão utilizável no dia a dia. Depende da US1.

**Independent Test**: Entrar, fechar e reabrir a extensão e verificar que continua conectada; sair e verificar
que nada do acesso ficou guardado; usar um acesso vencido e verificar a volta à tela de entrada.

**Acceptance Scenarios**:

1. **Given** um usuário conectado, **When** ele fecha e reabre a extensão com o Chrome ainda aberto, **Then** continua conectado.
2. **Given** um usuário conectado, **When** ele fecha e reabre o Chrome, **Then** continua conectado, sem digitar a senha, enquanto o acesso valer.
3. **Given** um usuário conectado, **When** ele sai, **Then** o acesso guardado é apagado e a tela de entrada aparece, mesmo sem conexão com o serviço.
4. **Given** um acesso vencido ou recusado pelo serviço, **When** o usuário abre a extensão, **Then** o acesso é apagado e a tela de entrada informa que é preciso entrar de novo.
5. **Given** um usuário com acesso válido, **When** ele abre a extensão e o serviço está fora do ar, **Then** o acesso é mantido e a extensão informa a falha de conexão.
6. **Given** um usuário conectado, **When** uma página visitada tenta ler os dados da extensão, **Then** ela não consegue obter o acesso.

---

### User Story 3 - Obter um pacote pronto da extensão (Priority: P3)

Quem mantém o projeto gera, com um comando documentado ou automaticamente a cada mudança, um pacote da extensão
que pode ser instalado no Chrome e, no futuro, enviado à loja.

**Why this priority**: Completa a issue e prepara a #20, mas a extensão já pode ser usada em desenvolvimento sem isso.

**Independent Test**: Gerar o pacote a partir de uma cópia limpa do repositório, instalá-lo no Chrome e entrar;
propor uma mudança que quebra um teste da extensão e verificar que a automação falha.

**Acceptance Scenarios**:

1. **Given** uma cópia limpa do repositório, **When** o mantenedor segue as instruções, **Then** obtém um pacote que o Chrome instala sem erros.
2. **Given** uma proposta de mudança na extensão, **When** ela é enviada ao repositório, **Then** a automação verifica o código, roda os testes, gera o pacote e o deixa disponível para baixar.
3. **Given** uma mudança com erro de código ou teste falhando, **When** a automação roda, **Then** ela falha e nenhum pacote é disponibilizado.
4. **Given** uma nova versão do sistema e o endereço de produção definido, **When** a release é criada, **Then** o pacote da extensão com a mesma versão acompanha a release.
5. **Given** um pacote destinado a usuários, **When** ele é gerado sem o endereço do serviço ou com um endereço sem conexão segura, **Then** a geração falha com uma mensagem clara.
6. **Given** o endereço de produção ainda não definido, **When** a release é criada, **Then** ela sai sem o pacote, com um aviso visível e sem falha.

---

### Edge Cases

- **Clique repetido em entrar**: só uma tentativa é enviada por vez.
- **A extensão é fechada durante a entrada**: ao reabrir, o usuário está conectado ou na tela de entrada, nunca num estado intermediário.
- **Extensão aberta em mais de uma janela**: ao sair em uma, as outras também voltam à tela de entrada.
- **Troca de conta**: depois de sair e entrar com outra conta, nenhum dado da anterior aparece.
- **Conta desativada depois da entrada**: é tratada como acesso recusado.
- **Dado guardado ilegível ou incompleto**: é descartado e a tela de entrada aparece.
- **Serviço demora a responder**: há um tempo máximo de espera, e depois vale a mensagem de falha de conexão.
- **Atualização da extensão**: um acesso ainda válido é mantido.

## Requirements *(mandatory)*

### Functional Requirements

**Extensão**

- **FR-001**: A extensão DEVE ser instalável no Google Chrome no formato Manifest V3, sem erros nem avisos de instalação.
- **FR-002**: A extensão DEVE pedir somente as permissões que esta entrega usa: guardar dados próprios e acessar o serviço do LinkedinBot. Ela NÃO DEVE pedir acesso às páginas visitadas.
- **FR-003**: Todo o código executado pela extensão DEVE estar no pacote; nada é baixado para execução.
- **FR-004**: Os textos da extensão DEVEM estar em português do Brasil, e a tela DEVE poder ser usada só com o teclado.

**Entrada e saída**

- **FR-005**: O usuário DEVE poder entrar com o e-mail e a senha da conta que já tem no LinkedinBot.
- **FR-005a**: A tela de entrada DEVE mostrar o texto "Ainda não tem conta? O cadastro pela extensão ainda não está disponível.", sem oferecer cadastro.
- **FR-006**: Depois da entrada, a extensão DEVE mostrar o nome e o e-mail da conta conectada.
- **FR-007**: A extensão DEVE usar mensagens distintas para credenciais inválidas, excesso de tentativas, falha de conexão e erro inesperado do serviço, sem mostrar detalhes técnicos.
- **FR-008**: A extensão DEVE confirmar com o serviço, ao ser aberta, que o acesso guardado ainda vale.
- **FR-009**: Um acesso vencido ou recusado DEVE ser apagado, e o usuário DEVE ser levado à tela de entrada com uma explicação. Uma falha de conexão NÃO DEVE apagar o acesso.
- **FR-010**: O usuário DEVE poder sair a qualquer momento, o que apaga da extensão o acesso e os dados da conta, com ou sem conexão.

**Segurança do acesso**

- **FR-011**: A senha NUNCA DEVE ser guardada; ela só é usada na tentativa de entrada.
- **FR-012**: O acesso DEVE ser guardado em área exclusiva da extensão, fora do alcance das páginas visitadas, e NÃO DEVE ser sincronizado com outros dispositivos.
- **FR-013**: O acesso guardado DEVE continuar disponível depois de fechar e reabrir o Chrome, até vencer, ser recusado pelo serviço ou o usuário sair, e nunca além da validade informada pelo serviço.
- **FR-014**: Senha e acesso NÃO DEVEM aparecer em registros, mensagens de erro ou endereços.
- **FR-015**: O acesso SÓ DEVE ser enviado ao serviço do LinkedinBot, por conexão segura. A exceção é o serviço local usado em desenvolvimento.
- **FR-016**: O serviço DEVE aceitar a extensão sem passar a aceitar chamadas de qualquer site em produção.

**Pacote**

- **FR-017**: O projeto DEVE ter um comando documentado que gera o pacote a partir de uma cópia limpa do repositório.
- **FR-018**: A automação DEVE verificar o código, rodar os testes e gerar o pacote em cada proposta de mudança que toque a extensão, e DEVE falhar se qualquer etapa falhar.
- **FR-019**: O pacote DEVE ter a mesma versão do sistema e acompanhar cada release, desde que o endereço de produção esteja definido.
- **FR-019a**: Sem endereço de produção definido, a release DEVE ser criada sem o pacote e com um aviso visível. Com um endereço inválido, a etapa do pacote DEVE falhar, sem desfazer a release.
- **FR-020**: O endereço do serviço DEVE ser definido na geração do pacote. Um pacote destinado a usuários DEVE ser recusado se o endereço faltar ou não usar conexão segura.
- **FR-021**: O pacote NÃO DEVE conter segredos, arquivos de teste nem configuração de desenvolvimento.

**Geral**

- **FR-022**: O bot local, o bot na nuvem e o contrato atual do serviço NÃO DEVEM mudar para os clientes existentes.
- **FR-023**: Cada comportamento novo DEVE vir com testes automatizados que falhariam sem ele.

### Key Entities

- **Conta do usuário**: a que já existe no LinkedinBot; a extensão usa o nome e o e-mail.
- **Acesso guardado**: a prova de que o usuário entrou, com a validade e a conta a que pertence. Existe no máximo um por perfil do Chrome.
- **Pacote da extensão**: o arquivo instalável, com a versão e o endereço do serviço a que se conecta.

## Success Criteria *(mandatory)*

### Measurable Outcomes

- **SC-001**: Com a extensão instalada, um usuário com conta entra em menos de 1 minuto.
- **SC-002**: Em 100% dos casos simulados de falha (credenciais, excesso de tentativas, conexão, erro do serviço), a mensagem corresponde à causa.
- **SC-003**: Depois de sair, 0 dados do acesso ou da conta permanecem guardados na extensão.
- **SC-004**: 0 ocorrências da senha nos dados guardados, e 0 ocorrências da senha ou do acesso em registros e mensagens.
- **SC-005**: A instalação não pede ao usuário permissão para ler dados de nenhum site além do serviço do LinkedinBot.
- **SC-006**: Uma pessoa sem conhecimento prévio do projeto gera e instala o pacote em menos de 10 minutos, seguindo só as instruções.
- **SC-007**: 100% das propostas com erro de código ou teste da extensão falhando são barradas pela automação.
- **SC-008**: Os testes automatizados que passavam antes continuam passando, e a compilação não ganha avisos novos.

## Assumptions

- TypeScript e Manifest V3 são exigências da issue, por isso aparecem no Contexto e no FR-001.
- A extensão só faz login. Criar conta e recuperar senha ficam fora; hoje o cadastro só existe no serviço, e a tela dele é do painel (#21). Quando ela existir, o texto do FR-005a poderá virar um link.
- Sair apaga o acesso da extensão, mas não o invalida no servidor, que não tem revogação. Criar essa revogação está fora do escopo.
- O armazenamento do navegador não é um cofre: quem controla o computador ou o perfil do Chrome pode ler o que estiver gravado em disco. Esse risco foi aceito ao manter o usuário conectado entre aberturas do Chrome.
- O endereço de produção ainda não foi definido (pendência de deploy, #24). Até lá, a extensão é usada com o serviço local, e as releases saem sem o pacote (FR-019a).
- Só o Google Chrome para computador é suportado; outros navegadores baseados nele podem funcionar, sem garantia.
- A constitution 3.1.0 (2026-12-29) já inclui a extensão como componente, em `extension/`, com regras e agente próprios. Esta entrega segue o Princípio VI dela.
- A issue #14 entrou na release depois desta spec (PR #66); esta entrega não depende dela.
- Fora do escopo: #16 a #20, painel web (#21) e envio da sessão do LinkedIn pela extensão.
