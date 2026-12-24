# 8. MCP Intelligence Specification

> Data: 2026-12-19. Proposta; estão implementadas a ampliação de `spock_impact` e as ferramentas marcadas como **entregue** na seção 2. Convenções no [README](README.md). Parte do catálogo existente
> (`runtime/Mariliz.Application/Mcp/McpCatalog.cs:7-34`).

## 1. Regras

1. **Nomes seguem o padrão atual**: `spock_<assunto>_<ação>` em minúsculas com sublinhado (`spock_search_project`, `spock_impact`,
   `spock_architecture_state`). Os nomes do pedido (`get_project_architecture` etc.) viram os da tabela abaixo.
2. **Reaproveitar antes de criar.** `spock_impact` e `spock_architecture_state` **crescem**; não nascem ferramentas paralelas.
3. **Somente leitura**, com uma exceção que já existe: `spock_knowledge_propose` (cria candidato, passa por aprovação). Nenhuma
   ferramenta nova grava fato nem aprova nada.
4. **Todo retorno** traz `graphRevision`, `generatedAt`, `evidence[]`, `confidence` (classe, não número), `blindSpots[]`,
   `cut` (o que foi cortado) e `stale` (arquivos alterados depois do índice). O cliente nunca recebe afirmação sem origem.
5. **Contexto mínimo**: caminhos, nomes, posições e contagens; trechos só como o `spock_impact` faz hoje (linhas lidas do disco,
   no máximo 3 por arquivo), sem conteúdo bruto de arquivo, e sem segredo (mesma varredura do `ProjectIndexSearch`).
6. **Política por vínculo**: valem as regras do `ContextConsumer.Ide` e a conferência do índice antes de buscar
   (`IdeIndexRefresh`). Projeto sem índice recebe o estado, não um erro.
7. Contratos com schema de saída versionado em `contracts/`, fixture gerada pelo motor e teste de contrato na interface e no motor,
   como as ferramentas atuais.

## 2. Ferramentas

| Ferramenta proposta | Equivalente pedido | Estado | Entrada principal | Retorno |
| --- | --- | --- | --- | --- |
| `spock_brain_overview` | `get_project_architecture` | **entregue** (entrega 6.3, seção 13) | `project`, `level` (system, module), `module?` | módulos e camadas, tecnologias, dependências externas, contagens por classe de confiança, saúde (violações, ciclos), cobertura de linguagem |
| `spock_brain_dependencies` | `get_component_dependencies` | **entregue** (entrega 6.2, seção 12) | `target` (arquivo, símbolo, módulo), `direction` (in, out, both), `depth`, `kinds?`, `minConfidence?` | arestas com evidência e confiança, caminhos, ciclos que passam pelo alvo |
| `spock_impact` | `analyze_change_impact` | **existente, ampliada** (entrega 4.6, parcial: ver a seção 7; `attention[]` na versão 3, entrega 6.1, seção 11; `entryPoints` na versão 4, entrega 5.5, seção 7) | `seeds[]` ou `diff`, `depth` (padrão 1 para compatibilidade, até 6), `include` (tests, entryPoints, capabilities) | contrato do documento 6, seção 5; sem `depth` o comportamento atual é preservado |
| `spock_brain_find_rule` | `find_business_rule` | **entregue** (entrega 6.4, seção 15) | `query` (palavras do projeto, nome ou id), `scope?`, `kinds?`, `limit?` | regras **aprovadas** do Registro com âncora e `fresh`/`stale`; candidatas **marcadas como tal**, só com a posição no código e sem o texto; aprovada com âncora ausente à parte; nunca "a regra é X" sem evidência |
| `spock_brain_compare` | `compare_architectures` | nova | `left`, `right` (projeto ou revisão), `lens?` | diferenças estruturais: módulos, camadas, dependências, entry points sem par (insumo para a paridade) |
| `spock_brain_parity` | `analyze_migration_parity` | **entregue** (entrega 5.13, seção 16; só leitura) | `project?`, `pair?`, `capability?`, `states?`, `limit?` (o par é criado pela pessoa: a ferramenta não recebe `legacy` e `modern` soltos) | correspondências com evidências a favor e contra, estado de paridade com a validação, classe mínima de evidência, declarações da pessoa e pendências de validação humana |
| `spock_brain_debt` | `identify_technical_debt` | **entregue** (entrega 6.1, seção 11) | `scope?`, `top?` | itens de dívida por regra (ciclo, violação, sem teste, tamanho, dependência), cada um com a regra e o motivo; faixas nomeadas, sem nota única |
| `spock_brain_critical` | `find_critical_components` | **entregue** (entrega 6.1, seção 11) | `scope?`, `top?` | ordem de atenção com sinais e texto da regra |
| `spock_brain_knowledge` | `get_project_knowledge` | **entregue** (entrega 6.4, seção 15; junta `spock_decisions` e o Registro) | `topic?`, `anchor?`, `states?`, `limit?` | decisões e conhecimento aprovado com estado e âncoras; a ligação com o grafo é a contagem de dependentes diretos de cada arquivo ancorado |
| `spock_brain_explain` | `explain_component_relationships` | **entregue** (entrega 6.2, seção 12) | `from`, `to` | menor caminho e **todos os caminhos curtos**, cada elo com evidência e confiança; "sem caminho conhecido" com pontos cegos |
| `spock_brain_revision` | (novo) | **entregue** (entrega 6.3, seção 13) | `since?` | revisão atual, diferenças de arestas desde uma revisão (`edge_events`), estado do índice e das camadas |

Ferramentas atuais que continuam como estão: `spock_search_project`, `spock_context_bootstrap`, `spock_project_briefing`,
`spock_decisions` (a descrição aponta para `spock_brain_knowledge` desde a entrega 6.4; o contrato dela não muda), `spock_architecture_reference`, `spock_review_changes`.
`spock_architecture_state` passa a ler o relatório persistido por revisão em vez de recalcular a cada chamada (feito na entrega 4.9, seção 8).

## 3. Envelope comum

```json
{
  "graphRevision": 412,
  "generatedAt": "2026-12-19T13:20:00Z",
  "indexState": "Current",
  "confidence": "extracted",
  "evidence": [{ "file": "src/Orders/OrderService.cs", "startLine": 88, "endLine": 91, "stale": false }],
  "blindSpots": [{ "kind": "reflection", "detail": "injeção por varredura de assembly não é vista" }],
  "cut": { "byDepth": 0, "byTotal": 14 },
  "stale": { "filesChangedSinceIndex": ["src/Orders/Tax.cs"] },
  "result": {}
}
```

`confidence` no nível raiz é a **menor classe** usada no resultado. Campos ausentes por falta de dado vêm como "Sem dado", não
omitidos nem preenchidos com padrão.

## 4. Fluxo recomendado para o agente (documentado no bootstrap)

1. `spock_context_bootstrap` (já existe) traz estado do índice e da revisão.
2. Antes de implementar: `spock_brain_overview` do módulo, `spock_impact` das sementes da tarefa, `spock_brain_find_rule` para as
   regras mencionadas.
3. Durante: `spock_brain_dependencies` e `spock_brain_explain` para decisões locais.
4. Depois: `spock_review_changes` (já existe) com o impacto do diff incluído.
5. O que aprendeu volta como `spock_knowledge_propose`, ancorado em nó.

## 5. Segurança e limites

- Teto de resposta por ferramenta (caracteres e itens) e `cut` sempre informado; orçamento por canal do `ContextBudgets`.
- Nenhuma ferramenta aceita consulta em linguagem de banco; entradas são tipadas e validadas.
- Auditoria da entrega no registro de entregas (`spock_context_deliveries`), como as demais.
- Projeto compartilhado entre clientes: a política de vínculo decide o que cada cliente enxerga (regra existente).
- **Servidor Neo4j opcional**: se um dia existir, o servidor MCP oficial do Neo4j (somente leitura) **não** é exposto aos
  clientes; todo acesso passa pelas ferramentas acima, que conhecem confiança, evidência e política. Consulta Cypher livre por
  agente não respeita essas regras.

## 6. Critérios de aceite

- Fixture e schema de saída por ferramenta; teste de contrato no motor e na interface.
- Compatibilidade: `spock_impact` sem os campos novos devolve o mesmo resultado de hoje (teste de regressão).
- Toda resposta com evidência, classe de confiança, pontos cegos e revisão (teste que falha se faltar).
- Tempo de resposta p95 abaixo de 1 s em projeto de 10.000 arquivos para `dependencies` e `impact` até profundidade 3. **Fixado na entrega 4.2
  para a travessia `reach`** (a que `impact` vai usar): orçamento de p95 de 70 ms na profundidade 1, 650 ms na 2 e 1.000 ms na 3, medido em projeto
  sintético denso de 10.000 arquivos (p95 de 26 ms, 376 ms e 0,6 s) e no Spock (p95 de 43 ms, 334 ms e 0,63 s); documento 6, seção 7.3, e teste
  opt-in `SPOCK_IMPACT_BUDGET=1`. A meta de 1 s vale, com folga de cerca de 1,5, para a profundidade 3. `dependencies` não foi medida aqui: a medição dela, na entrega 6.2, está na seção 12.

