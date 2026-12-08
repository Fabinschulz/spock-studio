# Auditoria da busca do Spock (fase 1 da Search Intelligence)

> Conferido no código em 2026-12-07, no commit `967871bb` do master. Tudo aqui foi lido do código e dos testes, não da
> documentação anterior. Onde um número foi medido, a medição está descrita. Onde o código não permite afirmar, está dito.
>
> É o retrato de antes da instrumentação. A fase 3a, feita depois, acrescentou o rastro à resposta da busca
> ([METRICAS.md §3.1](METRICAS.md)) sem mudar o cálculo descrito aqui: nota e canal de cada resultado agora saem do Python
> em `trace`, e continuam sem ser gravados em lugar nenhum até a fase 3b.

## 1. Resumo

- A busca é **lexical e híbrida**: BM25 do SQLite FTS5 sobre os trechos, mais uma busca exata na tabela de símbolos, fundidas
  por **Reciprocal Rank Fusion** com `k = 60`. Não há vetor nem modelo na recuperação (a PoC do vetor foi encerrada sem adoção).
- A nota final de um resultado **é a soma do RRF**, com um desempate pequeno e dois pesos. **O valor do BM25 não entra na nota
  final**: ele só decide a posição do trecho no canal lexical, e é a posição que o RRF usa.
- **Nenhuma execução de busca é registrada hoje.** A nota e o canal de cada resultado são calculados no Python e descartados
  antes de a resposta sair para o motor. Tempo, candidatos por canal e eliminações não são medidos em lugar nenhum.
- Recall@k, hit@k e MRR **existem como Evals**, com gabarito escrito à mão, sobre corpora de avaliação. Não existem para o
  projeto da pessoa, e Precision@K e NDCG não são calculados em lugar nenhum.

## 2. Fluxo real de recuperação

```text
quem chama (IDE pelo MCP, tela do mapa, Context Engine, resumo do pedido)
  -> ProjectIndexSearch.SearchAsync (.NET, ponto único)
  -> POST /v1/knowledge/search (loopback, ai.knowledge.search.v1)
  -> knowledge.lookup.lookup -> knowledge.retrieval.search (Python)
       1. nomes de código na pergunta? -> roda a recuperação duas vezes (pergunta inteira e só os nomes)
       2. expansão pt -> en pelo glossário
       3. canal lexical (FTS5 + BM25)      3'. canal de símbolos (tabela symbols)
       4. fusão por RRF, por trecho
       5. desempate por cobertura dos termos
       6. pesos: teste (0,5) e nome só em comentário (0,5)
       7. par teste/arquivo testado pelo mapa estrutural (entra sem ter sido achado)
       8. filtro de stack
       9. ordenação, teto de 2 trechos por arquivo, corte no limite
  <- lookup devolve caminho, hash, título, linha, tipo, corpo e data de indexação (sem nota e sem canal)
  -> o motor confere cada trecho contra as regras de conhecimento de agora (retidos, defasados)
```

Três chamadas não passam pelo motor .NET: o workflow de engenharia (`workflows/engineering/nodes.py`), a prévia
(`workflows/engineering/preview.py`) e a investigação de gestão (`workflows/investigation/nodes.py`) chamam
`retrieval.search` dentro do próprio processo Python.

