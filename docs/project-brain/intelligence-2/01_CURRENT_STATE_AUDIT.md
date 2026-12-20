# 1. Project Brain Current State Audit

> Data: 2026-12-19, base `a0c68449`. Leitura somente. Convenções em [README](README.md). Caminhos relativos à raiz do repositório;
> `K/` = `intelligence/knowledge/`, `APP/` = `runtime/Mariliz.Application/`, `UI/` = `desktop/ui/src/features/project/`.

## 1. Veredito

O Brain atual é um **índice estrutural de arquivos** com proveniência honesta, não uma memória arquitetural. Faz bem três coisas:
atualizar de forma incremental e barata, nunca afirmar mais do que enxerga (cada relação diz de que tipo é, a tela e o MCP declaram
o que não cobrem) e servir o mesmo contexto à tela, aos fluxos e a qualquer IDE por um único montador (`ContextEngine`).

Não faz o que o pedido 2.0 exige: não tem entidades abaixo de arquivo (classe, método), nem acima (contexto delimitado, capacidade,
regra de negócio), não tem chamadas, impacto transitivo, centralidade, comunidades, evidência por relação, versão do grafo, nem
qualquer comparação entre dois sistemas.

Nem Neo4j nem Graphify existem no código. As únicas ocorrências são em documentos e no lockfile **[F]**
(`docs/universal-intelligence/auditoria-2026-12-17-plataforma.md:15,93` registra "Neo4j não existe").

## 2. Como o grafo é construído

### 2.1 Extração **[F]**

Não há tree-sitter nem Roslyn. A extração é por **regex com strings e comentários mascarados**, e pelo `ast` do Python
(`K/structure.py:49-56,146-169,223,252`).

| Linguagem | O que gera relação | Limite visto no código |
| --- | --- | --- |
| Python | `Import` e `ImportFrom` pelo `ast`, inclusive dentro de função; relativos resolvidos por pasta; stdlib descartada | `from x import *` não gera aresta por nome (`structure.py:156`); re-export por `__init__` para no `__init__` |
| TypeScript e JavaScript | `import/export from`, `import "x"`, `import("lit")`, `require("lit")` | só caminho relativo e alias `@/` ou `~/` com pasta `src`; `tsconfig.paths` não é lido; pacote npm ignorado (`structure.py:201-219`) |
| C# | **todo token iniciado em maiúscula**, depois de remover strings, comentários, tipos declarados, nomes de chamada e membros; escopo por `namespace` + `using` | heurístico: homônimos no mesmo namespace ligam ambos; alias `using X =` ignorado; `using static` e nome qualificado sem `using` não resolvem (`structure.py:222-248`) |
| Java e Kotlin | `import` qualificado | `import a.b.*` não casa (inferência da regex) |
| Teste → sujeito | convenção de nome, só vira `tests` se o teste também importa ou usa o arquivo (`structure.py:113-125`, `graph.py:591-597`) | depende da convenção do projeto |
| Outras (Go, Ruby, PHP, Rust, SQL, HTML, CSS, Vue, C/C++ e mais) | nenhuma | 28 extensões listadas como "sem extrator"; aparecem só como contagem na tela (`structure.py:37-43`) |

Símbolos (`K/chunking.py`): função e classe de topo em Python, tipo e membro por regex de linha em C#, Java e Kotlin, declarações na
coluna zero em TS e JS, mais chaves de JSON e YAML, títulos de Markdown e ids `REQ`, `AC`, `ADR` (`chunking.py:19,22-29,100,170-205`).

**Não há aresta de chamada.** O C# usa o padrão de chamada só para apagar nomes de método do texto antes de contar tokens
(`structure.py:63,245`).

### 2.2 Persistência **[F]**

SQLite por projeto em `<dados>/projects/<id>/knowledge/index.sqlite`, `SCHEMA_VERSION` 5 (`K/store.py:15,25-34,83-142`). Mudou a
versão, o índice inteiro é apagado e refeito.

