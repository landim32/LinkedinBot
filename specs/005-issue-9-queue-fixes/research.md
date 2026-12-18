# Research: Issue 9: correção dos 2 bugs bloqueantes da fila do bot na nuvem

Base: `60eb082` (`origin/issue-9`). Pacotes: Hangfire.Core/NetCore 1.8.17, Hangfire.PostgreSql 1.20.10,
EF Core 9.x.

## R1. Reserva renovada do job (FR-001, SC-005)

- **Decision**: em `PostgreSqlStorageOptions`, usar `UseSlidingInvisibilityTimeout = true` e
  `InvisibilityTimeout = RunTimeoutMinutes + 6 min` (1 min a mais que a trava do usuário).
- **Rationale**:
  - A documentação do pacote (`Hangfire.PostgreSql.xml` 1.20.10) diz que, com
    `UseSlidingInvisibilityTimeout`, o `fetchedat` do job é atualizado continuamente em segundo plano
    (`PostgreSqlHeartbeatProcess`). Assim, jobs longos não voltam à fila enquanto rodam.
  - Enquanto o servidor está vivo, o job nunca volta a ficar visível, qualquer que seja o `RunTimeoutMinutes`.
  - Se o processo morrer, a atualização para e o job só volta à fila depois que a trava do usuário
    expira. Antes disso, as tentativas bateriam na trava e a run iria para dead-letter.
  - Ressalva da própria documentação: isso não funciona com `IsLightweightServer`. O CloudWorker usa
    `AddHangfireServer` completo (`CloudWorkerSetup.cs`), então não é afetado. A ressalva fica registrada
    no comentário do código.
- **Alternatives considered**:
  - `InvisibilityTimeout` maior que `RunTimeoutMinutes` sem renovação: descartado na clarificação 1.
  - 1 min: escolhido na clarificação e revertido depois da implementação. Com a trava de 35 min, as 3
    tentativas falhariam em uns 8 min (regressão em relação ao código revisado).

## R2. Validade da trava por usuário (FR-002, FR-004)

- **Decision**: `DistributedLockTimeout = RunTimeoutMinutes + 5 min`, calculado a partir de
  `BotQueueSettings`. Não entra chave nova de configuração.
- **Rationale**:
  - No Hangfire.PostgreSql, a trava é uma linha na tabela `lock` (`resource`, `acquired`). Uma trava com
    `acquired` mais antigo que `DistributedLockTimeout` é considerada expirada e apagada por quem tenta
    adquiri-la. Ela não é renovada.
  - Por isso a validade precisa cobrir a run inteira. A folga de 5 min cobre o encerramento depois do
    timeout (fechar o navegador e gravar o resultado), conforme a clarificação 2.
  - Derivar o valor do `RunTimeoutMinutes` evita que o operador precise ajustar dois valores (FR-004).
- **Alternatives considered**: chave `BotQueue:LockTimeoutMinutes`. Descartada porque criaria um valor
  que pode ficar menor que a run e exigiria espelhar a chave no `.example`, o que está fora do escopo.
- **Side effect (aceito, registrado)**:
  - `DistributedLockTimeout` é global no storage. A trava do `[DisableConcurrentExecution]` do
    `DispatchDueSearchesJob` também passa a expirar em 35 min, em vez de 10.
  - Ela só importa se o processo morrer no meio de um dispatch, que dura poucos segundos. Nesse caso, o
    dispatch fica parado até a trava expirar. Antes ficava parado até 10 min.
  - O risco é baixo e não muda o comportamento normal. Fica registrado na PR.

## R3. Validação na subida (FR-003, SC-002)

- **Decision**:
  - Um método público `SaasInitializer.CloudBotStorageOptions(BotQueueSettings)` monta as opções.
  - Um método público `SaasInitializer.ValidateCloudBotStorageOptions(PostgreSqlStorageOptions, BotQueueSettings)`
    lança `InvalidOperationException` quando:
    - `UseSlidingInvisibilityTimeout` é `false`;
    - `DistributedLockTimeout < RunTimeoutMinutes + 5 min`;
    - `InvisibilityTimeout < RunTimeoutMinutes + 6 min`.
  - `RegisterCloudBot()` chama o primeiro e depois o segundo, antes de `UsePostgreSqlStorage`.
