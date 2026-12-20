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

### Desenho da entrega 3.5: chave bruta na aresta, ligação na consulta

> Decisão técnica de 2026-12-20, dentro das DD-PBI-1 e 2 já tomadas. Não depende de decisão do dono.

**O problema.** Hoje a aresta guarda uma chave que o arquivo procura (`cs:Pedido`, `py:a.b`, `path:src/a`, `jvm:p.T`, `name:x`), e a
ligação com o arquivo que a oferece é feita na consulta, pelo conjunto de `provides` do projeto inteiro (`graph._choose`). O
esboço acima fala em `source_id` e `target_id` de nós, mas o destino de `cs:Pedido` depende de **outros** arquivos e do
namespace à vista de quem pergunta.

**Alternativas.**

1. *Resolver na gravação* (`target_id` preenchido). Quando `Pedido.cs` muda, toda aresta de outro arquivo que procurava `cs:Pedido`
   fica velha, e corrigi-la exige regravar linhas que **não são** do arquivo reindexado. Quebra a regra "reindexar um arquivo
   refaz só as linhas dele" e cria dependência de ordem (o arquivo novo só é ligado se o destino já tiver sido indexado).
2. *Resolver depois de cada sincronização, para o projeto inteiro.* Mantém as linhas locais, mas cada gravação passa a custar
   O(projeto) e a ligação deixa de ser incremental.
3. **Guardar a chave bruta e resolver na consulta (escolhida).** É o que o índice já faz, só que agora com a aresta e os nós
   modelados como no esquema 6. Nenhuma linha de um arquivo depende de outro arquivo, então a regra do `owner_file` vale sem exceção.

**O que a 3.5 grava, por arquivo (`owner_file`), no mesmo passo e na mesma transação que `edges`.**

| Tabela | Linhas | Observação |
| --- | --- | --- |
| `nodes` | um nó `file` por documento; um nó `symbol` por tipo que o arquivo declara (`provides` com prefixo registrado em `SYMBOL_PREFIXES`: hoje `cs` e `jvm`) | o id é determinístico (`file:<caminho>`, `symbol:<caminho>#<chave>@<escopo>`): nenhuma gravação consulta outro arquivo, e uma aresta continua válida por valor quando o arquivo de destino é reindexado |
| `graph_edges` | uma por `(tipo, chave bruta)` do arquivo, com `weight` igual às repetições | `target_key` é a chave bruta e é a fonte da visão de compatibilidade; `target_id` fica **nulo** nas arestas por chave, e preenchido (`file:<caminho>`, sem consulta) nas arestas cujo alvo já é um caminho (`touches`, `violates`, `changes`, `anchors`, `includes`) |
| `edge_evidence` | nenhuma na 3.5 | a tabela existe e é apagada junto com a aresta; a evidência real é a 3.6 |
| `edge_candidates` | **não é criada** | a ambiguidade só existe depois da ligação, que continua na consulta; a tabela nasce na entrega que persistir a ligação |

Alguns detalhes que mudam em relação ao esboço, todos decididos por medida (primeira versão: chave primária `id` em tabela
`WITHOUT ROWID`, com `ge_source`, `ge_owner` e `ge_key`; o JOIN de `graph_edges` com `provides` saiu 3 vezes mais lento que o de
`edges`, porque o resumo do id espalha as linhas de um mesmo arquivo pela árvore):

- `graph_edges` ganha a coluna `target_key` e a chave primária passa a ser `(owner_file, id)`, em tabela `WITHOUT ROWID`: as linhas de
  um arquivo ficam juntas, como em `edges`, o JOIN volta ao tempo de `edges` e `ge_owner` deixa de existir (a chave primária o faz).
  O `id` continua único (o resumo inclui o `source_id`); uma busca só por `id` vai pedir um índice na entrega que precisar dela (3.7).
- `ge_source` **não é criada na 3.5**: todo `source_id` é o nó de arquivo do `owner_file`, e a chave primária já o atende. Ela entra na
  entrega que gravar origens por símbolo (`CREATE INDEX IF NOT EXISTS` no esquema, sem reconstruir o índice).
- `ge_target` é parcial (`WHERE target_id IS NOT NULL`), porque quase toda aresta é por chave e não tem destino ligado; entra
  `ge_key(target_key, kind)`, o substituto do atual `edges_target`, sem o qual a consulta de quem depende de uma chave perde o índice
  quando o leitor trocar de tabela; `ge_repeated` é parcial (`WHERE weight > 1`) e só serve à visão de compatibilidade.
