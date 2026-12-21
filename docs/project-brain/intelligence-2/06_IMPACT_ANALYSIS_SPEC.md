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

## 6. Consumidores

- **Harness**: o planejamento recebe o impacto da tarefa (sementes vindas do pedido e dos arquivos citados) e inclui "testes a
  rodar" e "pontos cegos" no plano; mudança com `attention = alta` em núcleo central exige passo de refatoração prévia **sugerido**.
- **Juízes**: o juiz `DependencyImpact` (hoje de 1 salto, só pede conferência) passa a usar a travessia completa; continua **sem
  reprovar** por impacto, porque o impacto é incerto por natureza; reprova só violações determinísticas (regra existente).
- **Revisão de código**: a seção `<callers>` é substituída por um resumo do impacto do diff, com teto de caracteres e pontos cegos.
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
  evidência e candidatos). `TaskContextService`, `PlanningCodeSignals` e `PipelineEvidenceReader` chamam o mesmo `AnalyzeAsync(..., limit, ...)`
  de sempre, que é profundidade 1, e não mudaram.
- **A lista fixa de limites veio do motor.** A frase de aproximação que era texto fixo em `ProjectImpact.cs` é o ponto cego `approximation` do
  motor, igual palavra por palavra; os pontos cegos do motor chegam todos à saída (`blindSpots`, sempre presente, `not_indexed` quando não
  há mapa) e os de arquivo (`stale_map`, `edges_cut` e afins) só com arquivos que a política de visibilidade deixa mostrar.
- **O símbolo vale pelos arquivos que o declaram.** `target` de nome de código é resolvido como hoje (símbolo, arquivos declarantes) e a
  travessia parte desses arquivos: o alcance é o do arquivo inteiro, não só do símbolo, e um diff ainda não é alvo. A saída diz isso nas
  limitações quando se pede mais que o padrão.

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
