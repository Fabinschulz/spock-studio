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
| Estrutural | `solution`, `project` (.csproj, pacote), `module`, `namespace`, `package`, `folder`, `file` | P, E | módulo vem de `.csproj`, `package.json` e workspaces, com a pasta de primeiro nível como último recurso (entrega 3.8, ver o desenho abaixo) |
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
id            texto estável (hash de tipo + origem + destino; o extrator fica fora, ver a entrega 3.6)
kind          relação (tabela acima)
source_id     nó de origem
target_id     nó de destino (nulo se ambígua; ver edge_candidates)
confidence    resolved | extracted | inferred | ambiguous | declared | approved | broken
extractor     nome e versão (ex.: ts-syntax@1.4, csharp-roslyn@0.2); com mais de uma camada, os nomes em ordem alfabética unidos por `+`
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
| `edge_evidence` | nenhuma na 3.5; a 3.6 passa a gravar (próxima subseção) | a tabela existe e é apagada junto com a aresta |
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

**Provisório na 3.5, substituído na 3.6.** Na 3.5 `confidence` era sempre `extracted` e `extractor` era `provisional@0`, valores que
não afirmavam nada. A 3.6 troca os dois por valores reais (subseção seguinte). `first_revision` e `last_revision` eram `0` (ainda
não existia revisão do grafo): a 3.7 os preenche (seção 6).

**Visão de compatibilidade.** `edges_compat` reproduz `edges` (`source`, `kind`, `target`) a partir de `graph_edges`, repetindo
cada linha `weight` vezes (um ramo para o peso 1 e outro, pequeno, para os repetidos, para o índice valer nos dois); `source` é o
`owner_file` (na 3.5 todo `source_id` é o nó de arquivo dono). Os leitores liam `edges` e a visão só provava a equivalência; a 3.9
trocou a leitura (parte 1) e o esquema 11 retirou a tabela e a visão (subseção "Follow-ups da 3.9", na seção 6). Os custos medidos
estão na descrição do PR da 3.5 e na seção 10 deste documento.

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

### Entrega 3.6: extrator, confiança e evidência reais