- `nodes` é `WITHOUT ROWID` com `nodes_file` para apagar por arquivo.
- O id da aresta é um resumo curto (`kind`, `source_id`, `target_key`, extrator) e o `weight` conta as repetições do mesmo trio
  no arquivo (listas de `touches` e de links não são deduplicadas na origem).

**Provisório até a 3.6.** `confidence` é sempre `extracted`, `extractor` é `provisional@0` e `first_revision` e `last_revision`
são `0` (ainda não existe revisão do grafo, que é a 3.7). Os três valores moram em constantes únicas de `knowledge/graph_rows.py`
e **não afirmam nada**: a classe `inferred` das arestas `tests` por nome e a `declared` dos links do motor só entram com a 3.6.

**Visão de compatibilidade.** `edges_compat` reproduz `edges` (`source`, `kind`, `target`) a partir de `graph_edges`, repetindo
cada linha `weight` vezes (um ramo para o peso 1 e outro, pequeno, para os repetidos, para o índice valer nos dois); `source` é o
`owner_file` (na 3.5 todo `source_id` é o nó de arquivo dono). Os leitores continuam lendo `edges`; a visão só prova a equivalência,
e a entrega 3.9 troca a leitura e retira a tabela. Os custos medidos estão na descrição do PR da 3.5 e na seção 10 deste documento.

**Cobertura das chaves.**

| Prefixo | Aresta (`target_key`) | Nó | Ligação (continua em `graph._choose`) |
| --- | --- | --- | --- |
| `path:` | guardada bruta | só o nó de arquivo | por chave |
| `py:` | guardada bruta | só o nó de arquivo | por chave e raiz mais próxima |
| `cs:` | guardada bruta | nó `symbol` por tipo declarado | por chave e namespace à vista (`scopes`) |
| `jvm:` | guardada bruta | nó `symbol` por tipo declarado | por chave |
| `name:` | guardada bruta | só o nó de arquivo | por chave, só vale com import ou uso junto |
| prefixo novo (Dart, entrega 3.2) | guardada bruta, **sem registro**: a coluna é texto livre | só o nó de arquivo, até registrar o prefixo em `SYMBOL_PREFIXES` | regra nova em `graph._choose`, como hoje |

Quem acrescentar um prefixo (a 3.2) precisa de uma coisa só para a aresta funcionar na 3.5: emitir as linhas em `provides` e
`edges` como já faz. Registrar o prefixo em `SYMBOL_PREFIXES` é opcional e só serve para ele aparecer como nó de símbolo.
`tests/test_graph_rows.py` prova isso com um prefixo que nenhum extrator emite.

### Desenho da entrega 3.3: alias de TypeScript lido do tsconfig, ligado na consulta

> Decisão técnica de 2026-12-20, no mesmo desenho da 3.5 e da camada de Dart (3.2). Não depende de decisão do dono.

**O problema.** `@/lib/x` só resolve com o `tsconfig.json` (ou `jsconfig.json`): `paths`, `baseUrl`, `extends`. Cada arquivo é extraído
sozinho, então o `.ts` não tem como ler a configuração, e a regra antiga (`@/` e `~/` contra a pasta `src` acima de quem importa)
descartava em silêncio o import de um arquivo em `tests/`, ao lado de `src/`: 59 imports perdidos no frontend real da fase 2.

**Decisão.** Resolver na consulta, como o `package:` de Dart:

| Peça | O que faz |
| --- | --- |
| extrator léxico (versão 2) | todo import que não é relativo vira a aresta `ts:<texto escrito>`; a regra `@/` saiu daqui |
| camada `tsconfig` (`extract/tsconfig.py`, versão 1) | o `tsconfig.json` indexado oferece `tsconfig:file`, `tsconfig:base`, `tsconfig:paths:<padrão>` e `tsconfig:extends` (o JSON continua oferecendo o próprio caminho) |
| `knowledge/tsalias.py`, chamado por `graph._outgoing` | do `ts:<texto>` às chaves `path:` candidatas, pelo tsconfig mais próximo; vale a primeira chave que algum arquivo oferece |
| `graph._incoming`, `_incoming_cut` e `_cut` | o caminho inverso: do arquivo aos textos de import que o levariam até ele, só como candidatos que a ligação normal confirma |