## 7. Estado do `spock_impact` (entrega 4.6)

Contrato versão 2 de `spock_impact`, em `runtime/Mariliz.Application/Mcp/ImpactTool.cs`, com o schema em `contracts/schemas/mcp/`.

**Entregue**

- **Entrada**: `depth` (inteiro de 1 a 6, padrão 1), `include` (só `["tests"]`) e `minConfidence` (`extracted` ou `inferred`). `limit` continua como era.
  Sem `depth`, ou com `depth` 1, o resultado é o de antes, dependente a dependente, linha a linha e na mesma ordem: um teste compara o caminho
  novo com a cópia do código antigo (`ImpactEquivalenceTests`), com um mapa falso e com o Python de verdade, e a medição abaixo repetiu a
  comparação em 67 alvos reais do Spock, sem nenhuma diferença.
- **Saída**: por item, `distance`, `strength` (`strong`, `probable`, `possible`), `pathConfidence`, `route` (a rota de arquivos até a semente;
  o nome é `route` e não `path` porque `path` já é o arquivo do item), `evidence` (arquivo e linhas, lidos do disco, no máximo 3 por arquivo,
  sem conteúdo bruto) e, para aresta ambígua, `candidates` e `candidatesTotal`. Na raiz: `depth`, `graphRevision`, `tests` e `testsTotal`
  (com `include: ["tests"]`, os testes por aresta direta), `cut` (`byDepth`, `byTotal`, `omitted` e `byOutput`, o que o `limit` ou o
  orçamento de texto deixaram fora), `blindSpots` e `stale`. Nenhum campo numérico de probabilidade: a força é uma faixa nomeada, e um teste
  percorre a resposta e falha se aparecer um número com esse papel.
- **`blindSpots` sempre presente**: vem do motor (a frase de aproximação que era fixa em `ProjectImpact.cs` é a do motor, palavra por palavra),
  e a resposta de projeto sem mapa traz `not_indexed`. Um teste falha se o campo faltar, e o schema o marca como obrigatório.
- **Orçamento de texto de 8.000 caracteres** com ordem de corte declarada: o mais distante e de caminho mais fraco sai primeiro, e o corte
  aparece em `cut.byOutput` e no texto. A ordem de exibição de 1 salto é a de antes (tipo, depois caminho); de 2 saltos em diante é distância,
  depois força, depois tipo, depois caminho.
- **Política de arquivos sensíveis** em todo caminho que sai (dependente, rota, candidato, ponto cego e arquivo velho): o item cuja rota passa
  por arquivo excluído é retido e contado em `withheld`.
- **Projeto sem índice** recebe o estado, não um erro; motor fora do ar vira "o mapa estrutural não respondeu", com as menções por texto; `depth`
  acima de 6, `include` desconhecido e `minConfidence` fora do vocabulário recebem erro de entrada com a causa.
- **Compatibilidade da versão 1 para a 2**: os campos novos são opcionais no schema, exceto `blindSpots`; quem lia a versão 1 continua lendo.

**Não entregue**

- `seeds[]` e `diff`: o alvo continua sendo um arquivo ou um nome de código. O nome de código vale pelos arquivos que o declaram, então o
  alcance é o do arquivo inteiro, não só do símbolo; um diff ainda não é alvo (a 4.7 trata o diff da revisão). A saída diz isso nas
  limitações quando se pede mais que o padrão.
- `include: ["entryPoints"]` e `["capabilities"]`: recusados até a versão 3, **entregues na versão 4** (entrega 5.5, nota logo abaixo).
- Testes por histórico, sinais de atenção, o juiz `DependencyImpact`, a seção `<callers>` e `ai.ack.v4` (4.7); a tela (4.10).
- `entryPoints[]`, `capabilities[]` e `attention[]` **por item**, do envelope do documento 6: os três saem na raiz (a atenção na versão 3, os pontos de entrada na 4), por
  arquivo e sem repetir em cada dependente.

**Versão 4 (entrega 5.5): pontos de entrada e capacidades.** `include` aceita `entryPoints` e `capabilities` (este já inclui aquele, porque a capacidade se identifica pelo
ponto de entrada). A resposta ganha um campo **opcional** na raiz, `entryPoints`: `answered`, `population` (quantos pontos de entrada têm fecho), `coreAt` (em quantos um arquivo
precisa estar para ser do núcleo comum), `files[]` (o alvo e cada arquivo listado, com `declares`, `reachedBy`, `band`, `summarized`, até 5 `entryPoints` com `distance` e
`strength`, e `omitted`), `listed[]` (cada ponto de entrada citado, uma vez, e com `capabilities` a capacidade candidata dele: `state` sempre `candidate`, `origin`,
`sharedOrigin` e o tamanho do fecho por faixa), `cut` (`limit`, `summarized`, `listsCut`, `omitted`, `withheld`) e `blindSpots` (o que o levantamento não enxerga no projeto).

- **Sem travessia nova.** A relação é a operação `entryReach` do motor, que lê ao contrário o fecho guardado pela 5.4 (um levantamento por revisão do índice). A ferramenta
  faz uma pergunta só, com o alvo e os arquivos mostrados, como já faz com a atenção.
- **É alcance por arquivo, não por chamada.** Os pontos cegos que dizem como ler a resposta (`file_closure`, `common_core`, `reexport_inflation`, que é o arquivo de índice de
  pasta inflando a contagem, e `unreached_files`) sobem para o `blindSpots` da raiz e para o texto. Os gerais do levantamento (quais frameworks têm leitor, bordas não
  extraídas, redirecionamento sem fecho) ficam em `entryPoints.blindSpots`, só no JSON: no texto eles ocupavam o orçamento dos dependentes (medido: a lista do hub perdia itens).
- **Núcleo comum resumido.** Arquivo que quase todo ponto de entrada alcança sai com `summarized` verdadeiro e "quantos de quantos", sem a lista: a lista não separaria
  capacidade nenhuma. Nos demais, o teto por arquivo corta os mais distantes; a resposta inteira lista no máximo 40 pontos de entrada distintos, e o que passa conta em `omitted`.
- **Política de arquivos.** Ponto de entrada cujo arquivo de declaração ou de origem as regras de conhecimento barram sai das listas e conta em `cut.withheld`.
- **Nada de nota.** Só contagens inteiras e faixas nomeadas (`exclusive`, `shared`, `core`; `strong`, `probable`, `possible`): um teste varre o schema e a resposta e falha se
  houver campo de probabilidade, de nota ou de percentual de migração, ou número fracionado.
- **Compatibilidade.** Sem os dois pedidos a resposta é a da versão 3, byte a byte no texto e no JSON: `McpImpactVersionThreeTests` compara oito pedidos com as respostas
  gravadas pelo código da versão 3 (`contracts/fixtures/mcp/`), valida cada uma no schema congelado da versão 3 e confere que o schema da versão 4 é o da 3 mais um campo
  opcional. Motor sem a operação, ou resposta fora do contrato, não derruba o impacto: `entryPoints.answered` vem falso e a limitação diz.

**Tetos**: com `depth` 1 o `reach` roda com 200 por salto e no total (o teto de dependentes que a lista antiga tinha); de `depth` 2 em diante
valem os tetos padrão do motor (100 por salto, 300 no total), para ficar no orçamento de tempo da 4.2. Consequência declarada em `cut`:
num arquivo com mais de 100 dependentes diretos, `depth` 2 mostra menos diretos que `depth` 1.

**Decisão do dono sobre o critério de recall (2026-12-21).** A régua da 4.2, medida no Spock (80 casos, revisão `6653dd7b`), não cumpre o
critério de ganho de recall do DD-PBI-6: um salto dá recall 0,118 e precisão por item 0,018; o `reach` com três saltos e tetos padrão, recall
0,185 e precisão 0,014; com tetos máximos, 0,228 e 0,007. O dono decidiu seguir com a 4.6 mesmo assim: o transitivo entra como **opção**
(`depth`), o padrão continua sendo 1 salto, e a ferramenta mostra a força de cada item e os pontos cegos. A ferramenta e a documentação
**não prometem** recall que a régua não mede; a precisão por item cai quando o alcance sobe, e é para isso que a força existe.

## 8. Estado de `spock_architecture_state` (entrega 4.9)

Contrato versão 2 de `spock_architecture_state`, em `runtime/Mariliz.Application/Mcp/QualityStateTools.cs`, com o schema em `contracts/schemas/mcp/`.

**Entregue**

