# 2. Technology Benchmark: Brain atual, Neo4j e Graphify

> Data: 2026-12-19. Fontes oficiais lidas nessa data; o que não deu para confirmar está na seção 9. Convenções no [README](README.md).
> Nada foi instalado nem executado. As notas da matriz são **julgamento de projeto [R]** com a justificativa ao lado, não medição.

## 1. A pergunta certa

Neo4j **armazena e consulta** um grafo; Graphify **extrai** um grafo do código. Nenhum dos dois resolve sozinho o problema que o
audit encontrou: o Brain atual tem um **extrator fraco** (regex, arquivo para arquivo, sem evidência) e **nenhuma análise** sobre o
grafo. Trocar o armazenamento não melhora a precisão das relações; trocar o extrator sem mudar o modelo não dá evidência nem
versão. Por isso os cenários abaixo separam extração, armazenamento e análise.

## 2. A. Project Brain atual

Ver [documento 1](01_CURRENT_STATE_AUDIT.md). Resumo: SQLite por projeto, extrator por regex em 5 linguagens, `edges` com alvo textual
e ligação na consulta, atualização incremental forte, sem análise de grafo, sem evidência por relação. Custo de operação zero (sem
processo extra, sem rede).

## 3. B. Neo4j **[F]**

Páginas lidas: `neo4j.com/legal-terms/`, `neo4j.com/legal-terms/software-agreement/`, documentação do Graph Data Science (GDS),
manual de operações (requisitos), documentação do servidor MCP.

- **Modelo.** Property graph com Cypher; GDS traz famílias de algoritmos de centralidade, comunidades, similaridade, caminhos e
  embeddings. A edição Community do GDS "inclui todos os algoritmos" mas limita a 4 núcleos de CPU e 3 modelos de catálogo.
- **Licença.** Community é GPL v3, oferecida para uso gratuito. Enterprise e GDS Enterprise seguem o Neo4j Software Agreement
  (atualizado em 2026-06-17): licença interna, não transferível, **sem direito de distribuir, sublicenciar ou disponibilizar a
  terceiros**, com limites de uso e coleta de dados de uso (desativável). Embutir Enterprise num produto entregue a clientes exige
  acordo comercial separado. Embutir Community GPL v3 traz o efeito da GPL sobre o que for ligado a ele. **Não é aconselhamento
  jurídico**; a leitura precisa de compliance, como já aconteceu com os pesos do modelo de busca vetorial (PB-8).
- **Operação.** É um servidor (processo próprio, Bolt, cluster), com JVM compatível pré-instalada (a tabela do manual lista Java 21
  e 25 para versões recentes; o Neo4j Desktop já vem com uma JVM embutida). Memória: mínimo 2 GB para uso pessoal, 16 GB ou mais
  recomendados; servidor on-premises 8 GB. Versão atual lida: 2026.11 (LTS 5.26). Embutir em processo, como o SQLite, **não foi
  confirmado** nas páginas lidas.
- **MCP.** Servidor oficial com `get-schema`, `read-cypher`, `list-gds-procedures` (somente leitura, `read-cypher` rejeita escrita,
  `PROFILE` e administração) e `write-cypher` (marcado "apenas para desenvolvimento"), modo somente leitura por variável de ambiente.
- **Ajuste ao Spock.** O produto é local primeiro, sem telemetria, instalador com orçamento de pacotes (30 MiB para dependências
  Python), um índice por projeto na pasta de dados da pessoa. Um servidor JVM por máquina contradiz isso, a menos que seja opcional.

O que o Neo4j **daria** de fato: consultas de caminho e de vizinhança em escala de milhões de arestas, GDS (PageRank,
betweenness, Leiden, componentes) sem implementar, linguagem de consulta que modelos escrevem bem. O que **não daria**: extração,
evidência, precisão, atualização incremental a partir de arquivos (isso continua sendo do extrator).

## 4. C. Graphify **[F]**

Identificação, para não confundir com homônimos:

