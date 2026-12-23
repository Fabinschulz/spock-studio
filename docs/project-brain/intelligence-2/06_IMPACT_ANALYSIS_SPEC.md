# 6. Impact Analysis Specification

> Data: 2026-12-19. Proposta; nada implementado. Convenções no [README](README.md). Estende o que existe em `spock_impact`
> (documento 1, seção 5); **não cria uma segunda ferramenta de impacto**.

## 1. Objetivo e regra de honestidade

Responder, antes da implementação, **o que provavelmente é afetado por uma mudança, com que base, e o que o mapa não enxerga**.
Impacto é uma **análise de alcance estrutural**, não uma previsão de defeitos. Toda saída traz evidência, classe de confiança e pontos
cegos. A palavra "certo" só aparece para o que for `resolved` ou `extracted` em caminho inteiro assim.

## 2. Entrada

Uma ou mais **sementes**: arquivo, símbolo (classe, método), contrato (endpoint, evento, tabela, interface pública) ou um **diff**
(conjunto de nós alterados, extraído do PR ou das alterações locais). Opções: profundidade máxima (padrão 3, teto 6), tipos de
relação, incluir testes, incluir camadas externas (API, banco, fila).

## 3. Algoritmo **[R]**

1. **Resolver sementes para nós.** Arquivo vira os nós que ele declara; diff vira os nós cujos intervalos tocam as linhas
   alteradas; nome ambíguo devolve os candidatos e pede escolha.
2. **Travessia reversa** (quem depende) sobre `calls`, `uses`, `inherits`, `implements`, `instantiates`, `imports`, `registered_as`,
   `reads_table`, `writes_table`, `publishes`, `consumes`, `exposes`; a travessia de contrato segue a borda (uma mudança na
   interface alcança os implementadores **e** os clientes do endpoint).
3. **Confiança do caminho = a menor classe entre as arestas** (`resolved` > `extracted` > `inferred`). Aresta `ambiguous` **não é
   atravessada**; os alvos possíveis entram como pontos de atenção.
4. **Classificação do resultado:**
   - **Afetado, base forte**: caminho todo `resolved` ou `extracted`.
   - **Provavelmente afetado**: caminho com `inferred` (convenção, heurística).
   - **Pode ser afetado**: alcançado por menção textual, por aresta `ambiguous`, ou por contrato externo sem cliente conhecido.
5. **Impacto transversal**: de cada nó afetado, quais `entry_point` (rotas, jobs) o alcançam, para dizer **qual funcionalidade
   visível** muda, e quais `capability` aprovadas dependem dele.
6. **Testes a executar**: nós `test` com aresta `tests` (direta ou na travessia) para qualquer nó afetado, ordenados por proximidade e
   por classe; testes sem relação estrutural mas que cobriram os mesmos arquivos em revisões passadas entram como "sugeridos por
   histórico" (mesmo critério de "mudam juntos", seção 6).
7. **Pontos cegos**: lista fixa por linguagem e por situação: reflexão, injeção por varredura de assembly, configuração por string,
   `global using` fora do arquivo, chamada entre projetos sem referência, linguagens sem extrator, arquivos acima do teto, mapa
   desatualizado (hash). Herda e amplia o que `ProjectImpact.cs:157-166` já declara.
8. **Truncamento declarado**: tetos por salto e total, com `cut` e contagem do que ficou de fora.

## 4. Sinais que ordenam (sem virar previsão)

Para **priorizar** o que mostrar e o que revisar primeiro, não para dar probabilidade:

| Sinal | Origem |
| --- | --- |
| Centralidade (grau, PageRank, betweenness aproximado) | análise de grafo sobre a fatia |
| Participação em ciclo | Tarjan |
| Churn recente e acoplamento por mudança conjunta | `touches` do git |
| Violação de arquitetura | `violates` |
| Cobertura estrutural de teste | existência de aresta `tests`; **não** cobertura de linhas, que o Spock não mede, a menos que o projeto produza relatório |
| Complexidade e tamanho | métrica por método e por arquivo (camada 1) |
| Dependência desatualizada ou vulnerável | leitor de manifesto + auditoria que o Spock já roda |