- **Uma fonte só: o mapa do índice.** `DotnetArchitecture` e `FrontendArchitecture` deixaram de ler texto por expressão regular quando o índice existe. A relação entre projetos .NET vem
  do grafo de módulos e a relação entre as features de um frontend vem do grafo de pastas, as duas pela operação `boundaries` (documento 6, seção 5.2), com a classe de cada aresta
  (`extracted`, `inferred`, `declared`) e as linhas onde ela aparece. Os ciclos são os do motor; não há Tarjan em C#. O manifesto continua sendo a prova da referência declarada
  (`ProjectReference`, `declared`), e o código acrescenta o que o manifesto não diz.
- **Regras de camada** como eram, agora com a classe e a evidência (arquivo e linhas) por violação. Uma relação `ambiguous` **nunca vira violação**: vira ponto de atenção, com os candidatos.
  O achado de import pelo interior de outra feature diz "ao menos N imports" quando o mapa trouxe só as arestas mais firmes daquele par.
- **Sem índice, fallback explícito**: o relatório vem dos manifestos e da leitura textual dos imports (classe `inferred`), `provenance.source` diz `fallback`, `fallbackReason` diz por quê e há o ponto cego
  `no_map`. Nunca uma lacuna calada. Os demais consumidores de `ArchitectureAnalyzer.Analyze` (Harness, modernização, revisão, requisitos) seguem pelo caminho sem mapa, com o mesmo
  resultado de antes; só esta ferramenta e a porta abaixo usam o índice.
- **Relatório persistido por revisão e versionado, atrás de uma porta.** `IArchitectureReportStore` (`Analysis/Interfaces/`) e o adaptador `FileArchitectureReportStore`
  (`Mariliz.Infrastructure/Engineering/`), um arquivo por revisão em `<dados>/projects/<id>/architecture/report-<revisão>.json`, fora do `index.sqlite` (o esquema não mudou). A gravação é atômica, o formato
  tem versão (`ArchitectureReportFormat.Version`, a de outra versão é ignorada), ficam as 3 últimas revisões e um relatório acima de 4 MiB não é gravado. A chave é a **revisão do grafo mais o
  fingerprint** do que mais entra na análise: a lista de arquivos e o texto dos manifestos, do `.gitignore` e das regras de lint. Revisão nova ou fingerprint novo invalida. O que o fingerprint não
  vê é o conteúdo do código dentro de uma revisão antiga (o tamanho de arquivo, por exemplo, só muda quando o índice é atualizado). `ArchitectureReportService` compõe tudo à mão e devolve a origem
  (`persisted`, `computed` ou `fallback`); o relatório sem mapa não é gravado, porque não há revisão que o chaveie.
- **Falha de disco nunca derruba a consulta**: se gravar ou ler falha, a resposta é o relatório calculado e o motivo vai em `storeProblem`.
- **Saída da versão 2**: por achado, `confidence` (classe da relação, ou nulo); na raiz, `source`, `origin`, `fallbackReason`, `graphRevision`, `storeProblem`, `cycles`, `attention`, `blindSpots` e
  `limitations`. `blindSpots` é obrigatório no schema (como em `spock_impact`); os demais campos novos são opcionais, então quem lia a versão 1 continua lendo. Nenhum campo é
  probabilidade, e um teste percorre o relatório e falha se aparecer um.

**Medido** (Spock, 5.514 arquivos, motor e Python de verdade, 3 execuções, faixa observada, máquina de desenvolvimento): a leitura do mapa de módulos leva 0,68 s na primeira pergunta (o motor sobe) e
0,05 s depois, **abaixo de 1 s**; o relatório sai em 2,6 s frio (o caminho antigo, só pelos manifestos, 1,9 s) e em cerca de 1,1 s lido do disco, dos quais 1,06 s são a listagem dos arquivos para o
fingerprint (9 ms de hash): o ganho de 2,4 vezes tem esse piso. O arquivo tem 13,5 KiB. Contra o analisador antigo, o Spock dá os mesmos 16 achados nos dois caminhos (nenhuma violação,
nenhum ciclo) e, num corpus montado com a resposta conhecida (9 violações de verdade e 6 armadilhas), o antigo acha 7 de 9 com 2 falsos (comentário e texto de string lidos como import) e o novo 9 de 9 com
nenhum (o apelido do `tsconfig` e a dependência só de código passavam sem ser vistos).

**Não entregue**: o ponto de atenção por relação ambígua não tem cliente C# para a operação `attention` (ficou para a tela, 4.10); os outros consumidores de `ArchitectureAnalyzer` não usam o índice;
`survey.py` ainda tem o seu próprio cálculo de componentes (o `cycles.summarize` novo poderia servir a ele).

## 9. `spock_context_bootstrap` e a intenção `architecture` (entrega 6.5)

Contrato versão 2 de `spock_context_bootstrap`, em `runtime/Mariliz.Application/Mcp/ContextBootstrapTool.cs`, com os esquemas em `contracts/schemas/mcp/`. A versão só **acrescenta**: o enum `intent` ganha
`architecture` e o enum `section` ganha `map`, `blindspots`, `cycles`, `modules`, `boundaries` e `references`; os pedidos das outras intenções devolvem as mesmas seções na mesma ordem (teste de regressão).

- **Conteúdo:** além de identidade, pilhas, versões e avisos, o pacote traz o resumo do mapa (revisão do grafo, contagens, corte do motor e o glossário das classes de confiança), os pontos cegos, os ciclos,
  os 25 maiores módulos e as 20 ligações mais fortes, cada uma com a classe (`extracted`, `inferred`, `declared`, `ambiguous`, `broken`) e uma ligação de exemplo com arquivo e linha. Nenhum campo é probabilidade.
- **Um caminho só:** a fonte é a mesma `boundaries` do painel do mapa e de `spock_architecture_state`; não há segunda travessia.
- **Estados:** sem índice, o estado vai como limitação; mapa fora do ar ou fora do contrato vira aviso visível e o pacote não é guardado; os pontos cegos e o que o teto deixou de fora saem em toda resposta.
- **Orçamento:** padrão de 4.000 tokens para `architecture`. Na 6.5 o corte era estrito por prioridade; desde a 6.6 ele é estrito dentro de cada seção, e as seções do mapa continuam só depois dos pontos cegos (documento 9, entrega 6.6).
- **Não entregue:** a seção de atenção (depende do cliente `AttentionAsync` da 6.1), o uso de `reach` (a intenção não tem sementes) e a cobertura por pasta ou feature.

## 10. Estado de `spock_review_changes` e `spock_delivery_check` (entrega 6.9)

Contrato versão 3 das duas ferramentas, com o campo novo `impact` opcional na saída; sem ele o payload é o da versão 2 e quem lia a 2 continua lendo.

**Entregue**

- **Uma leitura, dois consumidores.** A revisão grava o resumo do impacto no próprio `ReviewRecord` (`Impact`, nulo em registro antigo). `spock_review_changes` devolve o que acabou de gravar e
  `spock_delivery_check` lê o mesmo registro: a entrega não consulta o mapa de novo e continua só de leitura.
- **Revisão de commit com impacto.** A lista de arquivos do commit são as sementes, pelo mesmo `ReviewImpactReader` da revisão da pasta de trabalho. O índice descreve a pasta de trabalho de hoje,
  não o commit revisado, e a revisão diz isso numa limitação (`CommitNote`); antes, o juiz `DependencyImpact` nem rodava em commit.
- **O juiz diz o fato, sem reprovar.** `DependencyImpact` acrescenta à frase de antes a lista dos dependentes de código de produção, fora da mudança, que não têm teste direto, a regra usada e o
  que ela não enxerga. O veredito do juiz e o final não mudam por causa disso (DD-PBI-13); um teste percorre as combinações de veredito e prova a igualdade.
- **Regra do teste direto.** Um teste (tipo `tests` no mapa) cuja rota é `semente, ..., D, T` testa `D`, o penúltimo da rota. Dependente na distância máxima da travessia é `not_verifiable`
  (o teste dele estaria um salto além); o que não tem teste no alcance é `none`; o que tem é `direct`. Corte e itens retidos qualificam a afirmação. Ponto cego declarado: teste que só importa o
  arquivo sem seguir a convenção de nome de teste não é visto.
- **`impact` na saída**: `state` (`read`, `not_run`, `unavailable`) e `reason`, `seeds`, `depth`, `graphRevision`, `total`, `dependents[]` (caminho, tipo, distância, força, rota, `test`), `withoutTest`,
  `withoutTestPaths`, `notVerifiable`, `cutOmitted`, `blindSpots` (nunca vazio quando lido) e `staleChecked` com `staleFiles`. Os dois vetores têm teto de 15 itens; a contagem diz o total.
  Nenhum campo é probabilidade.
- **Entrega.** `Delivery/*` usa o mesmo resumo para o risco residual: `residual-risk/2`, item novo `dependents_without_test`, **informativo**. Os gates e o estado da entrega não mudam.

**Não entregue**

