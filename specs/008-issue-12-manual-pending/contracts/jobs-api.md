# Contract: `/api/jobs`

Só acrescenta campos; autenticação, filtros, paginação e erros não mudam.

## Campos novos em cada vaga (`GET /api/jobs` e `GET /api/jobs/{id}`)

| Campo | Tipo | Descrição |
|---|---|---|
| `pendingReasonCode` | string \| null | `ExternalApplication`, `UnrecognizedStep`, `AnswersRejected`, `StepLimitReached`, `RepeatedTechnicalError`, `SubmissionUnconfirmed`. Nulo se a vaga não passou por uma pendência ou é anterior a esta mudança |
| `pendingStep` | number \| null | Etapa em que o bot parou, a partir de 1 |
| `discardUnconfirmed` | boolean | Pode haver um rascunho da candidatura no LinkedIn |

O código não muda se o texto de `reason` mudar. Clientes devem aceitar códigos desconhecidos e mostrar `reason`.

## Campo novo só no detalhe (`GET /api/jobs/{id}`)

`unansweredQuestions`: lista na ordem do formulário; vazia quando não há perguntas.

| Campo | Tipo | Descrição |
|---|---|---|
| `question` | string | Até 500 caracteres |
| `fieldType` | string | `Text`, `Number`, `LongText`, `Select`, `SingleChoice`, `Unknown` |
| `options` | string[] | Até 20 opções; vazia quando não se aplica |

As respostas que o bot tentou nunca são devolvidas.

## Exemplo (campos relevantes)

```json
{
  "userJobId": 42,
  "status": "ManualPending",
  "reason": "The Easy Apply form did not accept the bot's answers at step 3: apply manually.",
  "pendingReasonCode": "AnswersRejected",
  "pendingStep": 3,
  "discardUnconfirmed": false,
  "unansweredQuestions": [
    { "question": "Quantos anos de experiência com Kubernetes?", "fieldType": "Number", "options": [] },
    { "question": "Você aceita trabalho híbrido?", "fieldType": "SingleChoice", "options": ["Sim", "Não"] }
  ]
}
```