O resultado é uma **lista ordenada com os motivos de cada posição** ("alto grau de entrada, em ciclo, sem teste direto, alterado 9 vezes
em 90 dias"). **Não há nota numérica** (regra vigente do mapa); há faixas nomeadas (`baixa`, `média`, `alta atenção`) calculadas por
regras visíveis e documentadas, com o texto da regra no painel.

### 4.1 Como a atenção é calculada (entrega 4.3, feita em 2026-12-21)

Implementada em `intelligence/knowledge/analysis/`, em Python puro e sem dependência nova (nem `networkx`, nem `igraph`: DD-PBI-3). Cada módulo
tem uma responsabilidade, trabalha sobre estruturas em memória e só `slice.py` lê o banco.

| Módulo | Papel |
|---|---|
| `slice.py` | `project()` carrega o grafo do projeto (arquivos de código, módulo de `documents.module`, relações), `commits()` os commits indexados e `violations()` as arestas `violates`; teto de 20.000 arquivos, e o corte sai dito |
| `digraph.py` | Grafo dirigido numerado em ordem de caminho; escolhe as relações que contam (`imports` e `uses`, sem `ambiguous` nem `broken`, sem `tests`) e agrega por módulo |
| `cycles.py` | Tarjan **iterativo** (sem recursão: 20 mil nós em cadeia não estouram a pilha), componentes cíclicos e um ciclo curto de exemplo por componente; vale para arquivos e para módulos |
| `centrality.py` | Grau, PageRank por iteração de potência (amortecimento 0,85, tolerância `n x 1e-6`, teto de 100 iterações, massa dos nós sem dependência repartida por igual) e betweenness aproximado por 100 pivôs |
| `history.py` | Churn na janela de 90 dias que termina no commit mais novo do índice, e mudança conjunta por par de arquivos |
| `attention.py` | Cruza os sinais, aplica as regras das faixas e ordena; os limiares são constantes com o motivo ao lado |
| `survey.py` | Composição e forma da resposta da operação `attention` |

**Determinismo.** Os nós são numerados por caminho e nenhuma etapa sorteia: os pivôs do betweenness são nós espaçados por igual nessa ordem e a
semente (`PIVOT_SEED`) só desloca o primeiro. O mesmo índice dá a mesma resposta, e com todos os nós como pivô o resultado é o valor exato.

**Os sinais** (nome no contrato: regra):

| Sinal | Vale quando | Por que esse limiar |
|---|---|---|
| `centrality` | 10 ou mais dependentes diretos; ou, com 3 ou mais dependentes, posição entre os 2% primeiros em PageRank; ou posição entre os 2% primeiros em betweenness (ponte) | dez dependentes é onde a lista deixa de caber numa revisão; o topo é relativo para acompanhar o tamanho do projeto |
| `cycle` | o arquivo está num componente cíclico de dependência estrutural, ou é ponta (tem uma dependência que cruza a fronteira) de um ciclo entre módulos | um ciclo impede mudar uma parte sem a outra |
| `churn` | 5 ou mais commits na janela de 90 dias; commit que toca mais de 30 arquivos não conta | mais de uma mudança por quinzena num trimestre |
| `cochange` | mudou junto de outro arquivo em 4 ou mais commits e em metade ou mais das vezes em que mudou, **sem** dependência direta entre os dois | acoplamento que o mapa não vê |
| `violation` | uma análise de arquitetura indexada aponta o arquivo (`violates`) | regra do projeto contradita |
| `untested` | o arquivo tem dependentes e nenhum teste aponta para ele (`tests`) | cobertura **estrutural**, não de linhas |
| `size` (entrega 4.8) | 500 ou mais linhas de código no arquivo (sem linhas em branco, comentário nem documentação) | no Spock isso pega 15 de 2.907 arquivos (0,5%), o piso de onde um arquivo deixa de caber numa leitura; **informativo** |
| `complexity` (entrega 4.8) | um método com 100 ou mais linhas, ou 20 ou mais pontos de decisão (`if`, `for`, `while`, `case`, `catch`, `&&`, `\|\|`, `??`, ternário), ou 5 ou mais níveis de aninhamento | os três limites pegam a cauda de cada linguagem no Spock (percentil 95 do método mais longo: 59 a 130 linhas; das decisões: 19 a 37; do aninhamento: 2 a 5); 236 arquivos (8,1%); **informativo** |

**As faixas** (sem nota; o texto da regra vai em toda resposta, em `rules`, e o da faixa de cada arquivo em `ruleText`):

| Faixa (`band`) | Regra |
|---|---|
| `alta atenção` | 3 ou mais sinais, com ao menos um de ciclo, violação, mudança recente ou mudança conjunta; ou violação somada a qualquer outro sinal |
| `média` | 2 sinais; ou 1 sinal de ciclo, violação ou mudança recente |
| `baixa` | nenhum sinal, ou 1 só de centralidade, sem teste direto ou mudança conjunta |

**Sinais informativos (entrega 4.8).** `size` e `complexity` aparecem na lista, no texto da regra e no desempate dentro da faixa, mas **não entram na contagem que decide a faixa** (`rules.informative` diz isso em toda resposta). A seção 7.5 mostra o porquê: o ganho existe, mas é confundido com o tamanho do arquivo e não foi medido contra defeito. Um arquivo com só esses sinais fica em `baixa`. A contagem aproximada vem da camada léxica (comentários e textos são mascarados; sem árvore sintática nativa, DD-PBI-3), e toda resposta diz isso em `blindSpots` (`quality_approximate`), junto com as linguagens não medidas (`quality_languages`), os arquivos gerados (`quality_generated`), os grandes demais para medir (`quality_oversize`, teto de 200.000 caracteres) e a dependência desatualizada ou vulnerável, que ainda não é sinal (`quality_dependencies`).

Centralidade e falta de teste, sozinhas ou juntas, nunca passam de `média`. A lista traz só os arquivos com sinal (ou os que foram pedidos pelo
nome), ordenados por faixa, depois por número de sinais, por sinais de estado (ciclo, violação, churn, mudança conjunta), por dependentes e
por caminho. Arquivos de teste não entram.

**Hubs.** Um arquivo com mais de 100 dependentes diretos é hub: aparece em `hubs` (total, os 10 primeiros e quantos ficaram de fora) e o seu
sinal de centralidade diz que os dependentes não são listados. Ciclo e centralidade são sempre os do projeto inteiro; o escopo pedido (módulo
ou arquivos) só escolhe o que a resposta mostra.

**O que a resposta diz que não vê** (`blindSpots`, em 100% das respostas): a lista fixa do documento de impacto por linguagem, mais arquivos
cortados pelo teto, relações ambíguas deixadas de fora dos ciclos, commits em massa descartados, PageRank que não convergiu, ausência de
histórico, a convenção de nome que sustenta `untested` e a origem de `violation`.

## 5. Saída (contrato lógico)

```
impact {
  graphRevision, generatedAt, depth, seeds[]
  affected[]  { node, distance, strength: strong|probable|possible, pathConfidence,
                path[] (nós), evidence[] (arquivo, linhas), entryPoints[], capabilities[] }
  tests[]     { node, reason: direct|transitive|history, strength }
  attention[] { node, signals[], band, ruleText }       // ordenado, com motivo
  blindSpots[]{ kind, detail, where }
  cut         { byDepth, byTotal, omitted }
  stale       { filesChangedSinceIndex[] }
}
```

**Nota de implementação (entrega 4.5, cliente C#).** `ProjectStructureMap.ReachAsync` pergunta ao motor a operação `reach` (a 4.1) e devolve
`ReachResult`, em `runtime/Mariliz.Application/Context/` (`ProjectReach.cs`: records e vocabulários; `ReachWire.cs`: o pedido e a leitura da
resposta, puros e `internal`). Regras do cliente:

- **Pedido validado antes de sair.** Semente vazia, com `\`, com `..` ou acima de 500 caracteres, `kinds` fora de `imports`, `uses` e `tests`
  e piso de confiança que não seja vazio, `extracted` ou `inferred` lançam `ArgumentException` (erro de quem chama, nada sai). Profundidade e
  tetos fora dos limites do contrato (`ReachQuery.MaxDepth` 6, tetos 1.000 por salto e 2.000 no total) são trazidos para o limite, e o resultado
  diz a profundidade usada. Sem sementes não pergunta e devolve nulo. O objeto `graph.reach` sai sempre completo, com o padrão à vista.
- **Mesmo tratamento de erro das outras perguntas do mapa.** Sem índice, sem runtime, motor fora do ar ou recusando o pedido, ack de outro
  schema ou resposta que não é a do contrato: `null`, nunca exceção.
- **Leitura estrita no que o contrato exige e tolerante ao que vier a mais.** Campo novo, em qualquer nível, é ignorado. Faltando ou fora do tipo
  um campo obrigatório, ou uma força fora de `strong`, `probable` e `possible`, ou um tipo de relação fora de `imports`, `uses` e `tests`, ou
  `blindSpots` ou `limitations` vazios, a resposta inteira é recusada (nulo): descartar um item calado esconderia um arquivo afetado, e uma
  resposta sem ponto cego pareceria uma garantia que o mapa não dá. Um tipo de ponto cego que o cliente não conhece chega como texto.
- **Sem probabilidade.** Nenhum record tem campo numérico de chance; a força é a faixa nomeada `ImpactStrength`. Um teste de forma falha se
  alguém acrescentar um. Os vocabulários (`ImpactStrength`, `BlindSpotKinds`, `ReachSeedStates`) e os limites são escritos à mão dos dois
  lados e conferidos contra `strength.py`, `blind_spots.py`, `graph.py` e `contracts/messages.py` por `ProjectReachVocabularyTests`.
- `tests[]` do contrato lógico não tem tipo próprio no cliente: são os itens de `Affected` com `Kind` igual a `tests` (o motor repete a lista
  só por conveniência). `entryPoints` e `capabilities` não vêm do `reach`: quem os responde é a operação `entryReach` (entrega 5.5, pelo fecho por arquivo), e `stale` é `{ checked, files }`: `checked` falso é "não
  conferido", não "nada mudou".
- O cliente da operação `attention` (4.3) entra depois, em PR próprio, pela mesma `ProjectStructureMap` e pelo mesmo caminho de `AskAsync`
  (o objeto de opções da operação vai em `graph.<op>`).

### 5.1 A operação `attention` (entrega 4.3, feita em 2026-12-21)

A lista `attention[]` do contrato lógico acima é entregue, sozinha, pela operação `attention` de `ai.knowledge.search.v1`
(`graph.op = "attention"`). Ela não precisa de sementes: ordena o projeto, um módulo ou uma lista de arquivos.

Pedido (`graph.attention` é opcional; `module` e `paths` não se combinam; `top` vai de 1 a 200, padrão 30; `signal` é um de `centrality`,
`cycle`, `churn`, `cochange`, `violation`, `untested`, `size`, `complexity` e mostra só quem o tem):

```json
{
  "schema": "ai.knowledge.search.v1",
  "projectId": "p-aaaaaaaaaaaa",
  "query": "atencao",
  "knowledgeRoot": "C:/dados/spock",
  "limit": 5,
  "graph": {
    "op": "attention",
    "attention": { "module": "src", "top": 2 }
  }
}
```

Resposta (`graph.attention`, cortada para o exemplo; `rules`, `blindSpots` e `limitations` vêm completos):

```json
{
  "graphRevision": 1,
  "generatedAt": "2026-12-21T18:23:23Z",
  "scope": { "kind": "module", "module": "src", "files": [] },
  "signal": null,
  "attention": [
    {
      "file": "src/a.ts",
      "module": "src",
      "band": "alta atenção",
      "signals": [
        { "name": "centrality", "value": "1 dependentes diretos; ponte entre partes do projeto (betweenness na posição 1 de 17)", "rule": "10 ou mais dependentes diretos; ou ..." },
        { "name": "cycle", "value": "faz parte de um grupo de 2 arquivos que dependem uns dos outros em ciclo (exemplo de ciclo do grupo: src/a.ts -> src/b.ts -> src/a.ts)", "rule": "O arquivo está num grupo de arquivos que se alcançam ..." },
        { "name": "untested", "value": "nenhum teste aponta para ele; 1 dependentes diretos", "rule": "O arquivo tem dependentes e nenhum arquivo de teste aponta para ele ..." }
      ],
      "ruleText": "alta atenção: 3 ou mais sinais, com ao menos um de ciclo, violação, mudança recente ou mudança conjunta; ou violação somada a qualquer outro sinal. Neste arquivo: centrality, cycle, untested."
    }
  ],
  "cut": { "total": 7, "omitted": 5, "filesNotLoaded": 0 },
  "hubs": { "threshold": 100, "total": 0, "omitted": 0, "listed": [] },
  "cycles": {
    "files": { "total": 1, "omitted": 0, "components": [ { "size": 2, "nodes": ["src/a.ts", "src/b.ts"], "nodesOmitted": 0, "example": ["src/a.ts", "src/b.ts"] } ] },
    "modules": { "total": 0, "omitted": 0, "components": [] }
  },
  "measured": {
    "files": 22, "relations": 16,
    "pagerank": { "iterations": 19, "converged": true },
    "betweenness": { "pivots": 22 },
    "history": { "since": "2026-09-06", "until": "2026-12-05", "commits": 9, "windowDays": 90 }
  },
  "rules": { "bands": [], "signals": [] },
  "blindSpots": [ { "kind": "tests_convention", "detail": "..." } ],
  "limitations": []
}
```

Não há campo de probabilidade nem nota única: a faixa vem da contagem e do tipo dos sinais, e cada sinal traz o valor legível e a regra.
Sem índice, a resposta vem vazia, com o ponto cego `not_indexed` e `measured` nulo.

**Medição** (entrega 4.3; PoC com networkx: Tarjan 0,07 a 0,09 s, PageRank 0,7 s, betweenness com 100 pivôs 1,1 a 3,1 s). Máquina de
desenvolvimento, Python puro, mediana de repetições:

| Cenário | Tarjan | PageRank | Betweenness (100 pivôs) | Operação inteira | Pico de memória |
| --- | --- | --- | --- | --- | --- |
| Repositório do Spock (3.950 arquivos de código, 14.013 relações estruturais) | 0,008 s | 0,026 s (13 iterações) | 0,012 s | 1,27 s | 14,6 MiB na fatia |
| 10.000 nós sintéticos, grau 4 (≈39,8 mil relações) | 0,011 s | 0,025 s | 0,035 s (grafo sem ciclo), 0,344 s (com ciclos) | 1,01 s indexado | 24,7 MiB |
| 10.000 nós sintéticos, grau 12 (≈117 mil relações) | 0,025 s | 0,03 a 0,06 s | 0,25 s (sem ciclo), 1,29 s (com ciclos) | 2,41 s indexado | 63 MiB na fatia |

Nenhum algoritmo passou de 5 s com 10 mil nós; o maior custo da operação é ler o índice e montar a fatia, não o cálculo. O índice é
reaberto a cada pedido: guardar o resultado é a entrega 4.4.

**Cliente em C# (entrega 6.1).** `ProjectStructureMap.AttentionAsync` pergunta esta operação (`module`, `top`, `signal` e, opcionalmente, `paths`) e lê a resposta de forma estrita: campo obrigatório que falta, faixa ou sinal fora do vocabulário, resposta sem `blindSpots` ou sem `cut` viram resposta recusada inteira, nunca um arquivo descartado calado. As ferramentas `spock_brain_critical`, `spock_brain_debt` e a versão 3 de `spock_impact` (documento 8, seção 11) consomem esse cliente; a resposta é guardada por (revisão, escopo, `top`, `signal`, arquivos), então só a mesma pergunta repetida vem do cache.

### 5.2 A operação `boundaries` (entrega 4.9, feita em 2026-12-21)

O grafo de **unidades** do projeto, para a análise de arquitetura: uma unidade é um módulo do índice (o do manifesto mais próximo, 3.8) ou, com `under`, uma pasta de
primeiro nível abaixo de uma pasta do projeto (as features de um frontend), e cada `also` (por exemplo `src/shared`) vira uma unidade a mais. É a operação que faltava: `snapshot`
corta o detalhe do módulo em 300 arquivos e não traz as linhas da evidência, e `attention` e `reach` partem de arquivos, não de ligações entre unidades.

**Pedido** (`graph.op: "boundaries"`, opções em `graph.boundaries`, nenhum `paths`): `under` (pasta relativa do projeto, sem barra nas pontas, sem `\` e sem `..`), `also` (até 8 pastas,
só vale com `under`), `maxPerLink` (arestas de exemplo por ligação, padrão 10, teto 100) e `maxLinks` (ligações, padrão 500, teto 2.000). A opção em outra operação, `also` sem `under` e
pasta fora do formato são recusadas no contrato (schema, fixtures válidas e inválidas, e a mesma validação do lado C#).

**Resposta**: `graphRevision`, `mode` (`modules` ou `folders`), `units` (`id`, `files`, `testFiles`, `manifest`), `links` (`source`, `target`, `total`, `byConfidence` com a contagem por classe
da ligação inteira, `edges` de exemplo com tipo, classe, linhas da evidência e, na ambígua, os candidatos, e `omitted`), `cycles` (os componentes fortemente conexos, calculados pelo motor sobre
as arestas que o índice afirma: uma ligação `ambiguous` ou `broken` nunca entra), `cut`, `blindSpots` e `limitations`, estes dois **sempre** presentes. Sem índice, a mesma forma vazia com o ponto cego
`not_indexed`. Arquivo de teste não é origem de ligação. As arestas de exemplo saem das mais firmes para as mais fracas, e o corte diz quanto tirou. O resultado passa por `Slice.results.cached`
(4.4), então a segunda pergunta na mesma revisão não recalcula. Nenhum campo é probabilidade: a confiança é a classe do índice e os números são contagens.

## 6. Consumidores

- **Harness**: o planejamento recebe o impacto da tarefa (sementes vindas do pedido e dos arquivos citados) e inclui "testes a
  rodar" e "pontos cegos" no plano (o recorte da tarefa no pedido ao agente **feito na entrega 6.7**, nota abaixo; o planejamento e a evidência do pipeline são a 6.8); mudança com `attention = alta` em núcleo central exige passo de refatoração prévia **sugerido**.
- **Juízes**: o juiz `DependencyImpact` (hoje de 1 salto, só pede conferência) passa a usar a travessia completa; continua **sem
  reprovar** por impacto, porque o impacto é incerto por natureza; reprova só violações determinísticas (regra existente). **Feito na
  entrega 4.7** (nota abaixo): dois saltos, com distância, força e pontos cegos.
- **Revisão de código**: a seção `<callers>` é substituída por um resumo do impacto do diff, com teto de caracteres e pontos cegos.
  **Feito na entrega 4.7** (nota abaixo).
- **Agente da IDE**: ferramenta `spock_impact` ampliada (documento 8) antes de implementar.
- **Tela**: caminho destacado no mapa (documento 7), tabela alternativa por distância.

**Nota de implementação (entrega 4.6, `ProjectImpact` pela travessia).** `ProjectImpact` virou o orquestrador de três peças, cada uma com uma
razão para mudar: `ImpactTargets` (do pedido ao alvo: caminho de arquivo ou nome de código, o símbolo resolvido pelos arquivos que o declaram,
alvo ausente ou índice vazio), `ImpactDependents` (a seleção sobre o `ReachResult`: arquivos que a política de visibilidade deixa passar, ordem,
linhas lidas do disco, corte pelo `limit`) e `ImpactText` (o texto, em `Mcp/`, com teto de 8.000 caracteres). Regras:

- **Um caminho só.** O padrão (profundidade 1) passa pelo `reach` com teto de 200 por salto e no total, que é o teto de dependentes que a lista
  antiga tinha (`ProjectStructureMap.MaxDependents`); com o teto padrão do motor (100 por salto) o um salto devolveria menos do que hoje. De
  profundidade 2 em diante valem os tetos padrão (100 por salto, 300 no total), para ficar no orçamento de tempo da 4.2; o que sobra fica em `cut`.
  A equivalência é um teste (`ImpactEquivalenceTests`): a cópia do código de antes (`LegacyImpact`, só no teste) e o caminho novo devolvem os
  mesmos dependentes, tipos, ordem, linhas lidas do disco, total, retidos e limitações, com um mapa falso e com o Python de verdade.
- **`ImpactReport` compatível.** Todos os campos de antes continuam, com o mesmo significado; o que a 4.6 acrescenta vem em `Reach`
  (profundidade, revisão, testes, corte, `stale` e `blindSpots`) e em `Way` por dependente (distância, força, confiança do caminho, rota,
  evidência e candidatos). `TaskContextService`, `PlanningCodeSignals` e `PipelineEvidenceReader` chamavam o mesmo `AnalyzeAsync(..., limit, ...)`
  de sempre, que é profundidade 1, e não mudaram na 4.6 (o `TaskContextService` passou à `ImpactQuery` na 6.7).
- **A lista fixa de limites veio do motor.** A frase de aproximação que era texto fixo em `ProjectImpact.cs` é o ponto cego `approximation` do
  motor, igual palavra por palavra; os pontos cegos do motor chegam todos à saída (`blindSpots`, sempre presente, `not_indexed` quando não
  há mapa) e os de arquivo (`stale_map`, `edges_cut` e afins) só com arquivos que a política de visibilidade deixa mostrar.
- **O símbolo vale pelos arquivos que o declaram.** `target` de nome de código é resolvido como hoje (símbolo, arquivos declarantes) e a
  travessia parte desses arquivos: o alcance é o do arquivo inteiro, não só do símbolo, e um diff ainda não é alvo. A saída diz isso nas
  limitações quando se pede mais que o padrão.

**Nota de implementação (entrega 4.7, juiz de dependências, seção da revisão e `ai.ack.v4`).** O que mudou e o que não mudou:

- **Uma pergunta ao motor, três consumidores.** `ImpactTravel` é o núcleo que `ProjectImpact` (a ferramenta) e o novo `ReviewImpactReader` (a
  revisão) compartilham: pergunta o `reach`, aplica a política de visibilidade e seleciona. O leitor da revisão fixa a profundidade em 2 (o grafo
  do juiz e do prompt é leitura de apoio; a análise completa, até 6 saltos, é a `spock_impact`) e devolve o mesmo `ImpactReport` da ferramenta. O
  texto por dependente, o corte da travessia e os pontos cegos vêm de uma peça só (`ImpactRendering`), usada pela ferramenta e pela revisão: as duas
  dizem força, distância e o que o mapa não vê com as mesmas palavras. Não há segundo renderizador.
- **Juiz `DependencyImpact`.** Puro e testável com um `ImpactReport` fornecido (`Judge(impact, changed, inChange)`); a chamada ao motor fica na
  borda (`CodeReviewService`). **Continua sem reprovar por impacto**: o veredito máximo é `approved_with_warnings` (há teste que percorre as
  combinações de distância e força e exige que nunca saia `rejected`). Quando todos os dependentes de fora são diretos e fortes, o texto do veredito é
  o mesmo de antes; quando há dependente indireto, provável ou possível, o texto acrescenta "Por distância e força: ..." com a contagem por salto.
  Falha do motor (índice ausente, erro, resposta fora do contrato) é o motivo de não ter rodado, `MapUnavailable`, e uma limitação visível na
  revisão ("O mapa de dependências do índice não estava disponível..."): nunca exceção nem silêncio. Pontos cegos, corte e arquivos que mudaram
  depois da indexação vão para as limitações da revisão em toda revisão em que o juiz rodou, mesmo sem dependente, para "nenhum dependente" não
  parecer "ninguém usa".
- **Seção `<callers>` do prompt.** Os arquivos alterados são as sementes (até 8); o texto lista os dependentes por distância e força, com a rota
  quando passa por outro arquivo e as linhas lidas do disco hoje, no máximo 5 por semente, e cabe em 6.000 caracteres. O corte tira primeiro o mais
  distante e o de caminho mais fraco (a ordem em que o impacto já vem) e o aviso de corte diz quantos arquivos ficaram de fora; o corte da
  travessia e os pontos cegos saem **sempre**. Texto de arquivo passa pela redação de segredo do diff, e o arquivo que as regras de conhecimento não
  deixam citar (sensível, ignorado pelo git) já saiu do impacto, então não aparece nem no caminho nem nos pontos cegos. Sem dependente fora do diff a
  seção não entra no prompt, e sem mapa o prompt é byte a byte o de antes.
- **`ai.ack.v4`.** Grafo de impacto do workflow de engenharia `engineering.impact.graph.v2`: cada dependente é um nó com `distance`, `strength`,
  `pathConfidence` e `via`; o grafo traz `depth`, `graphRevision`, `cut`, `blindSpots` (nunca vazio) e `stale`; nenhum campo é probabilidade. O Python
  emite só o v4 (`reach` por arquivo citado, dois saltos); o motor C# lê o `ai.ack.v3` e o v4 (um runtime de IA de antes continua entendido) e
  `WorkflowResult.TryDependencyGraph` lê o grafo v1 e o v2 (o retrato guardado de antes continua v1). O leitor reconstrói o grafo campo a campo:
  nó sem distância, força ou `via` seguro sai, ponto cego fora do padrão sai, e `cut.omitted` é recontado. A interface lê as duas versões do grafo
  (`workflow.ts`). Detalhes do contrato e da emissão no [documento 4](04_KNOWLEDGE_GRAPH_SPEC.md), seção da entrega 4.7.
- **Diferenças de comportamento declaradas.** (1) O juiz agora vê dependentes de 2 saltos: um arquivo que só um intermediário usa entra no aviso e
  no texto por distância. (2) Um dependente alcançável por duas sementes aparece uma vez. (3) O teto de 200 por salto do motor conta como corte
  ("o mapa cortou"), além do corte do índice. (4) Os três citados no veredito seguem a ordem distância, força, caminho (antes, só caminho). (5) Na
  seção do prompt, testes e código de produção se misturam pela distância e pela força (antes, produção primeiro). (6) As linhas do dependente direto
  citam a semente por palavra inteira (antes, trecho do nome sem diferença de caixa). (7) A seção some quando não há dependente fora do diff. Com
  só dependentes diretos fortes, o veredito do juiz é idêntico ao de antes (teste de equivalência com a cópia do juiz antigo).
- **O que não mudou.** O `TaskContextService` passou à `ImpactQuery` na 6.7, e `PlanningCodeSignals` e `PipelineEvidenceReader` passaram a dois saltos
  na 6.8 (notas abaixo); o resultado da `spock_impact` no padrão é o mesmo (`ImpactEquivalenceTests`). Nenhuma tela nova.
- **Quanto custa (medido em 2026-12-21, motor e Python de verdade, índice do Spock com cerca de 5.300 arquivos).** O teste
  `ReviewImpactMeasurementTests` (só roda com `MARILIZ_MEASURE=1`) pergunta o que a revisão pergunta, na ordem dela: a seção do prompt (até 8
  arquivos) e depois o juiz (até 100). "Frio" é a primeira pergunta, com o `reach` ainda fora do cache do índice (a primeira revisão depois de o
  índice mudar); "quente" é a mediana de 7 repetições, que só custa o lado C#. A máquina estava dividida com outras sessões de teste, então os números
  são um teto, não um piso. Duas rodadas, em milissegundos, frio / quente, soma da seção e do juiz: **diff típico (3 arquivos)** 611 e 699 / 378 e 401;
  **um arquivo muito usado** 448 e 455 / 352 e 375; **diff grande (100 arquivos)** 1.711 e 2.009 / 458 e 523 (o juiz sozinho, frio, 1.310 e 1.535). A
  pergunta de um salto que o juiz fazia antes custava, no mesmo diff grande, 439 e 434 ms. Numa rodada com a máquina mais livre o diff típico somou 219
  ms e o grande 308 (quente). **O diff grande, frio, passa de 1,5 s**: é o custo do `reach` de 100 sementes a dois saltos (a régua da 4.2 mede o
  orçamento de uma semente, 650 ms a dois saltos em 10 mil arquivos). Acontece uma vez por revisão de 100 arquivos logo depois de o índice mudar; a
  repetição da mesma revisão sai do cache. Para o diff típico o acréscimo é de cerca de meio segundo frio e menos de meio segundo quente.
- **Revisão em modo commit e dependente sem teste (entrega 6.9).** O juiz `DependencyImpact` passou a rodar também na revisão de commit, com os arquivos do commit como
  sementes do mesmo `ReviewImpactReader`; o índice descreve a pasta de trabalho de hoje, não o commit, e a limitação diz isso. Ao texto de antes o juiz acrescenta, como fato e
  sem reprovar (DD-PBI-13), os dependentes de código de produção fora da mudança que não têm teste direto, com a regra e o que ela não enxerga. Regra: um item do tipo `tests`
  cuja rota é `semente, ..., D, T` testa `D`; dependente na distância máxima da travessia é `not_verifiable`, porque o teste dele estaria um salto além; sem teste no alcance é
  `none`. Teste que só importa o arquivo, sem a convenção de nome de teste, não é visto (ponto cego). O resumo (`ReviewImpact`) é gravado no `ReviewRecord` e lido por
  `spock_review_changes` e `spock_delivery_check` na versão 3 do contrato (documento 8, seção 10); a entrega usa o mesmo resumo para o risco residual, sem outra consulta ao
  mapa. O veredito do juiz e o final não mudam por impacto: um teste percorre as combinações de veredito e prova.
  **Quanto custa a mais (6.9, medido em 2026-12-22 com o mesmo `ReviewImpactMeasurementTests`).** Não há consulta nova ao mapa: o relatório que o juiz já lê alimenta o resumo, que é
  C# puro e leva cerca de 0,18 ms com 100 sementes e 300 dependentes. O que a 6.9 acrescenta de tempo é uma consulta só: a revisão de commit, que antes não perguntava ao mapa,
  agora faz a pergunta do juiz (até 100 arquivos do commit). A rodada de 2026-12-22 foi feita com a máquina a 100% de CPU por outras sessões e **não serve como régua**: a pergunta antiga de
  um salto, que na 4.7 levava 439 ms no diff grande, mediu 4,7 s frio e 954 ms quente no mesmo momento. Nela, em milissegundos (frio / quente), seção do prompt mais juiz: diff típico de
  3 arquivos 4.532 / 2.590, um arquivo muito usado 2.041 / 1.404, diff de 100 arquivos 7.415 / 1.911; só o juiz no diff de 100 arquivos, 4.831 / 1.005, contra 4.717 / 954 da pergunta antiga
  de um salto. Valem como referência os números da 4.7, de uma máquina menos carregada: diff típico 611 e 699 / 378 e 401, diff de 100 arquivos 1.711 e 2.009 / 458 e 523, e o juiz
  sozinho, frio, 1.310 e 1.535. **O diff de 100 arquivos, frio, continua acima de 1,5 s**, e o commit com 100 arquivos entra nessa conta. Saída proposta, **não aplicada**: limitar as
  sementes da pergunta do juiz (por exemplo 30, as de código de produção primeiro) e dizer no corte quantos arquivos do diff ficaram sem consulta. Depende de decisão do dono, porque
  troca recall por tempo num caso raro, e vale repetir a medição numa máquina livre antes de escolher o limite.
- **Sem promessa de recall.** A régua da seção 7 não atingiu o critério da DD-PBI-6; nenhum destes consumidores diz que a lista é completa. A frase
  de aproximação, o corte e os pontos cegos acompanham sempre a lista, e a força é a classe do caminho, não uma probabilidade.

**Nota de implementação (entrega 6.7, recorte da tarefa com impacto).** O `context.taskContext`, que vai dentro do pedido ao agente, deixou de olhar um salto
sem dizer o que não vê. Regras:

- **A mesma pergunta da `spock_impact`.** `TaskImpactReader` (novo, em `Context/`) pergunta a `ProjectImpact` com `ImpactQuery(limit 8, depth 2, tests)` nos
  três primeiros arquivos da evidência; não há segunda travessia. Dois saltos porque é o círculo que traz os testes dos dependentes e o que a régua da
  seção 7.3 mediu em orçamento.
- **O que o `TaskContext` ganhou (todos opcionais para quem lê, sempre presentes na saída do motor).** Por dependente e por teste, `distance` (saltos até o
  arquivo da evidência; nulo numa menção por texto) e `strength` (`strong`, `probable` ou `possible`, faixa e não probabilidade); na raiz, `impactDepth`, `cut`
  (`omitted` pelos tetos do motor, `dependents` e `tests` pelo limite do recorte, zero é "nada cortado"), `stale` (`checked` falso é "disco não conferido",
  não "nada mudou") e `blindSpots`, **sempre presente**: sem resposta do mapa, o ponto cego `not_indexed` é o próprio motivo. `tests` passou a ser a lista
  dos **testes a rodar** (os dos arquivos citados e os dos dependentes), à parte de `dependents`, que nunca leva teste.
- **Cada arquivo conta uma vez.** Um arquivo que dois alvos alcançam fica com a menor distância e a faixa mais firme; as listas saem do mais perto e firme ao
  mais longe e fraco, e a menção por texto vem depois de tudo o que o mapa ligou. Os pontos cegos iguais saem uma vez (teto de 10, o resto vira uma
  linha `more`). Listas de até 8 dependentes e 8 testes; o que passar disso é dito em `cut`.
- **O mapa mudo não vira "ninguém usa".** `ImpactReach.Answered` (novo, padrão verdadeiro) diz se o motor respondeu à travessia; sem resposta o recorte
  devolve o estado de antes (sem dependentes nem testes, `impactChecked` falso) com o ponto cego, nunca erro.
- **O impacto informa, não reprova.** Nada na tarefa é barrado por ele. A prontidão da tarefa (`TaskReadinessService`) continua lendo as contagens de
  `dependents` e `tests`, que agora incluem o segundo salto.
- **O texto ao agente** (`agent-handoff.ts`) diz a distância e a força em palavras, lista "Testes a rodar", e põe no fim, fora do corte de 2.600
  caracteres, os pontos cegos em poucas palavras, o que mudou depois da indexação, o que ficou fora das listas e a chamada `spock_impact` com `depth` e
  `include: ["tests"]` para ir além. O brief do `spock_boot` recomenda `spock_impact` com `depth=2` e `include=tests`.
- **Quanto custa (medido em 2026-12-21, motor e Python de verdade, cópia do Spock com 5.413 fontes, máquina dividida com outras sessões, então os números são
  um teto).** O teste `TaskContextMeasurementTests` (só roda com `MARILIZ_MEASURE_TASKCONTEXT=1`) mede a chamada inteira, só o impacto de agora e o de
  antes (um salto, três arquivos). Em milissegundos, primeira chamada / mediana / p95 de 15: impacto de antes 868 / 893 / 1.225 e 776 / 757 / 1.607 nas duas
  tarefas com evidência; impacto de agora 660 / 1.326 / 1.806 e 736 / 1.081 / 2.782; chamada inteira 1.361 / 1.275 / 2.036 e 1.109 / 1.065 / 1.317. O acréscimo
  de mediana é de cerca de 0,3 a 0,4 s sobre o de um salto. Payload do JSON: 6,2 e 7,1 KB com evidência (4,0 KB na fixture), dos quais cerca de um terço são
  os pontos cegos; 1,3 KB sem evidência.

**Nota de implementação (entrega 6.8, planejamento e pipeline com impacto).** O plano e o ciclo deixam de usar a pergunta de um salto e passam a
ler o mesmo `ImpactReport` da 4.6, a dois saltos e com os testes à parte (`ImpactQuery(limit, depth 2, tests)`):

- **Uma peça só para os dois leitores.** `ImpactReading` junta os relatórios dos arquivos citados: o dependente alcançado por mais de um arquivo fica
  uma vez, com a menor distância e a força mais alta; menções por texto (sem `Way`) não entram como dependente; o que o motor ou o limite cortou é
  somado em `omitted`; o `stale` é a união; os pontos cegos saem sem repetição (no máximo 12, o resto vira uma linha `more`). Arquivo cujo mapa
  não respondeu entra como ponto cego `not_indexed`, nunca como lista vazia.
- **Contrato do plano.** `PlanFiles` ganhou três campos opcionais, só escritos quando preenchidos: `tests` (os testes a rodar, com distância e faixa
  de força), `blindSpots` e `reach` (profundidade, revisão do grafo, `omitted`, `staleChecked`, `staleFiles` e os dependentes com distância e faixa).
  `null` quer dizer "o mapa não foi lido" (sem índice, como antes, com aviso nas limitações); `tests` vazio quer dizer "li o mapa e não achei teste".
  O hash do plano antigo não muda e quem lê o contrato antigo segue lendo (fixtures antigas idênticas, nova `planning-analyze-impact.json`).
- **O analisador.** Testes deixam de contar na sobreposição entre tarefas (só dependente de produção conta); cada achado de `ImpactedOverlap` diz se o
  arquivo está a 1 salto ou a 2 ("a 1 salto em ABC-1, a 2 saltos em ABC-2") e que é palpite; as limitações do plano dizem que o impacto vem do mapa
  estrutural, o corte e quantos arquivos o `stale` marcou ou não conseguiu conferir. A base segue `Inferred`.
- **O ciclo.** `ReadImpactAsync` usa `ImpactReading` (até 8 por alvo) e só fica pendente quando nenhum alvo foi respondido; o artefato `impact` guarda a
  lista de testes e os pontos cegos em `PipelineArtifact.Impact` (fatos escalares não carregam lista), e `tech_plan` copia a mesma lista
  (`tech-plan-rules/2`). Sem mapa, `tests` e `blind_spots` valem `unknown`, nunca 0. A prova do ciclo continua sendo conferência, não o impacto.
- **Diferenças de comportamento declaradas.** (1) Dependentes e testes de 2 saltos entram no plano. (2) Teste não conta mais em `impacted` nem na
  sobreposição. (3) Menção por texto não conta mais como dependente no artefato `impact` do ciclo. (4) Diretório citado não é mais enviado como alvo
  do impacto. (5) `tech_plan` passa de `rules/1` para `rules/2`.
- **Quanto custa (medido em 2026-12-22, motor e Python de verdade, índice do próprio Spock com 5.575 arquivos versionados).**
  `PlanningImpactMeasurementTests` (só roda com `MARILIZ_MEASURE=1`) compara a leitura antiga (um salto, uma pergunta por arquivo citado) com
  `ProjectPlanningSignals.ReadAsync` e mede o plano serializado. Duas rodadas com a máquina livre, em ms, frio / mediana, antes e agora:
  **1 tarefa, 1 arquivo citado** 95 e 105 / 50 e 51 contra 342 e 487 / 243 e 253; **3 tarefas, 1 arquivo cada** 235 e 270 / 220 e 238 contra 601 e 857 /
  560 e 581; **3 tarefas, 2 arquivos cada** 431 e 525 / 385 e 420 contra 849 e 1.154 / 750 e 800. Planejar leva de 2 a 5 vezes a leitura de um
  salto (cerca de 0,2 a 0,8 s a mais por plano, frio ou quente) e fica abaixo de 1,2 s; o prazo do `planning.analyze` é de 300 s. O **tamanho do
  plano** não depende da máquina: 3.694 para 7.558 bytes (1 tarefa), 11.908 para 21.773 (3 tarefas) e 12.132 para 24.825 (3 tarefas, 2 arquivos
  cada): cerca de o dobro, ou de 3,3 a 4,2 KB a mais por tarefa. Uma
  primeira rodada com a máquina saturada por outras sessões (CPU em 100%) deu tempos de 5 a 20 vezes maiores e sem sentido como medida; foi descartada.

### 6.1 O fluxo de impacto de mudança grande (entrega 6.11, feita em 2026-12-22)

Um fluxo LangGraph novo, `engineering.change_impact` (`intelligence/workflows/impact/`), que responde "o que esta mudança alcança" para uma mudança descrita por **arquivos e/ou módulos**
mais um texto curto. Só lê: nada é gravado no projeto, e o índice só ganha o cache de resultados de análise que `reach`, `attention` e `boundaries` já gravam (4.4).

- **Rota e contrato.** `POST /v1/impact-analyses` (NDJSON: `workflow.started`, os eventos do agente e, por último, o ack). Início `ai.impact.start.v1` e ack `ai.impact.ack.v1`
  (`contracts/schemas/intelligence/`, 9 fixtures válidas e 21 inválidas), a mesma validação do lado Python (`contracts/impact_flow.py`) e do lado C# (`ChangeImpactWire`). O pedido traz a pasta do
  índice e os nomes, nunca texto de arquivo; o motor decide se o modelo é permitido e entrega o proxy (sem modelo, o proxy não pode vir).
- **Nós determinísticos, um caminho só.** `scope` (arquivos pedidos mais os arquivos de código de cada módulo pedido, até 400 sementes; o teto vira corte dito) → `reach` (3 saltos,
  uma travessia; o corte de 2 saltos é a distância dos mesmos nós, sem segunda travessia) → `attention` (sementes mais os 100 dependentes mais próximos) → `boundaries` → montagem → explicação.
  O fluxo chama as operações do motor em memória, como `workflows/engineering/reach_graph.py`, e reaproveita dele a montagem do nó do grafo, a fusão e o corte dos pontos cegos
  (`graph_node`, `merge_spots`, `blind_spot` passaram a públicos, sem mudar comportamento).
- **O modelo só explica e ordena.** O agente `impact-explainer` recebe os fatos do motor e devolve `engineering.impact.narrative.v1`: resumo com evidência, "olhar primeiro", "testes primeiro" e quais
  pontos cegos importam. Cada nome citado precisa estar na lista que ele recebeu (arquivo, teste ou tipo de ponto cego); arquivo de fora, inclusive escrito no meio do texto, recusa a resposta, que
  volta uma vez ao modelo e, falhando de novo, vira o resultado sem narrativa. A ordem de atenção do motor nunca é alterada pela do modelo.
- **Sem modelo o resultado continua inteiro.** Modelo fora do ar, sem chave, sem orçamento ou recusado: o ack traz o mesmo grafo, a mesma ordem, os mesmos testes e pontos cegos, com
  `narrative.source = "none"` e o aviso `IMPACT_NO_MODEL` ou `IMPACT_NARRATIVE_FALLBACK` (mais o código do motivo) em `limitations`.
- **O ack.** `change` (o que o pedido virou), `graph` (profundidade, sementes e seu estado de leitura, contagem por distância, dependentes com distância, força, classe do caminho e `via`;
  o grafo é o `engineering.impact.graph.v2` onde cabe, com a mesma forma de nó), `attention` (ordem com faixa nomeada e sinais, as regras de cada faixa, sinal e força **em texto**, arquivos sem
  teste, ciclos), `boundaries` (ligações entre módulos), `tests` (a rodar, do mais perto ao mais longe), `cut` (o que cada teto deixou de fora), `blindSpots` (**sempre** pelo menos um; o limite do
  escopo `scope_limits` está em todo resultado), `narrative`, `limitations` e `usage`. Nenhum campo é probabilidade ou nota: o schema fecha os objetos e a faixa e a força são nomes fechados.
- **Falhas ditas.** Sem nenhuma semente (módulo que o índice não conhece e nenhum arquivo) `IMPACT_NO_SEEDS`; índice ilegível `INDEX_UNAVAILABLE`; sem índice o resultado sai com as sementes
  `notIndexed` e o ponto cego `not_indexed`; o tempo estourado depois do alcance pula a atenção e as fronteiras e diz isso (`IMPACT_STEP_SKIPPED_*`, ponto cego `analysis_skipped`).
- **Cliente C# e interface.** `IChangeImpactRuntime` (porta), `LoopbackAiRuntime.AnalyzeImpactAsync`, `ChangeImpactClient` (abre a concessão de modelo do motor quando há modelo configurado e a
  fecha sempre) e `ChangeImpactWire` (monta o pedido e confere o ack: vocabulário fechado, caminho relativo, trechos limitados; recusa e falha viram `IMPACT_REJECTED` e `IMPACT_FAILED`). O esquema
  da interface está em `workflow.ts` (`changeImpactAckSchema`). **Nenhuma tela nova, nenhum método do protocolo do motor e nenhum serviço a registrar**: quem pedir o fluxo (a 6.12, a tela da 6.10 ou o
  Harness) chama o cliente.
- **Quanto custa (medido em 2026-12-22, índice do Spock com 5.518 arquivos e 224 MB, máquina dividida com outras sessões, então os tempos são um teto).** "Frio" é a primeira pergunta depois de o
  cache de resultados esvaziar (a primeira depois de o índice mudar), "quente" é a mediana de 5 repetições. **Sem modelo:** um arquivo muito usado, frio 1,2 s (a `attention`, que calcula a centralidade
  do projeto, é 1,0 s; o `reach` 0,13 s), quente 0,14 s; três arquivos de três linguagens, quente 0,11 s; um módulo inteiro (1.951 arquivos, cortados em 400 sementes), frio 6,3 s (`reach` 1,5 s,
  `attention` 4,5 s), quente 0,12 s. **Com modelo falso** (responde na hora; o tempo da chamada real ao modelo não está na conta): 0,14 a 0,29 s quentes. **Tamanho do ack:** 25,6 KiB (1 arquivo, 63
  dependentes), 59,2 KiB (3 arquivos, 806 dependentes, 100 listados e o resto contado no corte) e 58,3 KiB (módulo, 400 sementes); a narrativa soma menos de 1 KiB. Os tetos de lista (100 dependentes,
  60 na ordem, 60 testes, 30 sem teste, 30 ligações, 40 pontos cegos) mantêm o ack abaixo de cerca de 65 KiB.
- **Achado da medição.** A primeira versão expandia o módulo com `Slice.project()`, que lê as arestas do projeto inteiro: um módulo levava de 3 a 30 s mesmo com o cache quente. A expansão passou a usar
  `Slice.module_files`, uma consulta só aos documentos, e o módulo inteiro quente caiu para 0,12 s.
- **O que ficou de fora.** Tela, método do protocolo e consumo pelo Harness ou pelo `ContextEngine` (6.5, 6.10 e 6.12); o fluxo de engenharia reversa (6.13); o histórico do ack (o motor guarda
  o que quiser). O fluxo não mede se o impacto acerta (a régua da seção 7 continua sendo a medida) nem se o texto do modelo ajuda a pessoa: isso é da rodada real da 6.12.

## 7. Como medir se acerta **[R]**

Sem rótulo manual: usar o próprio histórico.

1. Escolher PRs passados do projeto (Spock e projetos de gabarito). Para cada PR, tirar as **sementes** do primeiro commit e o
   conjunto real de arquivos que o PR acabou alterando, e os testes que o PR alterou ou que falharam.
2. Rodar o impacto sobre o grafo **da revisão anterior ao PR**.
3. **Recall do impacto** = arquivos alterados depois que o impacto previu / alterados depois (menos as próprias sementes).
   **Precisão do impacto** = previstos que de fato mudaram / previstos, separada por força (`strong`, `probable`, `possible`).
4. Resultado por linguagem e por classe de confiança. Baseline: dependentes de 1 salto do `spock_impact` atual. O ganho
   mensurável da travessia e da camada semântica é o critério para continuar investindo (mesma disciplina do canal vetorial).

Limite a declarar: mudança conjunta mede **co-alteração**, que mistura dependência real com hábito de commit; por isso é um proxy,
não verdade absoluta. **[H]**

### 7.1 A régua formal (entrega 4.2)

Implementada em `intelligence/evaluations/` e travada em `intelligence/tests/test_impact_gate.py`. Um módulo por responsabilidade:

| Módulo | Responsabilidade |
| --- | --- |
| `impact_cases.py` | Monta os casos a partir do git (puro sobre o texto do `git log`) e lê e grava o gabarito |
| `impact_score.py` | Recall e precisão por força e por linguagem, e o critério de aceite (funções puras sobre conjuntos de arquivos) |
| `impact.py` | Percorre os casos com o índice de cada base, roda os métodos, guarda a medição e imprime o relatório (`python -m evaluations.impact`) |
| `impact_budget.py` | Projeto sintético denso, medição de tempo e orçamento (seção 7.3) |

**O gabarito** (`datasets/impact-cases.json`, só caminhos e revisões do repositório do Spock, sem texto de arquivo) tem 80 casos, fixados na
revisão `6653dd7b`:

- **40 PRs mergeados** (`kind: pr`): os mais recentes que servem entre os últimos 400 merges de primeiro pai da `master`. A base é o pai do
  primeiro commit do PR, as sementes são os arquivos de código desse primeiro commit e a verdade é o que os demais commits do PR alteraram. O PR
  de um commit só (a maioria no Spock) não tem o que prever e não entra.
- **40 commits como proxy** (`kind: commit`): o critério do PoC, commits sem merge com 2 a 30 arquivos de código existentes. A base é o pai do
  commit, a semente é um arquivo escolhido por hash do commit e do caminho (sem viés para concentrador) e a verdade são os outros arquivos.
- Só entram arquivos de código de linguagem mapeada que **já existiam** na base (um arquivo criado pela mudança não está no índice da base) e
  fora dos gerados (`.d.ts`, `.g.cs`, `Migrations`) e dos dados do próprio medidor (`datasets/`). PR com mais de 60 arquivos de código sai
  (refatoração mecânica).
- Refazer: `python -m evaluations.impact --build [--pinned=SHA] [--prs=N] [--commits=N]`.

**O índice de cada caso é o da revisão anterior à mudança**, sem olhar o futuro: a árvore da base, lida dos objetos do git, passa pelo mesmo
`knowledge.index.sync` do produto. O PoC medido no documento 4, seção 7, indexava o `HEAD` para todos os commits, o que inclui as arestas que o
próprio commit criou. Um índice por revisão pesaria cerca de 200 MiB cada (80 casos, 16 GiB), então um único índice acompanha os casos em ordem de
data da base e só reextrai o que mudou de uma base para a seguinte. Custo: cerca de 15 s para o primeiro índice e pouco mais de 2 s por base, ao
todo 3 a 4 minutos para os 80 casos. O gate guarda a medição em `%TEMP%/spock-impact-cache`, por impressão digital do gabarito, do medidor e de
`knowledge/` e `contracts/`: enquanto nada disso muda, o teste responde na hora; um clone raso, sem as revisões, pula o gate.

**Métodos medidos por caso:** o 1 salto de hoje (`graph.users`, o que o `spock_impact` devolve) e `reach` nas profundidades 1, 2 e 3 com os tetos
padrão do contrato (100 por salto e 300 no total, o que o usuário recebe); e as mesmas três profundidades com os tetos no máximo do contrato (1.000
e 2.000, sufixo `Max`), para separar o que a profundidade traz do que o teto corta.

**Como se calcula.** Por caso, `recall` é o que o método achou da verdade sobre a verdade, e a média entre os casos é o `recall` do recorte (cada
caso pesa igual, então uma refatoração grande não decide sozinha). `precisão` é por item: acertos somados sobre itens previstos somados. Por
força, o recall é quanto da verdade os itens daquela força trouxeram (as três somam o recall) e a precisão é a só deles. Por linguagem, cada
arquivo conta no recorte da linguagem dele, na verdade e no previsto. Nenhuma saída é probabilidade.

**O critério de aceite da fase 4** (DD-PBI-6): `reach` a 2 ou 3 saltos supera o 1 salto em recall por pelo menos **0,10 absoluto**, **sem perder
precisão por item** além de uma tolerância declarada. A tolerância é **relativa**: a precisão por item fica com pelo menos **0,75** da do 1 salto.
Absoluta ela não serve: a precisão do 1 salto é de 0,02 (o previsto é muito maior que a mudança), e uma tolerância absoluta de 0,02 aprovaria
qualquer queda. O 0,75 é um número escolhido, não medido; o veredito abaixo só mudaria com uma tolerância acima de 59%. Uma linguagem com menos
de 8 casos com verdade fica "Sem dado".

**Limite que a medida carrega.** Co-alteração mede o que mudou junto, não o que depende: mistura acoplamento real com hábito de commit (dois
arquivos sem ligação alguma que um PR altera juntos contam como impacto perdido), e dependência real que ninguém precisou mudar naquele PR nunca
aparece como acerto. A medida serve para comparar métodos entre si sobre o mesmo gabarito, não como verdade absoluta nem como previsão de defeitos.

### 7.2 Resultado da régua (2026-12-21, extrator `51bf4b8f2b71`, esquema 11)

80 casos (40 PRs e 40 commits), 653 arquivos a achar: C# 38 casos com 244 arquivos, TypeScript 56 casos com 388, Python 7 casos com 21 (Python fica
"Sem dado" no veredito). Cada célula é recall / precisão por item; entre parênteses, o tamanho médio do resultado em arquivos.

| Recorte | 1 salto (`graph.users`) | `reach` 1 | `reach` 2 | `reach` 3 | `reach` 2 `Max` | `reach` 3 `Max` |
| --- | --- | --- | --- | --- | --- | --- |
| Todos | 0,118 / 0,018 (32,6) | 0,099 / 0,027 (19,6) | 0,156 / 0,017 (53,2) | 0,185 / 0,014 (84,2) | 0,192 / 0,009 (106,0) | 0,228 / 0,007 (178,0) |
| C# | 0,189 / 0,018 (22,9) | 0,148 / 0,028 (12,5) | 0,207 / 0,021 (25,8) | 0,229 / 0,015 (44,1) | 0,250 / 0,011 (53,4) | 0,278 / 0,008 (95,3) |
| TypeScript | 0,054 / 0,017 (9,4) | 0,054 / 0,024 (6,7) | 0,103 / 0,014 (26,5) | 0,135 / 0,013 (38,8) | 0,126 / 0,007 (51,7) | 0,166 / 0,007 (81,5) |
| Python | 0,071 / 0,032 (0,4) | 0,071 / 0,032 (0,4) | 0,071 / 0,013 (0,9) | 0,071 / 0,010 (1,3) | 0,071 / 0,013 (0,9) | 0,071 / 0,010 (1,3) |

Por tipo de caso (todos os recortes): PRs, 1 salto 0,137 / 0,011, `reach` 3 0,200 / 0,011 e `reach` 3 `Max` 0,286 / 0,006; commits, 1 salto
0,100 / 0,101, `reach` 3 0,171 / 0,027 e `reach` 3 `Max` 0,171 / 0,021.

Por força, `reach` 3 com os tetos padrão (recall / precisão): em todos, `strong` 0,096 / 0,013, `probable` 0,090 / 0,015, `possible` 0,000 / 0,000;
em C# nada é `strong` (a relação `uses` é `inferred` por desenho, então todo caminho de C# é `probable`: 0,229 / 0,015); em TypeScript tudo é `strong`
(0,135 / 0,013). Os itens `possible` (dependente por chave ambígua) existem no C# e não acertaram nenhum arquivo.

**O critério de aceite não foi atendido** em nenhuma linguagem:

| Recorte | Tetos padrão (`reach` 3) | Tetos no máximo (`reach` 3 `Max`) |
| --- | --- | --- |
| Todos | recall +0,067, precisão 0,78 da do 1 salto: não atendido | recall +0,110, precisão 0,43: não atendido |
| C# | +0,040, 0,84: não atendido | +0,089, 0,45: não atendido |
| TypeScript | +0,081, 0,74: não atendido | +0,112, 0,41: não atendido |
| Python | Sem dado (7 casos) | Sem dado |

O que os números dizem, sem arredondar a conclusão:

1. **Com os tetos padrão, o ganho de recall a 3 saltos fica entre +0,04 (C#) e +0,08 (TypeScript), abaixo dos 0,10 da DD-PBI-6**, com a precisão por
   item em 0,74 a 0,84 da do 1 salto. A 2 saltos o ganho é de +0,04 (todos) e +0,05 (TypeScript).
2. **Com os tetos no máximo do contrato, o recall passa de 0,10 no total (+0,110) e em TypeScript (+0,112)**, e C# fica em +0,089. Mas a precisão cai
   para cerca de 0,41 a 0,45 da do 1 salto: o resultado médio vai de 33 para 178 arquivos e os acertos de 46 para 107. Ganho de recall a esse preço
   não é "sem perder precisão". O veredito só muda com uma tolerância acima de 59%.
3. **O número do PoC era maior** (documento 4, seção 7: C# +0,11 a 3 saltos contra o reverso de 1 salto). A régua formal difere em três pontos, e
   não medi o peso de cada um: o PoC indexava o `HEAD` (com as arestas que o próprio commit criou), usava uma semente por par e tetos abertos.
4. **`reach` a 1 salto com os tetos padrão devolve menos que o 1 salto de hoje** (recall 0,099 contra 0,118; em C# 0,148 contra 0,189), porque o
   teto de 100 por salto é menor que os 200 dependentes que `graph.users` mostra. Com os tetos no máximo, a profundidade 1 coincide com o 1 salto
   nos quatro recortes (é a prova da compatibilidade da seção 9 do documento 6). **Aviso para a 4.6:** manter o padrão de profundidade 1 igual ao
   resultado de hoje exige teto por salto de pelo menos 200 nesse caso.
5. **O teto cortou algo em 28 dos 80 casos na profundidade 3** com os padrão e em nenhum com os máximos.
6. **Força:** em C# todo achado é `probable` e em TypeScript todo achado é `strong`; dentro de uma linguagem só há uma faixa com acertos, então a
   régua ainda não mostra se `strong` acerta mais que `probable`.

Consequência para a fase: o impacto transitivo entrega mais recall que o 1 salto, mas a medida não mostra ganho de 0,10 que se pague sem custo
de precisão; a 4.6 pode ampliar a ferramenta com `depth` opcional e o padrão 1, como planejado, e deve apresentar o alcance mais fundo como o que ele
é (mais arquivos, com a força dita, em ordem de proximidade), não como previsão. Os pisos do gate registram os números de hoje.

### 7.3 Orçamento de tempo de `reach`

Medido por `evaluations/impact_budget.py` (`python -m evaluations.impact --budget`), no extrator `51bf4b8f2b71`. O projeto sintético passa pelo esquema real (texto de C# e de
TypeScript, `knowledge.index.sync`): 10.000 arquivos, metade de cada linguagem, em 50 pastas, 14 dependências por arquivo com cauda longa
(concentradores com centenas de dependentes), cerca de 135 mil arestas, **13,5 por arquivo contra 11 do Spock**. Cada semente leva a mediana de 3
chamadas inteiras de `reach.reach` com os tetos padrão; o p95 é tirado entre 40 sementes (os 5 maiores concentradores de cada linguagem e 15
arquivos comuns sorteados por linguagem), o que pesa os concentradores mais do que uma pergunta real pesaria.

| Projeto | Profundidade | p50 | p95 | Máximo |
| --- | --- | --- | --- | --- |
| Sintético, 10.000 arquivos, 135.305 arestas | 1 | 7 a 8 ms | 26 a 27 ms | 27 ms |
| | 2 | 22 ms | 376 ms | 400 a 407 ms |
| | 3 | 70 a 72 ms | 591 a 615 ms | 635 a 636 ms |
| Spock na revisão fixada, 5.398 arquivos, 60.115 arestas (60 sementes) | 1 | 6 ms | 42 a 45 ms | 47 a 49 ms |
| | 2 | 14 a 15 ms | 334 ms | 466 a 470 ms |
| | 3 | 32 a 33 ms | 628 a 632 ms | 783 a 785 ms |

(Duas execuções seguidas, em máquina sem outra carga; numa execução anterior o sintético chegou a p95 de 404 ms na profundidade 2 e 631 ms na 3, e o
Spock a 662 ms na 3.) Nos 80 casos reais do gabarito, com as sementes dos PRs e dos commits, o p95 foi de 97 ms, 232 ms e 348 ms nas profundidades 1,
2 e 3, e o pior caso, 527 ms. O índice do sintético leva cerca de 13 s e o do Spock cerca de 14 s.

**A regra.** O orçamento (p95, em ms) é o maior p95 observado vezes 1,5 (folga para máquina mais lenta ou ocupada), arredondado para cima:
**profundidade 1, 70 ms; profundidade 2, 650 ms; profundidade 3, 1.000 ms** em projeto de 10.000 arquivos. O de profundidade 3 é a meta de 1 s do
documento 8, seção 6, e a medição a cumpre com folga (p95 de 0,6 s a 0,66 s). O teste `test_reach_cabe_no_orcamento_em_10_mil_arquivos_e_no_spock`
falha se o p95 passar, no sintético ou no Spock; é opt-in por `SPOCK_IMPACT_BUDGET=1` (mede 10.000 arquivos, cerca de 1,5 minuto). Os valores
ficam em `impact_budget.BUDGET_MS`.

**A causa do tempo, e o que a 4.4 resolve.** No hub C# do Spock, que levou 867 ms na profundidade 3 na entrega 4.1, o tempo é da ligação do
alvo por arquivo expandido (`graph._outgoing`, cerca de 6 ms por arquivo; 87 mil chamadas de `_link` para 201 expansões): a aresta guarda a chave
bruta (`cs:Pedido`) e a ligação é feita na consulta, então cada arquivo da fronteira paga a ligação dos alvos dele. A entrega 4.4 guarda o
resultado por revisão do grafo, o que tira o custo das perguntas repetidas sobre a mesma revisão; a primeira pergunta sobre um hub continua pagando
a ligação. Nada disso foi otimizado aqui.

### 7.5 A régua da camada de qualidade (entrega 4.8)

Medida em 2026-12-21 no repositório do Spock (2.907 arquivos de código sem os de teste, 934 commits até essa data, extrator `quality` versão 1). `python -m evaluations.quality` mede a relação `tests` e
`python -m evaluations.quality --census` o censo abaixo; o corpus tem gate em `tests/test_quality_gate.py`. Co-alteração continua sendo proxy (seção 7), e aqui nada é defeito medido.

**Sem teste (`untested`).** O sinal é a ausência da relação `tests`, então o que erra é a relação. No gabarito de `relations` a direção `tests` tem 8 assuntos no corpus e 5 casos no Spock:
recall 1,0 nos dois (nenhum arquivo testado deixa de ser ligado ao seu teste, ou seja, **taxa de falso "sem teste" 0 no gabarito**); precisão da relação 0,8889 no corpus (sobra de um teste ligado a quem
não testa, o que suja a lista de testes citados mas não cria "sem teste") e 1,0 no Spock. O gabarito só diz quais arquivos **têm** teste, não quais não têm, então a precisão do "sem teste" vem de
amostra manual: de 40 arquivos sorteados entre os 1.287 que disparam (44% dos arquivos), nos 20 com métodos quase nenhum tinha teste que citasse o nome (as citações achadas eram menções incidentais), e os 20 sem métodos
eram barris de `index.ts`, interfaces, `record`, `enum` e classes estáticas sem corpo. É leitura de amostra, não número fechado. Esses 332 arquivos sem método (26% dos disparos) são o único refinamento candidato (calar o sinal quando não há método), e
**não foi feito**: a contagem de métodos por chaves não vê membros com corpo de expressão (`=>`), então "zero métodos" não é prova de que não há o que testar, e o ganho de precisão não foi demonstrado
sem esse risco. O sinal ficou como estava. Ele também aponta para o lado contrário do churn (arquivos sem teste mudam menos que os testados: 0,46 vezes na taxa de churn), o que só reforça que ele fala de
cobertura estrutural e não de onde o código muda.

**Tamanho e complexidade.** O que há para medir é quantos arquivos disparam, se a contagem está certa e se quem dispara muda mais.

| Sinal | Dispara | C# | TypeScript | Python | Mudou na janela (dispara / não) | Churn alto (dispara / não) |
|---|---|---|---|---|---|---|
| `size` | 15 (0,5%) | 8 | 2 | 5 | 1,00 / 0,56 (razão 1,79) | 0,53 / 0,09 (razão 5,82) |
| `complexity` | 236 (8,1%) | 77 | 131 | 28 | 0,665 / 0,553 (razão 1,20) | 0,259 / 0,080 (razão 3,25) |
| `untested` | 1.287 (44%) | 360 | 918 | 9 | razão 0,66 | razão 0,46 |

**Amostra manual conferida por mim (acerto contado).** 24 disparos sorteados com semente fixa (6 de tamanho e 18 de complexidade, estes com 22 limites estourados), recontados por um caminho independente
(casamento de chaves e expressão regular para C# e TypeScript, `ast` do Python): linhas do arquivo, linhas do método e pontos de decisão. **Acertos: 28 de 28** conferências (tolerância de 3 linhas ou 15%). A contagem
bate exata em 26 e difere de 2 em 2 (60 contra 62 decisões numa tela de 271 linhas, 1.171 contra 1.173 linhas num script); o único caso que parecia errado (717 contra 859 linhas num módulo Python) era o critério:
o contador tira comentário e documentação, a recontagem crua não. Isso prova que **o contador conta o que diz contar**, não que o arquivo grande é um problema.

**Leitura honesta e a decisão.** Arquivos grandes mudam mais (razão de churn 5,8) e métodos complexos também (3,3), mas isso é confundido pelo tamanho: arquivo maior tem mais motivos para mudar, e a medida
não separa defeito de atividade. Não há gabarito de defeito no Spock que permita dizer que o sinal aponta para o que quebra. Pela regra da entrega ("sem ganho medido, o sinal não dispara a faixa alta"), `size` e
`complexity` ficam **informativos**: aparecem, explicam e desempatam, nunca mudam a faixa. Promover um deles pede um gabarito de defeito (por exemplo commits de correção ligados ao arquivo pela medição SZZ da
Quality Intelligence) e uma régua nova; isso é follow-up, não parte desta entrega. No censo, 2.359 dos 2.907 arquivos ficam em `baixa`, 467 em `média` e 81 em `alta atenção`.

**Dependência desatualizada ou vulnerável: não é sinal ainda.** `DependencyScanner` e a fonte OSV (C#, `Quality/`) só olham as dependências do diff, a pedido da pessoa (mandam a lista de pacotes a um
serviço público) e dizem "vulnerável", não "desatualizada". Trazer isso para dentro de uma consulta ao índice exigiria rede no caminho de leitura e uma dependência do motor C# no Python, as duas coisas
proibidas. Fica declarado como ponto cego (`quality_dependencies`). Follow-up descrito: o motor C# grava o resultado do scanner numa fonte de conhecimento (`@dependencies`, por manifesto e versão) quando a pessoa pede a
análise, e `attention` lê essa fonte sem rede.

## 8. Falsos positivos e negativos

- **Falso positivo** típico: hub muito usado (utilitário) infla o alcance. Mitigação: o relatório mostra **ordem de atenção** e
  resume hubs em vez de listar centenas de dependentes; corte declarado.
- **Falso negativo** típico: acoplamento por configuração, reflexão, banco compartilhado, comportamento. Mitigação: `blindSpots`,
  e a camada de dados (`reads_table`, `writes_table`) para o acoplamento por banco.
- **Mapa velho**: a saída marca arquivos alterados depois do índice; o MCP já confere o índice antes de buscar.

## 9. Critérios de aceite da especificação

- Para uma semente, a saída reproduz **todos** os dependentes diretos que o `spock_impact` atual devolve (não regride) e acrescenta
  os transitivos com caminho e classe.
- Nenhuma afirmação sem evidência; nenhum campo numérico de "probabilidade".
- Pontos cegos presentes em 100% das respostas.
- Recall do impacto medido nos PRs passados e publicado junto com a versão do extrator.