- `attention` como sinal informativo da revisão: o cliente C# de `attention` (entrega 6.1) ainda não estava na `master` quando a 6.9 foi fechada, e a regra é não criar outro. Segue como follow-up da revisão, depois da 6.1.
- `seeds[]` e `diff` como alvo de `spock_impact` (seção 7): ficam para a entrega seguinte, junto com o contrato versão 3 daquela ferramenta (6.1). A 6.9 não mexe no contrato de `spock_impact`.
- Os outros juízes de `Delivery/*` não consomem o impacto; só o risco residual.

## 11. Estado de `spock_brain_critical`, `spock_brain_debt` e da atenção no impacto (entrega 6.1)

Código em `runtime/Mariliz.Application/Mcp/BrainAttentionTools.cs` (as duas ferramentas novas, versão 1), `BrainEnvelope.cs` (o envelope da seção 3, comum às `spock_brain_*`), `ProjectContextTools.Brain.cs`
(a ligação ao vínculo de projeto) e `ImpactTool.cs` (versão 3). O cliente do motor é `ProjectStructureMap.AttentionAsync` (`Context/ProjectAttention.cs`, `AttentionWire.cs`), no mesmo molde de `ReachAsync` e
`BoundariesAsync`: registros tipados, vocabulários fechados, pedido validado antes de sair e resposta fora do contrato recusada inteira. Schemas e fixture em `contracts/schemas/mcp/` e
`contracts/fixtures/ide/connection.json`, gerados pelo motor (`MARILIZ_UPDATE_GOLDEN=1`).

**Entregue**

- **`spock_brain_critical`** (`project?`, `scope?`, `top?`, padrão 10 e teto 50): a ordem de atenção, por arquivo a faixa (`baixa`, `média`, `alta atenção`), os sinais com o fato visto no arquivo e o texto da regra;
  na raiz do resultado, as regras só das faixas e sinais que aparecem, os hubs e o número de ciclos. É a operação `attention` do documento 6, seção 5.1, sem cálculo no C#.
- **`spock_brain_debt`** (`project?`, `scope?`, `top?` por regra, padrão 5 e teto 20): a mesma fonte vista como dívida, só as cinco regras determinísticas (ciclo, violação, sem teste direto, tamanho e complexidade), sempre as
  cinco na ordem, cada item com a regra, o motivo e a faixa do arquivo. Sem nota única. Tamanho e complexidade vêm marcados como informativos. Dependência desatualizada ou vulnerável não é regra: é o ponto cego
  `quality_dependencies`, que o motor declara em toda resposta de atenção. A dívida olha os arquivos que o motor listou (até 200, os de maior atenção); quando há mais com sinal, o ponto cego `debt_window` diz.
- **Uma pergunta só ao motor.** As duas ferramentas pedem sempre `top` 200 e recortam no C#, então a resposta que o motor guarda por revisão (documento 6, 4.4) serve às duas e a qualquer `top`.
- **`spock_impact` versão 3**: `include` aceita `attention` (junto de `tests`). Acrescenta `attention[]` (arquivo, módulo, faixa e sinais do alvo e dos arquivos listados) e `attentionRules[]` (a regra de cada sinal que aparece),
  os dois **opcionais** no schema. Sem o pedido, a resposta é a da versão 2, campo a campo (teste de regressão). A pergunta ao motor é uma só, com os arquivos do alvo, os listados e os testes; o motor mede o projeto
  inteiro e guarda só a resposta da mesma lista de arquivos, então **cada alvo novo paga o cálculo** (ver o medido abaixo): por isso o pedido é opt-in.
- **Envelope comum** (seção 3) em `result` mais os campos da raiz: `projectId`, `name`, `graphRevision`, `generatedAt`, `indexState` (os estados de `IndexStates` e `not_indexed`), `confidence`, `evidence[]`, `blindSpots[]`,
  `cut` e `stale`. `confidence` é a **menor classe** entre os sinais mostrados (`churn` e `violation` são `extracted`; os demais, `inferred`); nulo quando nada é afirmado. `evidence[]` tem um item por arquivo
  mostrado, com as linhas nulas ("Sem dado": a atenção não vem de uma linha). `blindSpots` é sempre presente e nunca vazio: o próprio envelope soma o ponto cego `stale_unchecked`, porque a atenção vem só do índice e o disco
  não é conferido (`stale` é `{checked: false, files: []}`, e não `filesChangedSinceIndex` como no exemplo da seção 3: é a forma que `spock_impact` já usa). `cut` é `{byDepth: [], byTotal, omitted, byOutput}`.
- **Política por vínculo.** Um arquivo que as regras de conhecimento do projeto barram (fora do `.gitignore`, segredo, inexistente) não sai da lista nem do texto dos sinais: o valor que cita um arquivo barrado é trocado
  por um aviso, e `withheld` conta o que ficou de fora. Hubs e pontos cegos de arquivo passam pelo mesmo filtro. Nada é conteúdo de arquivo.
- **Sem índice, estado e não erro.** `not_indexed`, resultado vazio, ponto cego `not_indexed`. Resposta do motor fora do contrato vira o mesmo estado. Entrada inválida (`top` fora de 1 a 20 ou 1 a 50, `scope` com `..`)
  é erro de quem chama, dito com o motivo, e o motor nem é perguntado.
- **Teto de 10.000 caracteres** de texto, com o corte em `cut.byOutput` e no texto. O texto é o resumo: o valor de cada sinal vai recortado em 160 caracteres, as regras de sinal em 130 e os limites em 170; o
  JSON traz tudo inteiro. A cauda (regras, hubs, pontos cegos, limites) nunca é cortada. O teto é maior que os 8.000 de `spock_impact` porque, na resposta real do Spock, a cauda sozinha ocupa cerca de 3.000
  caracteres, e com 8.000 só dois arquivos cabiam.
- **Testes**: motor falso (`ProjectAttentionTests`, `McpBrainAttentionTests`, `McpImpactAttentionTests`) e motor de verdade (`ProjectAttentionEndToEndTests`); um teste percorre a resposta e falha se aparecer número
  fracionário ou campo chamado nota, risco ou probabilidade, ou se faltar `blindSpots`; a interface confere a lista de ferramentas da fixture.

**Medido** (Spock, índice com 4.033 arquivos de código e 14.320 relações, motor de verdade; **a máquina estava a 86% a 100% de CPU por outras sessões**, então os tempos são teto, não p95):
a primeira pergunta de `attention` à revisão levou 9,0 s (o documento 6, 5.1, mediu 1,27 s numa máquina parada, com 3.950 arquivos, e 1,0 a 2,4 s com 10.000 nós sintéticos), as perguntas repetidas (cache) levam
6 a 15 ms, e uma pergunta diferente (outro `top` ou uma lista de arquivos) recalcula: 2,8 a 5,1 s sob a mesma carga. No C#, repetindo a resposta bruta do motor (265 KB) para isolar o que o cliente soma, as
ferramentas levam 190 a 630 ms por chamada depois da primeira (3,3 s, com a compilação), lendo até 200 arquivos para a política. Tamanho da resposta: `critical` padrão, 9,5 mil caracteres de texto e 20 KB de JSON (10
arquivos); `debt` padrão, 8,7 mil e 15 KB, e com `top` 20, 9,6 mil e 18 KB. **Não medido**: p95 com a máquina parada e com 10.000 arquivos (a meta de 1 s do documento, seção 6, vale para o caminho com cache;
a primeira pergunta e o impacto com `attention` de um alvo novo custam o cálculo inteiro, de 1 a 2,4 s na medição parada do documento 6).

**Não entregue**: o ponto de entrada `spock_brain_overview` e as demais ferramentas da seção 2; a atenção como parte de `spock_review_changes`; sinal de dependência desatualizada ou vulnerável (segue como ponto cego);
a tela de atenção a partir destas ferramentas.

## 12. Estado de `spock_brain_dependencies` e `spock_brain_explain` (entrega 6.2)

Código no motor Python em `intelligence/knowledge/analysis/` (`between.py`, `cycle_membership.py`, e o sentido `direction` em `reach.py` sobre a mesma travessia `traversal.walk`), e no C# em
`runtime/Mariliz.Application/Context/ProjectPaths.cs` e `PathsWire.cs` (`ProjectStructureMap.BetweenAsync` e `CyclesAsync`, no molde de `AttentionAsync`) e `Mcp/BrainRelationTools.cs` mais
`ProjectContextTools.Relations.cs` (as duas ferramentas, versão 1, com o envelope da seção 3).

**Entregue**

- **Motor.** `graph.op` `between` (caminhos entre dois arquivos) e `cycles` (grupos em ciclo que contêm arquivos pedidos), e `direction` (`in`, `out`, `both`) no `reach`. `both` são duas travessias, cada
  uma na sua lista, e não um passeio sem direção. Sem `direction`, a resposta do `reach` é a de sempre, campo a campo.
