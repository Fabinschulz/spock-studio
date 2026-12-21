# 3. Target Architecture: Cognitive Project Brain

> Data: 2026-12-19. Proposta; nada implementado. Convenções no [README](README.md). Decisão de tecnologia no
> [documento 2](02_TECHNOLOGY_BENCHMARK.md).

## 1. Princípio

**Cada mecanismo tem uma responsabilidade e há uma só fonte de verdade.** Conhecimento sobre o projeto se divide em três
naturezas que não se misturam:

| Natureza | Exemplo | Quem produz | Pode ser refeito do zero? |
| --- | --- | --- | --- |
| **Fato derivado** | "A.cs usa B.cs na linha 42" | extrator determinístico | sim, a qualquer hora, a partir do código |
| **Afirmação com evidência** | "este módulo é um contexto delimitado de pagamentos", "estas duas peças têm a mesma responsabilidade" | regra, modelo, pessoa | não: tem autor, evidência, estado e revisão |
| **Texto recuperável** | trechos de código e documentos | indexador de texto (FTS, símbolos) | sim |

Consequências: o grafo de fatos é **descartável e reconstruível**; o significado é **registrado e auditado** (o Registro de
conhecimento que já existe); a busca de texto é **outro canal**, não o grafo. O modelo de linguagem **propõe** significado e
**nunca** produz fato: fato vem do código.

## 2. Responsabilidades

