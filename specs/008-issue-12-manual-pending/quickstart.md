# Quickstart: validar a issue 12

Rodar na raiz do repositório. Em máquina com pouca memória, desligar o reaproveitamento de processos:

```bash
export MSBUILDDISABLENODEREUSE=1
dotnet build -m:1 -p:UseSharedCompilation=false
```

## 1. Migration

Exige `dotnet-ef` 9.x (`dotnet ef --version`). Para não mexer na instalação global:

```bash
EF_DIR=$(mktemp -d)
dotnet tool install dotnet-ef --version '9.*' --tool-path "$EF_DIR"
"$EF_DIR/dotnet-ef" migrations has-pending-model-changes \
  --project LinkedinBot.Infra.Saas --startup-project LinkedinBot.Infra.Saas --context SaasDbContext
```

Esperado: nenhuma mudança pendente.

## 2. Testes

```bash
dotnet test LinkedinBot.Tests -m:1 -p:UseSharedCompilation=false
```

Esperado: tudo passa. Os testes com navegador aparecem como **pulados** se o Chromium do Playwright não
estiver instalado; nesse caso a validação está incompleta.

## 3. API

Com a API e o PostgreSQL no ar, abrir uma vaga `ManualPending` em `GET /api/jobs/{id}` e conferir os campos
de [contracts/jobs-api.md](contracts/jobs-api.md). Uma vaga antiga deve abrir com `pendingReasonCode` nulo e
`unansweredQuestions` vazia.

## 4. Execução real (obrigatória antes do merge)

`LinkedInApplyAppService` é compartilhado com o bot local, e a constitution exige uma execução real.

> **Atenção:** esta etapa usa uma conta real do LinkedIn e pode enviar uma candidatura de verdade. Só rodar
> com autorização do dono da conta e com `JobSearch:MaxApplicationsPerRun=1`. Se o login não chegar ao feed,
> parar na hora e analisar.

1. **Bot local**: `dotnet run --project LinkedinBot.Worker`. O comportamento deve ser o mesmo de antes.
2. **CloudWorker**: uma execução com uma vaga cujo formulário o bot não conclua. Conferir motivo, etapa, perguntas e, no LinkedIn, se ficou rascunho.
3. Conferir nos logs que nenhuma resposta ou valor de campo aparece.

## Resultado em 2026-12-22

| Verificação | Resultado |
|---|---|
| Referência antes da mudança | 543 testes aprovados, 0 avisos |
| Build da solução | 0 avisos, 0 erros |
| `LinkedinBot.Tests` sem `LinkedInApplyAppServiceTest` | 563 aprovados (562 antes da correção da sessão) |
| `LinkedInApplyAppServiceTest` (Chromium no Docker, sem rede) | 12 aprovados, 0 pulados |
| Migration no PostgreSQL 16 | aplicada pela API num banco vazio; tabela e colunas conferidas |
| `has-pending-model-changes` | nenhuma mudança pendente |
| Testes de API | 46 aprovados, 8 falhas já conhecidas (#58: 6, #59: 2) |
| Execução real, Worker (Firefox, Docker, limite 1) | login e busca corretos; 7 vagas, todas incompatíveis; **nenhum formulário aberto** |
| Execução real, CloudWorker (Chromium visível, limite 1, banco temporário) | login, currículo, busca, análise e gravação corretos; 24 vagas, todas incompatíveis; **nenhum formulário aberto**; no fim, a execução falhou em `TryUpdateStorageStateAsync` (`timestamp with/without time zone`), código anterior à #12 |
| Formulário real, envio bloqueado (cópia temporária do CloudWorker, 1 vaga sorteada, aprovação da IA ignorada) | 4 etapas preenchidas até o botão de envio, sem clicar; a janela foi fechada à mão antes do descarte. **Não verificados no LinkedIn real:** descarte, leitura das perguntas e gravação de `ManualPending` |
| Correção de `TryUpdateStorageStateAsync` (data calculada antes do comando) | aplicada nesta branch; teste novo com o provider do PostgreSQL falha sem ela; confirmada num PostgreSQL 16 temporário. Na conta real, a mesma mudança em cópia temporária terminou `Succeeded`, com os cookies salvos |
| T043, bot local (Firefox, conta real, envio bloqueado, 2 vagas sorteadas, aprovação da IA ignorada) | 2 formulários reais preenchidos até o botão de envio (4 etapas e 1 etapa), sem clicar; descarte acionado nos 2; histórico `Failed`, como antes; e-mail, senha e respostas de texto fora do log (só o nome de um arquivo, `curriculo.pdf`, usado como rótulo) |
| T043, CloudWorker (conta real, envio bloqueado, sem responder às perguntas de texto) | **interrompido a pedido antes do primeiro formulário**: login, busca e gravação das vagas corretos; `ManualPending` não verificado no LinkedIn real |