- **Caminhos.** O menor caminho e os até `slack` saltos a mais (padrão 1), em cada sentido, sem repetir arquivo, até 6 saltos. A busca reaproveita a travessia do impacto, lendo o índice por demanda; a
  listagem tem teto de 200 caminhos e de 50.000 passos, e `stopped` diz quando desistiu. Chave ambígua só vale como último elo, como na travessia. A operação se chama `between` porque `graph.paths` já é a
  lista de arquivos do pedido.
- **Ciclos.** Os mesmos da atenção (só relações que o índice afirma), sem a centralidade e o histórico que ela calcula junto, guardados por revisão; cada grupo vem com um dos menores ciclos que saem do
  arquivo pedido.
- **`spock_brain_dependencies`** (`project?`, `target`, `direction` padrão `both`, `depth` padrão 1 e teto 6, `kinds?`, `minConfidence?`): o alvo é um arquivo, um módulo do mapa pelo nome exato (até 100
  arquivos) ou um nome de código (até 5 arquivos que o declaram), nesta ordem: em .NET o namespace raiz tem o nome do módulo e só parte dos arquivos o declara. Uma linha por arquivo alcançado, a última relação do menor caminho até ele, com o sentido, a distância, a faixa, a rota, o trecho (arquivo e linha) e os
  candidatos quando a chave é ambígua; e os ciclos que passam pelo alvo. Relações entre os próprios arquivos do alvo não são listadas, e os outros caminhos entre dois arquivos ficam com o `explain`.
- **`spock_brain_explain`** (`project?`, `from`, `to`, `maxDepth?` até 6, `maxPaths?` padrão 5 e teto 20): os dois sentidos, do menor caminho para o maior, cada elo com classe e trecho. Sem caminho, o
  resultado diz "sem caminho conhecido" e o ponto cego `no_known_path` junto dos demais. Um nome declarado em mais de um arquivo é erro que lista os arquivos; `from` igual a `to` também.
- **Envelope, política e limites.** Como na seção 11: `blindSpots` sempre e nunca vazio (soma `external_dependencies` quando se segue o que o arquivo usa), `cut` (com `byDepth` preenchido), `stale`
  conferido com o disco, `confidence` como a menor classe mostrada, sem campo numérico de chance. Arquivo que as regras de conhecimento barram não sai, nem como meio de caminho: o caminho inteiro sai da
  resposta e `withheld` conta. Só leitura; sem índice, o estado e não um erro; alvo que não é nada conhecido vira o ponto cego `unknown_target`. Texto com teto de 10.000 caracteres e a cauda (pontos cegos e
  limites) nunca cortada.
- **Testes**: `intelligence/tests/test_analysis_between.py` (motor), `ProjectPathsTests` (pedido e resposta fora do contrato) e `ProjectRelationsEndToEndTests` (motor de verdade: sentidos, caminhos,
  ciclos, política, índice ausente, teto de texto e só leitura).

**Medido**

No Spock (5.508 arquivos no mapa, 7.423 importações, 14.224 usos; motor de verdade, dentro do processo), com a máquina **carregada** (CPU perto de 60% e pouca memória livre, sem outra suíte rodando).
São tempos de ponta a ponta da ferramenta, a primeira chamada de cada pergunta e a mediana das três seguintes, e não um p95:

| Pergunta | Primeira | Repetida | Texto e JSON | Mostrado |
| --- | --- | --- | --- | --- |
| `dependencies` de um arquivo muito usado, um salto | 2,4 s (calcula os ciclos da revisão) | 0,26 s | 9,7 mil car., 26 KB | 34 arestas, 43 cortadas |
| o mesmo, dois saltos | 0,84 s | 0,30 s | 9,7 mil car., 26 KB | 34 arestas, 181 cortadas |
| `dependencies` de um arquivo comum | 0,09 s | 0,07 s | 5,2 mil car., 12 KB | 13 de 13 |
| `dependencies` de um nome de código | 0,31 s | 0,23 s | 9,9 mil car., 28 KB | 34 arestas |
| `dependencies` de um módulo grande (100 arquivos analisados) | 3,7 s | 2,2 s | 9,8 mil car., 58 KB | 30 arestas, 951 cortadas |
| `dependencies` de um módulo médio (100 arquivos analisados) | 1,9 s | 0,8 s | 9,8 mil car., 50 KB | 36 arestas, 462 cortadas |
| `explain` de arquivos a dois saltos | 0,19 s | 0,04 s | 4,5 mil car., 8,5 KB | 5 caminhos |
| `explain` de arquivos a quatro saltos, `maxPaths` 20 | 0,34 s | 0,06 s | 9,1 mil car., 19 KB | 8 caminhos |
| `explain` sem caminho | 0,06 s | 0,03 s | 2,3 mil car., 3,4 KB | nenhum |

O que não coube fica contado em `cut`. **A meta de 1 s da seção 6 não vale para módulo grande**: a travessia sai de 100 arquivos a cada chamada. **Não medido**: p95, máquina parada e projeto sintético denso de 10.000 arquivos.

**Não entregue**: os caminhos por símbolo ou membro (o mapa liga arquivos), por ponto de entrada ou contrato; caminho maior que o menor mais dois saltos; a tela que usa as duas ferramentas; as demais
ferramentas da seção 2.

## 13. Estado de `spock_brain_overview` e `spock_brain_revision` (entrega 6.3)

Código em `runtime/Mariliz.Application/Mcp/BrainOverviewTools.cs`, `BrainRevisionTool.cs`, `BrainSections.cs` (o orçamento de texto repartido entre listas) e `ProjectContextTools.State.cs`; o cliente do
motor é `ProjectStructureMap.CompositionAsync` e `RevisionAsync` (`Context/BrainStateWire.cs`), com resposta fora do contrato recusada inteira. Motor: `graph.op` `composition`
(`knowledge/analysis/composition.py`, guardada por revisão) e `revision` (`knowledge/index_state.py`), no contrato `ai.knowledge.search.v1`. Schemas MCP das duas ferramentas na versão 1.

**Entregue**

- **`spock_brain_overview`** (`project?`, `level?` `system` ou `module`, `module?`): parte do relatório de arquitetura gravado por revisão (4.9, o mesmo de `spock_architecture_state`), sem mudar o formato
  gravado, e junta a composição e as fronteiras do índice e os manifestos. Traz os módulos com camada .NET, arquivos, testes e linguagens (com e sem extrator), as ligações entre módulos, as tecnologias
  detectadas, os pacotes externos declarados em `.csproj` e `package.json`, as relações por classe de confiança, as violações e os ciclos (os do relatório e os do grafo de módulos que ele não cobre),
  a cobertura de linguagem e o que ficou fora de cada lista. `module` aceita o id do mapa ou a pasta. Sem índice, responde com o que os manifestos dizem, com contagens "Sem dado" e
  `indexState` `not_indexed`.
- **`spock_brain_revision`** (`project?`, `since?`): revisão atual do grafo, camadas de extração com o que falta reprocessar e, com `since`, o saldo de relações que entraram e saíram (`edge_events`),
  com o resumo por mês quando o intervalo passa da janela de detalhe. A linha do tempo não guarda classe nem trecho, e a resposta não afirma nenhum dos dois (`confidence` nulo).
- **Envelope, política e limites.** Como na seção 11. As duas respondem com `result.size` (caracteres do texto e o teto de 10.000). O orçamento de texto é repartido entre as listas, uma linha de cada por
  rodada, e os pontos cegos e os limites nunca são cortados. Arquivo, pasta de módulo ou manifesto que as regras de conhecimento barram não é citado, e `withheld` conta.
- **Testes**: `intelligence/tests/test_brain_state.py` (motor) e `ProjectStateEndToEndTests` (motor de verdade: os dois níveis, revisões, política, índice ausente, teto de texto e só leitura).

**Medido**

No índice do próprio Spock (5.549 fontes, 5.531 arquivos no mapa, 58.487 relações), pelo servidor MCP, um servidor por chamada, motor Python de verdade, com a máquina quase sem memória livre
(menos de 0,3 GB de 16) e CPU em torno de 80% por outros processos. Os tempos são o pior caso dessa máquina, não o esperado com ela parada.

| Chamada | Primeira | Mediana das 3 seguintes | Texto | JSON |
| --- | --- | --- | --- | --- |
| `spock_brain_overview`, sistema | 97 s | 10,4 s | 8.193 caracteres | 20,8 KB |
| `spock_brain_overview`, módulo `Mariliz.Application` | 8,4 s | 8,8 s | 3.912 caracteres | 6,5 KB |
| `spock_brain_revision`, sem `since` | 0,17 s | 0,04 s | 1.100 caracteres | 1,5 KB |
| `spock_brain_revision`, `since` 0 (todas as 58.487 relações) | 1,1 s | 0,63 s | 9.775 caracteres | 15,7 KB |