| Etapa | Onde | O que faz, de fato |
| --- | --- | --- |
| Entrada | `contracts/messages.py` | Consulta de 1 a 300 caracteres, limite de 1 a 10. A tela do mapa aceita até 200 caracteres e sempre pede 10 |
| Canal de menção | `retrieval.search`, `_mention_names`, `_fuse_mention` | Se a pergunta traz um nome de código de 6 ou mais caracteres (`OrderService`, `order_service`) e não há filtro de prefixo, a recuperação inteira roda duas vezes com profundidade 50: a pergunta toda e só os nomes. As duas listas finais são fundidas por um segundo RRF (`k = 60`) |
| Expansão | `query_expand.expand` | Glossário fixo português para inglês, sem modelo. No máximo 6 termos acrescentados |
| Normalização da consulta | `index.query_terms` | Palavras de 2 ou mais letras ou dígitos; as de menos de 4 só entram se tiverem maiúscula ou dígito (`Pix`, `v2`); uma lista de 69 stopwords sai; minúsculas; sem repetição; **no máximo 12 termos** |
| Canal lexical | `index.lexical` | `MATCH` com os termos ligados por `OR`. Plural vira prefixo do singular (`"trecho"*`). Ordena por `bm25(chunks_fts, 1.0, 3.0)` e traz **até 50 candidatos**. Commits (`@activity/`) ficam de fora, a não ser que a busca os peça |
| Canal de símbolos | `index.symbols`, `retrieval.identifiers` | Só para palavras com cara de identificador (camelCase, snake_case, nome com ponto ou hífen, id de requisito, palavra com maiúscula no meio da frase). Três níveis: nome exato, membro final de um nome qualificado, e nome que contém um radical do glossário de 6 ou mais letras. Até 50 candidatos |
| Fusão | `retrieval._rank` | RRF por `chunkId`: o mesmo trecho achado pelos dois canais vira um candidato só, com a soma das duas parcelas |
| Desempate | `retrieval._coverage` | Soma `0,0002 × (termos da consulta presentes no título e no corpo) / (termos da consulta)`. É menor que um degrau do RRF |
| Pesos | `retrieval._rank` | Trecho de arquivo de teste vale metade, salvo se a pergunta fala de testes. Trecho de código que só cita o nome perguntado em comentário vale metade, salvo se veio do canal de símbolos |
| Mapa estrutural | `retrieval._relate` | Para os 3 melhores arquivos, o par de teste e arquivo testado entra na lista mesmo sem ter casado, com nota `0,999 ×` a de quem o puxou. O reforço de vizinhos (`NEIGHBOR_BOOST`) está em `0,0`: desligado por medição |
| Filtro de stack | `retrieval._rank` | Documento marcado com `technologies:` de outra stack sai. Documento sem marca vale para todos |
| Deduplicação | `retrieval._rank` | Por `chunkId` na fusão. Depois, **no máximo 2 trechos por arquivo** |
| Ordenação final | `retrieval._rank` | Nota decrescente; empate pelo `chunkId` em ordem alfabética. O resultado é determinístico |
| Conferência | `ProjectIndexSearch.SearchAsync` | Cada trecho é conferido contra as regras de conhecimento de agora. O que saiu das regras, não existe mais ou é de fonte externa é **retido**. Arquivo que mudou depois da indexação é marcado como defasado |

### Sem correspondência

| Situação | O que acontece |
| --- | --- |
| Consulta só com stopwords ou palavras curtas | `query_terms` devolve lista vazia e o canal lexical não consulta o índice. Só o canal de símbolos pode achar algo |
| Índice ainda não criado | Lista vazia, e a resposta diz `indexed: false`. A tela mostra `notIndexed` |
| Inteligência local parada | A tela devolve `unavailable` sem tentar buscar |
| Consulta que o FTS5 recusa | `KnowledgeError("consulta inválida")` |
| Achou, mas tudo foi retido | A IDE recebe a contagem dos retidos e nenhum trecho |

## 3. Algoritmos e parâmetros

### 3.1 Índice (SQLite FTS5)

Um arquivo `index.sqlite` por projeto, fora do projeto, reconstruível (`SCHEMA_VERSION = 5`).

```sql
CREATE VIRTUAL TABLE chunks_fts USING fts5(
    body, terms, chunk_id UNINDEXED, project_id UNINDEXED,
    tokenize = 'unicode61 remove_diacritics 2'
);
```

- **Unidade indexada:** o trecho, não o arquivo. O corte é estrutural (declaração, seção de Markdown), com âncora estável e
  corpo de até 1.600 caracteres; o arquivo entra inteiro, até 400.000 caracteres e 8.000 trechos.
