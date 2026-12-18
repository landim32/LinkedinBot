# Data Model: Issue 10, correção dos 2 bloqueantes

Sem tabela, coluna ou migration nova.

## LinkedInSession (existente, `saas.linkedin_sessions`)

Campos usados na conferência: `linkedin_session_id` e `updated_at`.

| Operação | Quem | Id | `updated_at` | Colunas gravadas |
|---|---|---|---|---|
| Enviar cookies | usuário | mantém (ou cria) | muda | todas |
| Gravar ou apagar credenciais | usuário | mantém (apagar as últimas remove a linha) | muda | todas |
| Desconectar | usuário | linha removida | – | – |
| Reconectar | usuário | **novo** | novo | todas |
| Recriptografar (rotação de chave) | sistema | mantém | **não muda** | todas |
| Renovar cookies no fim da run | bot | mantém | muda | só cookies, validade, contagem e `updated_at` |

## LinkedInSessionVersion (novo, só em memória)

| Campo | Tipo | Regra |
|---|---|---|
| `LinkedInSessionId` | `long` | id da linha lida no início da run |
| `UpdatedAt` | `DateTime` (UTC) | valor vindo do banco, nunca calculado em memória |

Nulo quando o usuário não tem sessão. Nesse caso a run não grava cookies.

## Regra de gravação no fim da run

Grava se, e somente se, existir uma linha do usuário corrente com o mesmo id **e** o mesmo `updated_at`.

| Situação durante a run | Resultado |
|---|---|
| Nada mudou | cookies renovados guardados |
| Desconectou | nada gravado, continua sem sessão |
| Enviou sessão nova | nada gravado, vale a nova |
| Desconectou e reconectou | nada gravado, vale a da reconexão |
| Mudou ou apagou só as credenciais | nada gravado, vale a alteração |

O resultado da run é o mesmo em todos os casos.