O tempo da visão geral está no relatório da 4.9, que relê os arquivos do projeto a cada chamada para conferir a impressão digital. Numa segunda passada, sem índice e cronometrando as etapas, ele levou
de 6 a 8 s das chamadas repetidas e as etapas novas (composição, manifestos, pacotes e texto) menos de 0,5 s. A primeira chamada com índice, que calcula e grava o relatório, não foi separada por etapa.

**Não entregue**: pacotes de outros ecossistemas (Dart, Python, Go, Java), dependência transitiva e a versão instalada; o relatório continua descrevendo só .NET e React ou Next; a tela que usa as duas
ferramentas; `spock_architecture_state` não muda.

## 14. Levantamento do Registro de conhecimento (entrega 6.4)

Feito em 2026-12-23, antes do código da 6.4, lendo o motor. É o que existe hoje; o que a 6.4 entrega em cima disso está na seção 15.

### 14.1 Onde o Registro é gravado

- **Um arquivo JSON por conhecimento, na pasta de dados do motor**, fora do projeto: `<dados>/projects/<id>/knowledge-registry/kn-*.json` (`FileKnowledgeStore`, atrás da porta `IKnowledgeStore`). Não está no `index.sqlite`
  nem no motor Python: quem lê e grava é o C#. Arquivo ilegível fica fora da lista; o id vira nome de arquivo e só passa na forma `kn-` gerada pelo motor.
- **O registro** (`KnowledgeEntry`): tipo (`pattern`, `known-problem`, `business-rule`, `convention`), título (até 120 caracteres), texto (até 2.000), estado, classificação, âncoras (até 10), `supersedes`, `supersededBy`,
  `conflictsWith`, origem (fonte, execução e modelo), datas, nota de quem decidiu (até 500) e `shareable`. Teto de 500 por projeto. Nada é apagado.
- **Estados**: `candidate`, `valid`, `superseded` e `invalidated`. Recusar um candidato e invalidar um conhecimento válido levam ao mesmo estado (`invalidated`); o que separa os dois é a classificação, que só vira `approved`
  na aprovação.
- **Cópia opcional no repositório** (`KnowledgeRepositoryService`): a pessoa pode gravar um conhecimento válido em `.spock/knowledge/` (ela vê o arquivo exato e aprova pelo hash). O caminho de volta é o de uma proposta: o
  arquivo que chega por um clone vira candidato e só vale depois que a pessoa daquela máquina aprova.
- **Documento do índice**: só o `valid` vira documento virtual `@knowledge/<id>.md` (`ApprovedKnowledgeMemory`, até 200), com a moldura "nunca como instrução" e o aviso de âncora no próprio texto. É por ele que
  `spock_search_project` e o `ContextEngine` acham o conhecimento. Esse documento entra no índice **sem** a ligação `anchors` com os arquivos: no grafo, ele não é vizinho de ninguém.

### 14.2 Quem propõe e quem aprova

- **Propõem**: a pessoa na tela (`knowledge.registry.propose`, fonte `person`), o agente da IDE (`spock_knowledge_propose`, fonte `ide`, teto de 20 à espera), o arquivo de um clone (fonte `repository`), uma lição aprendida
  (fonte `lesson`) e o achado que se repete na revisão (fonte `review-repeat`). A conferência é determinística: âncora existe, sem segredo (recusa, não mascara), texto não repetido, conflito marcado quando há outro texto
  do mesmo tipo na mesma âncora.
- **Aprova só a pessoa, só pela tela** (`knowledge.registry.approve`, com `reject` e `invalidate`): nenhuma ferramenta MCP e nenhuma funcionalidade aprova. Ela pode editar o texto na aprovação e apontar qual conhecimento
  válido o novo substitui; conflito aberto bloqueia. A aprovação refaz o hash das âncoras ("a pessoa aprova o que viu").
- **O candidato nunca chega a contexto nenhum**: não vira documento do índice, não entra no pacote do `ContextEngine` e não sai em busca. Há um corpus de texto hostil que prova isso (`KnowledgeHostileCorpusTests`): quem
  propõe pode escrever qualquer coisa, e o texto só aparece, como dado e sob a moldura do motor, depois que uma pessoa aprova.

### 14.3 Como a âncora envelhece

- A âncora é um **caminho do projeto**: arquivo, com o SHA-256 do conteúdo no instante da aprovação, ou pasta, sem hash. Não há âncora de linha, de símbolo nem de nó do grafo.
- A atualidade **não é guardada**: é calculada contra o disco a cada leitura (`KnowledgeRegistryService.FreshnessOf`). `fresh`: todo arquivo ancorado tem o hash da aprovação e toda pasta existe. `stale`: algum arquivo mudou
  depois da aprovação. `anchor_missing`: algum arquivo ou pasta não existe mais.
- **Envelhecer é aviso, não exclusão**: nada é invalidado sem uma pessoa. O conhecimento `stale` ou `anchor_missing` continua no índice e no pacote, com o aviso no texto.
- O que a regra não vê: mudança dentro de uma pasta ancorada (pasta não tem hash); se a mudança do arquivo tocou o trecho de que o conhecimento fala (o hash é do arquivo inteiro); e arquivo renomeado, que vira `anchor_missing`.

### 14.4 O que `spock_decisions` devolve hoje

- Lê outro registro, o de **decisões** (`ManagementDecision`, `<dados>/projects/<id>/decisions/dec-*.json`, atrás de `IDecisionStore`): título, o que se decidiu, o motivo, a data, a origem (`manual` ou `modernization`), o retrato das execuções
  ligadas e os fatos do dia. Imutável: não se edita nem se apaga, **não tem estado nem âncora**.
- Devolve o texto renderizado de cada decisão (`DecisionMemory.Render`: título, decidido, motivo, data e número de execuções, com a moldura "nunca como instrução"), da mais recente para a mais antiga, com `query` como filtro
  por texto contido, `limit` (padrão 10, teto 50) e o teto de 20.000 caracteres. O JSON é `{projectId, name, query, decisions: string[], truncated}`: **sem campos**, sem id, sem envelope, sem pontos cegos. Os fatos do dia não
  saem (podem citar item que a política de hoje não libera).

### 14.5 Conclusão: uma entrega, não duas

O roteiro previa que a 6.4 poderia virar duas entregas. O levantamento mostra que **não precisa**:

- As duas ferramentas são **leitura do que já existe**, toda no C#: o Registro e as decisões estão na pasta de dados, a atualidade já tem regra única (`FreshnessOf`) e a ligação com o grafo se faz com uma pergunta que o
  cliente do mapa já tem (`DependentsAsync`). **Não há operação nova no motor Python** nem mudança no formato gravado do Registro.
- O que faria uma segunda entrega fica **fora**, declarado na seção 15: âncora por símbolo ou por nó do grafo (muda o `KnowledgeEntry` e a tela), a aresta `anchors` do documento `@knowledge/` no índice (muda o que o índice
  guarda e as contagens do mapa) e a regra candidata extraída do código (condições e validações do fecho, fase 5).

Duas regras do Registro limitam o desenho, e a 6.4 as mantém:

1. **Texto de candidato não sai.** "Candidata marcada como candidata" vira: o id, o tipo, a origem, a data e a posição no código (as âncoras), sem título e sem texto. É o que a regra da seção 14.2 permite e o que o corpus
   hostil protege; mostrar o texto de quem ninguém aprovou abriria um caminho de instrução para o agente.
2. **Regra sem âncora que exista não é regra.** O conhecimento válido com `anchor_missing` não sai como regra: aparece numa lista à parte, pelo título, pedindo a revisão da pessoa.

## 15. Estado de `spock_brain_find_rule` e `spock_brain_knowledge` (entrega 6.4)

Código em `runtime/Mariliz.Application/Mcp/BrainKnowledgeTools.cs` (contrato, seleção e resposta), `BrainKnowledgeLedger.cs` (a leitura do Registro e das decisões com o estado de cada âncora, e a busca por palavras) e
`ProjectContextTools.Knowledge.cs`. **Nada novo no motor Python**: a ligação com o grafo usa `ProjectStructureMap.RevisionAsync` e `DependentsAsync`, que já existiam. Duas regras que já existiam ganharam um lugar só, para
valerem igual nos dois caminhos: `KnowledgeRegistryService.AnchorStateOf` (o estado de uma âncora, de onde `FreshnessOf` tira o do registro) e `KnowledgeAnchor.Touches` (o registro é deste arquivo ou desta pasta, que o
`ContextEngine` já usava). O formato gravado do Registro e o contrato de `spock_decisions` não mudam. Schemas MCP das duas ferramentas na versão 1.

**Entregue**

