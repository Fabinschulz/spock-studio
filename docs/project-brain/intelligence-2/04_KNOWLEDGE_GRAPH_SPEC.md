# 4. Knowledge Graph Specification

> Data: 2026-12-19. Proposta; nada implementado. Convenções no [README](README.md). Arquitetura no [documento 3](03_TARGET_ARCHITECTURE.md).

## 1. Regras do modelo

1. **O grafo não é um repositório indiscriminado.** Só entra nó ou aresta que (a) um extrator ou leitor determinístico produz com
   evidência, ou (b) uma pessoa aprovou no Registro. Opinião de modelo sem evidência é **candidato**, fica fora do grafo e fora do
   contexto (regra já vigente, DD-PB-2).
2. **Toda aresta carrega origem, evidência, confiança e revisão.** Sem isso não é gravada.
3. **Conteúdo de arquivo não entra no grafo.** Entram caminhos, nomes, posições e contagens; trechos continuam no canal de texto.
4. **Fato e significado têm classes de confiança diferentes e nunca se misturam em uma nota única.** Não há número de confiança
   (decisão já tomada para o Registro e para o mapa: `BRAIN_3D.md` §11); há uma **classe**.

## 2. Classes de confiança

Reaproveita o princípio de `proof` do mapa e dos rótulos de confiança que o Graphify usa, com semântica própria:

| Classe | Significado | Quem produz | Pode alimentar decisão automática? |
| --- | --- | --- | --- |
| `resolved` | símbolo de origem e de destino resolvidos por análise semântica | Roslyn, SCIP, verificador do TS | sim (impacto "certo") |
| `extracted` | explícito na sintaxe (import, herança declarada, `ProjectReference`) | tree-sitter, leitores de projeto | sim |
| `inferred` | deduzido por convenção ou heurística (nome, escopo, teste por convenção) | extrator, regra | só como "provável" |
| `ambiguous` | mais de um destino possível; todos gravados, nenhum afirmado | resolução | não; vira ponto cego no impacto |
| `declared` | afirmado por documento ou configuração do projeto (ADR, README, OpenAPI) | leitor de documento | como alegação a conferir contra o código |
| `approved` | afirmação aprovada por pessoa | Registro | sim, enquanto a âncora estiver `fresh` |
| `broken` | relação esperada que o código contradiz (violação, âncora ausente) | análise | alerta |

## 3. Nós

Toda entidade tem: `id` estável, `kind`, `name`, `qualified_name`, `file` (quando houver), `span` (linhas), `module_id`,
`language`, `first_revision`, `last_revision`, `status` (`live`, `removed`). Colunas "Fonte" indicam como nasce: **E** extrator
sintático ou semântico, **P** leitor de projeto ou configuração, **R** regra sobre fatos, **A** só por aprovação humana.

| Camada | Nós | Fonte | Observação |
| --- | --- | --- | --- |
| Estrutural | `solution`, `project` (.csproj, pacote), `module`, `namespace`, `package`, `folder`, `file` | P, E | módulo passa a vir de `.csproj`, `package.json` e workspaces, com a pasta de primeiro nível como último recurso |
| Estrutural | `class`, `interface`, `struct`, `enum`, `method`, `property`, `function`, `component` | E | nível 1 por declaração; `resolved` quando a camada 2 existir |
| Arquitetural | `layer`, `controller`, `endpoint`, `handler`, `repository`, `application_service`, `event`, `command`, `query` | R | por convenção e por herança ou atributo (por exemplo `[ApiController]`, `IRequestHandler<>`), com a regra citada |
| Arquitetural | `bounded_context`, `aggregate`, `entity`, `value_object`, `domain_service`, `pattern` | A (candidato por R) | **nunca automático**: o extrator sugere, a pessoa aprova; evita rótulos DDD inventados |
| Dependência | `package_dependency` (npm, NuGet, pip), `framework`, `database`, `external_api`, `queue`, `cloud_service`, `integration` | P, E | de manifestos, de `appsettings`, de IaC já lida pelo Spock, de clientes HTTP e SDKs identificáveis; segredo nunca é lido |
| Comportamental | `entry_point` (rota, job, consumidor, comando), `flow` (travessia a partir de um ponto de entrada), `business_rule`, `capability` | R, A | `flow` é **derivado** (consulta guardada), `business_rule` e `capability` são aprovados |
| Qualidade | `smell`, `violation`, `debt_item`, `risk`, `coverage_gap`, `outdated_dependency` | R | cada um aponta para o nó e para a regra que o gerou; não é "nota" |
| Inteligência | `decision`, `knowledge_entry`, `evidence_ref`, `lesson`, `recommendation` | A | já existem no Registro, decisões e biblioteca; o grafo guarda a **âncora**, não o texto |