- **Rationale**:
  - Segue o padrão do `ValidateBotQueueSettings` (público, testado direto e com falha rápida).
  - Mesmo com os valores derivados, a validação protege contra uma regressão futura, por exemplo alguém
    voltar a usar `new PostgreSqlStorageOptions { ... }`. Era isso o que o revisor pediu.
  - O `Application` não tem `InternalsVisibleTo`, por isso os métodos são públicos.
- **Alternatives considered**:
  - Validar só em teste: descartado, porque a revisão pede validação na subida.

## R4. Desanexar em todo caminho de falha (FR-005 a FR-008)

- **Decision**: em `SaasBotQueueStoreRepository`:
  - `TryAddRunAsync`:
    - Para a violação de unicidade, mantém o `catch (DbUpdateException) when (IsUniqueViolation)`:
      desanexa, zera `BotRunId` e retorna `false`.
    - Acrescenta um `catch` geral que desanexa, zera `BotRunId` e relança com `throw;`.
  - `DeleteRunAsync`: em qualquer exceção do `SaveChangesAsync`, desanexa a run e relança.
  - Um helper privado `Detach(BotRun)` evita repetição.
- **Rationale**:
  - O `BotDispatchService.TryQueueAsync` já captura as exceções por busca e segue o lote. O que quebrava
    o lote era só o `BotRun` que ficava `Added` ou `Deleted` no `SaasDbContext` compartilhado pelo escopo
    do job: todo `SaveChangesAsync` seguinte tentava gravá-lo de novo.
  - Desanexar e relançar mantém a propagação dos erros (FR-008) e limpa o estado (FR-005, FR-006).
  - O `catch` geral também cobre o cancelamento (edge case da spec).
- **Alternatives considered**:
  - `_context.ChangeTracker.Clear()`: descartado, porque descartaria outras entidades rastreadas do escopo.
  - Um `DbContext` novo por busca: mudança maior, fora do escopo.
- **Fora do escopo (observação)**:
  - `UpdateRunAsync` também pode deixar a run `Modified` quando falha. A revisão não cita esse ponto, e o
    efeito é menor: o próximo `SaveChangesAsync` regrava as mesmas colunas da mesma run.
  - Não muda nesta correção (regra: só os pontos da revisão).

## R5. Testes (FR-009)

- **Decision**: unitários em `LinkedinBot.Tests`, pelo `qa-developer`.
  - `Application/SaasInitializerCloudBotTest`:
    - as opções padrão: sliding ligado, 36 min de invisibilidade e trava de 35 min;
    - `RunTimeoutMinutes = 60` gera trava de 65 min;
    - a validação recusa sliding desligado, trava curta e invisibilidade que não passa da trava;
    - `RegisterCloudBot` continua montando o DI.
  - `Infra/Repositories/SaasBotQueueStoreRepositoryTest`, com o SQLite em memória
    (`SaasTestDatabase`), que já aplica `PRAGMA foreign_keys`:
    - um insert com `search_preference_id` inexistente gera `DbUpdateException` (FK). Ela é propagada, a
      run fica `Detached` e um `TryAddRunAsync` seguinte, válido, no mesmo contexto, grava;
    - remover uma run que não existe gera `DbUpdateConcurrencyException`. Ela é propagada, a run fica
      `Detached` e a gravação seguinte no mesmo contexto funciona;
    - a violação de unicidade continua retornando `false` (teste que já existe).
- **Rationale**: reproduz exatamente os cenários da spec (US2) sem Postgres. As opções da fila são
  verificáveis sem subir o Hangfire.
- **Alternatives considered**: teste de integração com Postgres e dois servidores Hangfire. É caro e
  frágil (envolve tempo), e o projeto não tem essa infraestrutura de teste.

## R6. Documentação

- **Decision**: atualizar `CLAUDE.md` (bullet "Cloud bot queue (#9)") e `README.md` (seção `BotQueue`)
  com uma frase sobre a reserva renovada (`RunTimeoutMinutes` + 6 min) e a trava (`RunTimeoutMinutes` + 5 min). Ajustar também o
  comentário de `BotRunJob`.
- **Rationale**: a constitution exige atualizar o `CLAUDE.md` quando a configuração ou o comportamento da
  fila mudam.