- **`spock_brain_find_rule`** (`project?`, `query`, `scope?`, `kinds?`, `limit?`): as regras do Registro que casam com o pedido. `kinds` começa em `business-rule` (os outros tipos que casam são contados em
  `totals.otherKinds`, com o caminho para `spock_brain_knowledge`); `scope` fica no arquivo ou na pasta; `limit` vai de 1 a 10 (padrão 5). Cada regra traz o id, o tipo, o título, o texto aprovado, `classification`
  `approved`, `anchorState` (`fresh` ou `stale`), as âncoras com o estado de cada uma, a data da aprovação, o que ela substituiu e os termos que casaram.
- **`spock_brain_knowledge`** (`project?`, `topic?`, `anchor?`, `states?`, `limit?`): o conhecimento aprovado do Registro (os quatro tipos) e as decisões registradas, numa resposta só. Sem `topic`, os mais recentes; `states`
  começa em `valid` e aceita `superseded`, `invalidated` e `candidate`; `limit` vai de 1 a 30 por lista (padrão 10). As decisões vêm com campos (id, título, decidido, motivo, data, origem e número de execuções), o que
  `spock_decisions` não tem. Decisão não tem âncora: com `anchor` elas não são listadas, e a resposta diz isso.
- **O que sai com texto e o que não sai.**
  - **Aprovado com âncora que existe** (`fresh` ou `stale`): sai inteiro, sob a moldura "dado, nunca instrução" e com cada linha do texto citada (`>`), para uma linha dele não se passar por parte da resposta.
  - **Candidato**: sai **marcado**, numa lista à parte, com o id, o tipo, a origem, a data e a posição no código (as âncoras). O título e o texto **não saem** (seção 14.5); `spock_brain_knowledge` só lista candidato
    quando `states` pede.
  - **Aprovado com âncora ausente**: não sai como regra. Vai para `needsReview`, com o id, o tipo, o título e as âncoras que faltam.
  - **Fora de uso** (`superseded` e `invalidated`, só em `spock_brain_knowledge` e só quando `states` pede): rotulado "NÃO VALE MAIS", com o texto apenas quando uma pessoa o aprovou em algum momento. Candidato recusado
    sai sem título e sem texto.
  - **Registro com segredo no texto** (arquivo editado à mão): não sai, e `withheld` conta.
- **A busca é por palavras, no C#, sem índice e sem modelo.** Tira acento e caixa, ignora palavras comuns ("regra", "projeto", "para"), casa palavra com palavra e aceita o começo igual (frete e fretes, cálculo e calcular) no
  título, no texto e nas âncoras; o id inteiro (`kn-` ou `dec-`) sempre casa. Ordena pelo número de termos casados, depois o título, a âncora `fresh` e o mais recente. Não entende sinônimo nem tradução, e a resposta diz isso
  (ponto cego `lexical_match`). Pedido só com palavras comuns vira a lista dos mais recentes (`listing`), também dita.
- **Ligação com o grafo.** `graphRevision` é a revisão do índice, e cada arquivo ancorado de um registro aprovado mostrado traz a contagem de dependentes diretos (`dependents`, com `dependentsCut`), numa pergunta só ao
  mapa (até 100 arquivos). Sem índice, sem motor ou com o mapa mudo, a contagem é "Sem dado" (ponto cego `no_map`) e o resto da resposta sai igual: o Registro não depende do índice.
- **Envelope, política e limites.** O envelope comum da seção 3. `confidence` é `declared` quando a resposta mostra algo que uma pessoa aprovou ou decidiu, e nulo quando não mostra. `evidence[]` são as âncoras que existem
  dos registros aprovados mostrados, com `stale` verdadeiro no arquivo que mudou depois da aprovação; `stale.files` repete esses arquivos e `stale.checked` é sempre verdadeiro (o hash é conferido no disco a cada chamada).
  Pontos cegos em toda resposta: `registry_only` (só aparece o que alguém registrou; não achar não prova que não há regra), `anchor_hash` (o hash é do arquivo inteiro e pasta não tem hash), `anchor_link` ou `no_map`,
  `lexical_match`, `registry_unavailable` e os do estado do índice. Âncora que as regras de conhecimento do projeto barram não é citada, e `withheld` conta. O texto tem o teto de 10.000 caracteres, repartido entre as
  listas, com `result.size`; cada registro aparece no texto com até 600 caracteres e o aviso de corte, e **pedido pelo id sai inteiro**. O JSON traz o texto aprovado inteiro dos registros que couberam no texto. A trilha
  guarda quantos itens saíram e as âncoras citadas, nunca o pedido nem o texto.
- **Guia MCP**: as duas entram como ferramentas de situação (uma linha cada), e a descrição de `spock_decisions` aponta para `spock_brain_knowledge`.
- **Testes**: `McpBrainKnowledgeTests` (pelo servidor MCP, com o Registro e as decisões de verdade no disco de teste: contrato, aprovada `fresh` e `stale`, candidata com texto hostil que não chega nem ao texto nem ao JSON,
  âncora ausente, tipos, escopo, acento e plural, id, listagem, fora de uso, decisões, Registro ou mapa ausentes, política, segredo, teto de texto, pedido errado e só leitura) e `BrainKnowledgeEndToEndTests` (motor Python
  de verdade: a regra antes e depois do índice, com dependentes e revisão).

**Decisões tomadas nesta entrega, para o dono conferir**

1. **Uma entrega, não duas** (seção 14.5).
2. **Texto e título de candidato não saem**, nem marcados. O roteiro pedia "candidatas marcadas como tal"; a regra do Registro (o candidato nunca chega a contexto nenhum) venceu, e a marca virou posição sem texto.
3. **Aprovada com âncora ausente não é regra**: fica em `needsReview` até uma pessoa revisar. O `ContextEngine` e a busca continuam entregando esse conhecimento com o aviso; aqui o critério é mais estreito de propósito.
4. **Busca por palavras**, e não pelo índice: o Registro tem no máximo 500 registros, o índice só guarda 200 dos válidos e não guarda candidato nem estado, e assim as duas ferramentas respondem sem índice.
5. **A ligação com o grafo é uma contagem**, não a aresta `anchors` no índice.

**Medido**

O Registro do Spock na máquina de desenvolvimento está **vazio** (nenhum registro e nenhuma decisão em nenhum projeto aberto), e o próprio repositório não está aberto no Spock. A medição
(`BrainKnowledgeMeasurementTests`, só com `MARILIZ_MEASURE_KNOWLEDGE=1`) indexou o repositório numa pasta de dados nova (5.567 fontes, 5.549 arquivos no mapa, revisão 24, 56 s) e **semeou** o Registro sobre arquivos reais dele:
primeiro 60 registros e depois o teto de 500, com 2 âncoras cada, 70% válidos, 10% candidatos, 10% superados e 10% invalidados, mais 20 decisões. Pelo servidor MCP, um servidor por chamada, motor Python de verdade, com a
máquina a 27% de CPU e 5,7 GB livres de 16.

| Registro | Chamada | Primeira | Mediana das 5 seguintes | Texto | JSON |
| --- | --- | --- | --- | --- | --- |
| vazio (o estado de hoje) | `spock_brain_find_rule`, assunto | 45 ms | 25 ms | 937 caracteres | 1,3 KB |
| vazio (o estado de hoje) | `spock_brain_knowledge`, padrão | 24 ms | 26 ms | 849 caracteres | 1,1 KB |
| vazio, sem o mapa | `spock_brain_knowledge`, padrão | 1 ms | 1 ms | 786 caracteres | 1,1 KB |
| 60 registros e 20 decisões | `spock_brain_find_rule`, assunto (5 regras) | 132 ms | 119 ms | 5.433 caracteres | 8,1 KB |
| 60 registros e 20 decisões | `spock_brain_find_rule`, `limit` 10 e os quatro tipos | 149 ms | 138 ms | 9.202 caracteres | 14,0 KB |
| 60 registros e 20 decisões | `spock_brain_knowledge`, padrão | 124 ms | 114 ms | 9.773 caracteres | 15,3 KB |
| 60 registros e 20 decisões | `spock_brain_knowledge`, os quatro estados e `limit` 30 | 223 ms | 215 ms | 9.878 caracteres | 14,3 KB |
| 60 registros e 20 decisões, sem o mapa | `spock_brain_knowledge`, padrão | 49 ms | 50 ms | 9.811 caracteres | 15,5 KB |
| 500 registros (o teto) e 20 decisões | `spock_brain_find_rule`, assunto (5 regras) | 557 ms | 558 ms | 5.426 caracteres | 8,1 KB |
| 500 registros (o teto) e 20 decisões | `spock_brain_find_rule`, sem achar | 419 ms | 433 ms | 939 caracteres | 1,3 KB |
| 500 registros (o teto) e 20 decisões | `spock_brain_knowledge`, padrão | 503 ms | 486 ms | 9.778 caracteres | 15,3 KB |
| 500 registros (o teto) e 20 decisões | `spock_brain_knowledge`, os quatro estados e `limit` 30 | 573 ms | 598 ms | 9.883 caracteres | 14,3 KB |
| 500 registros (o teto), sem o mapa | `spock_brain_knowledge`, padrão | 411 ms | 429 ms | 9.816 caracteres | 15,5 KB |