> Decisão técnica de 2026-12-20, dentro das DD-PBI-1 e 2. `SCHEMA_VERSION` 7 (o motor C# acompanha em `IndexSchema`): um índice de
> versão 6 tem as linhas provisórias da 3.5 e é reconstruído.

**Extrator.** `knowledge.extract.extract` anota, para cada aresta, as camadas que a produziram (`Relations.origins`, com o
`nome@versão` de `describe()`), e `graph_edges.extractor` guarda isso. Quando duas camadas produzem a **mesma** aresta, ela continua
sendo uma só (um `id`, um `weight`) e o campo lista as duas origens em ordem alfabética, como `dart@1+lexical@2`: não depende da ordem de
`LAYERS`, que é só a ordem em que as camadas rodam. A posição da evidência é, nesse caso, a mais acima das duas. As arestas por caminho
(`touches` e os links) não vêm de camada: o extrator delas é `engine-links@1` (os documentos que o motor monta). Uma `Relations`
montada à mão, que não passou por `extract`, sai `unattributed@0`. O `id` da aresta **deixou de incluir o extrator**: a unidade é
`(tipo, origem, chave)`, e subir a versão de um extrator não pode fazer a linha do tempo da 3.7 contar todas as arestas dele como
removidas e acrescentadas. Para "o que um extrator produziu" a 3.7 e a 3.9 leem a coluna (`extractor LIKE '%nome@%'`), que não é
indexada por não haver leitor ainda.

**Classe de confiança na gravação.** Por tipo de aresta (`graph_rows.CONFIDENCE_BY_KIND`), porque a classe diz quão explícita a relação é
no texto, e isso é do tipo. Um tipo não registrado sai `inferred`, a afirmação mais fraca que um extrator pode fazer.

| Tipo | Classe | Por quê |
| --- | --- | --- |
| `imports` | `extracted` | a sintaxe escreve o caminho ou o pacote (TS, JS, Python, Java, Kotlin, Dart) |
| `uses` | `inferred` | o tipo citado por nome em C#, com o namespace à vista: um nome em maiúscula parece um tipo, e quem liga é a consulta. Vale também para `using static`, para não haver duas classes na mesma chave |
| `tests` | `inferred` | convenção de nome do arquivo de teste |
| `touches` | `extracted` | o commit lista os arquivos que mudou |
| `violates` | `broken` | a análise de arquitetura diz que o código contradiz a regra |
| `changes`, `includes` | `declared` | o pull request e a execução afirmam; o índice não confere o diff |
| `anchors` | `declared` | `approved` exige saber que uma pessoa aprovou, e o índice só vê o documento que aponta para o arquivo |

**O que não é gravado e fica para a consulta (entrega 3.9).** `resolved` é de análise semântica (Roslyn, SCIP, verificador do TS): ligar
um nome ao único arquivo que o oferece não é resolver, então a ligação por texto **não** promove uma aresta a `resolved`. `ambiguous`,
sim, pode ser marcada sem custo na consulta: `graph._outgoing` já calcula `chosen`, os candidatos de cada `(origem, chave)`; quando
`len(chosen) > 1`, a aresta lida sai `ambiguous` (todos os candidatos, nenhum afirmado) e, com um só, mantém a classe gravada. Isso
toca a leitura, que a 3.9 troca e que a 3.3 altera em paralelo (alias do TypeScript), então **não entra na 3.6**: hoje a consulta
devolve todos os candidatos como se fossem certos, e continua assim até a 3.9. `edge_candidates` nasce junto. Não há nota numérica.

**Evidência (`edge_evidence`).** Uma linha por aresta cuja posição o extrator conhece: `file` (sempre o `owner_file`), `start_line`,
`end_line` e `snippet_hash`. **Aresta sem linha quer dizer posição desconhecida**, nunca posição inventada, e nesse caso não há linha
na tabela (o arquivo é o próprio `owner_file`). Havendo repetição da mesma aresta no arquivo, vale a ocorrência mais acima (o `weight`
conta as outras).

| Aresta | O que a posição cobre |
| --- | --- |
| `imports` de TS e JS | a linha da string do especificador (`from './b'`, `import './b'`, `require('./b')`); um import de várias linhas cita a do `from` |
| `imports` de Python | da primeira à última linha do `import` ou do `from ... import (...)`, inclusive o que está dentro de função |
| `imports` de Java e Kotlin | a linha do `import` |
| `imports` de Dart | a linha da URI de `import`, `export` (inclusive a condicional) e `part`; `part of nome` não tem linha |
| `uses` de C# | a primeira linha em que o tipo aparece solto no código (fora de comentário, string, `using` e `namespace`); o tipo que só aparece qualificado (`Pasta.Tipo.Membro`) cita a primeira ocorrência qualificada; `using static A.B.Tipo` cita a linha do `using` quando ela vem antes |
| `tests` por convenção, `touches`, links do motor | sem linha: a relação não está em um trecho do arquivo |

O `snippet_hash` é o `blake2b` de 8 bytes (16 caracteres hexadecimais) das linhas `start_line` a `end_line`, unidas por `\n`, com o `\r`
final de cada uma removido (`graph_rows.text_lines` e `graph_rows.snippet_hash`: quem lê o disco usa as mesmas duas funções). O trecho
não é gravado. O texto é o que o índice recebeu, que só difere do arquivo em Markdown (a linha `technologies:` do frontmatter sai, com as
linhas preservadas), e Markdown não tem aresta com posição.

**Obsolescência.** Nada disto é lido ainda. Como a 3.9 deve usar: o `documents.content_hash` diz se o arquivo mudou (é o que
`staleVia` já usa para a busca); só para as arestas de um arquivo que mudou, a leitura relê do disco as linhas `start_line` a
`end_line`, calcula o `snippet_hash` com as funções acima e compara. Igual, a aresta continua `fresh` (o arquivo mudou em outro ponto);
diferente, ou com as linhas fora do arquivo, é `stale`; sem evidência, é `stale` sempre que o arquivo mudou. O teste
`test_graph_evidence.py` prova que o hash do índice é o do disco, inclusive com fim de linha do Windows.

## 6. Versionamento do conhecimento

- **Revisão do grafo**: número crescente por projeto, ligado a `HEAD` e ao hash do conjunto de extratores (documento 3, seção 5).
- **Linha do tempo**: `edge_events` com retenção limitada (últimas 200 revisões, resumo mensal depois delas). Responde
  "o que mudou na arquitetura entre R1 e R2" e alimenta a vista de Evolução arquitetural. A decisão anterior (`DD-B3D-11`)
  recomendou **não** gravar fotografias inteiras; este modelo guarda só diferenças. **Decisão do dono (DD-PBI-4).** Desenho e limites
  na subseção seguinte (entrega 3.7).
- **Conhecimento obsoleto**: aresta cujo arquivo de origem mudou depois da gravação sai marcada (`staleVia`, já existe); âncora
  de conhecimento aprovado com hash diferente vira `stale` ou `anchor_missing` (já existe). O que não for reextraído na rodada
  seguinte é removido.
- **Reprocessamento completo**: por linguagem, quando a versão do extrator muda ou a reconciliação acusa divergência.

### Desenho da entrega 3.7: revisões do grafo e linha do tempo de arestas

> Decisão técnica de 2026-12-21, dentro da DD-PBI-4 e da DD-PBI-1 (o SQLite do Brain é a única fonte do grafo). `SCHEMA_VERSION` 8 (o
> motor C# acompanha em `IndexSchema`): um índice de versão 7 não tem as tabelas e é reconstruído, **e a linha do tempo recomeça na
> revisão 1**. O histórico não sobrevive a uma mudança de esquema; a reextração por linguagem da 3.9 existe justamente para que subir a
> versão de um extrator não precise apagar o índice (e, com ele, a linha do tempo).

| Tabela | Linhas |
| --- | --- |
| `graph_revisions(revision, head, extractors_hash, created_at, nodes, edges)` | uma por revisão, **nunca apagada**: custa dezenas de bytes, e é ela que dá o mês de um evento já resumido. `nodes` e `edges` contam o grafo depois da revisão (sem os commits) |
| `edge_events(revision, edge_id, event, kind, source_id, target_key)` | `added` ou `removed`, só as diferenças, e só das últimas 200 revisões |
| `edge_events_monthly(month, kind, added, removed)` | o que saiu da janela de detalhe: quantas arestas de cada tipo entraram e saíram em cada mês (`YYYY-MM`, UTC) |

**Desvio do esboço.** O esboço do `edge_events` tem só `(revision, edge_id, event)`. A aresta removida já não está em `graph_edges`, então
sem mais colunas não haveria como dizer a origem, o tipo e a chave do alvo do que saiu, nem agrupar o resumo mensal por tipo. O evento
carrega `kind`, `source_id` e `target_key` (a aresta tem três campos curtos; o tamanho está na seção 10).

**Quando nasce uma revisão.** Uma por `sync` que mudou o grafo, e nenhuma quando nada mudou: a sincronização sem mudança não grava
nada e custa o que custava. "Mudou" é uma só condição, avaliada por arquivo no momento em que as linhas dele são regravadas ou apagadas:
o conjunto de ids de aresta ou de ids de nó é diferente do que o arquivo tinha. Um arquivo editado que continua com as mesmas arestas
e os mesmos nós não muda o grafo; um arquivo novo (que sempre traz o nó de arquivo) muda, mesmo sem aresta. O primeiro arquivo que muda
abre a revisão e todos os outros do mesmo `sync` a dividem. A revisão é gravada no fim do `sync`, na mesma transação.

**Eventos.** Na regravação de um arquivo (`graph_rows.write`, que recebe o que o arquivo possuía antes de ser apagado) os ids antigos
são comparados com os novos: `added` para o que entrou, `removed` para o que saiu. Na remoção do arquivo, `removed` de tudo o que ele
possuía. Como o id é `(tipo, origem, chave)` (seção 5, entrega 3.6), uma aresta que só mudou de posição, de peso, de confiança ou de
extrator **não é evento**: subir a versão de um extrator não gera ruído na linha do tempo. Um documento que o banco recusa
(`ROLLBACK TO documento` no `sync`) leva junto os eventos dele e a revisão que ele tivesse aberto.

**Carimbos de revisão.** `first_revision` e `last_revision` de `nodes` e `graph_edges` deixaram de ser `0`. Um arquivo que mudou o grafo
carimba as linhas dele com a revisão do `sync`, preservando o `first_revision` do que já existia (mesmo id); um arquivo que não
mudou guarda os carimbos que tinha. Não há lápides: a linha existe desde `first_revision` até a revisão atual, e `last_revision` é a
última revisão que a regravou, não "a última em que existiu" (manter isso exato custaria atualizar o grafo inteiro a cada revisão). O que
saiu do grafo está em `edge_events`, não em `graph_edges`.

**Fora da linha do tempo.** Os commits (`@activity/...`, aresta `touches`) não geram evento nem revisão: cada commit novo seria uma revisão
e a janela de 200 passaria a medir commits, e não mudanças de arquitetura. Eles são carimbados com a revisão mais recente que existe e não
entram nas contagens de `graph_revisions`. Os documentos que o motor monta (análise, execuções, versões, com `violates`, `changes`,
`anchors` e `includes`) entram, porque dizem algo do projeto.

**Retenção (DD-PBI-4).** Ao gravar a revisão `R`, os eventos das revisões `<= R - 200` são somados por (mês da revisão, tipo) em
`edge_events_monthly` e apagados, na mesma transação (`timeline.prune`). Idempotente: repetir não soma de novo, porque o detalhe já saiu.
O mês é o `created_at` da revisão em UTC; um `sync` injeta a hora (`now`) nos testes. A poda só roda quando uma revisão nasceu.

**`head` e `extractors_hash`.** `extractors_hash` é `extract.fingerprint()` do processo que gravou a revisão; descreve os extratores em
uso, não os que produziram cada linha (um arquivo que não foi reextraído guarda a saída do extrator de antes: quem precisa disso lê a
coluna `graph_edges.extractor`). `head` é o commit atual **quando o motor o informa: hoje ele não informa** (o contrato
`ai.knowledge.sync.v1` não tem o campo), e a revisão grava texto vazio. `index.sync(..., head=...)` já aceita o valor; mandá-lo é uma
mudança do motor, de uma entrega seguinte.

**Leitura (`knowledge/revisions.py`, sem consumidor ainda).** `current()` devolve a última revisão (`revision`, `head`, `extractorsHash`,
`createdAt`, `nodes`, `edges`); `since(revision, until=None, limit=1000)` devolve o **saldo** das arestas depois de `revision`: uma aresta
que entrou e saiu no intervalo, ou saiu e voltou, não aparece. Cada item traz `revision` (a do último evento), `edgeId`, `kind`, `source`
(o caminho do arquivo) e `targetKey`; vêm também as contagens (`addedCount`, `removedCount`, `byKind`), `truncated` quando a lista passou do
teto, e `complete`, que é **falso** quando `revision` é anterior à janela de detalhe (o que ficou antes só existe em `monthly()`).
`monthly()` soma o resumo ao detalhe que ainda está na janela, por mês e tipo. É a forma que o `spock_brain_revision` pede (documento 8):
revisão atual, diferenças desde uma revisão e o estado do índice. Consultar nunca grava nem cria o índice.

**Limites.** O histórico não atravessa mudança de esquema; uma aresta de um arquivo renomeado é uma remoção e uma adição; nenhum evento
diz que o **peso** ou a **confiança** mudou (só a existência); a ligação na consulta continua sendo feita fora do grafo gravado, então
um `cs:Pedido` que passa a ter outro destino porque o arquivo de lá mudou não é evento (a aresta é a mesma chave bruta).

### Desenho da entrega 3.8: módulo pelo manifesto e sinal de corte

> Decisão técnica de 2026-12-21, dentro da DD-PBI-1 e da DD-PBI-3 (nenhuma dependência nativa nova). Não depende de decisão do dono.

**O módulo.** Até a 3.7, `documents.module` e `nodes.module_id` vinham da pasta de primeiro nível (duas pastas em `src`, `web`, `app`, `lib`,
`packages` e `apps`). Esse valor só existe no Python: o motor C# lê o mapa pronto (`graph.snapshot`) e só confere `IndexSchema`. A regra mora
em um lugar, `knowledge/modules.py`, e o mapa, a busca (`module` de cada trecho) e a evidência por módulo leem a mesma coluna.

Alternativas: (1) o extrator de cada arquivo olhar os manifestos acima dele, o que quebra a regra de um arquivo só; (2) calcular o módulo na
consulta, o que tira a coluna de `WHERE module = ?` e põe uma função Python no caminho de cada leitor; (3) **o manifesto oferece o que declara
e o índice atribui na gravação, refazendo o módulo de todos quando o conjunto de manifestos muda (escolhida)**, o desenho do `tsconfig` e do
`dart-package`.

- A camada `manifest` (`extract/manifest.py`, versão 1) faz `.csproj`, `package.json`, `pubspec.yaml`, `pyproject.toml`, `setup.cfg` e
  `pnpm-workspace.yaml` oferecerem `manifest:module` (o nome, no `scope`) e `manifest:workspace` (um padrão de pasta). Nome do `.csproj`: o
  `AssemblyName` quando é simples, senão o nome do arquivo. Manifesto ilegível, ou sem nome, não oferece módulo e não derruba o `sync`.
- `ModuleMap` (`modules.py`) lê essas chaves do índice. Vale o manifesto mais próximo acima do arquivo; na mesma pasta, a ordem `.csproj`,
  `package.json`, `pubspec.yaml`, `pyproject.toml`, `setup.cfg`. **Um manifesto na raiz do índice nunca dá módulo** (o projeto inteiro viraria um
  módulo só, pior do que a pasta de hoje). Um `package.json` dentro de um workspace que nenhum padrão do workspace alcança não é um pacote
  dele. Dois manifestos com o mesmo nome viram `nome (pasta)`. Sem manifesto, a regra de pasta de sempre: nada que funcionava piora.
- `sync` carrega o `ModuleMap`, grava o módulo no documento e nos nós do arquivo, e recarrega o mapa depois de gravar ou remover um manifesto.
  No fim, se a assinatura do mapa (pastas, nomes e padrões) mudou em relação ao começo, refaz o módulo de todos os arquivos do índice e
  atualiza só os que diferem. Editar um manifesto sem mudar o que ele declara (uma dependência nova no `package.json`) não refaz nada. O
  resultado não depende da ordem em que os arquivos chegam.
- Fora do alcance, de propósito: soluções (`.sln` e `.slnx` listam projetos que os `.csproj` já cobrem), `Directory.Build.props`, `Cargo.toml`,
  `pom.xml` e `build.gradle`.

**O corte.** O extrator corta o conjunto de arestas de cada arquivo em `MAX_EDGES = 400`, na camada léxica e na união das camadas. Agora
`Relations.dropped` conta as arestas distintas que o corte tirou (soma o que cada camada cortou e o que o corte da união tira; hoje só uma
camada produz arestas por linguagem, então a conta é exata), e `documents.edges_dropped` guarda o número (`0` é "nada cortado"). O conjunto de
arestas gravado é o mesmo de antes. A coluna segue o arquivo: a regravação a recalcula, e remover o arquivo a leva junto.

A consulta diz: `graph.cuts(índice, projeto, caminhos)` devolve só os arquivos cortados, com a contagem; `graph.summary` ganha `edgesCut`
(arquivos) e `edgesDropped` (arestas); o mapa em dois níveis traz `edgesCut` em cada módulo e `edgesDropped` em cada arquivo do módulo; o
resultado do `sync` traz `edgesCut`. Ficou de fora de propósito o `graph.of_files`, que alimenta o grafo de dependências do impacto
(contrato `ai.ack.v3`, estrito): acrescentar o campo lá é a 3.9, junto com a troca de leitura. O motor C# e a tela ainda não repassam os campos
novos (o `System.Text.Json` e o `zod` ignoram o que não conhecem).

**O limite.** Fica em 400. No repositório do Spock (5.369 arquivos, 59.880 arestas) nenhum arquivo passa de 400 (o maior tem 346) e, nas
bibliotecas Python vendoradas (1.270 arquivos), o maior tem 225. Sem arquivo cortado não há custo medido a pagar nem ganho a mostrar; subir o
limite aumentaria o índice sem nenhum arquivo que o justifique. Quem achar o limite curto agora tem o número por arquivo para decidir.

**Esquema.** `SCHEMA_VERSION` 9 (e `IndexSchema` 9 no motor): o índice de versão 8 não tem a coluna, e o módulo dos documentos já gravados era o
da pasta. O índice é reconstruído, como a cada mudança de esquema.

### Entrega 3.9, primeira parte: leitura de `graph_edges`, `ambiguous` e `stale` na consulta

> Decisão técnica de 2026-12-21, dentro da DD-PBI-1 (nenhuma dependência nova). Não depende de decisão do dono.

**A leitura.** `graph.py`, `activity.py` e `releases.py` leem `graph_edges` (`owner_file`, `target_key`, `kind`, `confidence`, `weight`)
no lugar de `edges`; ninguém mais lê `edges` no Python (a varredura do repositório só acha o `INSERT` e o `DELETE` do `sync` e os testes que
provam a equivalência). O motor C# não abre o SQLite (fala com o Python pelo `ai.knowledge.search.v1`), então nenhum código C# lê `edges`.
`graph.related`, o mapa em dois níveis, o impacto e a régua dão a mesma resposta: no Spock, na revisão `5cc3a74c`, o `related` de todos os
5.372 arquivos tem o mesmo resumo antes e depois, o `neighbors` é igual nos 123 arquivos amostrados, e o resumo, as estatísticas, o mapa e o
detalhe de cada módulo são iguais fora dos campos novos. Os testes repetem isso no corpus da régua e num projeto TypeScript sorteado.

**Aposentadoria de `edges`** (nada foi removido na parte 1): a tabela e a visão `edges_compat` continuaram gravadas até o primeiro
`SCHEMA_VERSION` que outra entrega precisasse subir de qualquer modo. **Feita no esquema 11**, junto da mudança do FTS (subseção
"Follow-ups da 3.9", na seção 6): `edges` e `edges_compat` saíram do `SCHEMA`, do `INSERT` e do `DELETE` de `index.py`, e os testes que
comparavam `edges` com `edges_compat` passaram a conferir o conjunto de `graph_edges`.
Motivo de não ter tirado antes: sem uma mudança de esquema que já reconstrua o índice, tirar a tabela obrigaria a um esquema novo só por
isso. Custo de mantê-la: cerca de 60 mil linhas no Spock.

**`ambiguous`.** O destino de uma chave bruta é resolvido na consulta (`_outgoing`, `_choose`). Quando a mesma chave leva a mais de um
arquivo (as partes de uma classe `partial` em C#, `x.ts` e `x.tsx` para `./x`), a relação sai com `confidence: ambiguous`, `candidates`
(até 5, em ordem, e `candidatesTotal` com o número real). Com um destino só, vale a classe gravada (`extracted`, `inferred` ou
`declared`); **nunca se promove a `resolved`**, que continua só de análise semântica. `related` segue devolvendo todos os candidatos (o
recall não muda); o que muda é que a ambiguidade passa a ser dita, em `neighbors`, no detalhe do mapa (`confidence`, `candidates`), no
mapa em dois níveis (`ambiguous` por par de módulos) e no resumo (`ambiguous`: relações com mais de um candidato). Uma aresta firme (um
destino) que chega ao mesmo arquivo de uma ambígua vence a ambígua. A tabela `edge_candidates` do esboço não foi criada: a lista é
derivada de `provides`, que já a tem.

**`stale`.** Vale só em `neighbors(..., root=<pasta do projeto>)`, que é onde o dono da relação precisa dizer se ela ainda vale:
compara o `snippet_hash` de `edge_evidence` com o trecho do arquivo de hoje (mesmas linhas, mesma regra de fim de linha de
`graph_rows.snippet_hash`). É `stale` quando o arquivo sumiu, ficou menor do que a linha gravada, ou o trecho naquele intervalo mudou (uma
linha que se moveu também conta: a posição gravada deixou de ser a verdadeira). **Quais arestas são conferidas:** as do arquivo consultado,
no máximo `limit + 1` arquivos lidos (cada um uma vez), só as que têm evidência; as sem evidência (`tests` por convenção, `changes`,
`touches` e `links`) e os arquivos ilegíveis, fora da pasta ou acima de 2 MB não recebem a chave `stale`, e sem `root` nada é lido. Não se
usa `documents.content_hash` porque ele é do texto inteiro (com truncamento) e acusaria `stale` por qualquer edição, mesmo longe do trecho.
`graph.of_files` (impacto, contrato `ai.ack.v3` estrito) **não ganhou** `confidence`, `candidates`, `stale` nem `edgesCut`: o grafo do
impacto é gravado na execução e conferido por esquema fechado, e acrescentar campo ali é versionar o contrato (`ai.ack.v4`), o que a
segunda parte decidiu deixar de fora (ver abaixo).

**Custo medido** (Spock, revisão `5cc3a74c`, 5.372 arquivos, 59.880 arestas; mínimo e mediana de 5 rodadas, 3 no mapa e no resumo,
o antes e o depois rodam em sequência no mesmo processo e no mesmo índice, o antes com o `graph.py` do commit anterior; o `graph.py` antigo
lê `edges`, o novo lê `graph_edges`):

| Medida | Antes | Depois |
| --- | --- | --- |
| `related` de todos os arquivos | 170,8 ms (mediana 176,3) | 207,7 ms (211,1), +22% |
| `related` de 300 arquivos | 4,4 ms | 4,9 ms |
| `neighbors` de um arquivo | 2,0 ms | 2,3 ms (com `root`, 2,6 ms) |
| Abrir o mapa (`snapshot` em dois níveis) | 200,3 ms (213,3) | 232,5 ms (237,1), +16% |
| `summary` | 387,0 ms | 313,9 ms, -19% (traz agora `ambiguous` e conta `touches` e `links` numa consulta) |
| `series` | 12,0 ms | 12,4 ms |

A leitura direta **não** ficou mais rápida: a ligação por `provides` continua sendo o custo, e a troca de tabela não o muda. O que se
soma é o desempate determinístico (`ORDER BY owner_file, kind, target_key`, para a precedência entre tipos não depender da ordem do
disco) e a anotação de confiança de cada relação. É uma perda pequena e em valor absoluto (cerca de 30 ms ao abrir o mapa), e o
`summary` ficou mais rápido. Tamanho do índice e tempo de `sync` não mudam nesta parte (nenhum
esquema nem gravação mudou); a segunda parte os mede de novo.

**No Spock:** 1.243 relações com mais de um candidato (todas em C#, nas partes de uma mesma classe; olhando os arquivos `.cs`, `.ts`,
`.tsx` e `.py`, nenhuma nos de TypeScript e Python). Exemplos: o `ArchitectureAssessment` tem dois candidatos para `OrganizationCriteria`;
o `BootService` usa as 13 partes do `ContextEngine`; o `HarnessComposer`, as 3 de `HarnessComposition`; o `McpBootDispatcher`, as 8 de
`ProjectAudit`; o `GitHubPullRequestProvider`, as 4 de `GitHubConnector`. `stale`: numa
amostra de 316 arquivos (2.172 relações com evidência), 2 `stale`, os dois por causa de `graph.py` e `store.py` terem sido editados depois
de o índice ser construído (o índice estava na revisão fixa, a pasta de trabalho não).

### Entrega 3.9, segunda parte: motor, tela, reextração por linguagem e reconciliação

> Decisão técnica de 2026-12-21, dentro da DD-PBI-1 (nenhuma dependência nova). Não depende de decisão do dono. `SCHEMA_VERSION` 10 (e
> `IndexSchema` 10 no motor): o índice de todo projeto é reconstruído uma vez, e a linha do tempo de arestas recomeça na revisão 1, como em
> 3.7 e 3.8.

**A passagem pelo motor C# e pela tela.** O motor não abre o SQLite; os campos novos viajam no que o Python já devolvia e a interface os
lê como opcionais (um motor antigo com a tela nova, ou o contrário, mostra o que mostrava antes):

| Campo | Vem de | Onde o motor o leva | Onde a tela o mostra |
| --- | --- | --- | --- |
| `confidence`, `candidates`, `candidatesTotal` de uma relação entre arquivos | `graph.snapshot` de um módulo | `MapFileLink` (`engineering.knowledge.graph`) | painel do arquivo: o nome da classe em texto ("inferida", "ambígua") e, se ambígua, o chip "Relação ambígua" e "Pode ser A, B e mais N." |
| `ambiguous` por par de módulos | `graph.snapshot` (visão geral) | `MapModuleLink` | painel da relação entre módulos: "N pares têm mais de um destino possível." |
| `edgesCut` por módulo e `edgesDropped` por arquivo | `graph.snapshot` e `documents.edges_dropped` | `MapModuleSummary`, `MapFile` | lacuna do módulo ("N arquivos têm arestas cortadas") e do arquivo ("N arestas cortadas"), que acende o chip "Com lacuna" |
| `edgesCut`, `edgesDropped`, `ambiguous` do projeto | `graph.summary` | `MapSummary`, `ProjectKnowledgeMap` (`engineering.knowledge.map`) | indicadores "O que o Spock não sabe": `edges-cut` e `ambiguous-edges` |
| `stale` e a classe de cada vizinho | `graph.neighbors` com `graph.root` | `MapNeighbor` | revisão de código (`CodeReviewExtras`): uma limitação quando algum chamador tem relação velha |

A classe de confiança sai em palavras e nunca só em cor (texto visível, não só `aria`), e `ambiguous` nunca é promovida a `resolved`: um
teste de ponta a ponta com o Python e o git reais (`ProjectMapEndToEndTests`) cobre as partes de uma classe `partial` chegando à tela como
duas relações ambíguas com os dois candidatos. As três fixtures do contrato foram regeneradas, e o Zod da interface as aceita.

`stale` só chega ao motor por um caminho: `neighbors` com o campo novo `graph.root` (a pasta do projeto, texto de até 1.000 caracteres, só
na operação `neighbors`; o esquema `ai.knowledge.search.v1` ganhou o campo opcional e o Python recusa o campo nas outras operações). Sem a
pasta, nada é lido do disco. A tela do mapa não mostra `stale`: ela lê o detalhe do módulo, que nunca abre arquivo. **Fora desta entrega,
de propósito:** `graph.of_files` e o contrato do impacto (`ai.ack.v3`, esquema fechado) seguem sem `confidence`, `candidates`, `stale` e
`edgesCut`. Acrescentar campo ali é versionar o contrato (`ai.ack.v4`), e o gabarito do impacto, que a fase 4 vai ampliar, não muda por
isso. Quem for consumir a confiança no impacto cria o `v4` junto.

**A reextração por linguagem.** O que muda quando uma versão de extrator sobe:

- Cada documento grava o resumo dos extratores da linguagem dele (`documents.extractor_fp`, o `extract.fingerprint(language)`: os 12
  primeiros caracteres do SHA-256 de `nome@versão` das camadas que atendem àquela linguagem). Subir a versão do extrator de Dart muda só o
  resumo de Dart; o de TypeScript fica igual, e nenhum arquivo TypeScript é extraído de novo (um teste conta as chamadas de `extract`).
  Uma camada que atende várias linguagens (a léxica) refaz todas as dela.
- `manifest()` devolve o hash do documento com o sufixo `!reextract` quando o resumo gravado difere do de hoje. O sufixo não é
  hexadecimal, então nunca bate com o hash de um arquivo: o motor, que compara o que o índice tem com o que lê do disco, vê uma
  diferença e reenvia o texto. É o mesmo mecanismo que já decidia que arquivo mandar; nenhum campo novo no contrato de sincronização.
- `sync` com o mesmo hash, resumo diferente e o texto na mão extrai de novo e regrava o documento; sem o texto, conta como `pending`.
  O lote tem teto de `REEXTRACT_BATCH` (500) por chamada; o resto fica `pending`, e o motor, que já chamava `sync` de novo enquanto houvesse
  pendência, continua dali (o `manifest` segue marcando o que falta). Parar no meio deixa o índice consistente: cada documento é uma
  regravação inteira, e o que não foi feito continua marcado. Os documentos de atividade (`@activity/`) não entram.
- **A linha do tempo não zera.** O id de uma aresta não inclui o extrator (3.6), o documento mantém a `version`, e só vira evento (e
  revisão) o que muda de verdade no conjunto de arestas: uma aresta nova é `added`, e a antiga segue com o `first_revision` dela. Reextrair com
  o conjunto igual não grava revisão nenhuma.
- **O que dispara a atualização no motor.** O motor responde `upToDate` sem ligar o Python quando o resumo das fontes não mudou, e uma versão
  nova de extrator não muda nenhum arquivo. Por isso o resumo das fontes (`Digest`) agora inclui `ExtractorRevision`, o `extract.REVISION`
  escrito à mão dos dois lados. Dois testes (`test_reextract` no Python e `O_resumo_dos_extratores_no_motor_e_o_do_python` no C#) falham se
  o valor escrito divergir do `fingerprint()` calculado. **Regra de manutenção:** quem sobe a versão de qualquer camada atualiza `REVISION`
  (Python) e `ExtractorRevision` (C#) no mesmo commit; o teste diz qual dos dois está errado.
- **Custo de transporte.** A primeira versão deste documento dizia que o motor reenvia o texto de todos os arquivos quando a revisão
  sobe. Não é assim, e o custo foi medido no esquema 11 (subseção "Follow-ups da 3.9"): o motor manda a primeira rodada sem texto dos
  arquivos que não mudaram, o Python devolve como pendentes os de resumo velho, e a rodada seguinte lê o `manifest` (que os marca) e
  manda o texto só deles. Uma camada de uma linguagem só reenvia os arquivos dela; só a léxica, que atende todas, reenvia tudo.
- **Onde estava o custo, e o que se fez.** Regravar um documento que já existe pagava uma varredura da tabela FTS inteira (`chunks_fts` não
  tem índice por `chunk_id`): cerca de 57 ms por documento no Spock, o mesmo preço de editar um arquivo. A primeira versão da reextração
  levava 28 a 33 s por lote de 500 e cerca de 4,4 minutos para refazer a linguagem léxica inteira, mais do que reconstruir o índice (14 s).
  O lote de reextração é conhecido antes do laço, então o FTS dele sai numa passada só (`_clear_fts`, 400 documentos por instrução) e
  `_replace` não repete: 500 documentos passaram a levar de 1,4 a 4,3 s (seção 10). Se o banco recusar um documento do lote, ele sai do
  índice por inteiro (o FTS dele já tinha saído fora do savepoint) e volta como documento novo na próxima atualização; um teste cobre isso.
  A edição comum de arquivos (132 arquivos levavam 8 s) pagava a mesma varredura por arquivo; isso foi resolvido no esquema 11, por
  outro caminho (o `rowid` do FTS), e esse lote deixou de existir (subseção "Follow-ups da 3.9").

**A reconciliação por amostragem.** `knowledge/reconcile.py`, `reconcile(index_root, project_id, root=None, sample=20, seed=None,
texts=None)`: sorteia arquivos do índice (`seed` fixa o sorteio), extrai de novo e compara com o gravado em `provides`, `graph_edges` e
`scopes`, e o número de arestas cortadas. Devolve `sampled`, `compared`, `divergent` (por arquivo, o que a extração de hoje tem a mais e a
menos, no máximo 10 itens de cada) e as listas que ficaram de fora da comparação: `changed` (o hash do texto de hoje não é o gravado),
`outdated` (extrator antigo: a reextração ainda vai refazê-lo) e `unreadable` (sem texto, fora da pasta do projeto). Não grava nada e não
roda sozinha. **Não está ligada ao motor C#**: quem a chama escolhe quando e quantos arquivos, e ligá-la a um agendamento (por exemplo, a
cada N sincronizações) é uma decisão de produto que fica para a fase seguinte. Ela acha o que a reextração não acha (um defeito de
gravação, um banco editado por fora, uma regra que depende de outro arquivo) e **não** compara a posição e o hash do trecho de
`edge_evidence`, nem a ligação que a consulta faz.

### Follow-ups da 3.9 (esquema 11)

> Decisão técnica de 2026-12-21, dentro da DD-PBI-1 e da DD-PBI-3 (nenhuma dependência nova). Não depende de decisão do dono.
> `SCHEMA_VERSION` 11 (e `IndexSchema` 11 no motor): o índice de todo projeto é reconstruído uma vez, e a linha do tempo de arestas
> recomeça na revisão 1, como em 3.7, 3.8 e 3.9. O `ExtractorRevision` não muda (nenhum extrator mudou).

**`edges` e `edges_compat` aposentadas.** O mapeamento antes de tirar: a tabela `edges` só era gravada (`INSERT` duas vezes e `DELETE` em
`index.py`) e declarada em `store.py`; nenhum leitor de produção, nem no Python, nem no motor C# (que não abre o SQLite). Nos scripts de
`intelligence/evaluations` a palavra `edges` aparece só como contagem de um relatório, e `poc/scale_impact.py` cria uma tabela própria, descartável,
com esse nome. O índice é privado do Spock (fica na pasta de dados e é reconstruído a cada mudança de versão), e o que o motor e a tela
consomem sai das operações do Python, nunca do arquivo; então nenhum consumidor de fora depende da tabela. Só os testes a liam, e agora conferem
o conjunto de `graph_edges` (cada aresta repetida `weight` vezes, `tests/support_graph.py`). A lista de tabelas apagadas em `store.ensure`
**continua com `edges` e `edges_compat`**: um índice das versões 5 a 10 as tem, e sem apagá-las o arquivo as carregaria para sempre.
A equivalência foi conferida no Spock (revisão `e7cfc102`, 5.383 arquivos) por resumo de conteúdo antes e depois: as arestas
de `graph_edges` (59.979 linhas), os documentos, os trechos, o `related` de todos os arquivos, as estatísticas e o resultado de buscas
lexicais, com a nota, são idênticos, e continuam idênticos depois de alterar 132 arquivos.

**FTS por `rowid`.** `chunks_fts` guarda o corpo e os termos e tem o `chunk_id` como coluna `UNINDEXED`, então apagar por `chunk_id` varre
a tabela inteira (cerca de 57 ms por documento no Spock). A tabela `chunks` ganha `chunk_no INTEGER PRIMARY KEY` (e `chunk_id` vira
`UNIQUE`, com o mesmo índice de antes), e o trecho entra no FTS com `rowid = chunk_no`: regravar ou remover um documento tira os
trechos do FTS por busca direta (`DELETE ... WHERE rowid IN (SELECT chunk_no FROM chunks WHERE path = ?)`, que usa o índice
`chunks_path`). Não foi usado o `rowid` implícito de `chunks`: um `VACUUM` pode renumerá-lo em tabela sem chave inteira e desalinharia
o FTS em silêncio. O lote que a reextração fazia (`_clear_fts`, `_reextract_batch`) deixou de ser preciso e foi removido, e com ele o
desvio de "o FTS saiu fora do savepoint": o FTS agora sai dentro do savepoint do documento, então um documento que o banco recusa volta
inteiro ao que era (a versão anterior o tirava do índice até a próxima atualização). Ver `test_index_fts.py`.

**A estimativa do idioma do código.** Medido com perfil: numa edição de um arquivo, a estimativa do idioma (`index._store_code_language`) era
cerca de 1,2 s dos 1,4 s perfilados (o perfil infla o total). Ela lê todos os símbolos do índice (cerca de 1,2 s no Spock inteiro) e era
refeita em todo `sync` que gravasse algo; com só o FTS resolvido, seria quase todo o custo de uma edição. Duas mudanças, sem mudar o
resultado quando a estimativa tem o que dizer de novo:

- **Edição que não mexe em nome não refaz.** A estimativa depende dos nomes que cada arquivo declara, dos caminhos e dos títulos de
  Markdown. Depois de gravar um documento já existente, o `sync` compara o que ele dá à estimativa (`_language_inputs`: nomes e, em
  Markdown, títulos) com o de antes; só um documento novo, um removido ou um que mudou de nome ou de título marca a estimativa para ser
  refeita. Um comentário novo num arquivo não paga a leitura dos símbolos. O teto de 40.000 nomes (`MAX_NAMES`, lido sem ordem) já tornava
  arbitrário quais nomes entram num projeto maior do que isso; a regra nova não piora isso.
- **Atualização em rodadas refaz só na última.** O motor manda o texto aos poucos (até 1,5 milhão de caracteres por rodada, 22 a 29
  rodadas no Spock), e cada rodada refazia a estimativa inteira. Agora ela é criada na primeira rodada (se não houver nenhuma guardada) e,
  se os nomes mudaram, a marca `code_language_stale` em `index_meta` fica até uma rodada terminar sem pendência (`pending` zero), que a
  refaz e apaga a marca. Quem consulta no meio lê a estimativa que ficou, nunca nada. Sincronizar uma lista em que nada mudou continua sem
  pedir a trava de escrita.

**O custo do lado C# quando a versão de um extrator sobe.** Medido com o motor de verdade e o Python de verdade sobre o repositório do
Spock (`KnowledgeReextractionCostTests`, só roda com `MARILIZ_MEASURE_REEXTRACT=1`; `MARILIZ_MEASURE_PROJECT` aponta outra pasta). A
subida é simulada como ela se apresenta: o resumo de extrator gravado nos documentos da linguagem fica diferente do de hoje, e o registro
do motor guarda um resumo de fontes de antes. Resultado na seção 10. **Não precisou de otimização**: o motor não reenvia tudo, só o que o
`manifest` marca; o custo é o de ler e mandar o texto dos arquivos da linguagem (mais a leitura de todos os arquivos para conferir o hash,
que a atualização faz de qualquer jeito), em pedidos de até 1,5 milhão de caracteres, e a memória do motor não passa de 240 MB. A medida
achou duas coisas menores, ambas sem ação: um pedido pode trazer mais de 500 documentos velhos (o Python refaz 500 por `sync` e devolve
o resto como pendente, então o motor reenvia esses textos na rodada seguinte: 70 textos de 2.007 no TypeScript do Spock, menos de 1%);
e uma subida da camada léxica refaz tudo e custa quase o mesmo que reconstruir o índice (23 s de Python contra 20 s).

**O que fica sem decisão do dono, de propósito, e não foi tocado:** ligar a reconciliação por amostragem ao motor e a um agendamento
(decisão de produto: quando e quantos arquivos, e o que fazer com uma divergência; o motor ainda não tem operação para ela) e o `ai.ack.v4`
(só quando o impacto for consumir a confiança, na fase 4). As DD-PBI-5, 7 e 8 seguem abertas e não bloqueiam a fase 4.

### Entrega 4.4: resultados de análise guardados por revisão (esquema 12)

> Feita em 2026-12-21. `SCHEMA_VERSION` 12 sobe junto de `IndexSchema` no motor C# (o teste `O_formato_do_indice_no_motor_e_o_do_python` confere os dois): **o índice
> de todo projeto é reconstruído na primeira gravação depois da atualização e a linha do tempo recomeça na revisão 1**, como já aconteceu na 3.7. Nada se perde que o
> próximo `sync` não refaça; os resultados guardados são, por definição, reconstruíveis.

**Por quê.** `reach` e `attention` repetem as mesmas perguntas no mesmo estado do índice, e o custo é a leitura e a ligação de alvo (`graph._outgoing`, cerca de 6 ms por
arquivo expandido), não o algoritmo. Guardar o resultado tira a repetição; os números estão na seção 10.

**Tabela.** `analysis_results(revision, kind, scope_key, payload, size, created_at)`, com chave primária `(revision, kind, scope_key)`, que é o índice que a leitura usa (uma
busca por igualdade nos três campos). `payload` é o JSON que a análise entrega e `size` o tamanho dele em bytes, para o teto não precisar ler a carga. A tabela não é
`WITHOUT ROWID`: as cargas são grandes, e o `rowid` dá a ordem de gravação em que o teto descarta o mais antigo.

**Chave.** `kind` é o nome da análise (`reach`, `attention`). `scope_key` é o SHA-256 (32 primeiros caracteres hexadecimais) do pedido normalizado em JSON com chaves em
ordem e sem espaço. No `reach`: as sementes sem repetição e em ordem de caminho (a ordem delas nunca muda o resultado, e por isso a resposta também as devolve assim),
a profundidade, os tipos em ordem, a confiança mínima e os dois tetos. No `attention`: a lista de arquivos **na ordem pedida** (ela volta em `scope.files`, então outra ordem é
outra pergunta), o módulo, `top` e o sinal. A pasta do projeto no disco (`graph.root`) nunca entra: ela só serve ao `stale`.

**O que se guarda e o que não.** Só a parte que depende do índice. No `reach` é a travessia (`seeds`, `affected`, `tests`, `cut`), os pontos cegos que vêm do índice
(`blind_spots.from_graph`) e `spans`, a lista dos trechos de evidência (arquivo, linhas e hash) que o `stale` confere. **Nunca se guarda** `stale`, os pontos cegos que dele nascem
(`blind_spots.from_disk`: arquivo alterado e "mapa não conferido com o disco") nem `generatedAt`: são refeitos a cada pergunta, sobre o disco de hoje, e juntados à resposta do
cache na ordem em que a resposta sem cache os traria. Um arquivo alterado depois do índice aparece como `stale` mesmo com a travessia vinda do cache, e deixa de aparecer quando volta
ao que estava (`test_analysis_cache.py`). No `attention` nenhum campo lê o disco, então a resposta inteira, sem a hora, é a carga.

**Invalidação: a revisão sozinha não basta.** A chave leva a revisão corrente (`graph_revisions`), e uma revisão nova não acha o que a antiga guardou. Mas a revisão só abre quando
uma **aresta** entra ou sai (3.7), e a resposta guarda mais do que isso: as linhas e o hash da evidência (que andam quando uma edição empurra o import duas linhas para baixo), o módulo
do arquivo, as arestas cortadas e os commits indexados (`@activity/`, fora da linha do tempo de propósito). Um cache só por revisão serviria a linha velha da evidência e marcaria o arquivo
como `stale` logo depois de reindexado. Por isso o `sync` apaga **todos** os resultados quando grava qualquer coisa (documento novo, alterado ou removido, ou módulo refeito), na mesma
transação (`cache.invalidate`); um `sync` em que nada mudou não toca neles. Sem revisão (índice que ainda não registrou nenhuma) não há onde guardar: a análise calcula e não grava.

**Retenção.** Fica só a revisão corrente, e na prática só o estado corrente do índice: o histórico de análise não é requisito, e a linha do tempo de arestas já está em `edge_events`.
Dentro de uma revisão, o teto é de 500 resultados e, no conjunto, de 2% do tamanho do índice (nunca menos de 512 KiB nem mais de 4 MiB de carga), descartando o mais antigo; uma carga acima de 1 MiB nem entra. Os tetos existem porque cada módulo e cada lista de
arquivos é uma chave nova, e o índice não pode crescer com a variedade das perguntas.

**Consistência, sem trava de leitura.** `cache.invalidate` também sobe um carimbo em `index_meta` (`analysis_stamp`), na mesma transação do `sync`. `Results.cached` lê a revisão e o carimbo numa instrução só,
calcula e, para guardar, abre uma transação de escrita (`BEGIN IMMEDIATE`), confere que o carimbo é o mesmo e só então grava: um `sync` que gravou durante o cálculo faz o resultado sair sem cache, em vez
de ficar guardado como se fosse do estado novo. A consulta não segura trava de leitura enquanto calcula (uma transação de leitura aberta faria o `sync` concorrente esperar o fim de um `attention` lento, e passado o
tempo de espera do SQLite ele falharia), e a gravação do cache espera no máximo 100 ms por um banco ocupado: o resultado já está calculado, e esperar um `sync` longo custaria mais que não guardar.

**Falha de gravação nunca derruba a consulta.** Banco ocupado, disco cheio ou carga ilegível viram "sem cache": a resposta sai calculada e o motivo vai para o erro padrão
(`[ai] cache de análise: ...`, só o tipo e o texto do erro do SQLite, sem caminho). Os testes enxergam o motivo (`test_analysis_cache.py`).

**Consultar nunca grava: a exceção.** A regra continua valendo para os dados do projeto: nenhuma consulta cria o índice, grava documento, aresta ou revisão. A única gravação de uma
consulta é a linha de `analysis_results`, em `knowledge/analysis/cache.py` (o único módulo de `analysis/` que grava) e acessada por `Slice.results`, que fica ligado à mesma sessão. O algoritmo
(`traversal`, `cycles`, `centrality`, `attention`) continua puro e não conhece o cache: quem o liga é a composição (`reach.reach`, `survey.attend`). O contrato não ganhou campo
(`cache: hit|miss` não entrou no ack: a resposta é a mesma e o ganho aparece no tempo).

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

### Entrega 4.1: o pacote `knowledge/analysis/` e a operação `reach`

> Feita em 2026-12-21. O SQL acima continua sendo o desenho de referência; a entrega mediu e escolheu outro caminho, pelo motivo abaixo.

**BFS em vez de CTE recursiva.** A CTE foi medida na fase 2 sobre um grafo sintético com `target_id` resolvido na gravação. No esquema real a
aresta guarda a chave bruta (`target_key`: `cs:`, `csq:`, `csx:`, `ts:`, `py:`, `dart:`, `jvm:`, `name:`, `path:`) e a ligação com o arquivo de
destino é feita na consulta (`provides`, `graph._incoming` e `_choose`). Não há `target_id` para a CTE juntar. A travessia faz uma busca em
largura por salto e chama a mesma ligação que `graph.users` usa, uma vez por arquivo visitado; por isso a profundidade 1 reproduz os
dependentes de hoje e nenhuma regra de ligação ficou duplicada. O custo medido é da ligação (cerca de 6 ms por arquivo expandido), não da
fatia; a medida está abaixo.

**Os módulos** (um por responsabilidade, funções puras, registros imutáveis):

| Módulo | Papel |
|---|---|
| `slice.py` | O único que lê o banco. Carrega sob demanda (e guarda) só os arquivos que a travessia visita; expõe `incoming(path)`, `facts(paths)` e os totais |
| `strength.py` | Vocabulário de confiança, o piso `FLOORS` e a classe do caminho (a menor das arestas); faixas `strong`, `probable`, `possible` |
| `traversal.py` | BFS reversa. Recebe `incoming` por injeção, então é testável com dicionários. Cada arquivo sai uma vez, na menor distância; no mesmo salto vence o caminho mais firme |
| `blind_spots.py` | Lista fixa por linguagem e situação (amplia a de `ProjectImpact.cs`) mais o que a consulta observou; presente em 100% das respostas |
| `freshness.py` | Com `root`, confere a posição e o hash do trecho de cada aresta com o arquivo de hoje (`stale.files`) |
| `reach.py` | Composição e a forma da resposta |
| `records.py` | `Evidence`, `Edge` e `FileFacts` |

**Regras da travessia.** Relações seguidas: `imports`, `uses` e `tests` (`REACH_KINDS`; o `tests` vem da convenção de nome e da importação
de um arquivo de teste). Um dependente `ambiguous` **entra** no resultado como `possible`, com `candidates` e `candidatesTotal`, porque a
profundidade 1 tem de reproduzir `users`; mas a travessia **não segue** a partir dele. `broken` não entra. `minConfidence` (`extracted` ou
`inferred`) tira os de piso mais baixo. Os tetos por salto e total cortam primeiro os mais fracos, com um quinto das vagas guardado para os testes, e `cut` conta o que foi visto e não
mostrado (o que está atrás de um arquivo omitido não é visitado). O dependente que o índice cortou em 200 candidatos (`MAX_INCOMING`, por
exemplo uma chave popular como `cs:Fact`) vira o ponto cego `dependents_cut`, como já era em `users`.

**O pedido.** `graph.op = "reach"`, `graph.paths` (arquivos semente), `graph.root` (opcional; a pasta do projeto no disco, liga a conferência
`stale`) e o objeto `graph.reach`, válido só com essa operação:

| Campo | Padrão | Limite |
|---|---|---|
| `depth` | 3 | 1 a 6 |
| `kinds` | `imports`, `uses`, `tests` | subconjunto dessas três |
| `minConfidence` | sem piso | `extracted` ou `inferred` |
| `maxPerDepth` | 100 | 1 a 1000 |
| `maxTotal` | 300 | 1 a 2000 |

Valor fora do limite, tipo errado ou campo desconhecido é recusado pelo contrato (`ContractError("graph.reach")`), e o schema
`ai.knowledge.search.v1` diz o mesmo (fixtures válida e inválidas em `contracts/fixtures/intelligence`).

```json
{
  "schema": "ai.knowledge.search.v1",
  "projectId": "p-aaaaaaaaaaaa",
  "query": "estrutura",
  "knowledgeRoot": "C:/dados/spock",
  "limit": 5,
  "graph": {
    "op": "reach",
    "paths": ["src/app/main.ts"],
    "root": "C:/projetos/loja",
    "reach": {"depth": 3, "kinds": ["imports", "uses", "tests"], "minConfidence": "inferred", "maxPerDepth": 100, "maxTotal": 300}
  }
}
```

**A resposta**, em `graph.reach` do ack (os campos da seção 5 do documento 6, mais `limitations`). Nenhum campo é número de probabilidade:

```json
{
  "graphRevision": 4,
  "generatedAt": "2026-12-21T15:00:00Z",
  "depth": 3,
  "seeds": [{"file": "src/app/main.ts", "state": "read"}],
  "affected": [
    {
      "file": "src/app/shell.ts", "distance": 1, "strength": "strong", "pathConfidence": "extracted", "kind": "imports",
      "path": ["src/app/main.ts", "src/app/shell.ts"],
      "evidence": [{"file": "src/app/shell.ts", "startLine": 3, "endLine": 3}]
    }
  ],
  "tests": [{"file": "src/app/shell.test.ts", "reason": "transitive", "strength": "strong"}],
  "cut": {"byDepth": [], "byTotal": 0, "omitted": 0},
  "blindSpots": [
    {"kind": "approximation", "detail": "O mapa liga arquivos por importação, uso do nome (using, namespace, módulo) e convenção de nome de teste, lido do índice: é uma aproximação, não análise de chamadas. Não vê chamada por reflexão, injeção configurada fora do código, nome montado em texto nem uso entre projetos ou serviços diferentes.", "where": ""},
    {"kind": "dynamic_import", "detail": "import() com expressão, require com variável e alias de empacotador que o tsconfig não declara não são ligados.", "where": ""}
  ],
  "stale": {"checked": true, "files": []},
  "limitations": ["As sementes são arquivos: símbolo, contrato e diff ainda não são sementes."]
}
```

(O exemplo mostra um recorte: a resposta real traz a lista completa de pontos cegos e de `limitations`.) A operação só lê: nunca grava no índice.

**Medida no repositório do Spock** (3.934 arquivos de código; mediana de 3 execuções; tetos padrão 100 por salto e 300 no total):

| Semente (dependentes diretos) | Profundidade 1 | Profundidade 3 | Profundidade 6 |
|---|---|---|---|
| Hub TypeScript (200) | 26 ms | 164 ms | 293 ms |
| Hub C# (200) | 45 ms | 867 ms | 1.165 ms |
| Arquivo comum C# (6) | 7 ms | 183 ms | 430 ms |
| Arquivo com 1 dependente | 6 ms | 9 ms | 14 ms |
| Folha (0) | 5 ms | 5 ms | 4 ms |

O hub C# na profundidade 3 ficou em 867 ms (máximo 943 ms), abaixo do limite de 1 s fixado para a entrega, com margem curta. O perfil mostra
que o tempo é da ligação de alvo já existente (`graph._outgoing`, cerca de 6 ms por arquivo expandido), não da fatia nem da travessia; não
foi otimizada aqui. A saída natural é guardar o resultado por revisão do grafo (entrega 4.4).

**Recall contra commits** (o `evaluations/poc/reach_cochange.py`, 300 commits; `poc` é o fecho simétrico do PoC, `reverso` a referência
reversa que só segue dependentes, `reach` a operação nova). Na profundidade 1, `reach` coincide com `reverso` onde o índice não corta em 200
(C#: 2.838 de 2.847 sementes idênticas; Python: 571 de 571). Com 2 e 3 saltos `reach` perde um pouco de recall (não atravessa `ambiguous`,
teto de hub) e ganha precisão por item; o fecho simétrico do PoC tem recall bem maior porque também conta o que o arquivo usa, enquanto
`reach` é só o sentido reverso do documento 6.

| Linguagem (sementes) | Saltos | `poc` recall | `reverso` recall (tamanho) | `reach` recall (tamanho) |
|---|---|---|---|---|
| C# (2.847) | 1 | 0,348 | 0,176 (15,9) | 0,176 (15,8) |
| C# | 2 | 0,837 | 0,267 (65,8) | 0,259 (53,4) |
| C# | 3 | 0,978 | 0,303 (157,4) | 0,288 (118,8) |
| TS e TSX (2.006) | 1 | 0,177 | 0,089 (13,4) | 0,083 (6,1) |
| TS e TSX | 2 | 0,732 | 0,192 (Sem dado) | 0,141 (37,5) |
| TS e TSX | 3 | 0,911 | 0,228 (Sem dado) | 0,169 (62,5) |
| Python (571) | 1, 2, 3 | Sem dado | 0,248, 0,312, 0,321 | idêntico ao `reverso` |

Estes números do PoC indexam o `HEAD` para todos os commits. A régua formal da entrega 4.2 (recall e precisão por força e por linguagem contra o
baseline de 1 salto, índice da revisão anterior a cada mudança, piso e ratchet) está no [documento 6](06_IMPACT_ANALYSIS_SPEC.md), seções 7.1 a 7.3: com os
tetos padrão `reach` a 3 saltos ganha +0,07 de recall sobre o 1 salto (C# +0,04, TypeScript +0,08), abaixo dos 0,10 da DD-PBI-6.

### Entrega 4.3: ciclos, centralidade e a operação `attention`

> Feita em 2026-12-21. O pedido, a resposta e as faixas estão no documento 6 (seções 4.1 e 5.1); aqui ficam o desenho dos módulos e a medida.

**Grafo inteiro em memória.** Ciclo e centralidade só têm sentido no projeto inteiro, então `Slice.project()` lê todos os documentos de código
(teto de 20.000; o corte é declarado em `cut.filesNotLoaded`) e as relações de `graph.outgoing`, a mesma ligação de chave bruta que `users`
e `reach` usam. O escopo do pedido (projeto, módulo ou lista de arquivos) só filtra o que aparece. Continua sendo o único módulo de
`analysis/` que lê o banco.

| Módulo | Papel |
|---|---|
| `digraph.py` | Grafo dirigido imutável (`successors`, `predecessors`); só relações estruturais (`imports`, `uses`), sem `tests` e sem `ambiguous` ou `broken`; versão entre módulos |
| `cycles.py` | Tarjan **iterativo** (sem recursão, para não estourar a pilha em 10 mil nós); componentes fortemente conexos, tamanho, nós e um ciclo de exemplo curto por componente; autorreferência conta como ciclo |
| `centrality.py` | Grau de entrada e de saída, PageRank por iteração de potência (amortecimento 0,85, tolerância 1e-6, no máximo 100 iterações, massa dos nós sem saída espalhada por igual) e betweenness aproximada de Brandes |
| `history.py` | Mudança recente e mudança conjunta a partir das arestas `touches` do índice de atividade; janela de 90 dias que termina no último commit indexado (e não em hoje, para o resultado ser determinístico) |
| `attention.py` | Sinais, faixas e texto da regra; ordena e resume os hubs |
| `survey.py` | Composição e a forma da resposta |

**Pivôs sem sorteio.** A betweenness usa 100 pivôs escolhidos de forma sistemática (espaçados por igual sobre os nós em ordem de caminho,
deslocados por `PIVOT_SEED`), então duas execuções sobre o mesmo índice dão o mesmo resultado, sem gerador aleatório. Com 100 pivôs ou mais
que nós a conta é exata. Nenhuma biblioteca de grafos foi adicionada (DD-PBI-3).

**Medida** (mediana; Python puro; script fora do repositório, porque `evaluations/` é da entrega 4.2):

| Cenário | Tarjan | PageRank | Betweenness, 100 pivôs | Operação inteira |
|---|---|---|---|---|
| Repositório do Spock (3.950 arquivos de código) | 0,008 s | 0,026 s | 0,012 s | 1,27 s |
| 10.000 nós, grau 4 | 0,011 s | 0,025 s | 0,035 s (sem ciclo), 0,344 s (maior grupo cíclico com 4.523 nós) | 1,01 s |
| 10.000 nós, grau 12 | 0,025 s | 0,03 a 0,06 s | 0,25 s (sem ciclo), 1,29 s (grupo com 8.480 nós) | 2,41 s |

O PoC com networkx marcava Tarjan 0,07 a 0,09 s, PageRank 0,7 s e betweenness com 100 pivôs 1,1 a 3,1 s: a versão em Python puro ficou abaixo
nos três. A parte mais cara da operação é ler o índice e ligar as relações (0,63 s no repositório do Spock, 0,93 s com 117 mil relações), não
os algoritmos; guardar o resultado por revisão do grafo é a entrega 4.4.

### Entrega 4.7: o grafo de impacto do resultado, `ai.ack.v4` e `engineering.impact.graph.v2`

O fim de cada etapa do workflow de engenharia passa a sair como `ai.ack.v4` (schema em `contracts/schemas/intelligence/ai.ack.v4.schema.json`).
**O que mudou** é só o `output.dependencyGraph`, que passa de `engineering.impact.graph.v1` para `engineering.impact.graph.v2`. O resto do ack
(plano, impacto, evidências, juiz, ações, uso) é o do v3, campo a campo.

| | `graph.v1` (ack v3) | `graph.v2` (ack v4) |
| --- | --- | --- |
| Dependentes de um arquivo citado | só os diretos, com o tipo da relação | até `depth` saltos (2), cada um com `distance`, `strength`, `pathConfidence` e `via` |
| Dependências de um arquivo citado | um salto | um salto (igual) |
| Pontos cegos | não havia | `blindSpots`, sempre pelo menos um (`kind`, `detail`, `where`) |
| Corte | só `cut` por arquivo (índice) | `cut` por arquivo (índice ou travessia) e `cut` do grafo (`byDepth`, `byTotal`, `omitted`) |
| Frescor | não havia | `stale` (`checked`, `files`) |
| Revisão do grafo | não havia | `graphRevision`, `depth` |

Cada dependente é um nó `{file, kind, distance, strength, pathConfidence, via}`: `kind` é a relação do último salto, `strength` é a faixa
nomeada (`strong`, `probable`, `possible`) pela menor classe de confiança do caminho, `pathConfidence` é essa classe como o índice a guarda
(`resolved`, `extracted`, `declared`, `approved`, `inferred` ou `ambiguous`) e `via` é o arquivo de que o nó depende no último salto (com a
distância, a rota se refaz). **Nenhum campo é probabilidade**; o validador (`contracts.engineering.graph_ok`) recusa chave de comando,
caminho, escrita e qualquer campo fora da lista. Um nó sem `distance`, com força fora do vocabulário, com `via` absoluto ou com distância 0
é recusado, e as fixtures inválidas provam cada caso.

**Como o grafo é montado** (`workflows/engineering/reach_graph.py`, chamado por `dependencies.py`): `graph.of_files` continua dando o estado e as
dependências de um salto de cada arquivo citado; para os arquivos `read`, a operação `reach` do motor (sem passar pelo contrato de busca,
em memória) devolve os dependentes até `GRAPH_DEPTH` (2: a régua da 4.2 mostrou que o terceiro salto custa mais tempo e perde precisão por item, e o
grafo do resultado é uma leitura de apoio, não a análise completa da `spock_impact`, que vai até 6). Os pontos cegos de todas as sementes são
unidos sem repetição (teto de 40, o excesso vira uma linha `more`), os cortes se somam por salto e o `total` de cada arquivo é o que a travessia
viu (mostrados mais os que o teto cortou). O fluxo não tem a pasta do projeto no disco, então `stale.checked` é falso e o ponto cego
`stale_unchecked` diz isso; o frescor por arquivo continua sendo calculado pelo motor C# na leitura do retrato. Arquivo que o mapa não lê
(`unmapped`, `noExtractor`, `notIndexed`) sai sem itens e com o ponto cego que explica; arquivo que ficou sem tempo ou cuja leitura falhou sai
`notRead` com um ponto cego `not_indexed` (por arquivo no tempo; da leitura inteira, com `where` nulo, quando o índice falha). Nunca sai
lista de pontos cegos vazia.

**Transição.** O Python emite só `ai.ack.v4`. O `ai.ack.v3` **não foi removido**: o schema, as fixtures e o leitor do motor C# o aceitam, e quem ainda
recebe um v3 (ou um retrato guardado com `engineering.impact.graph.v1`) continua funcionando; a interface lê as duas versões do grafo. Um grafo v1
que sobreviva num checkpoint de antes da troca é descartado na hora de montar o ack (o v2 é o único que passa na conferência), e a execução
segue sem o campo, como segue sem ele quando não há impacto. O v3 sai do código em uma entrega futura, depois de nenhum índice nem retrato guardado
depender dele.

### Entrega 4.8: camada de qualidade (tamanho e complexidade por arquivo e método)

Uma camada nova do extrator, `quality` versão 1 (`extract/quality.py`), separada da `lexical` (versão 3) para a reextração por linguagem da 3.9 tocar só o que precisa: ela cobre C#, TypeScript, JavaScript e Python,
então subir a versão refaz essas quatro linguagens e deixa JSON, Java, Kotlin e Dart como estão. `extract.REVISION` e `ExtractorRevision` (C#) mudaram juntos para `ae90232a4b19`. **O esquema continua 12**: nenhuma
tabela nem coluna nova, o índice **não** é refeito; os documentos das quatro linguagens são reextraídos em lotes quando a revisão do extrator muda.

**Onde fica.** Uma linha de `index_meta` por arquivo medido, chave `metrics:<caminho>`, valor JSON versionado `{"v":1,"l","c","m","lo","br","de","g"}` (linhas, linhas de código, métodos, e o mais longo, o mais
ramificado e o mais aninhado com nome e linha; `g` marca gerado). `metrics_rows.py` grava, apaga e lê o intervalo de chaves; formato desconhecido volta como "sem medida", nunca erro. É metadado derivado do arquivo
e some com ele (`_delete`). Se uma entrega futura precisar filtrar por esses números em SQL, a coluna em `documents` pede subir o esquema.

**O contador** (`code_metrics.py`, sem árvore sintática nativa nem dependência nova, DD-PBI-3). Máscara de comentários e textos que preserva as quebras de linha; em C# e TypeScript, uma pilha de chaves classifica cada bloco
(tipo, método, controle, função anônima, outro); métodos são disjuntos (função local e lambda ficam dentro do método de fora e somam aninhamento); decisões são `if`, `for`, `foreach`, `while`, `case`, `catch`, `&&`, `||`,
`??` e ternário contados por símbolo; em Python vale o `ast` da biblioteca padrão. Arquivo gerado (`<auto-generated`, `@generated`, `.g.cs`, `.designer.cs`, `.d.ts`) é marcado e não dispara sinal; acima de 200.000
caracteres só as linhas são contadas. É aproximação, e as respostas dizem isso.

**Custo medido** (Spock, 5.440 arquivos, 3.995 de código; mediana de 3 rodadas, máquina de desenvolvimento).

| Medida | Sem a camada | Com a camada |
|---|---|---|
| `sync` de 1 arquivo alterado | 0,081 s | 0,081 s |
| `sync` de 10 arquivos alterados | 0,113 s | 0,115 s |
| `sync` de 132 arquivos alterados | 0,831 s | 0,943 s |
| `sync` inteiro (índice do zero), tempo total | 25,3 s e 23,4 s | 28,8 s e 27,2 s |
| `index.sqlite` | 232,27 MB | 233,4 MB (+0,5%) |

O contador sozinho leva 2,6 s nos 3.995 arquivos de código (0,65 ms por arquivo); no `sync` inteiro a camada soma cerca de 3,5 a 3,8 s (a extração passa de 5,1 a 5,4 s para 8,7 a 8,9 s e a gravação das 3.986 linhas,
440.551 bytes de carga, leva 0,27 s). **Isso é cerca de 15% a mais no `sync` inteiro**, que só acontece na primeira indexação e na reextração por subida de extrator; a edição de arquivos soltos, que é o que acontece
o tempo todo, não mudou. O índice cresce 0,5%, abaixo do teto de 3% da entrega. Um corte de custo possível, não feito, é medir só no primeiro acesso a `attention` em vez de na extração, ao preço de a consulta passar a escrever.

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
- **Explosão de arestas** de chamada em projeto denso: tetos por arquivo com **sinal** de corte (feito na 3.8: o arquivo que passa de 400
  arestas guarda quantas foram cortadas, e a consulta e o mapa dizem), e consulta sempre por fatia.
- **Dependência de gramática**: cada linguagem nova é um extrator com versão, gabarito e custo de manutenção; entra uma por vez.

## 10. Custo medido do esquema 6 (entregas 3.5 a 3.9 e 4.4)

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

### Entrega 3.6: extrator, confiança e evidência reais

> Medido em 2026-12-20 no repositório do Spock (5.310 arquivos de texto), antes (revisão da 3.5, `996bbb1c`) e depois, em rodadas
> intercaladas, na mesma máquina Windows local **sob carga de outras sessões** (a mesma sincronização de um índice novo levou de 11 s,
> quando a máquina estava quieta, a mais de 17 s): por isso o tempo vem como diferença entre rodadas vizinhas e como tempo de CPU,
> e o tamanho, que não depende da carga, como número exato. Nada aqui é meta.

| Medida | Antes (3.5) | Depois (3.6) | Diferença |
| --- | --- | --- | --- |
| Tamanho de `index.sqlite` | 200,2 MB | 206,6 MB | +6,4 MB (+3,2%) |
| Linhas de `edge_evidence` | 0 | 48.100 de 49.142 arestas (97,9%) | `imports` 8.011 de 8.011, `uses` 40.089 de 40.089, `tests` 0 de 1.042 |
| Tamanho de `edge_evidence` e de `ee_edge` | 0 | 5,3 MB e 1,3 MB | |
| Sincronização inteira de um índice novo, CPU | 16,3 s (16,1 a 16,5) | 17,8 s (17,3 a 18,3) | +1,5 s (+9%), três pares intercalados |
| Sincronização inteira, tempo de parede | 17,8 a 19,2 s | 20,7 a 22,9 s | +2,9 s nos mesmos três pares; mais ruidoso do que a CPU |
| Sincronização sem mudança | 0,07 s | 0,07 s | nenhuma |
| Sincronização de 132 arquivos alterados | 9,7 a 14,2 s | 9,6 a 13,4 s | nenhuma mensurável |
| `graph_rows.write` somado (CPU, dois pares) | 1,8 a 2,2 s | 2,1 a 3,4 s | aproximadamente +0,5 a +1 s |

Onde está o custo: quatro quintos do tamanho são as linhas de `edge_evidence` e um quinto é o índice `ee_edge`; o tempo extra vem da inserção das 48 mil linhas e do cálculo dos hashes, com a extração em si
dentro da variação da máquina (a posição sai dos mesmos passos que já liam o texto: `ast` em Python, o número do literal em TS e JS,
`str.find` em C#). A primeira versão da posição de C# fazia uma passada de máscara a mais e varria todos os nomes em maiúscula do arquivo:
a extração de C# dobrou (1,9 s para 3,7 s no repositório inteiro); a forma final reaproveita o mascaramento que já existia (só anota as
quebras de linha que ele engole) e procura cada tipo com `str.find`, e ficou dentro da variação. A leitura (`graph.related`,
`graph.neighbors`) não foi tocada. O que **não** foi medido: máquina de disco lento e projeto de 10.000 arquivos densos com o esquema gravado.
A regressão de tempo de sincronização inteira (+9% de CPU) é pequena e não exigiu parar; o ganho do `weight`, do `id` e do JOIN da
3.5 continua valendo, porque o esquema das arestas não mudou.

### Entrega 3.7: revisões e linha do tempo

> Medido em 2026-12-21 no repositório do Spock (5.347 arquivos de texto, 52.122 arestas), antes (esquema 7, `23a73c34`) e depois, em
> cinco execuções intercaladas (antes, depois, antes, depois, antes) na mesma máquina Windows, **sob carga de outras sessões**: por
> isso o tempo vem como a faixa das execuções, e o tamanho, que não depende da carga, como número exato. Cada execução faz uma
> sincronização inteira de um índice novo, sete sem mudança, três com 132 arquivos alterados (todos ganham uma linha; os de TS e Python
> ganham também um import novo, então o grafo muda) e sete sem mudança de novo. Nada aqui é meta.

| Medida | Antes (3.6) | Depois (3.7) | Diferença |
| --- | --- | --- | --- |
| Tamanho de `index.sqlite` depois da sincronização inteira | 213,8 MB (duas medidas, 213,77 e 213,81) | 220,4 e 221,0 MB | +7,0 MB (+3,3%) |
| Linhas de `edge_events` depois da sincronização inteira | 0 | 52.122 (a revisão 1 acrescenta o grafo inteiro) | |
| Sincronização inteira, CPU | 13,0 s nas duas medidas mais quietas (14,4 s na primeira) | 13,4 e 13,7 s | cerca de +0,5 s (+4%), dentro da variação entre rodadas vizinhas |
| Sincronização inteira, tempo de parede | 13,8 a 14,6 s | 14,3 e 14,9 s | dentro da variação |
| Sincronização sem mudança | 0,045 a 0,050 s | 0,048 e 0,051 s | nenhuma |
| Sincronização de 132 arquivos alterados, CPU | 8,2 a 9,0 s | 8,3 a 9,0 s | nenhuma mensurável |
| Crescimento do índice por revisão de 132 arquivos | +0,55 a +0,69 MB | +0,58 a +0,72 MB | +0,03 MB (os eventos são poucas dezenas de linhas) |

Onde está o custo: quase todo o +7 MB é a revisão 1, que registra cada aresta existente como `added` (52 mil linhas de `edge_events` com
`kind`, `source_id` e `target_key`, e o índice `edge_events_revision`). Dali em diante o custo é proporcional ao que muda: as três revisões
seguintes juntas somam 264 eventos. Cada índice reconstruído (mudança de esquema, ou o primeiro de um projeto) paga a revisão 1 de novo.
Uma alternativa, não adotada, é tratar a primeira revisão de um índice vazio como a base e não gravar os eventos dela (-7 MB): ela custa
a regra "a primeira sincronização não tem `added`", e quem pedir `since(0)` não veria o grafo inteiro. Fica para o dono decidir se o
tamanho incomoda; com a janela de 200 revisões, a revisão 1 sai do detalhe e vira resumo mensal sozinha. O que **não** foi medido: máquina de disco lento, projeto
de 10.000 arquivos densos e a poda com a janela cheia no projeto real (os testes cobrem a poda com 230 revisões; cada poda é uma agregação e um `DELETE` por índice de revisão).

### Entrega 3.8: módulo pelo manifesto e sinal de corte

> Medido em 2026-12-21 no repositório do Spock, na revisão fixa `1bc44408` (5.369 arquivos de texto, 59.880 arestas), antes (esta revisão sem a
> entrega) e depois, em três sincronizações inteiras de um índice novo cada, **em sequência e não intercaladas**, na mesma máquina Windows, com
> as duas rodadas sem outro trabalho pesado em paralelo. Cada rodada faz também sete sincronizações sem mudança e uma com 132 arquivos
> alterados. O tempo vem como as três medidas (CPU do processo); o tamanho e as contagens são exatos. Nada aqui é meta.

| Medida | Antes (3.7) | Depois (3.8) | Diferença |
| --- | --- | --- | --- |
| Tamanho de `index.sqlite` | 226,32 MB | 226,51 MB | +0,19 MB (+0,08%) |
| Sincronização inteira, CPU | 14,06, 14,16 e 14,39 s | 14,05, 14,06 e 14,53 s | dentro da variação |
| Sincronização inteira, tempo de parede | 14,43, 14,68 e 15,21 s | 14,80, 14,95 e 15,35 s | cerca de +0,3 s, dentro da variação |
| Sincronização sem mudança | 0,053 a 0,056 s | 0,053 a 0,058 s | nenhuma |
| Sincronização de 132 arquivos alterados, CPU | 8,16, 8,22 e 8,45 s | 7,98, 8,09 e 8,20 s | nenhuma mensurável |
| Arestas (`edges`), com o resumo de `(source, kind, target)` ordenado | 59.880, `1f423e2d3305…` | 59.880, `1f423e2d3305…` | idênticas |

**Módulos.** De 10 módulos distintos para 23. **4.189 dos 5.369 arquivos (78%) mudaram de módulo**, e nenhuma das mudanças junta o que estava
separado:

| Antes | Depois | Arquivos |
| --- | --- | --- |
| `desktop` | `@mariliz/desktop-ui` | 2.234 |
| `runtime` | `Mariliz.Application` | 1.119 |
| `runtime` | `Mariliz.Application.Tests` | 482 |
| `runtime` | `Mariliz.Infrastructure` | 140 |
| `desktop` | `@mariliz/desktop-host` | 114 |
| `runtime` | `Mariliz.Core` | 52 |
| `runtime` | `Mariliz.Runtime.IntegrationTests`, `Mariliz.Infrastructure.Cloud`, `Mariliz.Runtime`, `Mariliz.Cli`, `Mariliz.Browser` | 14, 11, 11, 6 e 3 |
| `intelligence` | `oracle` e `oracle_dart` (os dois projetos de apoio da medição de Dart e de C#) | 2 e 1 |

Exemplos: `runtime/Mariliz.Browser/PlaywrightAdapter.cs` deixa de estar em `runtime` (1.839 arquivos de nove projetos) e passa a `Mariliz.Browser`;
`runtime/tests/Mariliz.Application.Tests/AckStatusTests.cs` passa a ser do projeto de testes, e a ligação dele com o código de produção passa a
cruzar módulos (antes ficava toda dentro de `runtime`); `desktop/ui/eslint.config.js` e os demais 2.233 arquivos da tela passam a
`@mariliz/desktop-ui`, separados de `@mariliz/desktop-host`; `intelligence/evaluations/poc/oracles/roslyn/Program.cs` sai de `intelligence`.
Ficaram como estavam os arquivos sem manifesto acima (`contracts`, `docs`, `scripts`, `.github`, a raiz) e os do Rust de `desktop/launcher`, que
não tem leitor de manifesto (`Cargo.toml` fica fora do alcance).

**Corte.** No Spock nenhum arquivo passa de 400 arestas: `edges_dropped` é 0 em todos os 5.369 (o maior arquivo tem 346). Nas bibliotecas Python
vendoradas de `intelligence/packages` (1.270 arquivos de código, 16.953 arestas, fora do índice do produto) o maior tem 225. Com um limite de 200 seriam 3
arquivos e 361 arestas no Spock; com 400, 800 ou mais, nenhum. Por isso o limite fica em 400: sem arquivo cortado não há o que o aumento
compre, e o aumento custa índice. Os testes cobrem o corte com arquivos sintéticos (no limite, 37 e 50 arestas acima dele, e a camada de Dart).

O custo do sinal é uma coluna inteira por documento e o mapa de manifestos lido uma vez por `sync` (uma consulta sobre as chaves `manifest:`).
A atribuição de módulo de todo o índice só roda quando o conjunto de manifestos muda: na primeira sincronização ela refaz o módulo do que foi
gravado antes do manifesto; nas seguintes, só quando um manifesto é criado, apagado ou muda de nome ou de lista de workspaces. O que **não** foi
medido: máquina de disco lento, projeto de 10.000 arquivos densos, e um repositório com centenas de manifestos que mudam juntos (a reatribuição
é uma passada pelos documentos com `UPDATE` só nos que diferem).

### Entrega 3.9, segunda parte: reextração por linguagem

> Medido em 2026-12-21 no repositório do Spock, na revisão fixa `5cc3a74c` (5.372 arquivos de texto), antes (o código da primeira parte da
> 3.9, esquema 9) e depois (esta parte, esquema 10), em cinco execuções intercaladas (antes, depois, antes, depois, antes) na mesma máquina
> Windows, sem outro trabalho pesado em paralelo. Cada execução faz uma sincronização inteira de um índice novo, sete sem mudança e uma com
> 132 arquivos alterados; as do "depois" fazem ainda duas versões de extrator em sequência (Dart e léxica) com o texto na mão. O tempo vem como
> as medidas de cada execução (CPU do processo); o tamanho e as contagens são exatos. Nada aqui é meta.

| Medida | Antes (3.9 parte 1) | Depois (3.9 parte 2) | Diferença |
| --- | --- | --- | --- |
| Tamanho de `index.sqlite` | 216,33, 216,32 e 216,32 MB | 216,40 e 216,39 MB | +0,07 MB (+0,03%, a coluna `extractor_fp`) |
| Sincronização inteira, CPU | 14,48, 14,83 e 14,06 s | 14,12 e 14,16 s | dentro da variação |
| Sincronização inteira, tempo de parede | 15,02, 15,43 e 14,96 s | 14,96 e 14,70 s | dentro da variação |
| Sincronização sem mudança, CPU (mediana de 7) | 0,06 s | 0,06 s | nenhuma |
| Sincronização de 132 arquivos alterados, CPU | 8,33, 8,55 e 8,44 s | 8,64 e 8,05 s | nenhuma mensurável |
| `manifest` dos 5.372 documentos (melhor de 7) | 6,4 ms | 9,8 ms | +3,4 ms (uma comparação de resumo por documento; nesta medida 4.481 deles saíam marcados) |

A leitura do grafo (`related`, `neighbors`, abrir o mapa, `summary`) não mudou nesta parte (só um `resolve()` na pasta do projeto em
`neighbors`), então os tempos da primeira parte valem.

**A reextração, só no código novo (duas execuções):**

| Versão que subiu | Documentos refeitos | Tempo |
| --- | --- | --- |
| Dart (o Spock não tem arquivo Dart) | 0 | 0,05 a 0,08 s: nenhum documento de outra linguagem é tocado |
| Léxica (TypeScript, JavaScript, Python, C#, JVM e outras: 4.481 dos 5.372) | 4.481, em 9 chamadas de `sync` (8 de 500 e uma de 481) | cada chamada de 1,4 a 4,3 s de CPU; soma de 22,9 e 23,2 s, contra 14,1 s para reconstruir o índice inteiro |

Os quatro primeiros lotes são os mais lentos (2,7 a 4,3 s) e os cinco últimos levam 1,4 a 2,3 s. A causa não foi investigada (as fontes
chegam em ordem de prioridade, então o tamanho dos arquivos de cada lote é a hipótese). A primeira versão, que apagava o FTS documento a
documento, levava 27,7 a 32,6 s por lote de 500 (soma de 267 s). Cada chamada ainda paga a estimativa do idioma do código, que o `sync`
refaz sempre que grava algo (cerca de 1 s no Spock, lido num perfil de 60 documentos).

O que **não** foi medido nesta parte: o custo do lado C# (medido no esquema 11, abaixo), máquina de disco lento e projeto de 10.000
arquivos densos.

### Follow-ups da 3.9 (esquema 11)

> Medido em 2026-12-21 numa cópia congelada do repositório do Spock na revisão `e7cfc102` (5.383 arquivos de texto aceitos pelo índice,
> o mesmo conjunto antes e depois), na mesma máquina Windows, sem outro trabalho pesado em paralelo: o código da 3.9 parte 2 (esquema
> 10) e o desta entrega (esquema 11) em cinco execuções intercaladas (antes, depois, antes, depois...). Cada execução faz uma
> sincronização inteira de um índice novo, uma sem mudança e, a partir de uma cópia do índice pronto, três repetições de 1, 10 e 132
> arquivos alterados (15 medidas por tamanho e por lado). O tempo vem como CPU do processo (e o de parede onde importa); o tamanho e as
> contagens são exatos. Nada aqui é meta.

| Medida | Antes (esquema 10) | Depois (esquema 11) | Diferença |
| --- | --- | --- | --- |
| Tamanho de `index.sqlite` | 219,24 e 219,25 MiB | 207,17 e 207,18 MiB | -12,07 MiB (-5,5%: a tabela `edges` e seus dois índices) |
| Sincronização inteira de um índice novo, CPU | 14,47 a 14,80 s (mediana 14,53) | 13,58 a 14,42 s (13,62) | -6% (a escrita dupla some) |
| Sincronização inteira, tempo de parede | 15,02 a 15,87 s (15,18) | 13,99 a 16,43 s (15,37) | dentro da variação |
| Sincronização sem mudança, CPU | 0,05 s | 0,05 s | nenhuma |
| 1 arquivo alterado, CPU (mediana) | 0,59 s | 0,08 s | -86% |
| 10 arquivos alterados, CPU (mediana) | 1,11 s | 0,09 s | -92% |
| 132 arquivos alterados, CPU (mediana) | 8,27 s | 1,14 s | -86% |
| 1, 10 e 132 arquivos alterados, parede (mediana) | 0,77, 1,29 e 8,66 s | 0,32, 0,25 e 1,38 s | |

O tempo de parede de uma edição pequena tem valores atípicos (até 4,5 s do lado novo, que parecem ruído de disco), por isso a mediana. Onde foi o ganho: das edições, o FTS por `rowid` (de 57 ms por documento para microssegundos) e a estimativa do idioma que
uma edição sem nome novo não refaz (0,6 s de uma edição de um arquivo). A sincronização inteira ganha só a escrita dupla.

**Atualização em rodadas** (o que o motor faz num projeto novo: a lista inteira a cada rodada, texto de até 1,5 milhão de caracteres,
29 rodadas no Spock; só o Python, 3 execuções de cada lado): 23,5 a 23,7 s de CPU antes, **15,8 a 16,0 s depois** (-32%). Com perfil, a
estimativa do idioma era 19,5 s dos 40,6 s e passou a 1,3 s (duas chamadas em vez de 29).

**Reextração da linguagem léxica inteira** (os 5.383 documentos marcados como velhos, 11 chamadas de `sync` de até 500 documentos, só o
Python, 3 execuções de cada lado): CPU 26,3 a 26,9 s antes e **18,4 s depois** (-31%); tempo de parede 30,1 a 30,2 s e 21,6 a 22,7 s. Cada
chamada deixou de pagar a estimativa do idioma (nenhum nome mudou) e o FTS saiu por `rowid` em vez do lote.

**O custo do lado C#** (motor e Python de verdade, repositório do Spock, 5.272 fontes entre arquivos e documentos do motor; os pedidos de
gravação são de até 1,5 milhão de caracteres porque é o teto de texto de uma rodada do motor; uma execução de cada cenário):

| Cenário | Tempo total | Pedidos de gravação | Textos enviados (caracteres) | Tempo dentro do Python | Fora do Python (leitura, hash, envio) | Alocado no motor |
| --- | --- | --- | --- | --- | --- | --- |
| Primeira indexação, índice vazio | 35,8 s | 22 | 5.272 (31,9 milhões) | 19,6 s | 16,2 s | 1,24 GB |
| Subida da camada léxica (todas as linguagens, 5.255 velhos) | 38,7 s | 23 | 5.255 (31,8 milhões) | 23,0 s | 15,7 s | 1,34 GB |
| Subida do extrator de C# (1.743 velhos) | 22,4 s | 9 | 1.743 (11,5 milhões) | 14,8 s | 7,6 s | 0,69 GB |
| Subida do extrator de TypeScript (1.937 velhos) | 11,2 s | 7 | 2.007 (7,9 milhões) | 4,9 s | 6,3 s | 0,61 GB |
| Subida do extrator de Dart (nenhum arquivo) | 2,8 s | 1 | 0 | 0,06 s | 2,8 s | 0,36 GB |

- **O lote cabe sempre**: nenhum pedido passa de 1.500.000 caracteres nem de 544 textos; o `manifest` de 5.272 documentos leva 24 ms.
- **Memória de pico** (conjunto de trabalho do processo do motor e do maior processo Python aberto durante o teste): motor 224 MB na
  primeira indexação, 228 MB na subida total e 227 MB na de C#; Python 109 MB na primeira indexação e 105 MB na subida total. O motor
  segura o texto de uma rodada por vez, não o do projeto.
- **O pior caso** (camada léxica, tudo velho) custa o mesmo que uma primeira indexação, e acontece uma vez por versão nova dessa camada.
  Uma camada de uma linguagem reenvia só os arquivos dela, e uma linguagem que o projeto não tem custa a leitura dos arquivos para conferir o
  hash (2,8 s e 0,36 GB alocados no Spock) e nenhum texto.
- Os tempos de Python desta tabela (19,6 s para a primeira indexação) incluem a conversa por HTTP no processo do motor; os do bloco anterior
  são só o Python, sem ela.

O que **não** foi medido: máquina de disco lento, projeto de 10.000 arquivos densos com o esquema 11, e a subida de uma camada com o motor
no caminho rápido pelo git (a medida usa a conferência completa, que lê todos os arquivos; o caminho rápido lê menos).

### Entrega 4.4: cache de resultados de análise (esquema 12)

Medido em 2026-12-21, Python puro, mediana, máquina de desenvolvimento. Dois índices: o do Spock (5.415 documentos, `index.sqlite` de 206,6 MiB, revisão fixada) e um sintético de 10.000
arquivos TypeScript que se importam de verdade (grafo com concentradores, grau 4, o da PoC; 31,0 MiB). O hub do Spock é o tipo C# com 200 dependentes diretos (o teto de `MAX_INCOMING`), o do sintético também.
*Miss* é a primeira pergunta depois de um `sync` (3 medidas, cache limpo a cada uma); *hit* é a repetida (5 medidas). As duas são a chamada inteira de `reach.reach` e `survey.attend`, com a hora e o `stale` refeitos.

| Pergunta | Spock, miss | Spock, hit | 10 mil arquivos, miss | 10 mil arquivos, hit |
|---|---|---|---|---|
| `reach` do hub, profundidade 1 | 50 ms | 2,5 ms | 21 ms | 2,2 ms |
| `reach` do hub, profundidade 3 | 872 ms | 3,5 ms | 689 ms | 2,8 ms |
| `reach` do hub, profundidade 6 | 1.135 ms | 3,1 ms | 793 ms | 3,2 ms |
| `attention` do projeto | 495 ms | 3,2 ms | 649 ms | 2,0 ms |

O miss é o que a 4.1 e a 4.3 já mediam (o cache não o piora: a gravação cabe nos milissegundos que sobram do cálculo), e o hit é dominado por abrir a sessão e decodificar o JSON, não pelo tamanho da
travessia. No índice de 10 mil arquivos o miss da profundidade 3 (689 ms) fica dentro do orçamento p95 que a régua da 4.2 fixou para ele (1.000 ms), e o de 1 salto (21 ms) dentro dos 70 ms; a profundidade 2 (650 ms) não foi medida.

**Custo do `sync`.** A invalidação é um `DELETE` e um `UPSERT` do carimbo, na transação que o `sync` já abriu. Medido com o cache cheio (uma travessia de profundidade 3 guardada antes de cada `sync`), 8 rodadas
com a ordem alternada, alterando 1, 10 e 132 arquivos, contra a mesma chamada com `cache.invalidate` desligado (o "antes"):

| Arquivos alterados | Spock, antes | Spock, depois | 10 mil arquivos, antes | 10 mil arquivos, depois |
|---|---|---|---|---|
| 1 | 73,6 ms | 73,9 ms | 66,9 ms | 69,5 ms |
| 10 | 96,9 ms | 105,1 ms | 78,7 ms | 72,4 ms |
| 132 | 694,7 ms | 694,5 ms | 174,2 ms | 181,5 ms |

A diferença está dentro da variação entre rodadas (a ordem das duas colunas muda de sinal entre as linhas): a invalidação não é mensurável. O `sync` não paga mais nada além disso: um `sync` em que
nada mudou não toca na tabela.

**Crescimento do `index.sqlite`.** Os quatro resultados típicos (`reach` do hub a 1, 3 e 6 saltos e `attention` do projeto) somam 505 KB de carga no Spock (+0,15% do arquivo) e 273 KB no sintético (+0,53%).
No pior caso, 520 perguntas distintas de `reach` a 3 saltos de concentradores (cada carga entre 100 e 200 KB), o teto do conjunto (2% do índice, entre 512 KiB e 4 MiB) segura o crescimento em 1,95% no Spock
(37 resultados, 3,92 MiB) e 2,02% no sintético (11 resultados, 0,61 MiB). Com o teto fixo de 16 MiB que a primeira versão tinha, o mesmo caso fez o Spock crescer 7,8% e o sintético 13%, acima do limite de 3% que a entrega
se deu, e por isso o teto passou a acompanhar o índice. O arquivo não encolhe quando o `sync` apaga os resultados (o SQLite reaproveita as páginas livres na próxima gravação, sem `VACUUM`), então o tamanho é o do
pico, não o de cada momento.

O que **não** foi medido: disco lento, e um `sync` de outro processo em disputa de verdade com uma consulta lenta (a corrida é coberta por teste com duas conexões, não por medida).
