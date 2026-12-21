# Research: Issue 11 – ressalvas da PR #36

Nenhum `NEEDS CLARIFICATION` ficou no Technical Context. As decisões abaixo fecham os detalhes deixados
para o plano na clarificação de 2026-12-21.

## R1 – Onde gravar o resultado da candidatura em relação ao cancelamento (#47)

- **Decision**: em `CloudBotCycleAppService.ProcessJobAsync`, depois de `ApplyToJobAsync`:
  - se `success == false` e o cancelamento foi pedido → `ThrowIfCancellationRequested()` (a vaga fica em
    `AutoApply`, como hoje);
  - se `success == true` → grava `Applied` **sem** checar o cancelamento antes, e só depois chama
    `ThrowIfCancellationRequested()`.
  - se `success == false` sem cancelamento → `ManualPending`, como hoje.
- **Rationale**: o envio é irreversível; o estado gravado precisa refletir o que já aconteceu no LinkedIn.
  `IJobTrackingService.RecordApplicationAsync` não recebe `CancellationToken`, então a gravação em si não é
  interrompida pelo token do run (FR-002). O cancelamento continua respeitado logo em seguida (FR-003).
- **Alternatives considered**: passar `CancellationToken.None` para um novo parâmetro (desnecessário, o
  método não recebe token); gravar dentro de um `finally` (mistura o caso "formulário fechado no meio",
  que deve ficar em `AutoApply`).

## R2 – Repetição da gravação após candidatura enviada (#47, clarificação Q2)

- **Decision**: até **3 tentativas** de `RecordApplicationAsync(job, true)`, com espera de **1 s** e
  **2 s** entre elas (≈3 s no total), num método privado do ciclo. A espera usa `CancellationToken.None`
  e um atraso injetável (como o `Pause` já existente) para os testes rodarem sem esperar. Se as 3 falharem:
  `LogError` com só o `UserJobId` ("could not record the application"), **sem** chamar `RecordErrorAsync`
  (não conta tentativa) e sem propagar a exceção. A vaga volta a `AutoApply` porque o repositório restaura
  a entidade quando o `SaveChanges` falha.
- **Rationale**: cobre falhas curtas do banco sem mecanismo novo. A duplicata é evitada pela busca, que já
  descarta vagas com "Candidatura enviada" (`LinkedInSearchAppService.cs:215`). Repetição é resiliência de
  infraestrutura, não regra de negócio, então fica no ciclo (Infra.Saas) e não no `JobTrackingService`.
- **Alternatives considered**: Polly (pacote novo, desproporcional para um ponto); repetir no repositório
  (afetaria todas as gravações); tempo total maior (segura o run e o contexto do navegador sem ganho).

## R3 – Exceção própria para transição inválida (#48)

- **Decision**: `InvalidJobTransitionException` em `LinkedinBot.Domain.Saas/Models/`, derivada de
  `InvalidOperationException`, com `UserJobId`, `From` e `To`. Lançada pelos três pontos que hoje lançam
  `InvalidOperationException` no `JobTrackingService` (`EnsureCanTransition`, a pré-condição de
  `RecordDecisionAsync` e a de `RecordApplicationAsync`). Mensagem só com id e nomes de status.
- **Rationale**: derivar de `InvalidOperationException` mantém o significado (bug de uso) para quem já
  trata esse tipo. Não é `AppException`: não é erro de negócio da API e nunca vira resposta HTTP. Fica
  junto de `JobStatus`/`JobStatusFlow`, que é quem define o que é válido.
- **Alternatives considered**: pasta `Exceptions/` nova em `Domain.Saas` (cria estrutura para um único
  tipo); colocar em `DTO/Exceptions` (é exceção de domínio, não contrato).

## R4 – Tratamento no ciclo (#48, clarificação Q3)

- **Decision**: no laço de `RunAsync`, um `catch (InvalidJobTransitionException ex)` **antes** do `catch`
  genérico, com o mesmo filtro de cancelamento: `LogError(ex, "Invalid status change of job {UserJobId}:
  {From} → {To}.", ...)` e segue para a próxima vaga, **sem** `RecordErrorAsync`. A repetição do R2 não
  repete essa exceção (é bug, não falha transitória): ela sobe para esse `catch`.
- **Rationale**: o erro fica visível e identificável; a vaga não perde tentativas nem vira `Failed`; as
  outras vagas seguem. O `JobTrackingService` valida antes de alterar a entidade, então a vaga fica
  exatamente como estava. O resultado do run não muda.
- **Alternatives considered**: abortar o run (recusado na clarificação); marcar o run com motivo novo
  (recusado na clarificação).

## R5 – Documentação do rollback (#49)

- **Decision**: subseção "Rolling back the job status flow migration" no `README.md`, dentro de
  "Jobs (status flow)", com: o comando (`dotnet ef database update AddBotQueue` com os argumentos do SaaS),
  a tabela de mapeamento, o que é apagado e o backup recomendado (`pg_dump` de `saas.user_jobs` e
  `saas.job_status_transitions`). No `Down` da migration, só o comentário muda, apontando para o README.
  O SQL do `Down` não muda (FR-013).
- **Rationale**: o modelo antigo (`ApplicationStatus`: Applied, Skipped, Failed, Incompatible) não tem
  equivalente para Found, Analyzed e AutoApply. Comentário em migration não altera o modelo, então
  `has-pending-model-changes` continua limpo.
- **Alternatives considered**: mapeamento "mais próximo" (já é o que o SQL faz: tudo não decidido vira
  `Skipped`); guardar os status numa tabela de backup no `Down` (mudança de schema fora do escopo).

## Mapeamento do rollback (referência para o README)

| Status novo | Valor | Volta como (`ApplicationStatus`) |
|---|---|---|
| Found | 1 | Skipped (1) |
| Analyzed | 2 | Skipped (1) |
| Incompatible | 3 | Incompatible (3) |
| AutoApply | 4 | Skipped (1) |
| ManualPending | 5 | Skipped (1) |
| Applied | 6 | Applied (0) |
| Failed | 7 | Failed (2) |

Perdidos no rollback: a tabela `saas.job_status_transitions` inteira e as colunas `found_at`,
`processing_attempts`, `search_preference_id` e `should_apply` de `saas.user_jobs`.