- **Duas colunas pesquisáveis:** `body` (o texto do trecho) e `terms` (o título e os símbolos do trecho, inteiros e quebrados
  em palavras: `ChargeRecurring` vira `charge recurring`).
- **Tokenização:** `unicode61` com remoção de acentos. Não há radicalização: o plural é tratado na consulta, não no índice.

### 3.2 BM25

O Spock chama `bm25(chunks_fts, 1.0, 3.0)`: a coluna `terms` pesa 3 vezes a coluna `body`. É a função do próprio FTS5:

```text
bm25(D, Q) = -1 × Σ  IDF(q) × f(q, D) × (k1 + 1) / ( f(q, D) + k1 × (1 - b + b × |D| / avgdl) )
                q∈Q

IDF(q) = ln( (N - n(q) + 0,5) / (n(q) + 0,5) )
```

- `f(q, D)` é a frequência do termo no trecho, somada pelas colunas com o peso de cada uma (1,0 e 3,0).
- `|D|` é o tamanho do trecho em tokens; `avgdl`, o tamanho médio; `N`, o total de linhas do índice; `n(q)`, quantas têm o termo.
- `k1 = 1,2` e `b = 0,75` são constantes do FTS5. O Spock não as altera.
- **O FTS5 multiplica por -1:** o valor bruto é negativo e **quanto menor (mais negativo), melhor**. O Spock ordena por ele
  assim, e ao montar o candidato guarda `round(-bm25, 4)`: um número positivo em que maior é melhor.
- Termo presente em mais da metade das linhas tem IDF não positivo, e o FTS5 troca por `0,000001`. Na medição desta auditoria
  (4 arquivos, 8 trechos, SQLite 3.49.1) o termo `frete` deu valores brutos entre `-1,85e-06` e `-8,41e-07`, que o
  arredondamento de 4 casas transforma em `0,0`. **Zero aqui não quer dizer "não casou".**

### 3.3 Canal de símbolos

Não há pontuação calculada. A ordem é o nível do casamento (exato, membro final, radical) e, dentro do nível, o `chunkId` em
ordem alfabética. Os valores `1,0`, `0,5` e `0,35` que o canal devolve são rótulos fixos do nível, não uma medida de
similaridade, e não entram na nota final.

### 3.4 RRF (as duas fusões)

Primeira fusão, entre os canais, dentro de `_rank`:

```text
RRF(d) = Σ  1 / (60 + posição_c(d))        c ∈ { lexical, símbolos }
```

Segunda fusão, só quando a pergunta nomeia código, entre as duas rodadas (`_fuse_mention`):

```text
nota(d) = Σ  1 / (60 + posição_r(d))       r ∈ { pergunta inteira, só os nomes }
```

A posição começa em 1. A constante `60` é `RRF_K` em `retrieval.py`. Na segunda fusão a nota da primeira é descartada: o que
entra é a posição do trecho em cada lista final.

### 3.5 Nota final de um resultado

Sem o canal de menção:

```text
nota = ( 1/(60 + pos_lexical) + 1/(60 + pos_símbolos) + 0,0002 × cobertura ) × peso_teste × peso_comentário
```

Cada parcela do RRF só existe se o canal achou o trecho. `cobertura` vai de 0 a 1; os pesos valem 1 ou 0,5. O teto teórico é
`2/61 + 0,0002 ≈ 0,032987`. Com o canal de menção, a nota é a soma da segunda fusão, com teto `2/61 ≈ 0,032787`.

Um trecho que entrou pelo mapa estrutural tem nota `0,999 ×` a do arquivo que o puxou.

## 4. O que existe hoje de diagnóstico e métrica