- Repositório canônico `github.com/Graphify-Labs/graphify` (branch `v8`; a URL antiga `safishamsi/graphify` devolve a mesma página);
  pacote PyPI **`graphifyy`** (dois "y"), comando `graphify`. O site oficial diz que outros pacotes `graphify*` e os sites
  `graphify.ai` e `getgraphify.com` **não são afiliados**.
- Versão lida no PyPI: 0.9.131 (indicada como de 2026-12-18); licença Apache-2.0 (mudou de MIT em julho de 2026, com NOTICE
  mantendo termos MIT para contribuições antigas); mais de 160 mil estrelas, 936 issues abertas, ritmo de versão muito alto
  (o esquema do cache do AST já passou por dezenas de números). Requer Python 3.11.5 a 3.14.
- **Análise.** tree-sitter local, sem modelo para código. Cerca de 40 linguagens segundo o site, entre elas Python, TypeScript,
  JavaScript, Go, Rust, Java, C, C++, Ruby, **C#**, Kotlin, Scala, PHP, Swift, SQL (PostgreSQL e T-SQL), Terraform. C# cobre
  `.cs`, `.csproj`, `.razor`, `.cshtml`, `.xaml`, `.vb`, com construtores, indexadores e acessores.
- **Entidades:** arquivos, classes, funções e métodos, imports, decoradores, seções de Markdown, conceitos de documentos.
  **Relações:** `calls`, `imports`, `imports_from`, `inherits`, `mixes_in`, `uses`, `defines`, `method`, `contains`, `indirect_call`,
  hiperarestas.
- **Rótulos de confiança por aresta:** `EXTRACTED` (explícito no código), `INFERRED` (por resolução), `AMBIGUOUS` (sinalizada em
  relatório). `graphify path` mostra a confiança do elo mais fraco. É o mesmo princípio que o Spock já usa com `proof`.
- **Persistência:** `graphify-out/graph.json`, `graph.html`, `GRAPH_REPORT.md`; NetworkX; cache de AST versionado por esquema;
  manifesto incremental com carimbo de conteúdo.
- **Atualização:** `graphify update .`, `--update` (só arquivos mudados), `graphify watch` (observador, 3 s de espera), hook de git
  em commit e troca de branch.
- **Comunidades:** Leiden (extra opcional), com queda silenciosa para Louvain do NetworkX sem o extra.
- **Modelo:** necessário só para documentos, PDFs, imagens e vídeo; a página admite uma contradição sobre rotular comunidades com
  modelo, não resolvida.
- **MCP:** servidor stdio com `query_graph`, `affected`, `shortest_path`, `get_node`, `get_neighbors`, `get_community`,
  `god_nodes`, `get_section`, `graph_stats` e ferramentas de PR (`get_pr_impact`).
- **Limitações documentadas:** despacho dinâmico, reflexão e ligação por configuração não são vistos; Python sem tipo anotado não
  gera aresta; C#: tipos `partial` só se unem dentro de um assembly, receptores `global::` e cadeias longas de membros estáticos
  não são lidos; sem níveis formais de suporte por linguagem; comportamento em monorepo grande **não documentado** no que li; o site
  admite que "arestas inferidas podem estar erradas".

O que o Graphify **daria**: extrator tree-sitter amplo pronto (chamadas, herança), rótulos de confiança, comunidades, relatório e
um servidor MCP próprio. O que **traz de custo**: segunda fonte de verdade com esquema próprio em fase 0.x e mudança rápida,
cache e saída gravados na pasta do projeto, dependência de Python 3.11.5 a 3.14 e de dezenas de gramáticas nativas (peso e
licenças a inventariar), resolução de C# limitada (a stack principal dos projetos do Spock), nada de evidência com linha,
nenhuma noção de decisão, conhecimento aprovado, âncora com hash ou ciclo de vida.

## 5. D. Cenários

