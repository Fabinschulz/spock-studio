# ADR-0021 — Contexto do trabalho e investigação de bloqueantes

**Status:** aceita em 2026-12-17. Estende as [ADR-0010](0010-universal-boot.md) e [ADR-0020](0020-turno-de-conversa-com-ferramentas.md) sem revogá-las.
**Contexto:** [../../universal-intelligence/auditoria-2026-12-17-recuperacao-da-inteligencia.md](../../universal-intelligence/auditoria-2026-12-17-recuperacao-da-inteligencia.md).

## Contexto

Perguntas como "quais são os bloqueantes da atividade atual?" voltavam como "Não encontrei uma capacidade do Spock para esse pedido".
A auditoria achou três causas, todas no fluxo e nenhuma na falta de componentes:

1. **O reconhecedor é léxico e exato por palavra.** O catálogo tinha "bloqueios" e "bloqueados", não "bloqueantes"; sem acento e sem
   radical, uma flexão fora da lista é "capacidade inexistente". O mesmo vale para "pendências" e "impedindo".
2. **Nenhuma capacidade lia o trabalho em andamento.** O catálogo (55 fichas) lia projeto, Harness, gestão e plataforma, mas nenhuma
   lia a branch, o pull request, a tarefa ligada a eles nem as especificações. O modelo da conversa não tinha ferramenta para isso, e
   a única leitura próxima (`management.risks`) exige Jira vinculado.
3. **Cada leitura redescobria o contexto à sua maneira.** Branch e pull request eram descobertos separadamente pelo MCP
   (`spock_git_changes`), pela criação de PR e pela revisão; a conversa não tinha nenhum.

## Decisão

1. **Um contexto do trabalho, tipado e com origem.** `WorkContextService` produz `ActiveWork`: git (branch, base, árvore, commits,
   arquivos), pull request da branch, tarefa ligada a ele e o estado de cada fonte. Cada fato carrega a fonte, a data e a confiança
   (`confirmed` ou `inferred`); o que não foi determinado vira `ContextGap` com código, nunca silêncio. Lê o git local e o que as fontes
   já sincronizaram: não chama a rede, então a resposta não depende de o provedor estar no ar, e uma sincronização com mais de 24 h
   é dita como lacuna. O escopo (`pull_request`, `branch`, `default_branch`, `no_repository`) diz o que "a atividade atual" significa.
2. **A branch principal não tem "pull request da atividade".** Nela a investigação cobre o projeto; procurar a PR de `main` geraria
   uma lacuna falsa (defeito achado pelo teste de aceitação).
3. **A tarefa só é ligada com prova.** A chave (`APP-123`) precisa aparecer no nome da branch ou no título da PR e existir entre as
   tarefas sincronizadas. Sem prova, o contexto diz que não sabe qual é a tarefa; ele não adivinha.
4. **`BlockerInvestigator` cruza as fontes e classifica.** Documentos do projeto (arquivo e linha), a PR (revisão que pediu mudança,
   check falho, conflito, revisão pendente), a tarefa (vínculos "bloqueada por", marca de bloqueio) e os evals do Harness. Cinco
   categorias que nunca se misturam: bloqueio confirmado, dependência pendente, risco, validação não executada, informação
   insuficiente. Cada item traz evidência, origem e próxima ação.
5. **O impacto é uma regra, não uma estimativa:** a categoria dá a base (confirmado alto, pendente e validação médio, risco baixo) e
   um degrau a mais quando o texto cita alguém de fora (cliente, fornecedor, terceiro). A leitura dos documentos é lexical e
   reprodutível, descarta linha negada ou resolvida ("sem bloqueios", "desbloqueado", `[x]`) e declara a limitação no resultado.
6. **Sem bloqueio não é "tudo bem".** O relatório lista as fontes consultadas e as que não foram lidas (não vinculada, indisponível,
   não se aplica). Jira e GitHub são opcionais: sem eles a investigação segue pelo repositório e diz o que não consultou.
7. **Duas fichas novas no catálogo, ambas só de leitura:** `engineering.work_context` e `engineering.blockers`. Entram na conversa
   como ferramentas pela regra da ADR-0020 e no Boot sem modelo pelo léxico, com radicais (`bloquea*`, `pendencia*`). O prompt da
   conversa manda ler o contexto antes de perguntar à pessoa o que o Spock já descobre e proíbe dizer "não há capacidade" sem conferir
   as ferramentas oferecidas.
8. **A matriz vem do motor, não do texto do modelo.** Quando a conversa ou o Boot usa `engineering.blockers`, a Home relê no motor e
   mostra a tabela (item, origem, estado, impacto, ação) com a evidência expansível e as fontes consultadas; o texto do modelo
   acompanha, mas a evidência é a do motor.
9. **O teto de ferramentas por turno sobe de 32 para 48** e um teste garante que a oferta da conversa não bate nele: antes, a ficha
   número 33 sumia em silêncio.

## Consequências

- A pergunta de bloqueantes funciona com e sem modelo, com e sem Jira, numa PR, numa branch ou na principal.
- O custo é uma leitura de git e de arquivos de texto por pergunta (limitada a 400 arquivos, 200 KB cada, 120 sinais).
- A leitura de documentos é por palavra-chave: uma pendência escrita de outro jeito não aparece, e o relatório diz isso.
- PR e tarefa vêm da última sincronização. Ler a PR ao vivo (`management.pullrequest.detail`) por pedido da pessoa continua na tela
  da PR; trazer comentários não resolvidos para a investigação é a próxima melhoria.
- Nenhuma escrita: o investigador nunca grava no projeto, no GitHub nem no Jira.

## Alternativas descartadas

- **Só aumentar a lista de palavras.** Resolve "bloqueantes" hoje e falha em "travando" amanhã; os radicais e o modelo na conversa
  cobrem o resto, e o catálogo continua a fonte única das fichas.
- **Deixar o modelo descobrir branch e PR por conta própria.** Cada resposta repetiria a descoberta, sem origem nem data, e exigiria
  uma ferramenta de shell que a ADR-0020 recusa.
- **Chamar o GitHub e o Jira a cada pergunta.** Torna a resposta dependente da rede e da credencial e gasta limite de taxa; a
  sincronização já existe e a data dela acompanha cada fato.