## 4. Relações

| Relação | De → Para | Confiança típica | Substitui hoje |
| --- | --- | --- | --- |
| `contains` | pasta, projeto, módulo, arquivo, tipo → filho | extracted | `contains` do mapa |
| `imports` | arquivo → arquivo ou pacote | extracted | `imports` |
| `references_project` | projeto → projeto | extracted | (análise .NET) |
| `depends_on_package` | projeto → pacote | extracted | novo |
| `inherits`, `implements` | tipo → tipo | extracted ou resolved | `uses` hoje |
| `calls` | método, função → método, função | resolved, inferred, ambiguous | novo |
| `instantiates`, `reads_type` | método → tipo | resolved, inferred | parte de `uses` |
| `registered_as` | tipo → serviço (DI) | extracted | novo (cobre injeção por registro explícito) |
| `exposes` | controlador, método → endpoint | extracted | novo |
| `calls_external` | método → API, fila, banco, serviço | inferred ou extracted | novo |
| `reads_table`, `writes_table` | método, repositório → tabela | inferred | novo |
| `publishes`, `consumes` | método → evento ou mensagem | extracted ou inferred | novo |
| `tests` | teste → alvo | extracted (referência) ou inferred (convenção) | `tests` |
| `touches` | commit → arquivo | extracted | `touches` |
| `violates` | nó → regra de arquitetura | broken | `violates` |
| `anchors` | conhecimento ou decisão → nó | approved | `anchors` (hoje arquivo) |
| `supersedes`, `conflicts_with` | conhecimento → conhecimento | approved | Registro |
| `equivalent_to` | nó legado → nó moderno | ver documento 5 | novo; **só no espaço de comparação** |
| `renamed_from` | nó → nó anterior | extracted | novo |

## 5. Atributos obrigatórios de uma aresta

```
id            texto estável (hash de tipo + origem + destino + extrator)
kind          relação (tabela acima)
source_id     nó de origem
target_id     nó de destino (nulo se ambígua; ver edge_candidates)
confidence    resolved | extracted | inferred | ambiguous | declared | approved | broken
extractor     nome e versão (ex.: ts-syntax@1.4, csharp-roslyn@0.2)
evidence      [{file, start_line, end_line, snippet_hash}]   (sem o trecho)
first_revision, last_revision    revisões do grafo em que existiu
weight        contagem de ocorrências (ex.: chamadas), nunca "importância"
```

Evidência guarda **posição e hash do trecho**, não o trecho: a tela e o MCP leem as linhas do disco no momento da consulta (como
`spock_impact` já faz) e marcam `stale` se o hash do arquivo mudou.

### Esquema 6 (esboço, tabelas novas ao lado de `edges`)

```sql
CREATE TABLE nodes (
  id TEXT PRIMARY KEY, kind TEXT NOT NULL, qualified_name TEXT NOT NULL,
  file TEXT, start_line INT, end_line INT, module_id TEXT, language TEXT,
  first_revision INT NOT NULL, last_revision INT NOT NULL, status TEXT NOT NULL DEFAULT 'live'
);
CREATE TABLE graph_edges (
  id TEXT PRIMARY KEY, kind TEXT NOT NULL, source_id TEXT NOT NULL, target_id TEXT,
  confidence TEXT NOT NULL, extractor TEXT NOT NULL, weight INT NOT NULL DEFAULT 1,
  first_revision INT NOT NULL, last_revision INT NOT NULL, owner_file TEXT NOT NULL
);
CREATE TABLE edge_evidence (edge_id TEXT NOT NULL, file TEXT NOT NULL, start_line INT, end_line INT, snippet_hash TEXT);
CREATE TABLE edge_candidates (edge_id TEXT NOT NULL, candidate_id TEXT NOT NULL, reason TEXT); -- para ambiguous
CREATE TABLE graph_revisions (revision INTEGER PRIMARY KEY, head TEXT, extractors_hash TEXT, created_at TEXT, nodes INT, edges INT);
CREATE TABLE edge_events (revision INT NOT NULL, edge_id TEXT NOT NULL, event TEXT NOT NULL); -- added | removed
CREATE INDEX ge_source ON graph_edges(source_id, kind);
CREATE INDEX ge_target ON graph_edges(target_id, kind);
CREATE INDEX ge_owner  ON graph_edges(owner_file);
```

