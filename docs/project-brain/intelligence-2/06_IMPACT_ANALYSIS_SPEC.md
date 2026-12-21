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

**As faixas** (sem nota; o texto da regra vai em toda resposta, em `rules`, e o da faixa de cada arquivo em `ruleText`):

| Faixa (`band`) | Regra |
|---|---|
| `alta atenção` | 3 ou mais sinais, com ao menos um de ciclo, violação, mudança recente ou mudança conjunta; ou violação somada a qualquer outro sinal |
| `média` | 2 sinais; ou 1 sinal de ciclo, violação ou mudança recente |
| `baixa` | nenhum sinal, ou 1 só de centralidade, sem teste direto ou mudança conjunta |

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
  só por conveniência). `entryPoints` e `capabilities` ainda não existem no motor, e `stale` é `{ checked, files }`: `checked` falso é "não
  conferido", não "nada mudou".
- O cliente da operação `attention` (4.3) entra depois, em PR próprio, pela mesma `ProjectStructureMap` e pelo mesmo caminho de `AskAsync`
  (o objeto de opções da operação vai em `graph.<op>`).

### 5.1 A operação `attention` (entrega 4.3, feita em 2026-12-21)

A lista `attention[]` do contrato lógico acima é entregue, sozinha, pela operação `attention` de `ai.knowledge.search.v1`
(`graph.op = "attention"`). Ela não precisa de sementes: ordena o projeto, um módulo ou uma lista de arquivos.

Pedido (`graph.attention` é opcional; `module` e `paths` não se combinam; `top` vai de 1 a 200, padrão 30; `signal` é um de `centrality`,
`cycle`, `churn`, `cochange`, `violation`, `untested` e mostra só quem o tem):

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

## 6. Consumidores

- **Harness**: o planejamento recebe o impacto da tarefa (sementes vindas do pedido e dos arquivos citados) e inclui "testes a
  rodar" e "pontos cegos" no plano; mudança com `attention = alta` em núcleo central exige passo de refatoração prévia **sugerido**.
- **Juízes**: o juiz `DependencyImpact` (hoje de 1 salto, só pede conferência) passa a usar a travessia completa; continua **sem
  reprovar** por impacto, porque o impacto é incerto por natureza; reprova só violações determinísticas (regra existente).
- **Revisão de código**: a seção `<callers>` é substituída por um resumo do impacto do diff, com teto de caracteres e pontos cegos.
- **Agente da IDE**: ferramenta `spock_impact` ampliada (documento 8) antes de implementar.
- **Tela**: caminho destacado no mapa (documento 7), tabela alternativa por distância.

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
