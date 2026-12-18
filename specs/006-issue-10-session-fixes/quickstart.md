# Quickstart: validação da correção da issue 10

## 1. Build e testes

Na raiz do worktree, em modo econômico de memória:

```bash
export MSBUILDDISABLENODEREUSE=1
dotnet build LinkedinBot.sln -m:2 -p:UseSharedCompilation=false
dotnet test LinkedinBot.Tests --no-build
```

Esperado: 0 avisos, 0 erros, os 427 testes atuais (com os que mudarem de método ajustados) e os novos passando.

## 2. Execução real do Worker (História 3)

> **Envia 1 candidatura de verdade.** Só rodar com autorização do usuário na hora e com a busca escolhida por ele.

1. Com o código commitado, construir a imagem a partir do worktree:

   ```bash
   docker build --build-arg PROJECT=LinkedinBot.Worker -t linkedinbot-worker:issue-10 .
   ```

2. Criar um override temporário **fora do repositório** (`$OVERRIDE`):

   ```yaml
   services:
     worker:
       image: linkedinbot-worker:issue-10
       restart: "no"
       environment:
         JobSearch__MaxApplicationsPerRun: "1"
         JobSearch__Keywords: "<busca escolhida pelo usuário>"
   ```

3. Subir pelo checkout principal, que tem o `.env` e o perfil do navegador, sem recriar o Postgres:

   ```bash
   cd ~/repos/LinkedinBot
   FILES="-f docker-compose.yml -f docker-compose.override.yml -f $OVERRIDE"
   docker compose $FILES config --images worker        # deve mostrar linkedinbot-worker:issue-10
   docker compose $FILES up -d --no-deps --no-build worker
   docker inspect linkedinbot-worker --format '{{.HostConfig.RestartPolicy.Name}}'   # deve mostrar "no"
   docker logs -f linkedinbot-worker
   ```

4. Durante a execução:
   - **Código do LinkedIn pedido**: o usuário roda `docker attach linkedinbot-worker`, digita só o código e sai com Ctrl+P, Ctrl+Q.
   - **Login não chega ao feed**: parar na hora e analisar, sem tentar de novo.
   - **`Submitting application for`**: esperar a confirmação por alguns segundos e parar com `docker stop linkedinbot-worker`. Se não vier confirmação, parar do mesmo jeito e conferir no LinkedIn se a candidatura foi enviada, antes de qualquer nova execução.
   - **Nenhuma vaga nova na primeira página**: parar e pedir outra busca ao usuário.

5. Depois: conferir que o container está parado. O próximo `docker compose up` normal do checkout principal volta à imagem e ao limite dele.

## 3. Registro na PR #35

- data, commit, host (Worker no Docker), navegador (Firefox sem janela) e resultado;
- etapas alcançadas: feed, busca, análise, formulário e envio de 1 candidatura;
- trecho do log **sem** e-mail, respostas, caminhos pessoais nem currículo. Empresa e vaga só com o aval do usuário;
- as capturas de `docker-debug/` mostram o formulário preenchido e **não** vão para a PR.

## Execução real (2026-12-18): parcial, ainda não vale como comprovação

Commit `ce9be51`, imagem `linkedinbot-worker:issue-10`, Worker no Docker, Firefox sem janela, limite de 1
candidatura e reinício automático desligado.

| Execução | Resultado |
|---|---|
| 1 (16:33) | Login ativo, busca com 2 vagas, as 2 já analisadas antes. Nenhuma análise nova |
| 2 (16:34) | Login ativo, busca com 20 vagas, 11 novas analisadas pela IA, todas incompatíveis. Nenhum formulário aberto |

- **Exercitado**: navegador, login já salvo, busca, análise com o limiar padrão e gravação do histórico. Nenhum erro no log.
- **Falta**: percorrer o formulário de candidatura simplificada e enviar 1 candidatura (FR-010, SC-006).
- **Log**: sem e-mail, credenciais nem conteúdo do currículo.