| Tabela | Conteúdo |
| --- | --- |
| `documents` | path, hash, versão (contador), linguagem, módulo, data, tecnologias |
| `chunks`, `chunks_fts` | trechos e FTS5 (BM25; corpo peso 1, termos peso 3) |
| `symbols` | nome, cauda, trecho, arquivo |
| `provides`, `edges`, `scopes` | o grafo: `edges(source, kind, target)` com alvo **textual** (`path:`, `py:`, `cs:`, `jvm:`, `name:`) |
| `index_meta` | chaves de controle |

Tipos de aresta: `imports`, `uses`, `tests` (extraídos do código), `touches` (commit para arquivo, do git), `violates`, `anchors`,
`changes`, `includes` (vindos de documentos do motor C#, no máximo 200 alvos) (`structure.py:27-29`, `index.py:33,41,529-533`). A
ligação arquivo para arquivo acontece **na consulta**, por JOIN com `provides` (`graph.py:564-600`).

A aresta não tem confiança, linha de origem, evidência nem extrator. `kind` é o único atributo (`structure.py:82-86`, `index.py:580`).
Na tela a proveniência é um campo `proof` (estrutura, detectada, declarada, quebrada), derivado do tipo, não gravado por aresta
(`UI/domain/brain/brain-model.ts:34,99-107`).

### 2.3 Módulo **[F]**

Módulo é a **primeira pasta** do caminho, ou `src|web|app|lib|packages|apps/<x>` (`K/index.py:629-635`). Não vem de `.csproj`,
`package.json` nem workspaces. A análise de arquitetura do motor C# conhece projetos .NET e features React, e as duas visões não se
ligam (`APP/Analysis/DotnetArchitecture.cs`, `FrontendArchitecture.cs`).

### 2.4 Análise de arquitetura (C#) **[F]**

`ArchitectureAnalyzer.Analyze` é determinística e sem modelo (`APP/Analysis/ArchitectureAnalyzer.cs:13-24`, teto de 8.000 arquivos).

- .NET: `ProjectReference` dos `.csproj`, camada inferida pelo nome do projeto, violação de direção, framework no domínio,
  infraestrutura na aplicação, projeto sem teste. Nenhum grafo por classe.
- Frontend: só pacote com React ou Next; grafo de imports entre features, import pelo interior de outra feature, `shared`
  importando feature, falta de lint de camadas.
- **O relatório não é persistido nem versionado**: recalculado em cada chamada (sete chamadores). Persiste só como documentos
  `@analysis/*.md` indexados, e os arquivos que provam violação viram arestas `violates`
  (`APP/Analysis/ArchitectureAnalysisDocuments.cs:36-57`, `APP/Workflows/KnowledgeFeed.cs:43-49`).
- Java, Python, Go e demais linguagens não têm análise de arquitetura.

## 3. Como o conhecimento se mantém atual **[F]**

O ponto forte do sistema.

- Hash por documento; só o que mudou é regravado (provides, edges, scopes, symbols, chunks do caminho). Uma transação por rodada,
  `SAVEPOINT` por documento (`K/index.py:94-126,549-626`).
- Arquivo novo que passa a oferecer uma chave liga sozinho a quem a procurava, sem reindexar esses (`K/graph.py:1-6`).
- Caminho rápido pelo git (`APP/Quality/Git/GitTrackedReader.cs`): só pula o arquivo limpo agora, limpo antes e que nenhum commit
  entre os dois `HEAD` tocou; reconciliação completa forçada depois de 24 h (`APP/Engineering/KnowledgeRefreshService.cs:48,286-309`).
- Segundo plano com orçamento de 30 minutos; no MCP, conferência antes da primeira busca da sessão e a cada 10 minutos
  (`APP/Mcp/IdeIndexRefresh.cs:26-28`). Estado do índice exposto no bootstrap.
- Histórico do git: até 1.000 commits como `@activity/<sha>`, incremental por `ActivityHead`, sem autor
  (`KnowledgeRefreshService.cs:314-343`).
- Marcação de velho: relação cuja dependência mudou depois da indexação sai com `staleVia` (`APP/Context/ProjectIndexSearch.cs`).

Lacunas: não há observador de arquivos (nenhum `FileSystemWatcher` em `runtime/`); dois processos gravando o mesmo índice não se
coordenam; arestas de quem apontava para um arquivo removido ficam sem alvo (não somem, não apontam); texto acima de 400.000
caracteres é cortado em silêncio e arestas acima de 400 por arquivo também (`K/index.py:21,526`, `structure.py:32,108`).

## 4. O que a IA realmente consome, e o que é só tela **[F]**

| Dado | Consumidor |
| --- | --- |
| Trechos do índice (FTS, símbolos, RRF), glossário | busca, `ContextEngine`, MCP `spock_search_project` |
| Relações de 1 salto (quem usa, o que usa) | `ContextEngine` com foco, revisão de código (`<callers>`, teto 6.000 caracteres, `APP/Quality/ModelReviewer.cs:45,65`), juiz `DependencyImpact` (só pede conferência, nunca reprova, `Quality/DependencyImpact.cs:31-51`), `spock_impact` |
| Relatório de arquitetura | regra `ProjectConventions` do Harness (`HarnessComposition.cs:352-361`), revisão, MCP `spock_architecture_state` |
| Conhecimento aprovado `@knowledge/`, `@shared/`, decisões | `ContextEngine` (intenções `development` e `investigation`) |
| **Visão geral e módulo do grafo (`engineering.knowledge.graph`)** | **só a tela** |
| **Série de commits por mês (`engineering.knowledge.series`)** | **só a tela; não entra em nenhum pacote de contexto** |

Pontos que contrariam a expectativa:

- A intenção `architecture` do `ContextEngine` entrega identidade, stacks, versões e referências da pasta Organização, **não o
  grafo nem o `@analysis` do projeto** (`APP/Context/ContextEngine.cs:62-69,206-214`).
- O Harness e os juízes **não planejam** com relações; o Harness usa só o relatório de arquitetura para uma regra.
- Quando o usuário clica em "Perguntar ao Spock" no mapa, o assistente recebe um **texto de até 1.200 caracteres** montado na tela
  (caminhos, contagens, até 8 vizinhos), não o subgrafo (`UI/domain/brain/brain-ask.ts:6,88-113`). Não existe método de foco no
  motor para a tela.

Ferramentas MCP de leitura relevantes: `spock_context_bootstrap`, `spock_project_briefing`, `spock_search_project`, `spock_impact`,
`spock_architecture_state`, `spock_architecture_reference`, `spock_decisions`, `spock_review_changes`, `spock_git_changes`. Escrita
de conhecimento: só `spock_knowledge_propose` (cria candidato, teto de 20 por projeto). Lista completa em
`APP/Mcp/McpCatalog.cs:7-34`.

### Ciclo de vida do conhecimento aprovado **[F]**

`candidate → valid → superseded | invalidated`; tipos pattern, known-problem, business-rule, convention; âncoras com hash do
arquivo; `Supersedes`, `SupersededBy`, `ConflictsWith`; origem, classificação (`inferred`, `declared`, `approved`); sem nota
numérica de confiança de propósito (`APP/Registry/KnowledgeEntry.cs:56`). Teto de 500 por projeto. É a peça mais próxima da camada
de "significado" do pedido, e é **o modelo certo para reaproveitar** (documento 4).

## 5. Impacto hoje **[F]**

`spock_impact` (`APP/Mcp/ImpactTool.cs`, `APP/Context/ProjectImpact.cs`): onde o nome é declarado, dependentes **diretos** com tipo
(`uses`, `imports`, `tests`, `mention`) e até 3 linhas lidas do disco por arquivo, teto de 15 (máximo 30). Declara o que não cobre:
reflexão, injeção fora do código, nomes montados em texto, uso entre projetos, linguagens sem extrator. Não há transitividade,
pontuação, "testes afetados" como campo, nem impacto em API, banco ou runtime. Na tela, o impacto de segundo grau é uma lista e só
avança entre nós da mesma categoria (`UI/domain/brain/brain-impact.ts:21-26`).

## 6. Precisão e recall

**[M, documentado]** O README registra para o gabarito de relações (`intelligence/evaluations/datasets/spock-relations.json`, 34
casos, 100 caminhos esperados, 57 armadilhas) recall 1,0 e precisão 1,0, depois 0,9762, depois 0,9535 em seções diferentes.

**[M, reexecutado nesta rodada pelo agente de auditoria, não conferido por mim]** a rotina `evaluations/relations.py` devolveu
recall 0,9355 e precisão 0,7755, com 10 dos 34 casos falhando. Parte vem de **deriva do gabarito** (arquivos que mudaram de pasta
desde que ele foi escrito, por exemplo `features/runs/components/activity-list.tsx` e `reporting.test.ts`); o resto são relações
"a mais" que podem ser verdadeiras e não constar no gabarito.

Conclusão **[R]**: o gabarito está defasado e **a precisão atual do extrator é desconhecida**. Antes de qualquer comparação
(fase 2), o gabarito precisa ser regerado e ampliado; ele cobre só C#, TypeScript e Python, e o mapa não é gate de CI
(`evaluations/relations.py:9-10`).

**[M, fase 1, 2026-12-19]** Resolvido. Cada relação "a mais" dos 10 casos que falhavam foi conferida lendo o arquivo (`git grep`)
e era verdadeira, ou o caminho do gabarito tinha mudado de pasta (um caso ficou obsoleto e saiu): os 33 casos restantes,
fixados em `9333e169`, medem recall 1,0 e precisão 1,0, e o gabarito deixou de depender do estado da árvore de trabalho. A medida ampla vem do corpus de fixtures
(`datasets/relations-corpus/`, 6 linguagens, 131 casos): recall 1,0 sobre o que o gabarito exige, mas **0,77 contando as
lacunas conhecidas** (C# 0,84; Python 0,82; TypeScript 0,81; Kotlin 0,50; Java 0,17) e precisão 0,96, com 5 erros conhecidos
(`import yaml` ligado ao `yaml.py` do projeto, arquivo e pasta de mesmo nome, teste que só usa um tipo contado como teste dele).
Os números por direção contam cada aresta duas vezes (a do arquivo e a de quem o usa). O README, a seção 4.4, descreve a régua.

Falsos negativos prováveis **[H]**: injeção por reflexão ou varredura de assembly, `extension methods`, `var x = Fabrica.Criar()`
sem o tipo escrito, `global using` em outro arquivo, tipos citados só por string, atributo ou configuração (C#); barrels e
`tsconfig.paths` (TS); `importlib` e re-export (Python); mesmo pacote sem import (Java e Kotlin). Falsos positivos prováveis
**[H]**: token em maiúscula igual a um tipo do escopo (C#), `import type` e `TYPE_CHECKING` contados como dependência de execução,
`_choose` devolvendo todos os provedores de uma chave `path:` (`K/graph.py:611-616`).

## 7. Escala **[M, documentado, Windows, uma máquina]**

| Cenário | Resultado |
| --- | --- |
| 10.000 arquivos, 42,4 M de caracteres (corpus sintético) | primeira indexação 19,2 s no Python; nada mudou 84 ms a 0,78 s; um arquivo mudado 2,1 s; busca 0,19 s; índice cerca de 300 MB |
| Projeto real com 2.728 arquivos | 25.056 relações; resumo do mapa cerca de 180 ms |
| Mapa na tela | até 1.500 nós e 6.000 arestas; no teto layout 3,7 s e desenho 4,8 ms por quadro; 10.000 arquivos nunca foi desenhado |

Ressalva **[H]**: o corpus sintético quase não tem referências cruzadas (`evaluations/index_scale.py:197-256`), então o custo de
arestas e JOIN em 10.000 arquivos **densos** não está medido; o corte do `summary` varre todos os arquivos
(`K/graph.py:507-518`).

## 8. Mapa na tela e acessibilidade **[F]**

Contrato em dois níveis (visão geral por módulo, módulo por arquivo), só caminhos e contagens (`desktop/ui/src/shared/schema/engineering.ts:175-228`).
Categorias de nó: projeto, módulo, arquivo, conhecimento, biblioteca, decisão, Harness, externo. Relações: `contains`, `imports`,
`uses`, `tests`, `anchors`, `manages`. Layout `d3-force-3d` em fatias de 10 ms, canvas 2D com câmera própria. Interações: zoom,
giro, duplo clique para abrir módulo, busca por nome e por conteúdo, filtros, período, vista Evolução, painel lateral, perguntar ao
assistente. Alternativas: lista em árvore (`BrainOutline`) e tabela, que são a vista inicial com `prefers-reduced-motion`.

Contra WCAG 2.2 AA, lacunas **[F]**: o `<canvas>` é focável (`tabIndex=0`) e ao mesmo tempo `aria-hidden`, sem anel de foco
(`render/canvas-renderer.ts:24-33`); não há navegação nó a nó por teclado no canvas (o documento `BRAIN_3D.md` §5 prometia); girar
exige arrastar e não há alternativa de clique (2.5.7); estados como violação e desatualizado são só cor no desenho (1.4.1); o
contraste das linhas e rótulos nunca foi medido; não há `prefers-contrast` nem `forced-colors`; não há overlay de dívida técnica,
risco, cobertura ou complexidade; não há filtro por tecnologia.

## 9. Lacunas frente à visão 2.0

| Capacidade pedida | Estado |
| --- | --- |
| Classes, métodos, funções, interfaces como entidades | não existe (só arquivo; símbolos só para busca) |
| Chamadas, fluxos, dados | não existe |
| Herança, implementação como relação própria | não existe (interface implementada sai como `uses`) |
| Camadas arquiteturais, contextos delimitados, agregados | só camadas .NET e features React, não persistidas |
| Regras de negócio | só como conhecimento aprovado à mão, ancorado em arquivo |
| Dependências externas (pacotes, banco, filas, nuvem) | não são nós |
| Evidência, confiança, versão por relação | não existe |
| Impacto transitivo, centralidade, comunidades, ciclos | não existe |
| Dívida técnica, complexidade, churn, cobertura como camada | não existe (só tamanho de arquivo e projeto sem teste) |
| Histórico do conhecimento e do grafo | commits sim (1.000), versões do grafo não |
| Comparar sistemas, paridade, GAP | não existe (`ModernizationService` planeja passos de versão) |
| Documentação x código | não existe |
| Consumo pelo assistente da tela | texto de 1.200 caracteres |

## 10. O que reaproveitar

- Índice por projeto em SQLite, hash por documento, transação por rodada, caminho rápido pelo git, atualização em segundo plano.
- `ContextEngine` como único leitor, com orçamento, proveniência, frescor e registro de entregas.
- Registro de conhecimento aprovado (estados, âncoras com hash, substituição, conflito), decisões imutáveis, biblioteca
  compartilhada.
- Disciplina de contrato: declarar o que não cobre (`limitations`), cortar com sinal (`cut`, `staleVia`), classificar a origem.
- Gabaritos e medidores (`relations.py`, `index_scale.py`, `ide-questions.json`) e a regra do projeto de **não construir sem ganho
  medido** (decisão sobre o canal vetorial, PB-8).
- Mapa na tela: canvas, lista, tabela, evolução, painel, handoff ao assistente.

## 11. Discrepâncias de documentação achadas

1. Recall e precisão do gabarito aparecem como 1,0, 0,9762, 0,9535 em seções do README e **a rotina atual não reproduz nenhum**.
2. README diz que o `spock_boot` não executa preparação; `APP/Mcp/McpBootDispatcher.cs:26,79` roda `engineering.knowledge_refresh`.
3. `BRAIN_3D.md` ainda diz que faltam etapas 6c-2 e 6c-3, já mergeadas (registrado em memória do projeto em 2026-12-06).
4. `BRAIN_3D.md` §5 promete setas movendo o foco entre vizinhos no canvas; não está implementado.
5. `BRAIN_3D.md` §3.1 prevê tecnologia como nó; `BrainCategory` não a tem.

**Corrigidas na fase 1 (2026-12-19).** 1: os números do README ficaram marcados como históricos e a régua nova está descrita na
seção 4.4. 2: o README diz que o Boot por MCP executa só a atualização do índice. 3: já estava corrigida no cabeçalho do
`BRAIN_3D.md` e no ROADMAP (conferido); sem mudança. 4 e 5: a seção 5 e a tabela da seção 3.1 do `BRAIN_3D.md` passaram a dizer o
que existe.

## 12. Não verificado nesta rodada

- Reexecução dos números de escala e dos testes (a suíte do motor e a do Python não foram rodadas).
- Precisão do extrator em projeto real fora do gabarito.
- Comportamento do mapa e do índice com dezenas de milhares de arquivos densos.
- Contraste real do desenho do mapa nos dois temas.