`owner_file` torna a atualização incremental trivial (apagar e regravar tudo o que o arquivo possui). A tabela `edges` atual
permanece durante a migração e é populada a partir de `graph_edges` por visão, até a tela e o MCP trocarem de leitura.

## 6. Versionamento do conhecimento

- **Revisão do grafo**: número crescente por projeto, ligado a `HEAD` e ao hash do conjunto de extratores (documento 3, seção 5).
- **Linha do tempo**: `edge_events` com retenção limitada (hipótese: últimas 200 revisões, resumo mensal depois dela). Responde
  "o que mudou na arquitetura entre R1 e R2" e alimenta a vista de Evolução arquitetural. A decisão anterior (`DD-B3D-11`)
  recomendou **não** gravar fotografias inteiras; este modelo guarda só diferenças. **Decisão do dono (DD-PBI-4).**
- **Conhecimento obsoleto**: aresta cujo arquivo de origem mudou depois da gravação sai marcada (`staleVia`, já existe); âncora
  de conhecimento aprovado com hash diferente vira `stale` ou `anchor_missing` (já existe). O que não for reextraído na rodada
  seguinte é removido.
- **Reprocessamento completo**: por linguagem, quando a versão do extrator muda ou a reconciliação acusa divergência.

## 7. Consultas que o modelo precisa responder

```sql
-- Quem é afetado (reverso) até 4 saltos, parando em ambiguidade:
WITH RECURSIVE r(id, depth, path_conf) AS (
  SELECT :seed, 0, 'resolved'
  UNION
  SELECT e.source_id, r.depth + 1, weakest(r.path_conf, e.confidence)
  FROM graph_edges e JOIN r ON e.target_id = r.id
  WHERE r.depth < :max_depth AND e.kind IN ('calls','uses','imports','inherits','implements','instantiates')
    AND e.confidence <> 'ambiguous'
) SELECT id, MIN(depth), path_conf FROM r GROUP BY id;
```

`weakest` é função registrada que devolve a menor confiança do caminho (a mesma ideia do "elo mais fraco" do Graphify). Ciclos
(Tarjan), centralidade (PageRank e betweenness aproximado) e comunidades (Leiden) rodam em memória sobre a fatia (módulo ou
projeto) em `knowledge/analysis/`.

## 8. Métricas de qualidade do conhecimento

Medidas por revisão, publicadas no painel de saúde (documento 7) e usadas como portão de CI nos gabaritos:

| Métrica | Definição | Meta inicial (hipótese, a confirmar na fase 2) |
| --- | --- | --- |
| Precisão e recall por relação e linguagem | contra gabarito regerado, separado por classe de confiança | `resolved` e `extracted`: precisão >= 0,98; `inferred`: relatada, sem meta |
| Recall do impacto | contra o conjunto real de arquivos alterados em PRs passados (documento 6, seção 7) | a medir antes de fixar |
| Cobertura de linguagem | arquivos em linguagem com extrator / arquivos do projeto | relatada (hoje há "sem extrator" na tela) |
| Frescor | arestas cujo arquivo de origem tem hash atual / total | >= 99% depois de uma rodada |
| Tempo até refletir uma mudança | commit ou gravação até a revisão do grafo, p95 | caminho rápido atual como referência |
| Taxa de ambiguidade | arestas `ambiguous` / arestas de chamada | relatada por linguagem |
| Consistência | divergência da amostra de reextração contra o gravado | 0 em `extracted`; limite fixado na fase 2 |
| Fundamentação das respostas | afirmações do assistente com evidência rastreável / total, em auditoria por amostragem | 100% das afirmações de fato |
| Concordância de paridade | acordo entre o casamento automático e a revisão humana (kappa) | a medir na fase 5 |

## 9. Riscos do modelo

- **Falsos positivos** em `inferred` (token que parece tipo, convenção de nome): por isso entram como "provável" e nunca em gate.
- **Falsos negativos** estruturais (reflexão, injeção por varredura, configuração por string): por isso toda resposta traz
  `blindSpots`, e a camada 2 é opcional mas **medida**: o ganho dela sobre a 1 é uma métrica da fase 2.
- **Explosão de arestas** de chamada em projeto denso: tetos por arquivo com **sinal** de corte (hoje 400 arestas cortam em silêncio,
  o que deve virar contagem exposta), e consulta sempre por fatia.
- **Dependência de gramática**: cada linguagem nova é um extrator com versão, gabarito e custo de manutenção; entra uma por vez.