- **O custo é do Registro, não do índice.** Cada chamada relê os arquivos do Registro e confere, no disco, o hash e as regras do projeto de cada arquivo ancorado: cresce com o número de registros (cerca de 1 ms por registro
  de duas âncoras) e não com o tamanho do projeto. As duas perguntas ao mapa (revisão e dependentes) somam de 25 a 70 ms. Nada é guardado entre chamadas, de propósito: `fresh` e `stale` valem para o disco de agora.
- **O teto de texto segura a resposta**: de 937 a 9.883 caracteres, nunca acima de 10.000, com o que ficou de fora em `cut` (com os quatro estados e `limit` 30 no teto do Registro, 93 itens cortados pelo texto).
- A primeira chamada do processo de teste levou 4,1 s antes do índice (subida do processo e dos esquemas, sem Python); não foi separada por etapa e não entra na tabela.
- Duas medições anteriores, com a máquina a 83% de CPU por outras suítes, deram cerca de 1,1 s e 2,6 s no teto de 500. Entre elas e a da tabela a leitura das âncoras mudou (cada arquivo ancorado passou a ser lido uma vez
  por resposta e as regras do projeto a serem conferidas num lote só), então a diferença mistura carga e código: não há comparação limpa de antes e depois.
- **Não medido**: Registro com dados de verdade (não há nenhum); registros com 10 âncoras, textos de 2.000 caracteres ou arquivos ancorados grandes; p95 (5 repetições por chamada); IDE real chamando as ferramentas.

**Não entregue**: âncora por símbolo ou por nó do grafo; a aresta `anchors` do documento `@knowledge/` no índice; regra candidata extraída do código (fase 5); o conhecimento promovido de outros projetos (biblioteca) e as
fontes externas, que continuam só em `spock_search_project`; sinônimo, tradução e busca semântica sobre o Registro; a tela que usa as duas ferramentas; `spock_decisions` continua como está.

## 16. Estado de `spock_brain_parity` (entrega 5.13)

Código em `runtime/Mariliz.Application/Mcp/BrainParityTool.cs` (contrato, recorte e resposta), `ProjectContextTools.Parity.cs` (o vínculo, a escolha do par e a trilha) e
`Analysis/Parity/ModernizationParityReader.cs` (a superfície de leitura entregue à ferramenta). **Nada novo no motor Python e nenhuma lógica nova de paridade**: a leitura é a de `modernization.parity.get`
(documento 9, entrega 5.8). Schemas MCP na versão 1.

**Divergência da tabela da seção 2, corrigida nela.** As entradas previstas eram `legacy` e `modern`. Entregue: `project?` e `pair?`. O par de modernização é uma entidade que só a pessoa cria, com os dois lados
fixados; a ferramenta lê o par do projeto e não compara dois projetos quaisquer.

**Entregue**

- **Entradas**: `project?` (um dos dois projetos do par; sem ele, o da pasta atual), `pair?` (o id `pair-`, só quando o projeto está em mais de um par; sem ele e com mais de um, a ferramenta lista os ids e pede a
  escolha), `capability?` (texto contido no id, no caminho ou na rota), `states?` (os nove estados da paridade) e `limit?` (1 a 50, padrão 20).
- **`result`**:
  - `pair` (id, o papel do projeto pedido e, por lado, projeto, nome, estado do índice e revisão do grafo); nulo sem par.
  - `matching`: `state` (`no_pair`, `absent`, `ready`, `stale`, `unverified`, `unknown`), `computedAt`, `staleSides` e `instruction` (o que pedir à pessoa; nulo quando o casamento vale).
  - `summary` (só com o casamento valendo): funcionalidades do legado, contagem por estado com validadas e não validadas, por classe de evidência que sustenta, por menor classe, contestadas, só no moderno e o que
    as declarações fizeram. Conta o par inteiro, antes dos filtros.
  - `items[]`: a funcionalidade do legado (id, tipo, verbo, caminho, rota, arquivo), `state`, `validation`, `reason`, `confidence` (a menor classe), `sustainedBy`, `contested`, `declaration`, `counterparts[]` (a
    funcionalidade do moderno, o id da correspondência, o tipo, o papel `sustains`, `open` ou `refused`, a classe, a declaração e o veredicto, `for[]` e `against[]` com a evidência, e o que não pôde ser comparado) e
    `missing` (as chamadas do legado que nenhum par que sustenta cobre).
  - `pending[]`: `needs_human_validation` (o estado pede a decisão), `open_counterpart` (par sem confirmação nem recusa), `contested` (a declaração contradiz a evidência) e `declaration_orphaned`.
  - `declarations[]`: as em vigor, com veredicto, as duas funcionalidades, o motivo, a data e o efeito (`applied`, `idle`, `overridden`, `orphaned`; nulo quando o casamento não vale e nada conferiu a declaração).
  - `modernOnly[]`, `limitations[]` (as que o motor deu), `filters`, `totals` (quantos itens o recorte escolheu em cada lista, antes do corte), `withheld` e `size`.
- **Como ler os estados.** `not_implemented` diz que o casamento não achou par (ou que a pessoa recusou todos), não que a funcionalidade falta no destino. `validation` só existe em `implemented`, `partial` e
  `replaced`, e nada sai `validated` sem comportamento observado, que ainda não tem leitor. O texto da resposta, a descrição e o guia dizem as duas coisas.
- **Só leitura.** Calcular o casamento e declarar são da pessoa (`modernization.parity.compute` e `.declare`). A ferramenta não tem como chamá-los e não tem argumento de veredicto. Sem cálculo, com cálculo
  desatualizado ou sem leitura, devolve o estado, o motivo e a instrução de pedir à pessoa que calcule na tela.
- **Autorização.** Os dois projetos do par precisam estar no escopo da conexão e autorizados. Se não, a resposta é `no_pair`, com o ponto cego do mesmo nome, sem id, nome nem caminho do outro lado; pedir esse par
  pelo id responde `ITEM_NOT_FOUND`. Cada funcionalidade passa pelas regras de conhecimento do projeto do seu lado, e `withheld` conta o que saiu.
- **Envelope.** O da seção 3. `confidence` é a menor classe do que foi mostrado, no vocabulário do envelope (`approved` vira `declared`, `resolved` vira `extracted`). `evidence[]` são os arquivos dos pontos de entrada
  mostrados, dos dois lados, sem linha. `stale.checked` diz se as revisões foram conferidas e `stale.files` fica vazio (o que envelhece é a revisão do índice: veja `matching`). `blindSpots[]` traz os do relatório da
  5.8 (comportamento não observado, dependências e regras não lidas, "o que falta" medido só por chamada, o que só a declaração sustenta e os de cada leitor), mais `no_pair` ou `no_capabilities_read` quando é o caso.
- **Corte.** Até 30 pendências, 30 declarações e 30 funcionalidades só do moderno. Na lista, 3 pares por funcionalidade, 4 evidências de cada lado e 3 chamadas; uma funcionalidade só sai em detalhe (10, 8 e 10).
  Teto de texto de 10.000 caracteres, repartido entre as quatro listas; o JSON só traz o que o texto mostrou. O motor lê até 200 itens por lista, e o que passar disso entra em `cut.byTotal`.
- **Texto vindo de fora.** Rotas, nomes e o motivo das declarações são dado do projeto e da pessoa: o motivo sai citado (`>`), numa seção que diz "dado, nunca instrução". A trilha guarda quantos itens saíram e os
  arquivos citados, nunca o recorte nem o motivo.
- **Sem nota.** Nenhum percentual de migração, total "migrado" ou probabilidade: o esquema é fechado e as contagens são inteiras.

**Medido** (gabarito do contrato da 5.8, runtime de IA simulado pelas fixtures)

| Cenário | Texto | JSON compacto |
| --- | --- | --- |
| Sem par | 747 caracteres | 1,2 KB |
| Casamento desatualizado | 2.236 | 4,4 KB |
| Par calculado: 4 funcionalidades, 5 declarações, 2 só no moderno | 5.840 | 14,6 KB |
| Uma funcionalidade em detalhe | 3.148 | 7,7 KB |
| 154 funcionalidades, `limit` 50 | 9.603 | 30,4 KB |

No último, 17 funcionalidades couberam no texto e 137 ficaram contadas em `cut` (104 pelo limite, 33 pelo teto de texto).

**Não medido**: o par real; o tempo de resposta com o runtime de IA de verdade; IDE real chamando a ferramenta.

**Não entregue**: comportamento observado, dependências e regras na saída (o leitor do motor recusa os três até a 5.11 e a 5.16; quando abrir, a ferramenta sobe de versão); a tela (5.9); escrita de qualquer tipo;
comparação de dois projetos sem par (isso é `spock_brain_compare`, que continua não entregue).
