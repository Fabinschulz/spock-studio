# 8. MCP Intelligence Specification

> Data: 2026-12-19. Proposta; só a ampliação de `spock_impact` (entrega 4.6, seção 7) está implementada. Convenções no [README](README.md). Parte do catálogo existente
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
| `spock_brain_overview` | `get_project_architecture` | nova (estende `spock_architecture_state`) | `project`, `level` (system, module), `module?` | módulos e camadas, tecnologias, dependências externas, contagens por classe de confiança, saúde (violações, ciclos), cobertura de linguagem |
| `spock_brain_dependencies` | `get_component_dependencies` | nova | `target` (arquivo, símbolo, módulo), `direction` (in, out, both), `depth`, `kinds?`, `minConfidence?` | arestas com evidência e confiança, caminhos, ciclos que passam pelo alvo |
| `spock_impact` | `analyze_change_impact` | **existente, ampliada** (entrega 4.6, parcial: ver a seção 7) | `seeds[]` ou `diff`, `depth` (padrão 1 para compatibilidade, até 6), `include` (tests, entryPoints, capabilities) | contrato do documento 6, seção 5; sem `depth` o comportamento atual é preservado |
| `spock_brain_find_rule` | `find_business_rule` | nova | `query` (linguagem natural ou nome), `scope?` | regras **aprovadas** (`@knowledge/`) com âncora e `fresh`/`stale`; candidatas **marcadas como tal** com a posição no código; nunca "a regra é X" sem evidência |
| `spock_brain_compare` | `compare_architectures` | nova | `left`, `right` (projeto ou revisão), `lens?` | diferenças estruturais: módulos, camadas, dependências, entry points sem par (insumo para a paridade) |
| `spock_brain_parity` | `analyze_migration_parity` | nova (fase 5) | `legacy`, `modern`, `capability?`, `states?` | correspondências com evidências a favor e contra, estado de GAP, classe mínima de evidência, pendências de validação humana |
| `spock_brain_debt` | `identify_technical_debt` | nova | `scope?`, `top?` | itens de dívida por regra (ciclo, violação, sem teste, tamanho, dependência), cada um com a regra e o motivo; faixas nomeadas, sem nota única |
| `spock_brain_critical` | `find_critical_components` | nova | `scope?`, `top?` | ordem de atenção com sinais e texto da regra |
| `spock_brain_knowledge` | `get_project_knowledge` | nova (junta `spock_decisions` e registro) | `topic?`, `anchor?`, `states?` | decisões e conhecimento aprovado com estado e âncoras; recebe a ligação com nós do grafo |
| `spock_brain_explain` | `explain_component_relationships` | nova | `from`, `to` | menor caminho e **todos os caminhos curtos**, cada elo com evidência e confiança; "sem caminho conhecido" com pontos cegos |
| `spock_brain_revision` | (novo) | nova | `since?` | revisão atual, diferenças de arestas desde uma revisão (`edge_events`), estado do índice e das camadas |

Ferramentas atuais que continuam como estão: `spock_search_project`, `spock_context_bootstrap`, `spock_project_briefing`,
`spock_decisions` (aponta para `spock_brain_knowledge` quando houver), `spock_architecture_reference`, `spock_review_changes`.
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
  opt-in `SPOCK_IMPACT_BUDGET=1`. A meta de 1 s vale, com folga de cerca de 1,5, para a profundidade 3. `dependencies` não foi medida aqui.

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
- `include: ["entryPoints"]` e `["capabilities"]`: o motor ainda não extrai pontos de entrada nem capacidades; o pedido é recusado com essa
  explicação, em vez de devolver uma lista vazia que pareceria "nenhum".
- Testes por histórico, sinais de atenção, o juiz `DependencyImpact`, a seção `<callers>` e `ai.ack.v4` (4.7); a tela (4.10).
- `entryPoints[]`, `capabilities[]` e `attention[]` por item, do envelope do documento 6.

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
- **Orçamento:** padrão de 4.000 tokens para `architecture`. O corte continua estrito por prioridade (`Fit()` não mudou).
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

- `attention` como sinal informativo da revisão: o cliente C# de `attention` (entrega 6.1) ainda não está na `master`, e a regra é não criar outro. Segue como follow-up da revisão, depois da 6.1.
- `seeds[]` e `diff` como alvo de `spock_impact` (seção 7): ficam para a entrega seguinte, junto com o contrato versão 3 daquela ferramenta (6.1). A 6.9 não mexe no contrato de `spock_impact`.
- Os outros juízes de `Delivery/*` não consomem o impacto; só o risco residual.
