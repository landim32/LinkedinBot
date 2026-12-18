# Research: Issue 10, correção dos 2 bloqueantes

## 1. Como detectar que o usuário mexeu na sessão

- **Decision**: comparar o id da linha e o `UpdatedAt` do início da run.
- **Rationale**: toda ação do usuário (enviar cookies, gravar ou apagar credenciais) já atualiza `UpdatedAt`, e reconectar cria um id novo. A recriptografia por rotação de chave (`ReEncryptAsync`) não mexe em `UpdatedAt`, então não conta como alteração do usuário (FR-007). Não exige migration.
- **Alternatives considered**:
  - Token de concorrência do EF (`xmin` ou coluna `version`): afetaria todas as gravações da API, e a recriptografia mudaria o `xmin`.
  - Comparar o texto cifrado: muda na recriptografia e não percebe alteração só nas credenciais.

## 2. Como conferir e gravar sem corrida

- **Decision**: um único `ExecuteUpdateAsync` com id e `UpdatedAt` no `WHERE`, gravando só cookies, validade, contagem e `UpdatedAt`.
- **Rationale**: o Postgres reavalia o `WHERE` quando a linha foi alterada por outra transação, então a conferência e a gravação são atômicas (FR-004). Se o usuário grava depois, a gravação dele prevalece. O comando nunca insere (FR-002) e não toca nas credenciais.
- **Alternatives considered**:
  - Reler com `GetAsync()` e comparar: o contexto da run já rastreia a entidade, e o EF devolve os valores **antigos** dela, mesmo consultando o banco. A comparação passaria sempre.
  - `AsNoTracking` + `Update`: a leitura fica correta, mas sobra a janela entre ler e gravar.
  - Transação serializável: mais pesada e exige nova tentativa.

## 3. Defeito adicional confirmado na leitura do código

Hoje o `UpdateAsync` grava **todas** as colunas da entidade rastreada. Se o usuário apagar ou trocar só as
credenciais durante a run, as antigas voltam junto com os cookies. O `UPDATE` parcial e condicional resolve
pela mesma mudança (História 2, cenário 3).

## 4. Quando ler a versão

- **Decision**: antes de ler os cookies e as credenciais.
- **Rationale**: se o usuário alterar a sessão entre as duas leituras, a versão guardada fica mais antiga que o conteúdo, e o descarte acontece. O erro possível é só descartar uma renovação.
- **Alternatives considered**: ler depois. Poderia associar cookies antigos a uma versão nova e sobrescrever a sessão do usuário.

## 5. Limitação conhecida, fora do escopo

A recriptografia por rotação de chave lê e grava a sessão inteira, em milissegundos, no início da run e
também nas leituras da API. Uma alteração do usuário exatamente nessa janela ainda pode se perder. É
anterior à PR #35 e não foi citada na revisão.

## 6. Limite de 1 candidatura na execução real

- **Decision**: `JobSearch__MaxApplicationsPerRun=1`, `restart: "no"` e parada do container no primeiro envio.
- **Rationale**:
  - O contador do Worker soma as candidaturas de todos os ciclos do processo, então o limite 1 vale no total.
  - Ele zera se o processo reiniciar, e o compose usa `restart: unless-stopped`. Por isso o reinício é desligado nessa execução.
  - Um erro logo após o clique em "Enviar candidatura" não soma no contador. A linha `Submitting application for` no log é o sinal para parar, mesmo sem confirmação.
  - Com limite 1 a busca ainda lê a primeira página inteira. Se todas as vagas dela já estiverem no histórico, é preciso trocar a busca.
- **Alternatives considered**: criar um modo de simulação. Seria comportamento novo, fora do escopo (FR-011).

## 7. Como rodar a imagem deste branch com o perfil já existente

- **Decision**: construir uma imagem com tag própria a partir do worktree e subi-la pelo compose do checkout principal, com um override temporário fora do Git.
- **Rationale**: reaproveita o perfil do Firefox já logado, o `appsettings.json`, o currículo e o `.env`, sem copiar arquivos pessoais para o worktree e sem recriar o Postgres (`--no-deps`).
- **Alternatives considered**: subir o compose pelo worktree. Faltam lá o `.env`, o `appsettings.json` e o currículo, e seria um login novo no LinkedIn.

## 8. Scripts do Spec Kit

`setup-plan` e `update-agent-context` só existem em PowerShell, e o `pwsh` não está instalado. O plano foi
criado à mão a partir do template. Não há tecnologia nova para acrescentar ao `CLAUDE.md`.