**Regras** (as do compilador, no que se prova sem rodá-lo): tsconfig da pasta mais próxima; `extends` relativo seguido; `paths`
do filho substitui o do pai; alvos contra o `baseUrl` final ou a pasta de quem declarou; padrão de maior prefixo; alvos na ordem; depois
o `baseUrl`; só vale alvo que existe no índice. Sem `baseUrl` nem padrão, `lodash` é o pacote npm mesmo havendo uma pasta `lodash`. A regra
antiga de `src` continua para quem não tem tsconfig, ou cujo tsconfig não tem padrão que case (se um padrão casou, vale o tsconfig).

**Custo e limites.** Uma aresta a mais por pacote importado (`ts:react`), dentro do corte de `MAX_EDGES`; as arestas de pacote ficam sem destino
e não aparecem em nenhum resultado. Fora do que a 3.3 resolve: `references` de projeto, `rootDirs`, `exports` de `package.json` e
workspaces (a 3.8 trata o módulo), `extends` de pacote, e o alias de bundler que não está no tsconfig (Vite `resolve.alias`).
`knowledge/surface.py` ainda tem a própria resolução de `@/`, sem tsconfig.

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

## 10. Custo medido do esquema 6 (entrega 3.5)

> Medido em 2026-12-20, no repositório do Spock na revisão `b5af9087` (5.248 arquivos de texto, as mesmas fontes que o motor envia),
> em rodadas de três execuções, intercaladas entre o código anterior (quatro rodadas) e o desenho final desta entrega (duas), numa máquina Windows local. Medianas.
> Nada aqui é meta: é o custo de gravar o esquema 6 ao lado do 5 sem que nenhum leitor o leia.

| Medida | Antes (esquema 5) | Depois (esquema 6 ao lado do 5) | Diferença |
| --- | --- | --- | --- |
| Tamanho de `index.sqlite` | 176,9 MB | 198,6 MB | +21,7 MB (+12,3%) |
| Linhas novas | 0 | `nodes` 9.062 (5.248 de arquivo e 3.814 de símbolo), `graph_edges` 48.596 (igual a `edges`), `edge_evidence` 0 | |
| Sincronização inteira de um índice novo | 10,3 s (9,2 a 10,4) | 10,6 s (10,6 a 10,7) | +0,3 s, dentro da variação |
| Sincronização sem mudança | 0,05 s | 0,05 s | nenhuma |
| Sincronização de 132 arquivos alterados | 8,0 s (7,4 a 8,6) | 7,5 s | nenhuma mensurável |
| `graph.related` de 300 arquivos, numa chamada | 17 ms | 16 ms | nenhuma |
| `graph.related` de um arquivo (abre a sessão) | 1,5 ms | 1,9 ms | +0,3 ms |
| `graph.neighbors` de um arquivo | 3,6 ms | 3,7 ms | nenhuma |

Onde estão os 21,7 MB: `graph_edges` 11,4 MB, `ge_key` 6,2 MB, `nodes` 2,5 MB, `nodes_file` 1,6 MB. O `+0,3 ms` por sessão é o script do
esquema (`CREATE ... IF NOT EXISTS`), que roda a cada abertura e ganhou uma dezena de instruções.

**O risco "regressão de desempenho no JOIN de arestas" (documento 9, fase 3), medido com as consultas que os leitores fazem hoje
reescritas para a tabela nova** (lote de 300 arquivos; vinte chaves por consulta; melhor de sete execuções):

| Consulta | `edges` (hoje) | `graph_edges` | `edges_compat` (visão) |
| --- | --- | --- | --- |
| Arestas de 300 arquivos ligadas a `provides` (`_outgoing`) | 7,2 a 7,8 ms | 6,8 ms | 9,1 ms |
| Quem procura vinte chaves (`_incoming`) | 3,7 a 4,3 ms | 1,9 ms | 7,2 ms |

**Declaração da regressão.** Na forma final não há regressão no JOIN: a tabela nova responde no mesmo tempo ou melhor. A primeira
versão do desenho (chave primária só no `id`, `ge_owner`, `ge_source`) **tinha**: 3,3 vezes mais lento no JOIN de saída (25 ms contra
7,5 ms) e 2,2 vezes na busca por chave (8,8 contra 4,0 ms), porque o resumo do id espalha as linhas de um arquivo; foi isso que levou
à chave primária `(owner_file, id)`. A visão custa mais (25% e 80%): serve para provar a equivalência, e a 3.9 deve ler `graph_edges`
direto. O que **não** foi medido: máquina de disco lento, projeto de 10.000 arquivos densos com o esquema 6 gravado, e a leitura por
`target_id`, que só existirá quando a ligação deixar de ser feita na consulta.
