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

## Execução real (2026-12-18)

Worker no Docker, Firefox sem janela, limite de 1 candidatura, reinício automático desligado.

| Imagem | Execuções | Resultado |
|---|---|---|
| Código do branch (`ce9be51`) | 6, a última interrompida à mão | 16 vagas analisadas, todas recusadas pela IA. Formulário não aberto |
| Teste: prompt e limiar em 50% | 3, a última interrompida à mão | 20 vagas analisadas, todas recusadas |
| Teste: filtro da IA desligado | 1 | 24 vagas coletadas, 1 formulário preenchido, currículo anexado e **1 candidatura enviada** |

- **Etapas exercitadas**: login já salvo, feed, busca, análise, formulário de 1 etapa, envio e gravação do histórico. Nenhuma linha de erro nos logs; 2 avisos de busca sem resultados.
- **Diferença para o branch na execução com envio**: `JobAnalyzerService` aceitando qualquer vaga e, no Worker, vagas de nível inicial primeiro. O `LinkedInApplyAppService` é o do branch. O filtro real foi exercitado nas 6 primeiras execuções.
- **Limites**: o bot registra sucesso depois do clique em "Enviar candidatura" e não captura a confirmação do LinkedIn. Não houve formulário de várias etapas.
- **Log**: sem e-mail, telefone, respostas, credenciais nem conteúdo do currículo.