1. **Evoluir só o Brain.** Substituir o extrator por tree-sitter (via bindings oficiais, uma gramática por linguagem, dentro do
   contrato atual de `structure.py`), acrescentar indexadores semânticos opcionais onde compensam (C#, TypeScript), novo modelo de
   nós e arestas com evidência, e análise de grafo própria sobre SQLite.
2. **Graphify substitui ou complementa.** Rodar o Graphify como extrator e importar o `graph.json` (substitui `structure.py`), ou
   rodar ao lado e usar a saída como mais uma fonte.
3. **Neo4j como infraestrutura central.** Migrar o grafo para Neo4j e consultar por Cypher; o extrator continua o atual.
4. **Combinar os três.** Graphify extrai, Brain orquestra e guarda significado, Neo4j consulta.

### Matriz (1 a 5, maior é melhor; "complexidade" e "manutenção" medem facilidade)

| Critério | 1. Evoluir o Brain | 2. Graphify | 3. Neo4j central | 4. Os três |
| --- | --- | --- | --- | --- |
| Precisão das relações | 4 | 3 | 2 | 4 |
| Profundidade de conhecimento | 4 | 4 | 3 | 5 |
| Engenharia reversa | 4 | 4 | 2 | 5 |
| Análise semântica | 3 | 3 | 2 | 4 |
| Escalabilidade | 4 | 3 | 5 | 5 |
| Atualização incremental | 5 | 3 | 3 | 3 |
| Desempenho de consulta | 4 | 3 | 5 | 4 |
| Custo (licença, operação, peso) | 5 | 4 | 1 | 1 |
| Complexidade de implementação | 3 | 3 | 1 | 1 |
| Facilidade de manutenção | 4 | 2 | 2 | 1 |
| Integração com IA | 4 | 4 | 4 | 5 |
| Experiência do desenvolvedor | 4 | 3 | 2 | 2 |
| **Total (de 60)** | **48** | **39** | **32** | **40** |

Justificativas que mais pesam:

- **Precisão 4 no cenário 1** vale **se** o extrator em camadas existir; o Brain de hoje vale 2. A nota é de destino, e é por isso que
  a fase 2 mede antes de decidir.
- **Precisão 3 no Graphify** por causa do C# (partial, `global::`, injeção) e da ausência de resolução semântica; **2 no Neo4j** porque
  armazenar não melhora a extração.
- **Incremental 5 no Brain**: já é hash por documento, transação por rodada e caminho rápido pelo git. O Graphify tem o seu
  próprio manifesto, desligado do `scan.json` do Spock; Neo4j exige reescrever as arestas de um arquivo por transação.
- **Custo 1 em Neo4j e nos três**: JVM, memória, servidor, licença Enterprise ou GPL, instalador e suporte multiplataforma.
- **Manutenção 1 nos três**: três esquemas, três estados de verdade, três ciclos de versão.

## 6. Alternativas que a pergunta não nomeava **[F ou H, conforme indicado]**

- **tree-sitter direto** (bindings oficiais): é o que o Graphify usa por baixo; dá sintaxe, não tipos. Licença permissiva
  (a confirmar por gramática, entra no inventário de licenças como as demais dependências). **[H]**
- **Indexador semântico por linguagem.** Para C#, o **Roslyn** resolve tipos, herança, implementações e chamadas, mas exige carregar
  a solução (restore e build); o formato SCIP e o indexador `scip-dotnet` (C# e Visual Basic, exige .NET 8) produzem símbolos e
  referências precisos; `scip-typescript` usa o verificador de tipos do TypeScript **[F]** (páginas lidas em 2026-12-19; licenças e
  versões **não** verificadas). Ganho de precisão alto, custo de build e de ambiente alto: entram como **camada opcional**, nunca como
  pré-requisito. **[H]**
- **Code property graph (Joern).** Pensado para fluxo de dados e segurança; a documentação oficial não lista C# entre as linguagens
  principais. Fora de escopo agora; relevante se a camada de segurança pedir fluxo de dados. **[F parcial]**
- **Banco de grafos embutido.** O Kùzu, que seria o equivalente "SQLite dos grafos", foi **arquivado em outubro de 2025**; existem
  forks (LadybugDB, RyuGraph) cuja maturidade **não foi verificada**. Depender de projeto sem mantenedor estável contradiz o
  princípio de baixo risco. **[F, fontes secundárias]**
- **SQLite com CTE recursiva e algoritmos em memória.** Para grafos de até dezenas de milhares de arquivos e centenas de milhares de
  arestas por projeto (a escala medida), travessia a N saltos por `WITH RECURSIVE` e PageRank, betweenness aproximado, SCC (Tarjan) e
  Leiden em memória cabem no orçamento. **[H, a medir na fase 2]**

## 7. Benchmark de mercado (categorias)

Os nomes de produtos comerciais ficam fora do repositório, pela regra do projeto de não citar produtos de terceiros aqui. Por
categoria:

| Categoria | O que faz bem | Limite que o Spock pode explorar |
| --- | --- | --- |
| Busca e navegação de código em escala | referências e definições precisas por indexador semântico, multi-repositório | sem noção de decisão, regra de negócio aprovada, paridade, nem ciclo de engenharia do time |
| Análise estática de qualidade e segurança | regras, dívida técnica, fluxo de dados | relatório por regra, sem mapa de responsabilidades nem comparação legado e moderno |
| Assistentes de IDE com índice do repositório | recuperação semântica de trechos | memória por sessão, sem grafo auditável, sem evidência por afirmação |
| Ferramentas de grafo de código para agentes (open source) | extração tree-sitter, consulta por MCP | esquema próprio, sem proveniência humana nem ciclo de vida do conhecimento |
| Migração assistida (upgrade de framework) | transformações automáticas por versão | passo a passo por versão, sem prova de **paridade de comportamento** |

**Diferencial possível do Spock [R]:** não é "ter um grafo". É ter um grafo **cujas relações carregam evidência e confiança, ligado a
conhecimento aprovado por pessoas, a decisões e ao ciclo de entrega**, e usá-lo para **provar** (ou recusar) paridade entre dois
sistemas. Ninguém na lista acima entrega a combinação.

## 8. Recomendação de tecnologia **[R]**

- **Fonte de verdade única por projeto: o SQLite do Brain**, evoluído (documento 4). Nenhuma outra base guarda fatos.
- **Extrator em camadas** dentro de `intelligence/knowledge/` com interface comum: (1) sintático amplo por tree-sitter, (2) semântico
  opcional por linguagem, (3) arquivos de projeto e configuração (`.csproj`, `package.json`, `Dockerfile`, IaC) por leitores
  determinísticos, (4) documentos de significado só como candidatos para aprovação.
- **Graphify: não incorporar como motor.** Usar como **oráculo de comparação** na fase 2 (rodar fora do produto, em pasta
  temporária, sobre os mesmos projetos do gabarito) e, se o ganho for medido, como **adaptador de importação opcional** que traz
  arestas com origem `graphify` e confiança `inferida`.
- **Neo4j: não adotar como infraestrutura central.** Manter uma porta (`IKnowledgeGraphStore`) que permita um adaptador Neo4j
  opcional para um modo servidor de equipe, **só** se a fase 2 medir um caso que o SQLite não atende (consulta entre muitos
  repositórios ou milhões de arestas) e a licença passar por compliance. Mesma regra que fechou o canal vetorial em PB-8: sem ganho
  medido, não entra.

## 9. Não confirmado

- Licença do código do GDS Community; texto da licença do Neo4j Desktop; subpáginas de algoritmos (PageRank, betweenness, Leiden,
  Louvain) para confirmar que estão na Community; valores de heap e page cache; suporte a execução embutida; sintaxe de
  caminhos variáveis e `shortestPath` na versão atual.
- Graphify: data do último commit, texto literal da licença, lista completa de linguagens e de dependências do `pyproject.toml`,
  comportamento em repositórios grandes, e a contradição sobre uso de modelo na rotulagem de comunidades.
- Licenças, versões e maturidade de `scip-dotnet`, `scip-typescript`, tree-sitter e gramáticas, LadybugDB e RyuGraph.
- Todo desempenho de qualquer alternativa sobre os projetos do Spock: é o objetivo da fase 2.
