# Research: Issue 13

## R1. Como distinguir os tipos

- **Decision**: ler texto e `aria-label` dos botões de candidatura do painel, reconhecidos pelo começo do texto, e classificar em C# (`ApplyButtonClassifier`), com três resultados.
- **Rationale**: a constitution exige o texto do botão. O seletor atual também aceita `.jobs-apply-button`, que o LinkedIn já usou nos dois tipos (pesquisa da spec 001, na `main`). Classificar fora do JavaScript permite testar sem navegador.
- **Alternatives considered**: manter o `bool` (não representa "não identificada"); usar o selo do cartão na lista (nem sempre aparece); clicar para descobrir (efeito colateral em toda vaga).
- **Em aberto**: o texto exato do botão externo no layout atual. Está previsto conferir numa página real.

## R2. Como obter a URL sem abrir o site

- **Decision**: primeiro ler o link; se ele não trouxer o destino, clicar com a navegação interceptada no contexto do navegador e ficar com o primeiro endereço fora do LinkedIn.
- **Rationale**: o site do empregador não é carregado, então site lento ou malicioso não afeta a execução, e nenhum dado é enviado.
- **Verificação**: teste em 2026-12-22, Playwright 1.49 e Chromium, com servidores locais:

| Caso | URL capturada | Requisições ao site externo |
|---|---|---|
| Nova aba direto para o site | Sim | 0 |
| Nova aba que passa por redirecionamento do LinkedIn | Sim | 1 |
| Mesma aba | Sim | 0 |
| Aba em branco que navega depois | Sim | 0 |

  Um iframe de terceiro na página foi ignorado em todos os casos. No redirecionamento, a rota não é chamada
  de novo; por isso também é preciso ouvir o evento de requisição. Numa aba nova, consultar o frame da
  requisição lança exceção, o que identifica a navegação principal.
- **Alternatives considered**: abrir o site e ler a URL final, como na `main` (mais lento e expõe a sessão a páginas desconhecidas); só ler o link (nem sempre existe).
- **Consequência**: vale o primeiro endereço fora do LinkedIn. Redirecionamentos seguintes acontecem no navegador do usuário.

## R3. Segunda coleta

- **Decision**: a mesma busca sem o filtro, devolvendo as vagas uma a uma, com limite de páginas e uma função que diz quais pular.
- **Rationale**: o LinkedIn não oferece filtro "só externas". Devolver uma a uma deixa o ciclo parar assim que junta 10 novas, e pular antes do clique evita gastar tempo com as conhecidas.
- **Alternatives considered**: reaproveitar `CollectJobsAsync` com outra configuração (o limite dela conta vagas conhecidas e simplificadas); uma execução separada na fila (dobra logins e contextos).

## R4. Tempo da execução

- **Decision**: a segunda coleta para em 80% de `BotQueue:RunTimeoutMinutes` (24 de 30 minutos no padrão), contados desde o início da execução e não do ciclo.
- **Rationale**: estourar o tempo máximo faz a fila tratar a execução como falha e repeti-la inteira, e os cookies renovados não são guardados. O limite começa a contar em `BotRunService`, antes da espera por um navegador livre (`MaxConcurrentContexts`); contar a partir do ciclo deixaria o prazo passar do limite quando há fila.
- **Alternatives considered**: configuração própria (mais um valor para manter coerente com o limite); nenhum controle (execuções repetidas).

## R5. Vaga não identificada

- **Decision**: contar em `processing_attempts` e, na 3ª vez, `ManualPending` com motivo e código próprios (`UnknownApplyKind`). Na segunda coleta, uma vaga nova sem tipo é ignorada.
- **Rationale**: usa o contador existente e não perde uma vaga compatível, como a #12 faz com o erro técnico repetido. Ignorar as novas evita gastar IA com vagas encerradas.
- **Alternatives considered**: `Failed` na 3ª vez (esconde a vaga do usuário); tratar como externa (é o problema atual); usar `RepeatedTechnicalError` (o usuário não saberia que o problema é o tipo da vaga).

## R6. Onde fica cada parte

- **Decision**: classificação em `Infra`, compartilhada; obtenção da URL em `Infra.Saas`, só da nuvem.
- **Rationale**: a coleta já é compartilhada com o bot local, que não precisa da URL.
- **Efeito no bot local**: mesmo filtro e nenhuma candidatura externa. Num layout antigo, uma externa que hoje é tentada e termina como `Failed` passa a `Skipped`.