| Camada | Responsabilidade | Hoje | Proposta |
| --- | --- | --- | --- |
| **Extração e parsing** | ler arquivos e produzir nós e arestas com evidência | `knowledge/structure.py`, `chunking.py` (regex, `ast`) | pacote `knowledge/extract/` com um extrator por linguagem atrás de uma interface; níveis sintático, semântico opcional, de projeto e de configuração |
| **Normalização e ligação** | dar identidade estável, resolver alvo textual para nó, deduplicar | JOIN na consulta (`graph.py`) | resolução na gravação para nó, com a ambiguidade registrada como aresta `ambiguous`, e não escondida |
| **Persistência de fatos** | guardar nós, arestas, evidências, revisão | tabelas `edges`, `provides`, `scopes` (esquema 5) | esquema 6 no mesmo `index.sqlite` (documento 4) |
| **Persistência de significado** | afirmações aprovadas, decisões, biblioteca | Registro de conhecimento, decisões (JSON) | igual; ganha **âncoras para nós do grafo** em vez de só para arquivo |
| **Recuperação de texto** | FTS, símbolos, RRF, menção | `retrieval.py` | igual; o grafo entra como canal de relação **só se medir ganho** (o reforço de vizinhos já foi desligado por não ganhar) |
| **Análise e inferência** | impacto, ciclos, centralidade, comunidades, dívida, paridade | só impacto de 1 salto | pacote `knowledge/analysis/` puro e determinístico sobre os fatos; paridade como fluxo próprio (documento 5) |
| **Montagem de contexto** | decidir o que cada consumidor recebe | `ContextEngine` (C#) | igual, ganha a intenção `architecture` com subgrafo e os blocos de impacto |
| **Exposição** | tela e MCP | `engineering.knowledge.graph`, ferramentas `spock_*` | contratos do documento 8; a tela passa a pedir foco e subgrafo ao motor |
| **Visualização** | mapa, lista, tabela, comparação | `UI/components/brain` | documento 7 |

## 3. Diagrama de componentes

```
                     +--------------------------------------------------------+
                     |  Experiência: Project Brain UI, Home (chat), MCP, IDEs |
                     +----------------------------+---------------------------+
                                                  |  contratos versionados
                     +----------------------------v---------------------------+
                     |  Motor C#: ContextEngine, ferramentas MCP, protocolo   |
                     |  fluxos: revisão, Harness, juízes, modernização        |
                     +----+------------------+----------------------+---------+
                          |                  |                      |
              leitura     |        aprovação |           orquestra  |
                          v                  v                      v
   +----------------------------+  +------------------------+  +-----------------------+
   | Análise (Python)           |  | Registro de conhecimento|  | Agentes (LangGraph)   |
   | impacto, ciclos, centrali- |  | candidato > válido >    |  | engenharia reversa,   |
   | dade, comunidades, dívida, |  | superado/invalidado     |  | paridade (propõe)     |
   | paridade (casamento)       |  | decisões, biblioteca    |  +-----------+-----------+
   +-------------+--------------+  +-----------+------------+              |
                 |                             |                           |
                 +--------------+--------------+---------------------------+
                                v
              +-------------------------------------------+
              |  index.sqlite por projeto (fonte única)   |
              |  nós | arestas | evidências | revisões     |
              |  texto (FTS5) | símbolos | ledger de refresh|
              +----------------------^--------------------+
                                     | só o extrator grava fatos
              +----------------------+--------------------+
              |  Extração em camadas (interface única)    |
              |  1 sintática (tree-sitter)                |
              |  2 semântica opcional (Roslyn, SCIP, TS)  |
              |  3 projeto e configuração (.csproj, IaC)  |
              |  4 git (commits, autoria sob política)    |
              +----------------------^--------------------+
                                     |
                         repositório (somente leitura)
```

Adaptadores opcionais, atrás de portas, desligados por padrão: **importador Graphify** (entra como extrator da camada 2, origem
`graphify`, confiança inferida) e **repositório Neo4j** (espelho de leitura para o modo servidor de equipe). Nenhum dos dois é
fonte de verdade.

## 4. Respostas às dez perguntas de arquitetura

1. **Como o código-fonte é analisado.** Rodada do `KnowledgeRefreshService` (já existe) entrega ao Python a lista de arquivos
   novos e alterados; cada extrator da linguagem produz nós e arestas com evidência. Arquivos de projeto (`.csproj`,
   `package.json`, `Dockerfile`, IaC) têm leitores próprios e determinísticos.
2. **Como as informações são extraídas.** Camada 1 por tree-sitter: declarações, herança, imports, chamadas **sintáticas**
   (nome chamado e escopo). Camada 2, quando o ambiente permite, **resolve** a chamada para o símbolo definido (Roslyn ou SCIP para
   C#, verificador do TypeScript) e promove a aresta de `inferida` para `resolvida`. Se o ambiente não permite (sem restore, sem
   build), a camada 1 continua respondendo e o limite fica declarado.
3. **Como as entidades são normalizadas.** Identidade estável por `(projeto, tipo, nome qualificado, arquivo de origem)`; renomear
   cria nó novo e uma aresta `renamed_from` quando o git acusa o movimento; nome qualificado é o do idioma (namespace .NET, caminho
   de pacote TS).
4. **Como os relacionamentos são construídos.** Cada aresta nasce de **um extrator, com evidência (arquivo, linhas, revisão)** e
   classe de confiança. Relações derivadas por regra (camada arquitetural, módulo por `.csproj`) nascem de leitores determinísticos.
   Relações de significado (mesma responsabilidade, regra de negócio) **só** nascem como candidato do Registro.
5. **Como o conhecimento é persistido.** Fatos no `index.sqlite` (esquema 6); significado no Registro; decisões imutáveis; nada
   novo fora disso.
6. **Como o grafo é consultado.** Operações nomeadas do módulo `analysis` sobre SQLite (travessia a N saltos por CTE recursiva,
   algoritmos em memória sobre a fatia pedida), expostas por `ai.knowledge.search.v1` (`graph.op`) como hoje. Texto livre de
   consulta nunca vai ao banco.
7. **Como os agentes consomem.** Sempre pelo `ContextEngine` e pelas ferramentas MCP; o agente recebe subgrafo com evidência e
   `blindSpots`, não acesso ao banco. Fluxos de agentes (LangGraph) existem para tarefas que exigem várias etapas: engenharia
   reversa, paridade, impacto de mudança grande.
8. **Como o mapa é apresentado.** A tela pede ao motor um foco (nó, módulo, comparação) e recebe subgrafo e camadas (documento 7).
9. **Como ocorre a atualização incremental.** Seção 5.
10. **Como o conhecimento é compartilhado via MCP.** Documento 8; leitura sempre com `graphRevision`, evidência e limites; escrita só
    de candidato.

## 5. Atualização contínua **[R]**

O que já existe cobre o grosso (hash, caminho rápido pelo git, segundo plano, estado do índice). Acrescenta-se:

- **Revisão do grafo** (`graph_revision`): identificador de `HEAD` mais um hash do **conjunto de extratores e versões**. Mudou o
  extrator de uma linguagem, **só os arquivos daquela linguagem** são reextraídos (hoje, mudar `SCHEMA_VERSION` apaga tudo).
- **Dono da aresta é o arquivo de origem.** Reindexar o arquivo apaga e regrava as arestas dele (já é assim); o que apontava para
  um arquivo removido vira `dangling` e some do resultado, com contagem em `index_meta` e limpeza na rodada seguinte, em vez de
  ficar sem alvo.
- **Eventos de aresta** (`edge_events`: adicionada ou removida na revisão R) com retenção limitada, para responder "o que mudou na
  arquitetura entre duas revisões" sem guardar fotografias inteiras (decisão aberta, documento 4, seção 6).
- **Análise de Pull Request**: ao abrir ou atualizar um PR, o diff vira conjunto de nós alterados e o motor calcula o impacto
  (documento 6) e o anexa à revisão; hoje a revisão só tem `<callers>` de 1 salto.
- **Reconciliação**: tarefa periódica que reextrai uma amostra de arquivos do zero e compara com o gravado (consistência medida,
  seção 6 do documento 4); divergência acima do limite dispara reconstrução completa da linguagem.
- **Observador de arquivos**: opcional, só enquanto o projeto está aberto na tela; o caminho rápido pelo git continua sendo o
  mecanismo de base.
- **Cache e invalidação**: a análise pesada (comunidades, centralidade) é calculada por revisão e guardada com a revisão; revisão
  nova invalida. Feito na entrega 4.4 para `reach` e `attention` (`analysis_results`, documento 4, seção 6), com uma correção ao
  desenho: a revisão só abre quando uma aresta muda, então o `sync` apaga o cache a qualquer gravação.
- **Processamento assíncrono**: segue o modelo atual (`StartDetached`, orçamento de 30 minutos, estado visível). A camada 2
  (semântica) roda em **segundo plano e depois da camada 1**, para nunca atrasar o primeiro índice.

## 6. Limites de projeto (evitar excesso de complexidade)

- Uma base, um esquema, uma linguagem de acesso (SQL) para fatos.
- Nenhuma tecnologia nova de servidor. As dependências novas são bibliotecas locais (tree-sitter e gramáticas), passam por
  inventário de licenças e pelo teto de pacotes (`PACKAGES_BUDGET`, hoje 30 MiB; as gramáticas precisam caber ou virar download
  sob demanda, no molde do que foi especificado para o canal vetorial).
- Clean Architecture: o domínio (nó, aresta, evidência, revisão) não conhece SQLite nem tree-sitter; o motor C# fala com o Python por
  contrato versionado como hoje; o repositório de grafo é uma porta com um adaptador SQLite.
- Funcionalidades já consolidadas (índice, busca, `ContextEngine`, Registro, mapa atual) **continuam funcionando durante toda a
  migração**: o esquema 6 convive com a tabela `edges` até a tela e as ferramentas migrarem (fase 3).
