# Quickstart: verificar as correções

Worktree: `/home/hiram/repos/LinkedinBot-005-issue-9-queue-fixes` (branch `005-issue-9-queue-fixes`).

## 1. Build e testes (modo econômico: notebook de 7,4 GB)

```bash
export MSBUILDDISABLENODEREUSE=1
dotnet build -m:1
dotnet test LinkedinBot.Tests -m:1 --no-build
# ao final: matar MSBuild/VBCSCompiler órfãos
pkill -f VBCSCompiler; pkill -f MSBuild.dll
```

Esperado: os 348 testes que já existiam e os novos, todos passando.

## 2. Bug 1: opções da fila

- `SaasInitializerCloudBotTest`:
  - padrão: sliding `true`, invisibilidade de 36 min, trava de 35 min;
  - `RunTimeoutMinutes=60`: trava de 65 min;
  - a validação recusa sliding desligado, trava curta e invisibilidade que não passa da trava.
- Opcional, manual: subir o CloudWorker com `BotQueue__RunTimeoutMinutes=60` e confirmar que ele sobe.
  Também dá para confirmar, na tabela `hangfire.jobqueue`, que o `fetchedat` de um job em execução avança a
  cada poucos segundos.

## 3. Bug 2: falha de gravação ou remoção

- `SaasBotQueueStoreRepositoryTest`:
  - insert com FK inválida: propaga o erro, a run fica `Detached` e o insert seguinte no mesmo contexto grava;
  - remoção de run inexistente: propaga o erro, a run fica `Detached` e a gravação seguinte funciona;
  - a violação de unicidade continua retornando `false`.

## 4. Entrega

- Commit com prefixo `fix:` e push do branch para `issue-9` (PR #34), só com autorização do usuário.
- Nunca fazer merge.