| Dado | Onde nasce | Persistido? |
| --- | --- | --- |
| Documentos e trechos indexados, arquivos cortados no teto, índice válido | `index.sync` (`documents`, `chunks`, `truncated`, `valid`) | Não: sai na resposta da sincronização |
| Arquivos permitidos, indexados, desatualizados, pendentes, órfãos | `engineering.knowledge` (o mapa de conhecimento) | Não: é lido do índice e do disco a cada pedido |
| Índice existe ou não | `indexed` na resposta da busca | Não |
| Trechos devolvidos pelo Python, entregues e retidos | `IndexSearchResult` (`Found`, `Delivered`, `Withheld`) | Não |
| Trecho defasado, e por qual dependência | `IndexedHit.Stale`, `StaleVia` | Não |
| Nota final e canal do resultado (`lexical`, `symbol`, `relation`, `fused`) | `retrieval._rank` | **Não, e é descartado** em `lookup._hit` |
| Chamada de `search_project` e do resumo do pedido pela IDE | Arquivo de auditoria (`ide.context_read`): ferramenta, quantidade de itens, caminhos, cliente | Sim, **só quando houve ao menos um trecho entregue**, sem o texto da consulta e sem a duração |
| Fontes de cada pacote de contexto entregue | `context-deliveries/` | Sim, mas é o pacote, não a busca |
| Recall@k, hit@k, MRR, contaminação | `intelligence/evaluations/` | Só o que alguém grava em `history.jsonl` |

## 5. Métricas disponíveis, deriváveis e que pedem instrumentação

### 5.1 Disponíveis sem mudar nada

- Documentos e trechos indexados; arquivos permitidos, desatualizados, pendentes e órfãos (por projeto, no instante da leitura).
- Por busca, enquanto a resposta está na mão: trechos entregues, retidos e defasados.
- Evals com gabarito: Recall@3 e MRR do corpus sintético (14 casos, com gate em teste), Recall@3, MRR e contaminação das
  referências (20 casos), hit@5, Recall@5 e MRR das 42 perguntas de IDE no projeto sintético.

### 5.2 Deriváveis com segurança do que já existe

- **Buscas da IDE com resultado, por dia:** contando as linhas `ide.context_read` de `search_project` no arquivo de auditoria.
  É um piso: busca sem resultado não é gravada.
- **Arquivos mais entregues à IDE:** dos caminhos dessas mesmas linhas (até 20 caminhos por linha).
- **Precision@K e NDCG@K binário dos Evals:** os gabaritos (`expect`) permitem calcular, com a ressalva de que a lista de
  esperados não é exaustiva (ver §6).

### 5.3 Pedem instrumentação

| Métrica pedida | O que falta |
| --- | --- |
| Consultas executadas, taxa de consultas sem resultado | Registrar cada execução, inclusive a que não achou nada |
| Tempo total e por etapa | Medir no Python (expansão, lexical, símbolos, fusão, mapa) e no motor (ida e volta, conferência) |
| Candidatos por canal | Contar o que `index.lexical` e `index.symbols` devolvem antes da fusão |
| Eliminados por filtro e por deduplicação | Contar o que sai no filtro de stack, no teto por arquivo e no corte do limite |
| Posição, nota e canal de cada resultado | Parar de descartar `score` e `retriever` em `lookup._hit` |
| Posição e valor do BM25 por resultado, nível do símbolo, parcelas do RRF, cobertura e pesos | Guardar durante `_rank` o que hoje é somado e esquecido |
| Termos que casaram | `snippet()` é chamado com marcadores vazios. Dá para pedir os marcadores ou comparar os termos normalizados com o corpo |
| Estratégia da execução | Dizer se houve expansão, canal de menção e mapa |

Nada disso pede trocar algoritmo. É devolver o que o cálculo já produz e contar o que já passa pelas etapas.

## 6. Limitações e riscos de interpretação

1. **O BM25 não é a nota.** Mostrar o BM25 como "a pontuação" do resultado estaria errado: ele decide a posição no canal
   lexical e mais nada. A tela precisa separar "posição e valor no canal" de "nota final".
2. **Nenhuma nota é percentual nem probabilidade.** O RRF vai de 0 a cerca de 0,033. Dividir pelo teto para chegar a "100%"
   inventaria uma escala que o mecanismo não tem.
3. **Há duas escalas de nota final.** Com e sem o canal de menção, a nota é calculada de formas diferentes (§3.5). Um
   histograma que junte as duas mistura coisas distintas; a execução precisa dizer qual fusão produziu a nota.
4. **O rótulo `fused` tem dois sentidos.** Em `_rank` quer dizer "achado por mais de um canal". Em `_fuse_mention` quer dizer
   "apareceu nas duas rodadas". Hoje o segundo sobrescreve o primeiro. Na medição desta auditoria, um trecho achado só pelo
   canal lexical saiu rotulado `fused`. A instrumentação precisa guardar os canais de verdade, não o rótulo.
5. **O sinal do BM25 é invertido pelo Spock, e o arredondamento esconde valores.** O bruto do FTS5 é negativo; o Spock guarda
   o oposto com 4 casas. A tela deve dizer qual dos dois mostra, e a instrumentação deve guardar o bruto sem arredondar.
6. **O IDF vem do índice inteiro do projeto,** inclusive dos commits (`@activity/`) que a busca comum exclui do resultado. O
   mesmo termo tem BM25 diferente em projetos diferentes: valores de BM25 não se comparam entre projetos nem entre consultas.
7. **"Candidatos" não é "documentos pesquisados".** O FTS5 consulta o índice invertido de todos os trechos, mas só os 50
   melhores de cada canal viram candidatos. "Documentos indexados" é o tamanho do corpus; "candidatos" é o que entrou na fusão.
8. **A unidade é o trecho.** "Resultados" são trechos; vários podem ser do mesmo arquivo (até 2). Contar arquivos e contar
   trechos dão números diferentes, e a tela precisa dizer qual conta.
9. **`found` muda de sentido entre camadas.** No motor é o que o Python devolveu antes da conferência. Na tela do mapa é
   quantos trechos de arquivo foram entregues. A instrumentação precisa de nomes distintos para cada contagem.
10. **Os Evals não medem o projeto da pessoa.** Os números de Recall e MRR são de corpora de avaliação. O gabarito lista o que
    precisa aparecer, não tudo o que é relevante: Precision calculada sobre ele é um piso, e o Recall é sobre os esperados
    conhecidos.
11. **As buscas internas do Python** (workflow, prévia, investigação) não passam pelo ponto único do motor. Instrumentar só
    o motor deixa essas execuções de fora.
12. **A auditoria de hoje subconta.** Busca da IDE sem resultado não é gravada, então a taxa de consultas sem resultado não
    se deriva dela.
13. **Palavra curta com maiúscula vira termo.** `query_terms` deixa passar palavra de menos de 4 letras quando ela tem
    maiúscula ou dígito, para não perder sigla (`RRF`, `Pix`, `v2`). A primeira palavra de uma frase também tem maiúscula:
    em "Se eu mudar o ShippingCalculator, o que quebra?", `se` entra como termo da consulta e vai para o `OR` do FTS. Visto
    no rastro da fase 3a; não foi corrigido, porque muda a ordem dos resultados e pede medição nos Evals.
14. **O desempate por cobertura casa pedaço de palavra.** "Termo presente no trecho" é `termo in texto`, sem fronteira de
    palavra: `se` conta como presente em qualquer trecho que tenha "service" ou "base". Os "termos que casaram" do rastro
    são os desse critério, e a tela tem de dizer isso em vez de sugerir que a palavra inteira está lá. O efeito na nota é
    no máximo `0,0002`.

## 7. Como a medição desta auditoria foi feita

Índice temporário com 4 arquivos sintéticos (uma classe C#, um serviço que a usa, um Markdown e um teste), consulta
`como o FreteCalculator calcula o frete da entrega`, chamando `index.lexical`, `index.symbols` e `retrieval.search` do
checkout. Tempo da busca completa nesse índice: 12,8 ms (duas rodadas, por causa do nome de código). É um índice de
brinquedo: serve para conferir sinais, escalas e rótulos, não para falar de desempenho.
