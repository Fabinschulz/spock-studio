# 9. Implementation Roadmap

> Data: 2026-12-19. Proposta; **nada aqui está aprovado**. Convenções no [README](README.md). Complexidade: **P** (pequena, uma
> entrega), **M** (média, mais de uma entrega), **G** (grande, várias entregas e medição), **MG** (muito grande, frente própria).
> Ordem por dependência e por valor; a fase 2 decide o que as fases 3 e 4 constroem.

Regra que atravessa o roteiro: **ganho medido antes de custo permanente** (a mesma que fechou o canal vetorial em PB-8). Cada
fase termina com números publicados e com a decisão do dono sobre a seguinte.

## Fase 1: Diagnóstico

- **Objetivo:** estado confiável do que existe e medidores que não mentem.
- **Escopo:** este conjunto de documentos (feito); regerar e ampliar o gabarito de relações (hoje defasado, precisão atual
  desconhecida); gabarito de relações em C# com injeção, `partial`, `extension`, `global using`; corrigir as divergências de
  documentação do documento 1, seção 11; transformar o medidor de relações em teste de regressão com limite por linguagem.
- **Componentes:** `intelligence/evaluations/`, `docs/project-brain/`.
- **Dependências:** nenhuma.
- **Aceite:** gabarito regerado com pelo menos 3 linguagens e 100 casos, medida reprodutível e registrada; documentação sem as 5
  divergências.
- **Riscos:** o gabarito escrito por quem escreveu o extrator favorece o extrator; mitigação: casos tirados de PRs reais e de um
  segundo projeto do dono.
- **Complexidade:** P a M. **Benefício:** sem isto nenhuma comparação vale.
- **Estado (2026-12-19): feita.** Gabarito do repositório fixado numa revisão e corpus de fixtures com 131 casos em 6
  linguagens (C#, TypeScript, JavaScript, Python, Java, Kotlin), medida com piso por linguagem em
  `intelligence/tests/test_relations_gate.py`, divergências de documentação corrigidas. Duas ressalvas: o corpus foi escrito
  por quem já conhecia o extrator pela auditoria, então a verdade vem da definição de cada linguagem e o que o extrator não prova ficou
  registrado como lacuna (36 direções, recall 0,77 contando-as), em vez de omitido; e não entraram casos de PRs reais nem de
  um segundo projeto, que dependem da DD-PBI-9 (a fase 2 faz isso).

## Fase 2: Prova de conceito

- **Objetivo:** decidir com números entre extrator atual, tree-sitter próprio, camada semântica, Graphify e (se houver razão)
  armazenamento em grafo.
- **Escopo:** sobre 3 projetos (Spock, um serviço .NET real do dono, um projeto TypeScript) e o gabarito da fase 1:
  1. extrator atual (linha de base);
  2. tree-sitter com extração de declarações, herança, imports e chamadas sintáticas, em C#, TypeScript e Python;
  3. camada semântica para C# (Roslyn ou indexador SCIP) e para TypeScript, medindo também o **custo de ambiente** (restore, build,
     tempo, falhas);
  4. Graphify rodado **fora do produto**, em pasta temporária, sobre os mesmos projetos, só como oráculo de comparação;
  5. impacto transitivo por CTE recursiva em SQLite e algoritmos em memória (PageRank, betweenness aproximado, Tarjan, Leiden) com
     tempo e memória em 10.000 arquivos **densos** (o corpus sintético atual não os tem);
  6. recall do impacto contra PRs passados (documento 6, seção 7).
- **Componentes:** pasta de medição fora do pacote, scripts em `evaluations/`, nada no instalador.
- **Dependências:** fase 1.
- **Aceite (limiares **propostos**, o dono confirma):** relatório com precisão e recall por linguagem e classe de confiança; ganho
  em recall de relações de pelo menos 0,10 absoluto sobre a linha de base **sem** perder precisão para considerar a troca de
  extrator; ganho do impacto transitivo sobre 1 salto medido nos PRs; custo de ambiente e de peso (MiB de gramáticas) declarado;
  licenças das dependências inventariadas.
- **Riscos:** projetos de medição pouco representativos; gramática com licença ou peso inaceitável; Roslyn exigir build que
  falha em projetos reais (a camada semântica pode ficar só como opcional).
- **Complexidade:** G. **Benefício:** evita construir a alternativa errada e fixa as metas de qualidade.
- **Estado (2026-12-20): medida, falta a decisão do dono.** Resultado no [documento 11](11_PHASE2_POC_RESULT.md), sobre um serviço .NET,
  um frontend moderno e um frontend legado. Em síntese: o extrator atual tem recall 0,86 em C# e 0,94 em TypeScript com precisão 1,0 e
  0 em Dart; tree-sitter puro em C# não passa o limiar proposto (precisão cai de 1,0 para 0,82); Graphify não supera o extrator; o
  impacto de 2 saltos quase quadruplica o recall contra o histórico; a CTE atende 10 mil arquivos densos. Ficaram sem medida SCIP,
  Leiden nativo, Java e Kotlin, e o recall contra PRs reais (o serviço não tem PR; usei commits). Os limiares (DD-PBI-6) seguem
  propostos, não confirmados.

## Fase 3: Nova arquitetura cognitiva

- **Objetivo:** esquema 6, extratores em camadas, evidência e confiança por aresta, revisão do grafo.
- **Escopo:** interface de extrator e o primeiro extrator novo (o que a fase 2 mostrar melhor, começando por C# e TypeScript);
  tabelas `nodes`, `graph_edges`, `edge_evidence`, `graph_revisions`, `edge_events`; módulo vindo de `.csproj`, `package.json` e
  workspaces; sinais de corte em vez de corte silencioso; coexistência com `edges` e visão de compatibilidade; atualização por
  linguagem quando a versão do extrator muda.
- **Componentes:** `intelligence/knowledge/` (novo pacote `extract/`), `store.py` (esquema 6), contratos em `contracts/`.
- **Dependências:** fase 2 e decisões DD-PBI-1 a 4 (decididas em 2026-12-20, ver a tabela ao fim). `edge_events` guarda só
  diferenças, com as últimas 200 revisões e um resumo mensal depois delas.
- **Ajuste pela fase 2 e pela DD-PBI-2:** o primeiro extrator novo não troca a base por gramática. Entra a interface em camadas
  com o extrator atual como primeira camada, e as lacunas medidas viram as primeiras entregas: Dart (diretivas), alias de
  TypeScript lido do `tsconfig.json`, membros herdados em C#. Sem dependência nativa nova (DD-PBI-3).
- **Divisão em entregas (proposta, cada uma um PR pequeno com a régua da fase 1 verde):**
  - **3.1 Interface de extrator (feita).** Pacote `extract/` com a camada atual (`structure.py`) embrulhada, nome e versão por extrator, sem
    mudar nenhum resultado: o `test_relations_gate.py` e o gabarito passam idênticos. Abre as duas trilhas abaixo.
  - **Trilha A, lacunas medidas (só mudam o que se extrai; independem do esquema):**
    - **3.2 Dart (feita):** diretivas `import`, `export` e `part`, com `package:` e relativo; entra no corpus e no piso por linguagem.
    - **3.3 TypeScript (feita):** alias `@/` e `paths` lidos do `tsconfig.json` mais próximo, o que recupera os imports de `tests/`.
    - **3.4 C# (feita):** `global using`, nome totalmente qualificado e método de extensão; os membros herdados de classe base ficaram
      de fora porque a medição mostrou precisão de 0,10 (limiar da DD-PBI-6, seção 9 do [documento 11](11_PHASE2_POC_RESULT.md)).
  - **Trilha B, esquema 6 (cadeia sequencial):**
    - **3.5 Esquema 6:** `SCHEMA_VERSION` 6 com `nodes`, `graph_edges` e `edge_evidence` ao lado de `edges`; gravação dupla e visão
      de compatibilidade; os leitores continuam lendo `edges`.
    - **3.6 Confiança e evidência (feita):** cada aresta com extrator, confiança e posição do trecho (sem o trecho).
    - **3.7 Revisões (feita):** `graph_revisions` e `edge_events` com a retenção da DD-PBI-4.
    - **3.8 Módulo e corte (feita):** módulo vindo de `.csproj`, `package.json` e workspaces; sinal de corte no lugar do corte silencioso
      de `MAX_EDGES`.
    - **3.9 Troca de leitura e reextração por linguagem (feita, em duas partes):** os leitores passam a ler `graph_edges`
      direto; `ambiguous` e `stale` na consulta; depois, passagem pelo motor e pela tela, reextração por linguagem quando a versão do
      extrator muda e reconciliação por amostragem.
  - **Ordem:** 3.1 primeiro; depois as trilhas A e B em paralelo (arquivos diferentes: `structure.py` e extratores contra
    `store.py` e `index.py`); 3.9 por último. A 3.2 é a primeira com valor visível ao usuário (o legado Dart deixa de ter 0 arestas).
  - **Cuidados:** `SCHEMA_VERSION` 5 para 6 reconstrói o índice de todos os projetos (já ocorre assim a cada mudança de esquema);
    toda entrega de extração passa a régua (um ganho de lacuna derruba o teste até o gabarito acompanhar, como desenhado).
- **Aceite:** os testes e gabaritos atuais passam sem regressão pela visão de compatibilidade; toda aresta nova tem extrator,
  confiança, revisão e evidência; reextração de uma linguagem não toca as outras; reconciliação por amostragem implementada.
- **Entregas feitas:**
  - 3.1: pacote `knowledge/extract/` com o contrato `Extractor`, o registro `LAYERS` e a camada léxica, sem mudar nenhum resultado.
  - 3.3: o extrator léxico (versão 2) deixa o import que não é relativo como a aresta `ts:<texto>`, e a camada `tsconfig` (`extract/tsconfig.py`)
    faz cada `tsconfig.json` e `jsconfig.json` indexado oferecer `baseUrl`, `paths` e `extends` relativo (lê JSONC). A ligação é feita na
    consulta (`knowledge/tsalias.py`, chamado por `graph._outgoing` e, no sentido inverso, por `graph._incoming`): vale o tsconfig da
    pasta mais próxima acima de quem importa, com `extends`, padrão de maior prefixo e `baseUrl`; sem tsconfig, ou sem padrão que case,
    `@/` e `~/` seguem contra a `src` mais próxima. Corpus: 3 projetos novos (`tsalias`, `tsbase`, `tsext`) e as duas lacunas `@app/*`
    fechadas. Na régua, TypeScript com as fixtures novas: recall 0,537 antes e 1,0 depois (54 relações esperadas), `recallWithGaps`
    0,518 para 0,964, precisão 0,936 para 0,964; no repositório do Spock na revisão fixada, sem mudança (recall 1,0). Desenho na seção 5 do
    [documento 4](04_KNOWLEDGE_GRAPH_SPEC.md).
  - 3.2: camada `dart` (`extract/dart.py`) e camada `dart-package` (lê o nome em `pubspec.yaml`). Lê `import`, `export` (inclusive
    condicional), `part` e `part of` sem analisador, ignora `dart:`, comentário e string. O `package:` liga na consulta
    (`graph._dart`) pelo nome do pacote no `pubspec.yaml`, com as chaves `dart:`, `dartpkg:` e `dartlib:`. Dart entrou em
    `MAPPED_LANGUAGES`; o corpus ganhou 16 fixtures de Dart (29 relações esperadas, armadilhas de comentário, string e pacote
    homônimo) com piso de recall e precisão 1,0. Um índice já gravado só enxerga Dart depois de reconstruído (a versão do índice
    sobe com o esquema 6 da 3.5).
  - 3.6: o extrator de cada aresta (`nome@versão`; duas camadas na mesma aresta guardam as duas origens em ordem alfabética), a classe de
    confiança por tipo na gravação (`imports` e `touches` `extracted`, `uses` e `tests` `inferred`, `changes`, `includes` e `anchors`
    `declared`, `violates` `broken`) e a evidência real (linha inicial e final e hash do trecho, sem o trecho) para `imports` de TS, JS,
    Python, JVM e Dart e `uses` de C#. `Relations` ganhou `lines` e `origins` fora da igualdade; o id da aresta deixou de incluir o
    extrator; `SCHEMA_VERSION` 7 (e `IndexSchema` 7 no motor). Fica para a 3.9: `ambiguous` na consulta (`len(chosen) > 1` em
    `graph._outgoing`) e a leitura de `stale` pelo hash do trecho; `resolved` é só de análise semântica. Custo: +6,4 MB (+3,2%) e +9% de
    CPU na sincronização inteira (seção 10 do documento 4).
  - 3.4: o extrator léxico (versão 3) ganhou três chaves, todas `inferred` e sem virar nó: `csglobal:<namespace>` (o `global using` não
    estático; a consulta o estende aos arquivos do mesmo projeto, pela pasta do `.csproj` mais próxima, em `knowledge/csproject.py`, e sem
    `.csproj` indexado nada se propaga), `csq:<namespace>.<Tipo>` (tipo citado pelo nome totalmente qualificado, sem `using`; comentário e
    texto não contam) e `csx:<Receptor>.<Método>` (método de extensão chamado num receptor de tipo declarado no mesmo arquivo; só liga
    quando um único arquivo com o namespace à vista o declara, ambíguo não gera aresta). No projeto real medido pelo Roslyn (`runtime/`,
    1.810 arquivos C#, 16.992 relações): recall 0,8637 para 0,8794 e precisão 0,9872 para 0,9874, 266 arestas novas todas confirmadas
    (229 de nome qualificado, 37 de extensão, 0 erradas), e zero ganho de `global using` porque esse projeto não tem nenhum. Custo na
    sincronização do mesmo projeto: cerca de +16% de tempo e +5,9% no índice (a extensão sozinha responde por +8% de tempo e +3,5% de
    tamanho, para +0,22 ponto de recall). Regras medidas e descartadas, com os números, na seção 9 do documento 11.
  - 3.7: `graph_revisions` (uma revisão por `sync` que mudou o grafo, nenhuma quando nada mudou), `edge_events` (`added` e `removed`, só as
    diferenças, calculadas por arquivo na regravação ou remoção) e `edge_events_monthly` (o resumo do que saiu das últimas 200 revisões, na
    mesma transação). `first_revision` e `last_revision` de `nodes` e `graph_edges` ganham a revisão real. Uma aresta que só muda de
    posição ou de extrator não é evento. Os commits ficam fora da linha do tempo. Leitura em `knowledge/revisions.py` (`current`, `since`,
    `monthly`), sem consumidor. `SCHEMA_VERSION` 8 (e `IndexSchema` 8 no motor): o índice é reconstruído e a linha do tempo recomeça na
    revisão 1. `head` fica vazio enquanto o motor não o enviar. Custo: +7,0 MB (+3,3%, quase tudo a revisão 1), sem diferença mensurável
    de tempo (seção 10 do documento 4).
  - 3.8: a camada `manifest` (`extract/manifest.py`) faz `.csproj`, `package.json`, `pubspec.yaml`, `pyproject.toml`, `setup.cfg` e
    `pnpm-workspace.yaml` oferecerem o nome e os padrões de workspace, e `knowledge/modules.py` dá a cada arquivo o módulo do manifesto mais
    próximo acima dele (manifesto da raiz nunca dá módulo; `package.json` fora dos padrões do workspace não é fronteira; nome repetido leva a
    pasta; sem manifesto, a regra de pasta de sempre). O módulo é gravado no documento e nos nós, e refeito para todos quando o conjunto de
    manifestos muda, em qualquer ordem de chegada. O corte de `MAX_EDGES` deixa de ser silencioso: `Relations.dropped` e `documents.edges_dropped`
    contam as arestas tiradas, expostas em `graph.cuts`, `graph.summary`, no mapa em dois níveis e no resultado do `sync`; o limite fica em 400
    (nenhum arquivo do Spock passa de 346). `SCHEMA_VERSION` 9 (e `IndexSchema` 9 no motor). No Spock: 10 para 23 módulos, 78% dos arquivos
    mudam de módulo (o projeto `runtime` vira nove módulos, `desktop` vira dois), as arestas ficam idênticas, +0,19 MB e nenhuma diferença de
    tempo mensurável (seção 10 do documento 4). Fica para a 3.9: o campo de corte no `graph.of_files` (contrato do impacto) e a passagem
    pelo motor C# e pela tela.
  - 3.9, primeira parte: `graph.py`, `activity.py` e `releases.py` leem `graph_edges` direto, com a mesma resposta de antes (resumo do
    `related` de 5.372 arquivos idêntico no Spock); `edges` e `edges_compat` seguem gravadas, com o plano de aposentadoria no documento 4.
    `ambiguous` na consulta (chave que leva a mais de um arquivo, com até 5 candidatos; nunca vira `resolved`) e `stale` pelo hash do
    trecho contra o arquivo de hoje (só em `neighbors` com `root`). No Spock, 1.243 relações ambíguas, todas em C#. Custo: +22% no
    `related` de todos os arquivos (171 para 208 ms) e +16% ao abrir o mapa (200 para 233 ms); o `summary` ficou 19% mais rápido. Sem
    mudança de esquema.
  - 3.9, segunda parte: o motor C# e a tela levam `confidence`, `candidates`, `edgesCut`, `edgesDropped` e `ambiguous` onde o dado já
    aparecia (resumo do mapa, painel do arquivo, relação entre módulos), com a classe de confiança em texto e o aviso "N arestas cortadas"
    no arquivo afetado; `stale` chega só pela consulta de vizinhos com a pasta do projeto (campo novo e opcional `graph.root`), usada pela
    revisão de código. O contrato do impacto (`ai.ack.v3`) não ganhou campo: acrescentar ali é criar o `v4`. Reextração por linguagem:
    cada documento grava o resumo dos extratores da linguagem dele (`documents.extractor_fp`), o `manifest` marca o que ficou velho, e o
    `sync` refaz só esses, em lotes de 500, sem zerar a linha do tempo; o resumo das fontes do motor inclui a revisão dos extratores
    (`extract.REVISION` e `ExtractorRevision`, escritos à mão dos dois lados e conferidos por teste). Reconciliação por amostragem em
    `knowledge/reconcile.py`, sem agendamento. `SCHEMA_VERSION` 10 (e `IndexSchema` 10 no motor). No Spock: +0,07 MB, nenhuma diferença de
    tempo de sincronização; refazer a linguagem léxica inteira (4.481 documentos) leva cerca de 23 s de CPU em 9 chamadas, contra 14 s para
    reconstruir o índice (a primeira versão levava 4,4 minutos, por apagar o FTS documento a documento; o lote o apaga de uma vez).
  - 3.9, follow-ups (esquema 11): a tabela `edges` e a visão `edges_compat` saíram (nenhum leitor de produção; os testes passaram a
    conferir `graph_edges`, com resultado idêntico no Spock), e o FTS passou a sair por `rowid` (`chunks.chunk_no`), o que dispensou o lote e
    deu o ganho dele à edição comum. A estimativa do idioma do código, que era cerca de 90% de uma edição de um arquivo, só é refeita quando
    um nome ou título muda, e numa atualização em rodadas só na primeira e na última. No Spock: índice -12,07 MiB (-5,5%); sincronização
    inteira -6% de CPU; edição de 1, 10 e 132 arquivos de 0,59, 1,11 e 8,27 s para 0,08, 0,09 e 1,14 s de CPU; primeira indexação em 29
    rodadas -32%; refazer a linguagem léxica inteira de 26,3 a 26,9 s para 18,4 s. O custo do lado C# de uma subida de extrator foi
    medido com o motor e o Python de verdade (subida total 38,7 s, pico do motor 228 MB, nenhum pedido acima de 1,5 milhão de caracteres) e
    não precisou de otimização: o motor só reenvia os arquivos da linguagem velha (seção 10 do documento 4).
- **Riscos:** migração de esquema em índices existentes (reconstrução, como já ocorre ao mudar a versão); peso do instalador;
  regressão de desempenho no JOIN de arestas.
- **Complexidade:** G a MG. **Benefício:** base de toda a inteligência seguinte.
- **Estado (2026-12-21): fase 3 concluída**, nas entregas 3.1 a 3.9 aprovadas pelo dono. Feitas: **3.1** (interface de extrator em
  camadas e camada léxica, sem mudar resultado, PR #910), **3.2** (extrator de Dart, PR #913), **3.3** (alias de TypeScript pelo `tsconfig.json`), **3.4** (C#: `global using`, nome qualificado e extensão), **3.5** (esquema 6 do grafo: `nodes`, `graph_edges`, `edge_evidence` e a
  visão `edges_compat` gravados ao lado de `edges`, `provides` e `scopes`, no mesmo passo e por arquivo; a aresta guarda a chave bruta e a
  ligação continua na consulta; `SCHEMA_VERSION` 6) **3.6** (extrator, classe de confiança e evidência reais em cada aresta, no lugar dos valores provisórios da 3.5; `SCHEMA_VERSION` 7) e **3.7** (revisões do grafo e linha do tempo de arestas com a retenção da DD-PBI-4; `SCHEMA_VERSION` 8) e **3.8** (módulo do arquivo vindo do manifesto de projeto mais próximo, e sinal de corte de arestas no lugar do corte silencioso; `SCHEMA_VERSION` 9). Desenho na seção 5 do
  [documento 4](04_KNOWLEDGE_GRAPH_SPEC.md) e custo medido na seção 10: a 3.5 custou +21,7 MB (+12,3%) no índice do próprio repositório, sem diferença
  mensurável de sincronização e de `graph.related`, e sem regressão no JOIN de arestas; a 3.6 custou mais +6,4 MB (+3,2%) e cerca de +9% de CPU na sincronização inteira; a 3.7, +7,0 MB (+3,3%) e nenhuma diferença de tempo mensurável; a 3.8, +0,19 MB e nenhuma diferença de tempo mensurável; a primeira parte da 3.9, sem mudança de esquema, +16% ao abrir o mapa; a segunda, +0,07 MB e nenhuma diferença de tempo de sincronização
  (`SCHEMA_VERSION` 10); os follow-ups do esquema 11 tiraram 12,07 MiB do índice e deixaram a edição comum 7 a 12 vezes mais rápida.
  **O que sobra da fase 3, sem decisão do dono:** criar o `ai.ack.v4` quando o impacto for consumir a confiança (fase 4); ligar a
  reconciliação por amostragem ao motor e a um agendamento, o que pede uma operação nova no contrato, a ligação no motor C# e um lugar na
  tela, além de uma decisão de produto sobre quando rodar e o que fazer com uma divergência; por isso fica registrada e sem ligação
  automática. Já feitos no esquema 11: aposentar `edges` e `edges_compat`, o FTS na edição comum e a medida do custo do lado C#. **Decisões do dono ainda abertas:** DD-PBI-5 (camada semântica para C#, medida e opcional), DD-PBI-7
  (Neo4j) e DD-PBI-8 (ordem das fases 5 e 7); nenhuma bloqueia a fase 4, a próxima.

## Fase 4: Inteligência arquitetural

- **Objetivo:** impacto transitivo, centralidade, ciclos, comunidades, dívida e saúde, calculados e persistidos por revisão.
- **Escopo:** pacote `knowledge/analysis/`; `spock_impact` ampliada; relatório de arquitetura persistido e versionado (hoje
  recalculado); camada de qualidade (smells, complexidade, sem teste, dependência desatualizada); ligação do relatório de
  arquitetura .NET e React com o grafo de módulos; juiz `DependencyImpact` e seção da revisão usando a travessia.
- **Componentes:** `intelligence/knowledge/analysis/`, `APP/Analysis`, `APP/Context/ProjectImpact.cs`, `APP/Quality`.
- **Dependências:** fase 3 (e o gabarito de impacto da fase 2).
- **Aceite:** recall e precisão do impacto publicados contra PRs passados e melhores que o 1 salto; saída sem campo numérico de
  probabilidade, com pontos cegos em 100% das respostas; tempos dentro do orçamento fixado.
- **Riscos:** hubs inflando o alcance; análise lenta em projeto denso (cálculo por revisão e cache).
- **Complexidade:** G. **Benefício:** primeira entrega visível ao assistente e à revisão.
- **Estado real do código antes da fase (mapeado em 2026-12-21):** não existe ciclo, centralidade nem comunidade em produção, só o PoC e os
  documentos; `ProjectImpact` (C#) olha 1 salto e ignora a confiança que o mapa já devolve; `ArchitectureAnalyzer` recalcula a cada chamada e
  a análise de React lê o texto por expressão regular, sem usar o mapa do índice; o juiz `DependencyImpact` e a seção `<callers>` da revisão
  são de 1 salto; nenhum resultado de análise é persistido; `networkx` e `igraph` não são dependências; a tela tem um segundo grau calculado
  no cliente (`brain-impact.ts`). A divisão abaixo parte disso, para reaproveitar e não duplicar.
- **Decisões de desenho da fase (propostas, sem bloquear):**
  - **Algoritmos próprios, em Python puro, sem `networkx`:** Tarjan iterativo, PageRank por iteração de potência e betweenness aproximado
    por pivôs amostrados são poucas dezenas de linhas cada, medidos na fase 2 (Tarjan 0,07 a 0,09 s, PageRank 0,7 s, betweenness com 100
    pivôs 1,1 a 3,1 s em 10 mil nós) e evitam uma dependência nova com inventário de licenças (DD-PBI-3).
  - **Comunidades ficam por último e condicionadas (DD-PBI-11):** Louvain em Python puro levou 29 a 144 s em 10 mil nós, não é interativo; Leiden
    nativo (`igraph`) é dependência nativa nova e não foi medido. A partição por módulos da 3.8 já cobre o uso imediato; nenhuma outra
    entrega depende das comunidades.
  - **Uma só travessia e uma só lista de pontos cegos**, no motor Python, devolvidas pelo contrato: o impacto de 1 salto de
    `ProjectImpact`, o juiz `DependencyImpact`, a seção `<callers>` e o segundo grau da tela passam a consumi-las, em vez de cada um ter a sua.
- **Padrões obrigatórios em toda entrega da fase (SRP, DRY, KISS e SOLID, no molde do projeto):**
  - **Python (`knowledge/analysis/`):** um módulo por responsabilidade (`slice.py` carrega a fatia do SQLite e é o único que lê o banco;
    `traversal.py`, `strength.py`, `blind_spots.py`, `cycles.py`, `centrality.py`, `attention.py`, `cache.py`), funções puras sobre
    estruturas em memória, `@dataclass(frozen=True)` para registros, tipos modernos, constantes em maiúsculas com o motivo, docstring de
    abertura dizendo o papel e o que o módulo não faz, consulta que nunca grava (só `cache.py` grava), nenhuma consulta de grafo repetida
    fora de `slice.py`. Operação nova do contrato entra por uma tabela de operações (aberto para extensão), não por mais um `if` em cadeia.
  - **C# (`Mariliz.Application`):** serviços `sealed` por capacidade na pasta da feature, construtor primário, detectores e juízes puros
    `internal static`, portas em `Ports/` ou `*/Interfaces/` com adaptador em `Mariliz.Infrastructure`, composição manual em
    `Mariliz.Runtime/Program.cs` (o projeto não usa contêiner de injeção), records posicionais para os DTOs, vocabulários fechados em
    classes de constantes, limites como `const`, `Limitations` sempre presente; contrato MCP com schema e hash em
    `contracts/schemas/mcp/versions.json`, fixture e teste de contrato nos dois lados.
  - **UI:** `zod` em `shared/schema`, domínio e hooks separados dos componentes, kit `@mariliz/ui-kit`, texto além da cor.
  - **Régua:** cada entrega de análise publica os números no PR (recall e precisão por força e por linguagem, tempo e tamanho); nenhuma
    saída tem campo numérico de probabilidade; faixas nomeadas com o texto da regra; pontos cegos em 100% das respostas.
- **Divisão em entregas (proposta, cada uma um PR coeso com a régua verde):**
  - **Trilha A, motor de análise (Python):**
    - **4.1 Fatia e impacto transitivo.** `analysis/slice.py`, `traversal.py`, `strength.py` e `blind_spots.py`; operação `reach` em
      `GRAPH_OPS` e em `lookup`. Travessia reversa até a profundidade pedida (padrão 3, teto 6) pelas relações do documento 6, confiança do
      caminho igual à menor classe, `ambiguous` não atravessada (os candidatos viram pontos de atenção), tetos por salto e total com `cut`.
      Reproduz todos os dependentes diretos de hoje. CTE recursiva ou BFS sobre a fatia, escolhida pelo número medido.
    - **4.2 Régua do impacto (feita).** `evaluations/impact.py` promove `poc/impact_cochange.py` a gate: sementes do primeiro commit e arquivos
      realmente alterados, em PRs mergeados do próprio Spock e em commits como proxy; recall e precisão por força e por linguagem contra o
      baseline de 1 salto; piso e ratchet em `test_impact_gate.py`; fixa o orçamento de tempo (p95 em 10.000 arquivos).
    - **4.3 Sinais de atenção.** `cycles.py` (Tarjan iterativo), `centrality.py` (grau, PageRank, betweenness aproximado), `attention.py`
      (churn, mudança conjunta, `violates`, sem teste direto) com faixas `baixa`, `média` e `alta atenção` e o texto da regra; operação
      `attention`. Tempo medido em 10 mil nós.
    - **4.4 Persistência por revisão.** `analysis/cache.py` e a tabela `analysis_results` (revisão, tipo, escopo, carga), `SCHEMA_VERSION`
      12: a análise pesada é calculada uma vez por revisão do grafo, a revisão nova invalida, a poda acompanha a retenção das revisões.
  - **Trilha B, motor C# e consumidores:**
    - **4.5 Contrato e cliente.** Cliente das operações novas em `ProjectStructureMap`, records tipados, vocabulários fechados, schemas e
      fixtures; nenhum comportamento visível muda.
    - **4.6 `spock_impact` ampliada.** `ProjectImpact` passa a usar a travessia e a confiança: `depth` (o padrão 1 preserva o resultado de
      hoje), `include` (testes, pontos de entrada, capacidades), força por item, `blindSpots`, `cut` e `stale`; a lista fixa de
      `ProjectImpact.cs` vem do motor; schema do MCP em versão nova, com teste de regressão do comportamento atual e teste que falha sem
      pontos cegos.
    - **4.7 Consumidores da travessia.** Juiz `DependencyImpact` (continua sem reprovar por impacto), seção `<callers>` da revisão trocada
      por um resumo do impacto do diff com teto de caracteres e pontos cegos, e `ai.ack.v4` (grafo de impacto do workflow com transitivo e
      confiança; schema, fixtures, Python, C# e `workflow.ts`).
  - **Qualidade e arquitetura:**
    - **4.8 Camada de qualidade.** Sem teste (aresta `tests`), tamanho e complexidade aproximada por arquivo e método na camada léxica
      (versão nova do extrator, com `extract.REVISION` e `ExtractorRevision` no mesmo commit), dependência desatualizada ou vulnerável
      reaproveitando `DependencyScanner` e a fonte OSV existente; só smells determinísticos e medidos; tudo entra como sinal da 4.3.
    - **4.9 Arquitetura sobre o grafo de módulos.** `DotnetArchitecture` e `FrontendArchitecture` passam a ler o mapa do índice (módulo da
      3.8 e `graph_edges`) em vez de texto por expressão regular; relatório persistido por revisão e versionado atrás de uma porta
      (`IArchitectureReportStore`, adaptador de arquivo), e `spock_architecture_state` lê o persistido.
  - **Tela e condicional:**
    - **4.10 Impacto do motor na tela.** O painel do mapa mostra o impacto do motor (por força, caminho, pontos cegos e cortes) no lugar
      do cálculo de `brain-impact.ts`; texto além da cor, `zod` em `shared/schema`, testes de interface. Lentes e desenho novo seguem na fase 7.
    - **4.11 Comunidades (opcional, DD-PBI-11).** Mede Leiden nativo contra o algoritmo próprio em 10 mil nós e propõe a decisão ao dono;
      sem decisão, vale a partição por módulos.
  - **Ordem:** 4.1 sozinha primeiro (cria o pacote, a fatia e a operação). Depois 4.2, 4.3 e 4.5 em paralelo (arquivos diferentes:
    `evaluations/`, `analysis/` e o cliente C#). 4.4 depois da 4.3; 4.6 depois da 4.5 e da 4.2 (a régua prova o ganho antes de a
    ferramenta ser ampliada); 4.7 depois da 4.6; 4.8 depois da 4.3; 4.9 depois da 4.4 e da 4.5; 4.10 depois da 4.6; 4.11 por último e
    independente. Só a 4.4 sobe o esquema.
  - **Cuidados:** 4.8 sobe a versão da camada léxica (a reextração por linguagem da 3.9 refaz só o necessário); mudança de contrato MCP
    é versionada e o comportamento antigo continua valendo sem os campos novos; índices e app já instalados continuam lendo o que leem hoje.
- **Entregas feitas:**
  - 4.1: pacote `knowledge/analysis/` (`slice.py`, o único que lê o banco e carrega a fatia sob demanda; `strength.py`, `traversal.py`,
    `blind_spots.py`, `freshness.py`, `reach.py` e `records.py`) e operação `reach` no contrato (`GRAPH_OPS`, `graph.reach` com `depth`,
    `kinds`, `minConfidence`, `maxPerDepth` e `maxTotal`) e em `lookup`, que passou a despachar por uma tabela de operações. Travessia
    reversa por BFS em Python que reaproveita a ligação de alvo de `graph._incoming` (a ligação é feita na consulta, então a CTE sobre
    `target_id` medida na fase 2 não vale para o esquema real). Profundidade 1 reproduz todos os dependentes de `graph.users`, no corpus
    da régua e no repositório do Spock; o dependente `ambiguous` entra como `possible` com os candidatos e não é atravessado; tetos por
    salto (100) e total (300) cortam o mais fraco primeiro e dizem o corte em `cut`; `blindSpots` em 100% das respostas, com a frase
    fixa de `ProjectImpact.cs` ampliada por linguagem e pelos dados reais; sem campo numérico de probabilidade. Nenhum resultado existente
    mudou (`test_relations_gate.py` e os testes atuais passam sem alteração). Medido no Spock (3.934 arquivos de código), mediana de 3
    execuções: o hub TypeScript com 200 dependentes diretos leva 26 ms na profundidade 1, 164 ms na 3 e 293 ms na 6; o hub C# com 200
    leva 45 ms, 867 ms e 1,17 s (o limite de 1 s da profundidade 3 não foi ultrapassado, margem curta); o custo é da ligação por arquivo
    expandido (cerca de 6 ms), não da fatia. Recall contra commits (PoC): na profundidade 1 o `reach` coincide com a referência reversa,
    salvo onde o índice corta em 200; em 2 e 3 saltos perde um pouco de recall (ambíguo não atravessado, teto de hub) e ganha precisão por
    item. Números completos no PR e no [documento 4](04_KNOWLEDGE_GRAPH_SPEC.md), seção 7.
  - 4.2: régua do impacto em `evaluations/impact.py`, `impact_cases.py`, `impact_score.py` e `impact_budget.py`, e o gate em
    `tests/test_impact_gate.py`. Gabarito versionado (`datasets/impact-cases.json`) de 80 casos fixados na revisão `6653dd7b`: 40 PRs mergeados do
    Spock (sementes do primeiro commit, verdade nos demais commits do PR) e 40 commits como proxy (2 a 30 arquivos de código). Cada caso roda sobre
    o índice da revisão anterior à mudança (um índice único acompanha as bases e reextrai só o que mudou, 3 a 4 minutos na primeira vez; a medição
    fica guardada em pasta temporária por impressão digital do código). Mede o 1 salto de hoje e `reach` nas profundidades 1 a 3, com os tetos padrão
    e com os tetos no máximo do contrato, por força e por linguagem; piso e catraca por método e linguagem, e o veredito do aceite por linguagem
    fixado no teste. **O critério da DD-PBI-6 (ganho de recall de 0,10 sem perder precisão) não foi atendido em nenhuma linguagem:** com os tetos
    padrão o ganho a 3 saltos é de +0,067 (todos), +0,040 (C#) e +0,081 (TypeScript), com a precisão por item em 0,74 a 0,84 da do 1 salto; com os
    tetos no máximo o recall chega a +0,110 (TypeScript +0,112, C# +0,089) e a precisão cai a 0,41 a 0,45 da do 1 salto; Python tem 7 casos e fica
    "Sem dado". A tolerância de precisão (0,75 da do 1 salto, relativa) é número escolhido e fica para o dono confirmar; o veredito só muda acima de
    59%. `reach` a 1 salto com os tetos padrão devolve menos que o 1 salto de hoje (teto de 100 contra 200 do `graph.users`): a 4.6 precisa disso ao
    manter o padrão de profundidade 1. Orçamento de tempo (p95 em 10.000 arquivos): 70 ms, 650 ms e 1.000 ms nas profundidades 1, 2 e 3, com p95
    medido de 26 ms, 376 ms e 0,6 s no sintético denso e 43 ms, 334 ms e 0,63 s no Spock; o hub C# da 4.1 tem a causa registrada (ligação de alvo
    por arquivo expandido). Números e leitura no [documento 6](06_IMPACT_ANALYSIS_SPEC.md), seções 7.1 a 7.3.
  - 4.3: ciclos, centralidade e a operação `attention` no pacote `knowledge/analysis/` (`digraph.py`, `cycles.py` com Tarjan iterativo,
    `centrality.py` com grau, PageRank e betweenness aproximada por pivôs sistemáticos, `history.py`, `attention.py` e `survey.py`;
    `Slice.project()` carrega o grafo inteiro e continua o único leitor do banco). Contrato: `attention` em `GRAPH_OPS` e `graph.attention`
    (`module` ou `paths`, `top`, `signal`) com schema, fixtures válidas e inválidas e o teste do contrato em C# verde. Cada arquivo sai com
    `signals[]` (nome, valor legível, texto da regra), faixa `baixa`, `média` ou `alta atenção` e `ruleText`; sem campo de probabilidade nem
    nota única; limiares como constantes com o motivo; só a centralidade nunca leva à faixa mais alta; hubs (mais de 100 dependentes)
    resumidos e o corte declarado; pontos cegos em 100% das respostas. Python puro, sem biblioteca de grafos (DD-PBI-3). Medido: nenhum
    algoritmo passa de 0,35 s com 10 mil nós e grau 4 (1,3 s no pior caso, grau 12 com grupo cíclico de 8.480 nós); operação inteira 1,27 s
    no Spock e 1,0 a 2,4 s em 10 mil arquivos indexados, abaixo do PoC com networkx. Operação `cycles` separada não foi feita (o resumo de
    ciclos já vai na resposta). Números no PR e nos documentos [4](04_KNOWLEDGE_GRAPH_SPEC.md) (seção 7) e [6](06_IMPACT_ANALYSIS_SPEC.md)
    (seções 4.1 e 5.1).
  - 4.4: persistência por revisão do grafo, `SCHEMA_VERSION` 12 (`IndexSchema` do motor C# junto; o índice de todo projeto é refeito e a linha do tempo recomeça na revisão 1). Tabela
    `analysis_results(revision, kind, scope_key, payload, size, created_at)` e `analysis/cache.py` (chave, leitura, gravação, teto e limpeza; sem algoritmo); `reach` e `attention` passam por
    `Slice.results.cached`, e o algoritmo continua puro. Guarda só o que depende do índice: `stale`, os pontos cegos que dele nascem e `generatedAt` são refeitos a cada pergunta, e um arquivo alterado depois
    do índice continua `stale` com a travessia vinda do cache. **A revisão sozinha não invalida o bastante:** ela só abre quando uma aresta muda, e a evidência (linhas e hash), o módulo, as arestas cortadas e os
    commits mudam sem ela; por isso o `sync` apaga todo o cache a qualquer gravação (um carimbo em `index_meta` evita que uma consulta lenta guarde resultado velho), e fica só o estado corrente. Teto de 500
    resultados por revisão, 1 MiB por carga e 2% do índice (512 KiB a 4 MiB) no conjunto; falha de gravação nunca derruba a consulta (resposta calculada, motivo no erro padrão); consultar continua sem
    gravar dado do projeto, e a única exceção é a linha do cache. Sem campo novo no contrato. Medido no Spock: o hub C# a 3 saltos de 872 ms (miss) para 3,5 ms (hit), a 6 de 1.135 para 3,1 ms, a 1 de 50 para
    2,5 ms, e `attention` de 495 para 3,2 ms; em 10 mil arquivos sintéticos o miss a 3 saltos é 689 ms (orçamento de 1.000 ms da 4.2) e o hit 2,8 ms; `sync` de 1, 10 e 132 arquivos sem diferença mensurável; índice
    +0,15% (Spock) e +0,53% (10 mil) com os resultados típicos e no máximo 2% com o teto. Números no documento 4, seções 6 e 10.
  - 4.5: cliente C# da operação `reach`, sem mudar nenhum comportamento visível: `ProjectStructureMap.ReachAsync`, com os records `ReachResult`,
    `ReachAffected`, `ReachCut`, `ReachBlindSpot` e `ReachStale`, os vocabulários fechados `ImpactStrength`, `BlindSpotKinds` e `ReachSeedStates`
    e os limites como `const` em `ReachQuery`. Pedido validado do lado C# (semente, tipo, piso, profundidade e tetos), resposta lida de forma
    estrita no que o contrato exige e tolerante a campo novo, nulo no mesmo tratamento de erro das outras perguntas do mapa, nenhum campo
    numérico de probabilidade. `AskAsync` ganhou só o objeto de opções da operação e a pasta do projeto também para `reach`; nenhuma outra
    operação mudou. Desenho e regras na nota de implementação da seção 5 do [documento 6](06_IMPACT_ANALYSIS_SPEC.md). Testes: pedido, resposta,
    vocabulários presos ao motor e ponta a ponta com o Python de verdade. `spock_impact`, `ProjectImpact`, o juiz `DependencyImpact` e a seção
    `<callers>` não foram tocados (4.6 e 4.7).
  - 4.6: `spock_impact` ampliada (contrato versão 2) e `ProjectImpact` pela travessia, por decisão do dono de 2026-12-21 de seguir mesmo com o
    `reach` abaixo do critério de recall do DD-PBI-6 (a régua da 4.2 no Spock: 1 salto recall 0,118 e precisão por item 0,018; 3 saltos com
    tetos padrão 0,185 e 0,014): o transitivo é **opção** (`depth`, de 1 a 6, padrão 1), o padrão preserva o resultado de hoje e nada promete
    recall que a régua não mede. Entrada com `depth`, `include` (só `tests`; `entryPoints` e `capabilities` são recusados com a explicação,
    porque o motor ainda não os extrai) e `minConfidence`; saída com distância, força, confiança do caminho, rota, evidência lida do disco,
    `cut`, `blindSpots` (sempre, do motor; a frase fixa de `ProjectImpact.cs` passou a ser a do motor) e `stale`, sem campo de probabilidade.
    `ProjectImpact` foi dividido em alvo (`ImpactTargets`), dependentes (`ImpactDependents`) e texto (`ImpactText`), com `ImpactReport`
    compatível para `TaskContextService`, `PlanningCodeSignals` e `PipelineEvidenceReader`, que não mudaram. Um caminho só, o `reach`, com teto
    de 200 por salto no padrão: equivalência com o código antigo provada por teste (mapa falso e Python de verdade) e em 67 alvos reais do
    Spock, sem diferença. Não entregue: `seeds[]` e `diff` (o símbolo vale pelos arquivos que o declaram), pontos de entrada e capacidades.
    Medido ponta a ponta com o motor e o Python de verdade, no Spock (5.292 arquivos no mapa), p50 e p95 de 15 execuções: hub C# com 200
    dependentes diretos, 1 salto 193 e 250 ms, 2 saltos 533 e 573 ms, 3 saltos 849 e 898 ms (orçamento da 4.2: 650 ms e 1.000 ms; ficou
    dentro, sem chegar perto de 1,5 s); só a análise do hub em 1 salto passou de 122 e 146 ms (lista de dependentes) para 186 e 215 ms (`reach`
    com evidência por item), um custo declarado do caminho único. Arquivo comum (9 dependentes) 94 e 111 ms, 47 e 59 ms, 141 e 158 ms; folha
    77 e 85 ms, 77 e 88 ms, 76 e 79 ms. Detalhes na seção 7 do [documento 8](08_MCP_INTELLIGENCE_SPEC.md) e na nota da seção 6 do
    [documento 6](06_IMPACT_ANALYSIS_SPEC.md). O juiz `DependencyImpact`, a seção `<callers>` e `ai.ack.v4` seguem na 4.7; a tela na 4.10.
  - 4.7: consumidores da travessia. O juiz `DependencyImpact` lê o impacto do motor (`reach`, dois saltos) e diz quem depende por distância e força,
    com os pontos cegos e o corte nas limitações da revisão; é puro (`Judge(impact, changed, inChange)`) e continua **sem reprovar** por impacto
    (teste percorre as combinações). Com só dependentes diretos fortes o veredito é idêntico ao de antes (equivalência com a cópia do juiz antigo, no
    teste); a chamada ao motor fica na borda e a falha dele vira "o mapa não respondeu", visível, sem exceção. A seção `<callers>` do prompt virou o
    resumo do impacto do diff: arquivos alterados como sementes (até 8), dependentes por distância e força com a rota e as linhas lidas do disco, no
    máximo 5 por semente, teto de 6.000 caracteres declarado, corte do mais distante e mais fraco primeiro, corte da travessia e pontos cegos sempre
    presentes, segredo redigido, arquivo que as regras de conhecimento escondem nunca aparece, e sem mapa o prompt é o de antes, byte a byte. Uma
    peça de texto (`ImpactRendering`) e um núcleo de pergunta (`ImpactTravel`) são compartilhados com a `spock_impact` (nada duplicado).
    `ai.ack.v4`: grafo `engineering.impact.graph.v2` com `distance`, `strength`, `pathConfidence`, `via`, `depth`, `cut`, `blindSpots` e `stale`, sem
    probabilidade; schema, 24 fixtures (válidas e inválidas), emissão em Python (`reach_graph.py`), leitura em C# e em `workflow.ts`. O `ai.ack.v3`
    **continua aceito na leitura** (teste) e o retrato guardado com o grafo v1 também; o v3 só sai do código numa entrega futura. Diferenças de
    comportamento declaradas na nota do [documento 6](06_IMPACT_ANALYSIS_SPEC.md) (dois saltos entram no aviso; dependente alcançável por duas
    sementes aparece uma vez; o teto do motor conta como corte; a ordem dos citados; testes misturados por distância na seção; seção omitida sem
    dependente de fora). `TaskContextService`, `PlanningCodeSignals` e `PipelineEvidenceReader` não mudaram. Medido com o Python de verdade no Spock,
    em ms, frio / quente: diff típico (3 arquivos) 611 a 699 / 378 a 401 (antes, um salto: 122); um arquivo muito usado 448 a 455 / 352 a 375; diff
    grande (100 arquivos) 1.711 a 2.009 / 458 a 523, **acima de 1,5 s no frio** (o `reach` de 100 sementes a dois saltos custa cerca de 1,3 a 1,5 s
    fora do cache; antes, 439 ms). Máquina dividida com outras sessões: são tetos. Nenhuma tela nova (a 4.10 segue aberta).
  - 4.8: camada de qualidade, sem subir o esquema (continua 12; o índice não é refeito): extrator `quality` versão 1 (C#, TypeScript, JavaScript e Python), `REVISION` e `ExtractorRevision` em `ae90232a4b19`, métricas por arquivo e método
    (linhas de código, métodos, o mais longo, decisões por símbolo e aninhamento) em `index_meta` com chave `metrics:<caminho>`, lidas por `Slice.metrics()`. Sinais novos na `attention`, `size` (500 linhas de código ou mais) e `complexity`
    (método com 100 linhas, 20 decisões ou 5 níveis), **informativos**: aparecem e desempatam, nunca mudam a faixa, porque o ganho medido (churn 5,8 e 3,3 vezes maior em quem dispara) é confundido pelo tamanho e não há gabarito de
    defeito. Nomes novos em `contracts/messages.py`, no schema e em duas fixtures válidas. `untested` não foi mexido (falso "sem teste" 0 no gabarito; o refinamento de calar arquivo sem método não pagou o risco, ver documento 6, seção 7.5).
    Dependência desatualizada ou vulnerável **não virou sinal**: `DependencyScanner` e OSV só leem o diff, a pedido, com rede; fica ponto cego (`quality_dependencies`) e follow-up descrito. No Spock dispararam `size` em 15 de 2.907
    arquivos e `complexity` em 236; amostra manual de 24 disparos com 28 de 28 conferências corretas. Custo: edição de 1, 10 e 132 arquivos sem diferença mensurável, índice +0,5%, **`sync` inteiro cerca de 15% mais lento (+3,5 a
    3,8 s em 25 s), acima do que a entrega aceitava como "mensurável"**, e por isso declarado. Números nos documentos [4](04_KNOWLEDGE_GRAPH_SPEC.md) (seção 7) e [6](06_IMPACT_ANALYSIS_SPEC.md) (seção 7.5).
  - 4.9: arquitetura sobre o grafo de módulos. Operação nova `boundaries` no motor (grafo de unidades, módulos ou pastas de feature, com a classe e as linhas de cada aresta, os ciclos e os pontos cegos, em
    cache por revisão; schema, fixtures e documento 6, seção 5.2) e `DotnetArchitecture` e `FrontendArchitecture` divididos em leitor, analisador puro por plataforma e compositor, lendo o mapa em vez de
    texto; sem índice, fallback declarado em `provenance`. Relatório por revisão atrás de `IArchitectureReportStore` com `FileArchitectureReportStore` (arquivo por revisão, gravação atômica, 3 revisões,
    teto de 4 MiB, versão do formato, chave pela revisão mais o fingerprint dos manifestos e da lista de arquivos), fora do `index.sqlite`; `spock_architecture_state` na versão 2 do contrato. `ambiguous`
    nunca é violação. Medido no Spock: mapa de módulos 0,68 s na primeira pergunta e 0,05 s depois, relatório 2,6 s frio e 1,1 s do disco (1,06 s de listagem de arquivos), 13,5 KiB; mesmos 16 achados do
    analisador antigo, e no corpus com resposta conhecida recall 0,78 para 1,00 e precisão 0,78 para 1,00. Detalhes na seção 8 do [documento 8](08_MCP_INTELLIGENCE_SPEC.md).
  - 4.10: impacto do motor na tela. Rota nova `engineering.knowledge.reach` (`ProjectMapService.ReachAsync`, método aberto, resposta `state` `read`, `unavailable` ou `notIndexed`, sem ligar a inteligência local) que
    chama a mesma travessia da 4.6 (`ProjectImpact.AnalyzeAsync` com testes e a profundidade pedida, de 1 a 6, padrão 3): um caminho só, sem segundo cálculo. Contrato com `zod` em `shared/schema/engineering.ts`
    (força `strong`, `probable` ou `possible` com `.catch`, relação `imports`, `uses` ou `tests`, distância, rota, evidência, corte, `stale` e pontos cegos obrigatórios) e fixture do motor
    (`contracts/fixtures/engineering/knowledge-reach.json`, gerada pelo teste de ponta a ponta com o Python de verdade e lida pelo `zod` da tela). O painel de um arquivo do mapa mostra por item a distância, a faixa de
    força em palavra ("Caminho forte", "provável" ou "possível"), a rota (`via`), a evidência (arquivo e linhas) e as linhas lidas; sempre mostra o corte, o aviso de disco não conferido (`stale`), o que o
    mapa não vê (pontos cegos) e a legenda de que a força é uma faixa e não uma probabilidade; carregando, erro com "Tentar de novo", "o mapa não respondeu" (sem inteligência local ou sem índice) e resposta fora do
    contrato são estados visíveis. `brain-impact.ts` e os testes dele foram apagados, sem fallback. Diferença declarada: o impacto passa a existir só para arquivo (o motor trabalha com arquivos); o módulo
    perde o segundo grau local e segue com as relações diretas na seção Relações. O texto das linhas (até 3 por item, 160 caracteres) sai do motor para a tela local, como em `spock_impact`. Lentes e desenho
    novo do mapa seguem na fase 7. Testes: tela (estados, texto, a11y e contrato) e ponta a ponta do motor (golden, profundidade 1, sem inteligência, alvo inválido).
- **Estado (2026-12-21):** divisão 4.1 a 4.11 proposta; a 4.1 a 4.10 estão **feitas**; a 4.11 (opcional) não foi iniciada.
  Decisão nova: DD-PBI-11 (comunidades, ver a tabela), sem bloquear as demais.

## Fase 5: Modernização e paridade

- **Objetivo:** capacidade como unidade comparável, casamento por evidência, GAP Analysis.
- **Escopo:** extração de pontos de entrada e fechos; espaço de comparação `parity`; casamento por contrato, dados e estrutura
  (determinístico) e candidatos por modelo; estados do GAP; geração de testes de caracterização como tarefa; relatório; integração
  com `ModernizationService` (plano por fatias com portões); registro de decisão do destino.
- **Componentes:** fluxos novos (Python, LangGraph para candidatos), `APP/Analysis/ModernizationService.cs`, Registro de conhecimento,
  contratos novos.
- **Dependências:** fase 4; teste real em um par legado e moderno do dono.
- **Aceite:** em um par real, concordância entre o casamento e a revisão humana medida (kappa); nenhum estado "validado" sem teste
  verde; relatório com distribuição por estado e classe de evidência.
- **Riscos:** falso casamento; falta de testes de caracterização no legado; esforço.
- **Complexidade:** MG. **Benefício:** o diferencial de produto (documento 10).
- **Estado real do código antes da fase (mapeado em 2026-12-23):**
  - **O grafo é de arquivo para arquivo.** Os nós são `file` e `symbol` (`knowledge/graph_rows.py`; `symbol` só para tipos de C#, Java e Kotlin, sem linha e sem método) e as
    arestas dos extratores são `imports`, `uses` e `tests`. **Não existe aresta `calls` nem nó de método**: a chamada solta de método é removida antes da leitura em C#. O
    "fecho de execução por `calls`" do documento 5 não tem base pronta. A travessia já anda nos dois sentidos, por arquivo (`direction` de `in`, `out` e `both` no `reach`, entrega 6.2).
  - **Pontos de entrada:** nenhum nó, aresta ou tabela. Existe um leitor de telas, rotas e endpoints (`knowledge/surface.py`, rota `v1/knowledge/surface`) que cobre React Router e
    ASP.NET (Minimal API e controllers), usado só pela avaliação do sistema (`Quality/Assessment`); ele não grava no índice e não cobre rotas por arquivo (Next.js), Flutter, jobs,
    consumidores de fila nem comandos. Por isso `spock_impact` recusa `include` de `entryPoints` e `capabilities` (`ImpactTool.cs`).
  - **Bordas:** nenhuma extração de chamada HTTP externa, tabela, SQL, fila ou arquivo. O extrator de Dart lê só `import`, `export` e `part`.
  - **Dois projetos:** o índice é um arquivo por projeto e toda consulta recebe um `projectId`; nada abre dois índices na mesma operação e não existe vínculo entre dois projetos
    (par legado e moderno). A comparação que existe é de revisões do mesmo índice (`edge_events`) e de telas declaradas contra a aplicação aberta (`SurfaceComparer`), num projeto só.
  - **Modernização:** `ModernizationService` lê o plano que o agente gravou (`.spock/modernization-plan.json`), confere e guarda a decisão da pessoa por passo; os passos se ligam a
    divergências da avaliação ou a saltos de versão, **sem campo de capacidade**. Os saltos só valem no caminho de LTS em LTS que o Spock calcula (`upgrade-path`); a migração direta
    do documento 5 só cabe hoje como passo `rewrite`. A caracterização existe como texto do plano (`CharacterizationItem`): o Spock não gera esse teste, não o executa e não liga o
    resultado a nada. Mudança de quebra é só o link da página oficial, sem cruzar com o que o projeto usa.
  - **Tarefa e teste:** a tarefa do ciclo exige uma chave de item (`PipelineInput`) e o Spock não cria tarefa para o agente; o molde que existe de "o agente grava, o Spock confere,
    a pessoa aprova" são os pares MCP `prepare` e `check`. O que executa de fato e observa resultado são os cenários de navegador e de API da avaliação do sistema (`AssessmentPlan`).
    A frase do documento 5 de que gerar o teste de caracterização "é uma tarefa que o Spock já sabe orquestrar" não tem apoio no código.
  - **Registro e decisões:** o Registro tem `business-rule` com candidato e aprovado, âncora só por arquivo ou pasta, e nenhuma regra candidata vem do código. As decisões são um
    registro genérico (título, decisão, justificativa; origens `manual` e `modernization`), sem campos de versão candidata, suporte, alternativas ou projeto de destino.
  - **Tela e nomes:** existe "Plano de modernização" em Arquitetura; nada de paridade nem de comparação entre projetos. Dois nomes já têm outro sentido no produto: "Capacidades" é
    o inventário de assistentes e checagens de IA, e "lacuna" (`Gap`) é a falta de dado da tarefa e do mapa.
  - **O par da prova (DD-PBI-9) é um frontend legado em Flutter e Dart e um frontend moderno em Next.js e TypeScript:** justamente os dois casos que o leitor de superfície não cobre, e
    um par em que um teste escrito para o legado não roda no moderno.
- **Decisões de desenho da fase (propostas, sem bloquear a onda 1):**
  - **Fecho por arquivo primeiro, medido; por chamada só se a medida pedir (DD-PBI-14).** O fecho de um ponto de entrada é a travessia de saída que já existe, a partir do arquivo
    que o declara, com a menor classe de confiança do caminho, teto e `cut`. É aproximação declarada: endpoints do mesmo arquivo dividem o fecho, e a resposta diz isso. A 5.4 mede
    quanto do fecho é exclusivo de cada ponto de entrada; se o fecho por arquivo não separar as capacidades, a fase para e a decisão da camada semântica (DD-PBI-5) volta ao dono
    antes do casamento. Construir `calls` sem essa medida contraria a regra "sem ganho medido não se constrói".
  - **Um leitor só de pontos de entrada.** `surface.py` vira uma camada de extração e passa a gravar no índice; a avaliação do sistema continua lendo do mesmo leitor. Nada de
    segundo leitor de rotas.
  - **Capacidade nasce derivada e candidata.** É ponto de entrada, fecho, bordas, testes que tocam o fecho e regras aprovadas ancoradas nele, calculada por revisão do grafo. O que a
    pessoa aprova nesta fase é a **correspondência** entre legado e moderno; aprovar, renomear e agrupar capacidades fica para quando o uso pedir.
  - **A comparação é um terceiro lugar.** O espaço `parity` tem armazenamento próprio por par, lê os dois índices sem gravar em nenhum e é invalidado quando a revisão de qualquer
    um dos dois muda. Apagar a comparação não altera o conhecimento de nenhum projeto.
  - **A evidência decide, na ordem do documento 5.** Para o par de frontends, o contrato forte é o conjunto de endpoints do backend que cada tela chama (verbo e caminho), mais a rota
    da tela; nome parecido só abre candidato. Candidato por modelo é a última entrega, condicionada, e nunca confirma.
  - **Comportamento observado num par de tecnologias diferentes é de caixa-preta (DD-PBI-16).** O teste do legado não roda no moderno; o que pode ser reexecutado nos dois é um
    cenário de navegador ou de API, no molde da avaliação do sistema. Sem isso o melhor estado possível é "implementado, não validado", e o relatório diz.
  - **Linguagem por vez, a do par primeiro.** Next.js e Flutter antes de jobs, filas, comandos e acesso a dados do .NET, que ficam condicionados a existir um par de backend.
  - **Nomes na tela (DD-PBI-17):** "Funcionalidades" para capacidade e "Paridade" para o GAP, para não colidir com "Capacidades" e "lacuna". No código, `Capability` e `ParityState`.
- **Padrões obrigatórios em toda entrega da fase:** os das fases 4 e 6 (Python puro com um módulo por responsabilidade; C# com serviços `sealed`, portas em `Ports/` e composição
  manual; `zod` em `shared/schema`; envelope com `evidence[]`, `blindSpots[]`, `cut` e `stale`; contrato versionado com schema e fixture; saída sem campo numérico de probabilidade)
  mais: nenhuma resposta traz percentual único de migração (um teste falha se o campo existir); "equivalente" nunca sai de nome, estrutura ou texto; toda correspondência guarda as
  evidências a favor **e contra** e a menor classe entre elas; o modelo nunca confirma; a comparação nunca grava nos índices dos projetos; os dois projetos do par precisam estar
  autorizados e a política por vínculo vale para os dois; framework sem leitor aparece em `blindSpots`, nunca como "sem pontos de entrada"; nome e dado do par real ficam fora do
  repositório (os números são publicados pelo papel: frontend legado, frontend moderno); cada entrega de extração traz gabarito em fixtures e publica precisão e recall.
- **Divisão em entregas (aprovada em 2026-12-23, cada uma um PR coeso com a régua verde):**
  - **Trilha A, extração** (as três mexem em `knowledge/extract/`, em `REVISION` e em `ExtractorRevision`: **uma de cada vez, na ordem**):
    - **5.1 Pontos de entrada no índice.** `surface.py` passa a ser uma camada de `LAYERS`: nó `entry_point` (tipo, framework, verbo, caminho, arquivo, linha, resolvido ou não) e
      aresta `exposes` do arquivo para o ponto de entrada; expressão dinâmica sai como não resolvida, com o texto escrito. Operação nova do grafo para listar os pontos de entrada,
      cliente em `ProjectStructureMap`, schema e fixture. Cobre o que o leitor já lê (React Router e ASP.NET), sem framework novo; a avaliação do sistema continua funcionando igual.
      Começa decidindo, pelo número medido, se os atributos cabem em `nodes` ou pedem coluna (só então o esquema sobe para 13).
    - **5.2 Pontos de entrada do par.** Rotas por arquivo do Next.js (`app/` e `pages/`, com segmentos dinâmicos e grupos) e rotas do Flutter. **Começa por um levantamento** de como o
      legado declara as rotas (nomeadas, geradas, pacote de roteamento), feito no par com autorização do dono e publicado sem nomes. Gabarito em fixtures para os dois, com piso de
      precisão e recall; no par real, uma amostra conferida à mão.
    - **5.3 Bordas.** Chamada HTTP externa com caminho literal em TypeScript, Dart e C# (cliente HTTP e os invólucros mais comuns): nó `external_api` e aresta `calls_external`,
      classe `inferred`; caminho montado em tempo de execução sai como não resolvido. Acesso a dados do .NET (`DbSet<>`, SQL literal), filas e arquivos **não entram**: ficam nos
      pontos cegos até existir um par de backend.
  - **Trilha B, capacidade:**
    - **5.4 Fecho e capacidade candidata.** `analysis/closure.py` (travessia de saída a partir do ponto de entrada, pela `traversal` que existe) e `analysis/capabilities.py`
      (ponto de entrada, arquivos do fecho, bordas, testes que tocam o fecho), guardados por revisão em `analysis_results`; operação nova e cliente C#, que junta as regras
      `business-rule` aprovadas do Registro ancoradas no fecho. Publica o tamanho dos fechos, a parte exclusiva de cada um e o tempo, no Spock e no par. **É o portão da DD-PBI-14:**
      o limiar de "o fecho separa as capacidades" é fixado antes de medir.
    - **5.5 `spock_impact` com pontos de entrada e capacidades.** `include` de `entryPoints` e `capabilities` deixa de ser recusado (versão 4, campos opcionais): para cada arquivo
      afetado, quais pontos de entrada o alcançam. O comportamento de hoje continua valendo sem os campos (teste de regressão) e `LIMITATIONS` do `reach` é atualizada.
  - **Trilha C, paridade:**
    - **5.6 Par de projetos e espaço de comparação.** No C#, o par de modernização (projeto legado e projeto moderno, criado só pela pessoa), com porta e adaptador de arquivo fora
      das pastas dos dois índices. No Python, `knowledge/parity/`, que abre os dois índices somente para leitura e tem armazenamento próprio, com as duas revisões gravadas.
      Contrato novo (`ai.parity.*`), rota, cliente C#, schema e fixtures. Nenhum comportamento visível muda.
    - **5.7 Casamento determinístico.** Correspondências por contrato (rota e verbo; conjunto de chamadas externas), por dados tocados e pela impressão digital do fecho; a
      semelhança de nome só abre candidato. Cada correspondência sai com as evidências a favor, as contrárias e a menor classe; uma capacidade pode ter mais de um par. Gabarito: um
      par sintético em fixtures, com armadilhas (nomes iguais e contratos diferentes, uma tela que virou duas), e piso de precisão e recall. Depende da 5.3, da 5.4 e da 5.6.
    - **5.8 Estados de paridade, declaração e relatório.** Classificador puro dos nove estados do documento 5, seção 6, a partir das evidências, das declarações e do teste; declaração
      da pessoa (confirmar, recusar, "substituído por outra solução", "não aplicável"), imutável, com autor e data, método só da pessoa. Sem teste verde nenhum estado diz
      "validado". O documento 5 cita "implementado, não validado" na seção 5.2 e não o lista entre os estados da seção 6: a entrega resolve (estado próprio ou
      qualificador de validação) e corrige o documento. Relatório com a distribuição por estado e por classe de evidência. Método do protocolo, fixture e `zod`.
    - **5.9 Tela de revisão da paridade.** Em Arquitetura, ao lado do plano de modernização: escolher o par, ver as correspondências por estado com as evidências a favor e contra,
      decidir e ler o relatório. Tabela e texto, sem mapa: a comparação visual é da fase 7. É a tela em que a revisão humana do aceite acontece.
  - **Trilha D, modernização:**
    - **5.10 Registro de decisão do destino.** Decisão com origem própria e campos estruturados: versão candidata, suporte e fim de suporte (do catálogo da `VersionPolicy`),
      restrições, alternativas descartadas com o motivo e o projeto de destino. Imutável como as demais. **Não entrega** mudanças de quebra cruzadas com o uso do projeto: hoje só
      existe o link do guia oficial. Independente das outras.
      **Feita em 2026-12-23.** A decisão tem origem própria (`destination`) e é gravada por método próprio, `modernization.destination.record`, só da pessoa (o `decision.record`
      ficou como era: nele a origem nunca vem do pedido e a justificativa é opcional). A pessoa escolhe uma linha por tecnologia e escreve a justificativa, obrigatória; canal,
      situação do suporte, fim de suporte e a linha que a política recomendava no dia o motor lê no catálogo embutido, sem rede, e o que o pedido disser sobre suporte é ignorado.
      Tecnologia ou linha fora do catálogo é aceita com suporte "Sem dado". Guarda restrições (banco, hospedagem, pipeline), alternativas descartadas com o motivo e o projeto de
      destino, que precisa ser outro projeto autorizado (não cria o vínculo de par: isso é a 5.6). Registrar de novo cria outra decisão que aponta para a anterior (`supersedes`);
      a anterior não é tocada e sai marcada como substituída na leitura. O `FileDecisionStore.Save` passou a recusar um id que já está no disco. Leitura: painel "Decisão do
      destino" no Plano de modernização (`modernization.destination.get`), detalhe estruturado em "Decisões registradas", texto em `spock_decisions` e campos `destination`,
      `supersedes` e `supersededBy` em `spock_brain_knowledge`, que subiu para a versão 2 do contrato. **Não entrega:** mudanças de quebra cruzadas com o uso do projeto, validação
      do alvo por compilação de uma fatia mínima e nada de paridade, par ou plano por fatias (5.6, 5.8, 5.12). Conferida por testes do motor e de componente; **não vista no
      aplicativo instalado**.
    - **5.11 Comportamento observado.** **Começa por um levantamento** de como um resultado de teste chega ao Spock hoje (verificações do projeto, portões de entrega, cenários da
      avaliação do sistema) e segue a DD-PBI-16 (decidida: cenário de caixa-preta). Caminho recomendado: um par MCP `prepare` e `check` em que o agente escreve o cenário de caixa-preta de uma capacidade, o Spock
      confere e o executa no legado e no moderno, e o resultado vira a evidência "comportamento observado" da 5.8. Pode virar duas entregas. **Virou duas: a primeira está feita** (nota "Entrega 5.11 feita"); a segunda é a tela e o que a nota lista.
    - **5.12 Plano por fatias com portões.** O passo do plano de modernização ganha a capacidade que ele entrega e só é concluído com os portões do documento 5, seção 7 (contrato
      compatível, comportamento observado, verificações do projeto, revisão humana de "diferente" e "necessita validação"). A entrega confere se o passo `rewrite` por capacidade
      cobre a migração direta; se o `upgrade-path` barrar um caso legítimo, a mudança da regra vira decisão do dono. Depende da 5.8 e da 5.11.
  - **Agentes e fechamento:**
    - **5.13 `spock_brain_parity`.** A ferramenta do documento 8: correspondências com evidências, estado, classe mínima e pendências de validação humana; versão 1, só leitura,
      com o envelope comum e entrada em `McpToolGuide`. Depende da 5.8.
    - **5.14 Medição no par real.** Concordância (kappa) entre o casamento e a revisão humana numa amostra que a pessoa rotula **antes** de ver o resultado do Spock, relatório do par
      e o que só apareceu no projeto real. **Precisa de uma pessoa e do par.** Fecha o aceite da fase.
  - **Condicionadas (só com decisão ou medida):**
    - **5.15 Candidatos por modelo.** Fluxo LangGraph que propõe correspondência e explica, só para o que a 5.7 deixou sem candidato; entra se a 5.14 mostrar que falta candidato,
      e o que ele propõe não pontua como prova.
    - **5.16 Regras candidatas extraídas do código (DD-PBI-15).** A recomendação é não fazer nesta fase: sem árvore sintática, a posição de cada condição vira ruído. O estado
      "regra de negócio não identificada" usa as regras aprovadas do Registro.
    - **5.17 Pontos de entrada e dados de backend.** Jobs, consumidores de fila, comandos e acesso a dados do .NET, quando houver um par de backend para medir.
  - **Ordem:** onda 1, em paralelo: 5.1 (trilha A), 5.6 (trilha C) e 5.10 (trilha D), com conflito esperado só em `server.py`, `LoopbackAiRuntime.cs` e docs. Onda 2: 5.2 (depois da
    5.1) e 5.4 (depois da 5.1, medida primeiro no próprio Spock, que usa React Router). Onda 3: 5.3 (que também entrega as bordas à capacidade) e 5.5 (depois da 5.4). **Antes da
    onda 4 o dono decide a DD-PBI-14**, com a medida da 5.4 refeita no par. Onda 4: 5.7. Onda 5: 5.8. Onda 6, em paralelo: 5.9, 5.11 e 5.13. Onda 7: 5.12. Por último a 5.14. A
    trilha A serializa a si mesma e dita o calendário; a 6.13 (engenharia reversa) fica possível depois da 5.4.
  - **Cuidados:** o risco principal é o fecho por arquivo não separar as capacidades (por isso o portão da 5.4 vem antes de qualquer casamento); o segundo é o comportamento não
    poder ser observado no par, o que deixa o relatório em "implementado, não validado" e precisa ser dito, não escondido; subir a versão de uma camada de extração obriga
    `REVISION` e `ExtractorRevision` no mesmo commit e reextrai os arquivos daquela linguagem; a 5.1 muda um leitor que a avaliação do sistema usa, e os testes dela são o
    critério de não regressão; "Gap" e "Capacidades" não entram como nome novo no código nem na tela.
- **Fora da fase, declarado:** comportamentos implícitos (efeito colateral não declarado pede fluxo de dados, que o grafo não tem); documento que cita rota ou regra inexistente,
  além do ponto de entrada sem âncora de documento; requisitos não funcionais medidos; mudanças de quebra cruzadas com o uso do projeto; a comparação visual (fase 7).
- **Estado (2026-12-24):** divisão 5.1 a 5.17 **aprovada pelo dono** (#958); as entregas 5.1 (pontos de entrada no índice, nota abaixo), 5.2 (pontos de entrada do par, nota abaixo), 5.3 (bordas: chamada HTTP externa no índice e na capacidade candidata, nota abaixo: no par a borda não separa as capacidades onde o fecho não separa), 5.6 (par de projetos e espaço de comparação, nota abaixo), 5.10 (registro de decisão do destino, nota na própria entrega), 5.4 (fecho e capacidade candidata, nota abaixo: no Spock o fecho por arquivo não separa as capacidades), 5.5 (`spock_impact` com pontos de entrada e capacidades, nota abaixo), 5.7 (casamento determinístico por contrato, nota abaixo: o gabarito sintético fica nos pisos e o par real não, porque o contrato visível pelo fecho por arquivo não distingue as telas do legado), 5.8 (estados de paridade, declaração da pessoa e relatório, nota abaixo: validação como qualificador, declaração guardada no motor, e no par real 8 de 11 capacidades do legado saem "não implementado" porque o casamento não acha par) e 5.9 (tela de revisão da paridade, área "Paridade" em Arquitetura, nota abaixo: vista num navegador com as fixtures do contrato, não no aplicativo) estão feitas; a 5.13 (`spock_brain_parity`, a leitura da paridade para o agente, só leitura, nota abaixo) também; a 5.11 (comportamento observado) tem a primeira de duas entregas feita (nota abaixo: os cenários de caixa-preta rodam nos dois lados pela avaliação do sistema e o resultado chega aos estados como evidência; sem tela, e o par real não foi observado, porque não pode ser executado); as outras não começaram. A DD-PBI-14 (fecho por arquivo ou por chamada) foi **decidida pelo dono em 2026-12-24: fecho por arquivo** (item "DD-PBI-14 decidida", no fim das notas da fase). Decisões novas, ainda abertas: DD-PBI-15 (regras candidatas do
  código). A DD-PBI-16 (como observar comportamento num par de tecnologias diferentes) e a DD-PBI-17 (nomes na tela) foram **decididas pelo dono em 2026-12-24**, as duas como recomendado, ver a tabela. A aprovação decidiu a DD-PBI-8: paridade antes da
  experiência visual.
- **Entrega feita (2026-12-23), 5.1 Pontos de entrada no índice:**
  - **Esquema: continua 12.** O número medido decidiu: lido um arquivo por vez, o Spock tem 43 pontos de entrada e **nenhum** resolve, porque todo caminho vem de uma
    constante de outro arquivo (`paths.home`). Os atributos, então, não cabem em colunas de `nodes` nem numa coluna nova: o caminho só existe na consulta. A camada grava o
    que o arquivo escreve (os pedaços do caminho e as constantes de texto dele) numa linha de `index_meta` por arquivo (`surface:<caminho>`, como as métricas da 4.8) e a
    consulta resolve. O índice não foi refeito nem a linha do tempo recomeçada: os arquivos de TypeScript, JavaScript e C# são reextraídos em lotes, e enquanto isso a
    resposta diz quantos faltam.
  - **Camada `entry-points` versão 1** (`knowledge/extract/entry_points.py`), a primeira de `LAYERS`: nó `entry_point` (id `entry_point:<arquivo>#ep:<verbo ou tipo> <caminho
    escrito>`, com a linha) e aresta `exposes` do arquivo para ele, classe `extracted`, com a evidência (linha e hash do trecho). A chave não leva a linha: mover a rota não a
    torna outra. `REVISION` e `ExtractorRevision` em `6c10da83fa9a`.
  - **Um leitor só.** `knowledge/surface.py` ficou em duas fases, `read` (um arquivo) e `link` (resolve com as constantes de todos). A avaliação do sistema chama as duas
    juntas, como antes; o índice grava a primeira e roda a segunda na consulta. Os testes de `test_surface.py` e os da avaliação seguem verdes sem mudar o que afirmam, e um
    teste compara as duas leituras. Mudança de comportamento declarada: constante com espaço ou com mais de 200 caracteres deixou de resolver rota (é o que impede o índice de
    guardar os textos do projeto).
  - **Operação `entryPoints`** em `GRAPH_OPS` e na tabela de `lookup.py`, com o envelope (`evidence`, `cut`, `blindSpots`, `stale`), schema `ai.knowledge.entrypoints.v1`,
    fixtures e teste de contrato dos dois lados; cliente `ProjectStructureMap.EntryPointsAsync` com registros tipados. O que nenhum leitor lê sai sempre em `blindSpots`
    (rota por arquivo, por convenção ou reflexão, jobs, filas, comandos, linguagem e framework sem leitor): lista vazia nunca é "sem pontos de entrada".
  - **Gabarito** (`evaluations/datasets/entry-points-corpus/`, régua em `evaluations/entry_points.py`, trava em `tests/test_entry_points_gate.py`): React Router, 14
    declarações, recall 1,0, precisão 1,0, caminho inteiro em 13 de 13; ASP.NET, 19 declarações, recall 1,0, precisão 1,0, recall contando a lacuna conhecida 0,95 (hub de
    SignalR por `MapHub` não é lido), caminho inteiro em 16 de 19 (constante de C# e grupo recebido por parâmetro saem como não resolvido ou parcial, ditos). O corpus é
    pequeno e foi escrito para as construções que o leitor conhece mais as lacunas: mede regressão, não cobertura do mundo.
  - **Medido no Spock** (5.677 fontes na revisão `761b5a3eb`): 43 pontos de entrada no índice (40 telas, 2 redirecionamentos, 1 layout, todos de React Router, nenhum não
    resolvido), iguais aos da leitura conjunta; nenhum endpoint de ASP.NET, porque o motor C# não usa ASP.NET; o servidor HTTP do motor Python está em linguagem sem leitor, e a resposta diz isso (python, 208 arquivos). Sync inteiro de 33,5 a 34,2 s sem a camada e de 35,8 a 36,9 s
    com ela (cerca de 7% a mais; a camada sozinha lê os 3.919 arquivos em 1,15 s); 332 linhas `surface:` com 100 KB; a operação responde em 42 ms (mediana de 7) com 24,8 KB.
  - **Não verificado:** nenhum projeto real com ASP.NET (só o corpus), o aplicativo instalado e a atualização de um índice já existente numa máquina de usuário (a reextração
    em lotes foi exercitada só pelos testes). Fora desta entrega, como combinado: framework novo (5.2), chamadas externas (5.3), fecho e capacidade (5.4), `entryPoints` no
    `spock_impact` (5.5) e tela.
- **Entrega 5.2 feita (pontos de entrada do par), em 2026-12-23:** o mesmo leitor passa a ler a rota por arquivo do Next.js e as rotas do Flutter.
  - **Levantamento no par real** (autorizado pelo dono, leitura somente, nada do par no repositório): o frontend legado declara **todas** as rotas com `auto_route`, num
    arquivo de roteador só (`AutoRoute(path: ..., page: TelaRoute.page, children: [...])`): 12 declarações ativas (11 telas e 1 redirecionamento) e 3 comentadas, um nível de
    aninhamento com caminho relativo, todos os caminhos literais, 11 telas anotadas para o gerador em arquivos próprios. Nenhuma rota nomeada do Navigator, `go_router`, GetX
    nem `Navigator.push` com rota sem nome. O leitor escrito antes do levantamento, só com as formas públicas mais comuns, leria 0 de 12: a forma do par entrou por causa
    dele. O frontend moderno é Next.js com App Router em `src/app`: 35 arquivos de rota (30 telas, 4 layouts e 1 `route.ts` com 1 verbo), 3 grupos, 7 telas com `[id]`, sem
    catch-all, sem rota paralela e sem `pages/`; o `next.config` não muda `basePath`, `pageExtensions` nem `i18n`, e tem 2 `rewrites` e um `proxy` (middleware) que a lista
    não cobre (dito nos pontos cegos).
  - **Leitor em pacote.** `knowledge/surface.py` virou `knowledge/surface/`, um módulo por responsabilidade (`records`, `source`, `constants`, `react_router`, `aspnet`,
    `nextjs`, `flutter`, `linking`); os imports de fora não mudam. As funções de leitura de texto do Dart saíram de `extract/dart.py` para `knowledge/dart_lexer.py`, que os
    dois usam.
  - **Next.js** (`nextjs-app`, `nextjs-pages`): `page`, `layout` e `route` de `app/`, todo arquivo de `pages/` (com `pages/api` como endpoint sem verbo), grupo fora do
    caminho, segmento dinâmico como escrito (`[id]`, `[...slug]`, `[[...slug]]`), `src/` ignorada quando a pasta existe na raiz. Só debaixo de uma pasta com `next.config.*`:
    sem ele nada é lido como rota, e o arquivo com nome de rota do App Router sai no ponto cego `unconfirmed_file_routes`. Rota paralela e interceptada saem em
    `unread_file_routes`. **Decisão de desenho:** a rota por arquivo é deduzida na consulta, da lista de arquivos do índice, e **não vira nó `entry_point` nem aresta
    `exposes`**, porque nenhum arquivo sozinho sabe se a pasta dele é de rotas; sai com a classe `inferred` e o arquivo como evidência. O índice guarda só os verbos de cada
    `route.ts`. Quem consome pontos de entrada (5.4, 5.5, 5.7) vai pela operação `entryPoints`, não pelos nós do grafo.
  - **Flutter** (`flutter-navigator`, `go-router`, `getx`, `auto-route`), com nó e aresta como os outros: a tabela `routes`, o `home` e o `onGenerateRoute` que compara
    `settings.name`; `GoRoute` e `GetPage` com o caminho dos pais; a lista de rotas do `auto_route`, com o destino do `RedirectRoute` relativo à rota de fora. Constante de
    Dart (`static const`, apelido e soma) resolve pelo projeto; interpolação, chamada e rota de `auto_route` sem `path` saem não resolvidas com o texto escrito. Arquivo
    gerado (`.g.dart`, `.gr.dart`, `.freezed.dart`) não é lido. Fora, e dito em `flutter_routes`: Modular, Beamer, tela aberta por `Navigator.push` sem nome e o
    redirecionamento que o `initial: true` do `auto_route` cria. No `auto_route` o componente é o nome da rota gerada (`TelaRoute`) e o módulo é o arquivo da classe
    anotada com `@RoutePage` que gera esse nome (regra padrão do pacote, ou o `name` escrito): sem isso todo ponto de entrada do legado ficaria no arquivo do roteador e o
    fecho da 5.4 partiria do mesmo lugar para todas as telas.
  - **Camada `entry-points` versão 2**, com Dart entre as linguagens; `REVISION` e `ExtractorRevision` em `66939e5fad38`; esquema 12 mantido. Contrato
    `ai.knowledge.entrypoints.v1` sem campo novo (framework e tipo já eram nomes livres): mudaram as descrições e as fixtures (a válida do corpus agora se chama `gabarito`).
    O comparador da avaliação do sistema (`SurfaceComparer`) passou a casar `[id]`, `[...slug]` e `[[...slug]]` com a URL real.
  - **Gabarito** (pisos fixados antes de medir, corpus sintético com armadilhas): Next.js, 21 declarações, recall 1,0, precisão 1,0, caminho inteiro em 21 de 21; Flutter, 23
    declarações, recall 1,0, precisão 1,0, recall contando a lacuna conhecida 0,96 (rota do Modular), caminho inteiro em 20 de 20 (3 saem não resolvidas, como esperado).
    React Router e ASP.NET seguem com os números da 5.1.
  - **No par real, conferido à mão contra a lista inteira de cada lado (não uma amostra):** frontend legado, 12 listados de 12 declarados, precisão 1,0 e recall 1,0, todos
    resolvidos e as 11 telas ligadas cada uma ao seu arquivo; frontend moderno, 35 listados de 35 arquivos de rota, precisão 1,0 e recall 1,0. A leitura pelo índice e a leitura conjunta deram a mesma lista nos dois.
    Os dois lados são pequenos e regulares: o número diz que o leitor cobre as formas deste par, não as de qualquer projeto.
  - **Medido:** no Spock (5.690 fontes, 3.941 arquivos das linguagens da camada), sync inteiro de 23,7 a 36,0 s antes e de 23,3 a 34,9 s depois, em três rodadas alternadas
    de cada: a variação entre rodadas é maior que qualquer diferença. O leitor sozinho (as duas fases) leva 0,73 s antes e 0,76 s depois (mediana de 5). A operação
    `entryPoints` respondeu entre 25 e 63 ms nas duas versões (28 ms na mediana de 30 chamadas depois), também sem diferença que se separe do ruído; os mesmos 43 pontos de
    entrada e as mesmas 333 linhas `surface:`. No frontend legado (663 fontes, 637 de Dart): sync inteiro 1,4 s, leitor sozinho 0,22 s, operação 5 ms. No frontend moderno
    (569 fontes, 431 de TypeScript): sync inteiro 1,1 s, leitor sozinho 0,11 s, operação 6 ms.
  - **Mudanças de comportamento:** um projeto de Next.js ou de Flutter deixa de aparecer só nos pontos cegos e passa a ter lista; `framework_without_reader` não cita mais
    Next.js nem Flutter; arquivos de Dart passam pela camada (são reextraídos uma vez, em lotes); a rota por arquivo vem com `confidence: inferred` e `stale` não a confere.
  - **Não verificado:** nada foi visto no aplicativo instalado; projeto de Next.js com Pages Router, catch-all ou rota paralela e projeto de Flutter com rotas nomeadas,
    `go_router` ou GetX só no corpus sintético; a atualização de um índice já existente numa máquina de usuário só pelos testes de reextração.
- **Entrega 5.6 feita (par de projetos e espaço de comparação), em 2026-12-23:** a fundação da paridade, sem tela e sem correspondência calculada.
  - **Par (C#):** `ModernizationPairService` (em `Analysis/Parity/`), porta `IModernizationPairStore` e adaptador `FileModernizationPairStore`, que guarda os pares em
    `modernization-pairs.json` na raiz dos dados, fora de `projects/` e fora das pastas dos dois projetos. Criar e remover são só da pessoa (`modernization.pair.create` e
    `modernization.pair.remove` em `MethodRoles`); listar e ler o estado são abertos (`modernization.pair.list` e `modernization.pair.state`). O par exige dois projetos
    diferentes e autorizados, e os mesmos dois projetos não formam outro par nem com os papéis trocados; a recusa diz qual lado não está autorizado. `Require` aceita o escopo
    de quem pede (o vínculo de uma IDE): par com projeto fora dele responde como inexistente, que é o que a 5.13 vai usar.
  - **Espaço de comparação (Python):** `knowledge/parity/` lê os dois índices pela fatia de `analysis/slice.py`, agora com uma abertura somente leitura
    (`store.read_session` e `open_readonly_slice`) que não cria índice nem refaz um de outra versão do esquema. O espaço fica em `parity/<par>/space.sqlite` na raiz dos índices,
    com a revisão do grafo de cada lado. Revisão diferente da gravada deixa o espaço `stale`, e abrir de novo o refaz do zero. Apagar o espaço não abre índice nenhum.
  - **Contrato:** `ai.parity.start.v1` e `ai.parity.ack.v1`, rota `POST /v1/parity-spaces`, transporte em `LoopbackAiRuntime`, porta `IParitySpaceRuntime` e `ParitySpaceClient`. A
    resposta diz se o espaço existe, as revisões dos dois lados, se está desatualizado (e de que lado) e os pontos cegos, que nunca vêm vazios. Não há campo de correspondência,
    percentual nem caminho de arquivo.
  - **Estados ditos:** lado sem índice, índice de outra versão do esquema, índice que não abre, índice sem revisão, espaço ausente, desatualizado ou não conferido, arquivo do
    espaço ilegível, runtime de IA fora do ar ou sem resposta no prazo e par inexistente saem como limitação ou erro com código, nunca como lista vazia.
  - **Medido (dois índices de teste sintéticos, 5.000 arquivos cada, 10,7 MB e 12,5 MB):** ler os dois lados leva 16 ms na mediana de 15 execuções (19 ms na maior), abrir o
    espaço 36 ms e apagar 1 ms, no processo do Python e sem contar o HTTP de loopback nem a subida do runtime.
  - **Não verificado e fora desta entrega:** não há par real de legado e moderno nesta máquina, então tudo foi provado com dois índices de teste; nada foi visto no aplicativo
    (não há tela, que é a 5.9). Abrir o espaço não tem método de protocolo: só o serviço e o cliente o chamam, e quem vai usar é a 5.7. A revisão do grafo só muda quando o
    grafo muda, então uma edição que não altera nó nem relação não desatualiza o espaço (dito como ponto cego em toda resposta). Casamento (5.7), estados de paridade e
    declaração humana (5.8) e a ferramenta `spock_brain_parity` (5.13) não entraram.
- **Entrega 5.4, limiar da DD-PBI-14 fixado antes da medida (2026-12-23).** Este item entra num commit anterior ao de qualquer número; o limiar não muda depois de medir.
  - **De onde o fecho parte.** A aresta `exposes` sai do arquivo que declara a rota, e um arquivo de rotas declara muitas telas: um fecho que partisse dele seria o mesmo
    para todas. O ponto de entrada já traz, resolvido na consulta, o arquivo da tela (`module`). A origem do fecho é esse arquivo quando ele é um arquivo do projeto; sem
    ele (endpoint, tela cujo componente o leitor não liga a um arquivo), a origem é o arquivo que declara, e a resposta diz qual das duas valeu.
  - **Fecho.** A origem mais os arquivos que a travessia de saída alcança a partir dela, por `imports` e `uses` (`tests` não entra), sem piso de confiança (como no `reach`:
    `broken` não é atravessada e `ambiguous` entra como `possible` sem ser atravessada), até 32 saltos e 2.000 arquivos por fecho.
  - **População.** Todo ponto de entrada que tem fecho: telas, layouts e endpoints. Redirecionamento fica de fora, porque não renderiza nada. Cada ponto de entrada conta
    sozinho: dois com a mesma origem têm o mesmo fecho, nenhum dos dois tem parte exclusiva e os dois contam como não separados.
  - **Faixas.** Cada arquivo de um fecho cai numa de três, pelo número de pontos de entrada da população cujo fecho o contém: **exclusivo** (só um), **núcleo comum** (90% ou
    mais deles, arredondado para cima) e **partilhado** (o resto).
  - **Limiar.** "O fecho por arquivo separa as capacidades" no projeto medido quando as duas condições valem:
    - **L1, parte própria:** em pelo menos 80% dos pontos de entrada da população (arredondado para cima), a parte exclusiva tem pelo menos 2 arquivos (a origem e mais um)
      e é pelo menos 25% do fecho fora do núcleo comum. Abaixo disso, três quartos do que descreve uma tela também descrevem outras, e casar pelo fecho as confundiria.
    - **L2, núcleo comum:** o núcleo comum é no máximo 50% do fecho mediano, em arquivos. Acima disso, a maior parte do que o fecho lista de uma tela é o que ele lista de
      todas: uma regra ou uma borda ancorada no núcleo passaria a pertencer a todas as capacidades.
  - **Regras da medida.** Fecho cortado pelo teto conta como não separado. O resultado é passou ou não passou, sem meio-termo; se uma das duas condições falhar, o veredito é
    "não separa" e a nota diz qual falhou. Os demais números (tamanho mínimo, mediano e máximo, parte exclusiva sobre o fecho inteiro, tempo e peso no índice) são publicados
    como informação e não entram no veredito.
- **Entrega 5.4 feita (2026-12-23): fecho e capacidade candidata, e a medida do portão da DD-PBI-14.** O limiar é o do item acima, que entrou num commit anterior (`80fa54579`).
  - **Veredito no próprio Spock: o fecho por arquivo não separa as capacidades.** As duas condições falharam, e com folga. **L1:** 10 dos 41 pontos de entrada têm parte
    própria (eram precisos 33). **L2:** o núcleo comum tem 265 arquivos para um fecho mediano de 366, ou 72% (o limite era 50%). Nenhum fecho foi cortado pelo teto.
  - **Números (5.789 arquivos de texto do git; 43 pontos de entrada, todos de React Router: 40 telas, 1 layout e 2 redirecionamentos):** 41 viram capacidade, em 40 origens
    (`/ciclo` e `/ciclo/:key` montam a mesma tela). Fecho: mínimo 271, mediana 366 e máximo 1.066 arquivos. União dos fechos: 1.453 arquivos, sendo 429 exclusivos, 759
    partilhados e 265 do núcleo comum (estar em 37 ou mais dos 41). Parte exclusiva por ponto de entrada: mínimo 0, mediana 1 e máximo 105; em 27 dos 41 ela é só o arquivo da
    tela, e em 2 não há nenhuma (as duas rotas da mesma tela). Sobre o fecho fora do núcleo, a parte exclusiva é 1,5% na mediana. As 10 que separam: `/execucao/:runId` (77
    exclusivos), `/qualidade/avaliacoes` (61), `/projeto/banco` (36), `/infraestrutura` (32), `/qualidade` (26), `/ideia` (16), `/uso-de-modelos` (15), `/seguranca` (13),
    `/rotinas` (13) e `/auditoria` (6).
  - **Por que não separa (informação, fora do veredito):** entre 98,5% e 99,6% de cada fecho chega por um caminho que passa por um arquivo de índice de pasta (o `index.ts` que
    só reexporta os vizinhos). O grafo é de arquivo: importar um botão de uma pasta com índice traz tudo o que o índice reexporta. As telas que separam são as que importam o
    próprio código sem passar por um índice partilhado.
  - **Tempo e peso (no processo do Python, sem o HTTP de loopback):** a operação fria leva 1,44 s (mediana de 3, apagando o resultado guardado; numa rodada anterior, com a
    máquina ocupada, levou 2,9 s), a repetida 0,036 s (mediana de 7) e o detalhe de uma capacidade 0,026 s (mediana das 41). O levantamento guardado ocupa 330.175 bytes num
    índice de 228,7 MB (0,14%), abaixo do teto de 1 MiB por resultado e do orçamento de 4 MiB do cache; a resposta da lista tem 49.995 bytes.
  - **Leitura para a DD-PBI-14 (a decisão é do dono):** pela régua fixada antes, casar capacidades pelo fecho por arquivo confundiria as telas do Spock: em 27 de 41 a única
    coisa própria é o arquivo da tela, e uma regra ou borda ancorada no núcleo pertenceria a todas. A condição que a DD-PBI-14 põe para o fecho por chamada (só se o fecho por
    arquivo não separar) vale no Spock. Hipótese não medida, de quem fez a entrega: como a causa observada é o índice de pasta, seguir o nome importado através do
    arquivo que só reexporta pode separar as telas sem a camada de chamada inteira; isso muda a extração e não foi tentado aqui. **A medida no par real foi feita em
    2026-12-24** (item "Medida do fecho no par real", abaixo): o fecho por arquivo também não separa em nenhum dos dois lados, e no frontend legado a causa não é arquivo de
    índice, então a hipótese acima não o alcança. A leitura atualizada, com as opções e o custo de cada uma, está naquele item.
  - **O que foi construído (Python):** `analysis/closure.py` (função pura sobre a `traversal`, no sentido de saída, por `imports` e `uses`, com teto, `omitted` e o aviso do
    teto de saltos) e `analysis/capabilities.py` (por ponto de entrada: a origem e de onde ela veio, as contagens do fecho por faixa e por força, os testes que dependem
    diretamente de um arquivo do fecho e, no detalhe, os arquivos em ordem de salto com o anterior e a evidência). A capacidade sai sempre `candidate`. As bordas saem com `read`
    falso e sem item, e o ponto cego `boundaries_not_read` vem em toda resposta, inclusive sem índice. O levantamento do projeto inteiro é uma linha só em `analysis_results`
    (tipo `capabilities`) por revisão do grafo, apagada pelo sync; a lista e o detalhe são recortes dela. `Slice.tested()` lê os testes de uma vez, sem o corte de 200 do
    `incoming`.
  - **Contrato:** operação `capabilities` em `GRAPH_OPS` e na tabela de `lookup.py`; opções `limit` (até 500), `entryPoint` (o id do nó) e `maxFiles` (até 2.000), aceitas só
    nessa operação; resposta `ai.knowledge.capabilities.v1` com `cut`, `blindSpots` (nunca vazio), `stale` e `limitations`; 3 fixtures válidas e 6 inválidas da resposta e 3
    válidas e 3 inválidas do pedido. Todo número do contrato é contagem inteira: um teste do Python e um do C# falham se uma resposta, uma fixture válida, o schema ou um
    registro tipado tiver campo de probabilidade, de percentual ou número fracionado.
  - **O que foi construído (C#):** `ProjectStructureMap.CapabilitiesAsync` e `CapabilityAsync`, com registros tipados e vocabulário fechado (estado, origem, faixa e força):
    valor fora dele, campo faltando ou borda lida recusam a resposta inteira. `CapabilityKnowledgeService` junta à capacidade as regras `business-rule` em estado `valid`
    ancoradas em arquivo do fecho ou em pasta que contém arquivo do fecho, cada uma com as âncoras que tocam, os arquivos e a faixa; o texto da regra continua no Registro.
    Lista vazia de regras vem sempre com o ponto cego que diz o que não entra.
  - **Mudanças de comportamento:** a busca aceita a operação nova; `analysis_results` ganha um tipo de resultado, que divide o orçamento do cache com `reach` e `attention` (o
    mais antigo sai primeiro, então o levantamento pode ser despejado por perguntas mais novas e é refeito na próxima); `entry_points.py` foi reorganizado por dentro (a lista
    inteira e a descrição viraram funções que a capacidade reaproveita) e a resposta de `entryPoints` continua igual à fixture. Nada mudou na extração, em `surface.py`, em
    `REVISION`, em `ExtractorRevision` nem no esquema do índice (12).
  - **Limites conhecidos:** levantamento acima de 1 MiB não é guardado e a operação refaz a conta a cada pergunta (no Spock ele usa um terço do teto); o levantamento para em
    2.000 pontos de entrada e diz quantos ficaram de fora; dois pontos de entrada com a mesma origem não têm parte exclusiva; a régua da medida pede a lista inteira e não dá
    veredito acima de 500 capacidades; `stale` confere a declaração e, no detalhe, as relações listadas, não o fecho inteiro.
  - **Verificado:** suíte Python inteira (1.390 testes, 8 pulados, nenhuma falha; dois testes acrescentados depois dessa rodada passaram à parte), `ruff check` sem achado e, do
    motor, os filtros de mapa, contrato, Registro, paridade e tipografia (1.136 aprovados, 3 ignorados, nenhuma falha). A suíte inteira do motor não rodou. O corpus de 16
    arquivos tem gabarito escrito à mão (a origem, a faixa de cada arquivo e de cada teste) e a régua tem um teste de cada lado de cada condição do limiar; o próprio corpus não
    passa na L1 (1 de 5), porque foi montado para exercitar as faixas e as rotas gêmeas, não como exemplo de projeto que separa.
  - **Não verificado e fora desta entrega:** a medida no par real (feita depois, em 2026-12-24, no item seguinte); nada foi visto no aplicativo instalado (não há tela,
    método de protocolo nem ferramenta MCP: o cliente e o
    serviço só são chamados pelos testes, e quem vai usá-los é a 5.5 e a 5.7); o caminho do motor até o Python pelo HTTP de loopback não foi exercitado (o C# lê as fixtures do
    contrato, que o Python prova serem o que a operação escreve); a origem pelo arquivo que declara (endpoint sem handler ligado a arquivo) só foi provada em teste, porque o
    Spock não tem endpoint lido; o caminho do resultado maior que 1 MiB não foi exercitado com dado real. `spock_impact` com pontos de entrada (5.5), bordas (5.3) e casamento
    (5.7) não entraram.
- **Medida do fecho no par real (2026-12-24): nos dois lados o fecho por arquivo não separa as capacidades.** A régua da 5.4 rodou uma vez em cada lado do par
  (`python intelligence/evaluations/closures.py --repo <pasta> --list`), com o limiar, o fecho, a origem e a população do item "limiar da DD-PBI-14 fixado antes da medida", sem
  mudança nenhuma. Leitura somente: o índice de cada rodada ficou numa pasta temporária fora do par e fora do repositório, e nada do par entra aqui (os números saem pelo
  papel). Esta medida não mudou código: só documentos.
  - **Frontend legado (Flutter com `auto_route`): não separa, e as duas condições falham no pior valor possível.** 669 arquivos de texto do git; 12 pontos de entrada (11 telas e
    1 redirecionamento), 11 com fecho, em 11 origens. **L1:** 0 de 11 com parte própria (eram precisos 9). **L2:** núcleo comum de 595 arquivos para um fecho mediano de 595, ou
    100% (o limite é 50%). Fecho: mínimo, mediana e máximo de 595 arquivos. Os 11 fechos são o mesmo conjunto, que é 93% dos 637 arquivos Dart do projeto. Parte exclusiva: 0
    em todos; nem o arquivo da tela é exclusivo, porque cada tela está no fecho das outras dez. Nenhum fecho cortado pelo teto. Tempo: operação fria 0,45 s, repetida 0,012 s e
    detalhe 0,039 s; o levantamento guardado ocupa 93.674 bytes num índice de 13,7 MB e a resposta da lista tem 17.262 bytes.
  - **Frontend moderno (Next.js com App Router): não separa, e as duas condições falham.** 622 arquivos de texto do git; 35 pontos de entrada (30 telas, 4 layouts e 1
    endpoint), os 35 com fecho, em 35 origens. **L1:** 4 de 35 com parte própria (eram precisos 28). **L2:** núcleo comum de 148 arquivos para um fecho mediano de 177, ou 84% (o
    limite é 50%). Fecho: mínimo 1, mediana 177 e máximo 247 arquivos. União dos fechos: 366 arquivos, sendo 71 exclusivos, 147 partilhados e 148 do núcleo comum (estar em 32
    ou mais dos 35). Parte exclusiva por ponto de entrada: mínimo 1, mediana 1 e máximo 18; em 31 dos 35 ela é só o arquivo da rota. Sobre o fecho fora do núcleo, a parte
    exclusiva é 3,4% na mediana. Os 4 que separam: o endpoint, o layout da área autenticada, a tela de painel e uma tela de aviso. Nenhum fecho cortado pelo teto. Tempo:
    operação fria 0,37 s, repetida 0,011 s e detalhe 0,014 s; o levantamento guardado ocupa 91.093 bytes num índice de 12,2 MB e a resposta da lista tem 40.804 bytes.
  - **Origem do fecho, conferida.** No legado as 11 origens vêm do `module`, que é o arquivo da classe anotada com `@RoutePage` (a ligação da 5.2): são 11 arquivos diferentes,
    os 11 trazem a anotação e nenhum é o arquivo do roteador. O fecho igual não vem de partir do roteador. No moderno as 35 origens são o próprio arquivo de rota
    (`declaring-file`): a rota por arquivo não tem `module`, porque o arquivo que declara a rota já é o da tela.
  - **Causa no legado (contada nas arestas do índice, fora do veredito): um ciclo de importações que passa pelo roteador, e um registro de injeção de dependência que alcança
    quase tudo. Não é arquivo de reexportação.** As 11 telas, o roteador (com a parte gerada) e o arquivo de injeção de dependência (com o registro gerado) estão num mesmo
    componente fortemente conexo de 114 arquivos: cada um alcança todos os outros, e por isso todo fecho é o mesmo. O roteador importa as 11 telas e é importado por 4 arquivos
    (a parte gerada, um store e dois componentes que navegam). O arquivo de injeção é importado direto por 34 arquivos (10 das 11 telas) e importa o registro gerado, que
    importa 140 arquivos (48 deles stores e 41 em pastas de tela). O projeto não tem arquivo de reexportação: zero diretivas `export` em Dart.
    Retirando arquivos do grafo em memória, só para separar as causas (não é proposta de fecho e não muda a régua): **sem o roteador** nenhuma tela alcança outra (0 de 110
    pares, contra 110 de 110), os 11 fechos ficam diferentes, mas com 544 a 561 arquivos e núcleo de 544 (99% do mediano), porque o registro gerado sozinho ainda alcança 541
    arquivos; L1 ficaria em 5 de 11. **Sem o arquivo de injeção** o ciclo continua (10 das 11 telas num componente de 18) e o fecho mediano fica em 587. **Sem os dois** o
    fecho vai a mínimo 36, mediana 307 e máximo 449: L1 passaria no limite (9 de 11) e L2 não (núcleo de 272, 89%). Tirando ainda um arquivo de utilitários partilhado, que
    importa componentes de várias telas, L2 passaria (núcleo de 37, 25%) e L1 cairia para 3 de 11. Em nenhuma das retiradas testadas as duas condições passam juntas.
  - **Causa no moderno (idem): dois arquivos de índice de pasta, um para cada condição.** L1: 29 dos 35 arquivos de rota importam um arquivo só, o índice da pasta da
    funcionalidade, que reexporta todas as telas dela (lista, novo e detalhe). Tirando o próprio arquivo de rota, há 14 fechos diferentes para 35 pontos de entrada, e 28 dos
    35 têm o fecho igual ao de outra rota. L2: o núcleo comum é exatamente o que o índice raiz dos componentes partilhados alcança sozinho (148 de 148); 72 arquivos o
    importam direto (59 deles em pastas de funcionalidade) e ele está em 33 dos 35 fechos. Dos 366 arquivos da união, 114 são arquivos de índice (53 dos 148 do núcleo), e,
    na mediana, 98,9% de cada fecho chega por um caminho que passa por um deles (a informação que a régua imprime; de 0% na tela sem importação do projeto a 99,2%).
    Na mesma retirada de diagnóstico: sem o índice raiz o núcleo cai para 5 arquivos (6% de um mediano de 84) e L2 passaria, mas L1 fica em 3 de 35, porque a causa da
    L1 é o índice da funcionalidade.
  - **Régua e leitores:** rodaram nos dois lados sem erro. A travessia refeita à parte sobre as arestas do índice dá os mesmos tamanhos nos 46 fechos (os 11 do legado e os 35
    do moderno). No legado a pasta tem alterações locais sem commit, e a medida refeita sobre o último commit (lendo os objetos do git, sem tocar na pasta) deu os mesmos
    números. Nenhum defeito achado e nenhuma correção feita. Uma limitação que a medida mostrou: a informação "chega por um arquivo de índice de pasta" só conhece os nomes de
    índice de JavaScript e TypeScript e sai 0 no Dart; aqui o zero está certo, porque o projeto não tem arquivo de reexportação.
  - **Leitura para a DD-PBI-14, atualizada com o par (escrita antes da decisão; o dono decidiu em 2026-12-24 pela opção (a), item "DD-PBI-14 decidida").** Pela régua fixada antes, o fecho por arquivo não separa as capacidades em
    nenhum dos três projetos medidos (o Spock e os dois lados do par), então a condição que a DD-PBI-14 põe para o fecho por chamada vale nos três. A causa não é a mesma: no
    Spock e no moderno é o arquivo de índice que reexporta; no legado é o ciclo pelo roteador e o registro de injeção. As opções e o que cada uma custa:
    - **(a) Manter o fecho por arquivo como está.** Não custa construção. Custa na 5.7: o fecho não serve para distinguir telas. No legado ele é o mesmo conjunto para as 11; no
      moderno distingue 14 grupos (perto de um por funcionalidade), não a lista do detalhe. O casamento teria de se apoiar em outros sinais (caminho, nome, bordas da 5.3), e
      uma regra ou borda ancorada num arquivo do fecho pertenceria a todas as telas do legado. O fecho ficaria como informação de alcance, não como o que identifica a capacidade.
    - **(b) Continuar por arquivo, seguindo o nome importado através do arquivo que só reexporta** (a hipótese de quem fez a 5.4). Custa mudar a extração de TypeScript e
      JavaScript (aresta por nome importado), o que sobe a versão da camada, `REVISION` e `ExtractorRevision` e reextrai os arquivos; é na pasta em que a 5.3 trabalha agora.
      Ataca a causa do Spock e a do moderno, onde as duas condições falham por arquivo de índice; quanto separaria não foi medido. **Não muda nada no legado**, que não tem
      arquivo de reexportação: sozinha, deixa um lado do par com o mesmo fecho para todas as telas.
    - **(c) Fecho por chamada**, que pede a camada semântica da DD-PBI-5 (aberta). É o caminho que a DD-PBI-14 prevê quando o fecho por arquivo não separa. É o maior custo dos
      três: a camada semântica para TypeScript e para Dart, com a DD-PBI-5 decidida antes da 5.7 (a regra do desenho é a fase parar e a decisão voltar ao dono). É a única das
      três que alcança a causa do legado. Observação não medida: lá a tela chega à implementação por um localizador de serviço que recebe o tipo como argumento e por um
      registro gerado, então o fecho por chamada só separa se resolver esse tipo até a implementação registrada.
    - As opções (b) e (c) não se excluem. A régua de hoje mede o resultado de qualquer uma das duas nos três projetos, porque lê a resposta da operação `capabilities`.
  - **Não verificado:** não foi construído nem medido fecho por chamada, nem fecho que siga o nome através do arquivo de reexportação (é a decisão do dono); as retiradas
    acima são diagnóstico em memória e não dizem quanto essas alternativas separariam. Nenhuma capacidade do par foi conferida à mão contra a tela real. O par foi medido no
    estado local de 2026-12-24 (o último commit de cada lado e, no legado, também a árvore de trabalho); arquivo fora do git não entra. Os tempos são de uma rodada, no
    processo do Python, com outra sessão usando a máquina. Nada foi visto no aplicativo instalado.
- **Entrega 5.5 feita (2026-12-23): `spock_impact` com pontos de entrada e capacidades.** A ferramenta sobe para a versão 4 do contrato e deixa de recusar `include` de
  `entryPoints` e `capabilities`. Sem os dois pedidos a resposta é a da versão 3, byte a byte.
  - **O que foi construído (Python):** operação `entryReach` em `GRAPH_OPS` e na tabela de `lookup.py` (`analysis/entry_reach.py`): para cada arquivo pedido, os pontos de
    entrada cujo fecho o contém, com a distância e a força, a faixa (`exclusive`, `shared`, `core`) e quantos o declaram. **Não há travessia nova nem cache novo**: é o
    levantamento que a 5.4 guarda por revisão do índice, lido ao contrário (um teste intercepta `closure.of` e falha se a operação o chamar com o levantamento guardado). De
    `capabilities.py` só mudou o que era privado e a operação nova reaproveita (faixa, limiar do núcleo, resumo da capacidade), sem mudar comportamento. Resposta
    `ai.knowledge.entryreach.v1`, com 3 fixtures válidas e 8 inválidas, e 2 válidas e 3 inválidas do pedido.
  - **O que foi construído (C#):** `ProjectStructureMap.EntryReachAsync` com leitor estrito (campo faltando, valor fora do vocabulário, lista num arquivo resumido, conta que
    não fecha, capacidade citada que não veio ou capacidade com detalhe recusam a resposta inteira); `ImpactEntryReach` junta ao relatório do impacto, numa pergunta só pelo
    alvo e pelos arquivos mostrados, como a atenção já faz; `ImpactEntryPointsReply` escreve o schema, o JSON e a seção de texto. Campo novo e opcional na raiz:
    `entryPoints` (`answered`, `population`, `coreAt`, `files[]`, `listed[]`, `cut`, `blindSpots`); com `capabilities`, cada ponto de entrada listado traz a capacidade
    candidata que origina (estado sempre `candidate`, origem, tamanho do fecho por faixa).
  - **Honestidade da resposta:** o fecho é por arquivo e não por chamada (`file_closure`); arquivo do núcleo comum não separa capacidade (`common_core`); caminho por arquivo
    de índice de pasta infla a contagem (`reexport_inflation`); arquivo fora de todo fecho não prova que nenhuma tela o usa (`unreached_files`). Os quatro sobem para o
    `blindSpots` da raiz e para o texto. **Arquivo do núcleo comum cuja lista passaria do teto sai resumido**: "quantos de quantos", sem a lista. Nos demais o teto é de 5
    pontos de entrada por arquivo e 40 distintos na resposta, e o que fica de fora conta em `omitted`. Ponto de entrada cuja declaração ou origem as regras de conhecimento
    barram sai e conta em `cut.withheld`. Nenhum número de probabilidade, nota ou percentual de migração: um teste de cada lado varre a resposta, as fixtures válidas, o
    schema e os registros tipados e falha se o campo existir ou se houver número fracionado.
  - **Regressão da versão 3:** `contracts/fixtures/mcp/` guarda os dois schemas da versão 3 e a resposta inteira (texto e JSON) de oito pedidos, gravada com o código da
    versão 3 num checkout do commit anterior. `McpImpactVersionThreeTests` compara byte a byte, valida cada resposta no schema congelado e no de agora, e confere que o schema
    de saída da versão 4 é o da 3 mais um campo opcional e que o de entrada só muda o `include`.
  - **Medido no próprio Spock** (motor e Python de verdade, índice de 5.744 fontes, 41 pontos de entrada com fecho, núcleo comum a partir de 37; `ImpactEntryPointsMeasurementTests`,
    com `MARILIZ_MEASURE_IMPACT_ENTRY=1`). Tempo em ms, fria (levantamento apagado antes, o que acontece uma vez por revisão do índice) e repetida (mediana de 9); texto em
    caracteres (teto 8.000) e JSON em bytes:

    | Alvo | Pedido | Fria | Repetida | Texto | JSON | Dependentes mostrados |
    |---|---|---|---|---|---|---|
    | Núcleo comum (`no-project-state.tsx`) | sem os campos | 371 | 133 | 1.823 | 4.128 | 3 de 3 |
    | | `entryPoints` | 1.108 | 150 | 3.587 | 9.270 | 3 de 3 |
    | | `capabilities` | 988 | 150 | 3.685 | 9.388 | 3 de 3 |
    | Próprio de uma tela (`FirstRunLayout.tsx`) | sem os campos | 93 | 71 | 1.770 | 3.393 | 2 de 2 |
    | | `entryPoints` | 938 | 92 | 3.047 | 8.425 | 2 de 2 |
    | | `capabilities` | 915 | 92 | 3.236 | 8.822 | 2 de 2 |
    | Hub C# (`EngineException.cs`, 200 dependentes) | sem os campos | 211 | 151 | 6.235 | 13.535 | 15 de 200 |
    | | `entryPoints` | 1.014 | 169 | 7.349 | 20.346 | 15 de 200 |
    | | `capabilities` | 959 | 167 | 7.447 | 20.464 | 15 de 200 |
    | Hub C#, `limit` 30 | sem os campos | 152 | 148 | 7.836 | 17.340 | 21 de 200 |
    | | `entryPoints` | 944 | 169 | 7.919 | 21.918 | 17 de 200 |
    | | `capabilities` | 964 | 170 | 7.795 | 21.256 | 16 de 200 |

    Leitura: a pergunta fria custa perto de 1 s (o levantamento dos 41 fechos) e a repetida 17 a 21 ms a mais. O JSON cresce de 5 a 7 KB, dos quais cerca de 3 KB são os 13
    pontos cegos do levantamento, iguais em toda resposta do mesmo índice. O texto cresce de 1.100 a 1.800 caracteres. **Com `limit` 30 no hub a lista perde 4 ou 5
    dependentes para o orçamento de texto** (21 vira 17 ou 16), e `cut.byOutput` diz. Nos três alvos (limite padrão) foram 23 arquivos respondidos: **3 resumidos como
    núcleo comum** (o alvo do núcleo e os dois dependentes dele, 41 de 41 cada), **nenhuma lista cortada pelo teto**, 1 ponto de entrada listado. Nenhum dos 16 arquivos da
    resposta do hub C# é alcançado: o Spock não tem endpoint lido e arquivo C# não entra no fecho de tela, então para C# a resposta diz zero e os pontos cegos dizem por quê.
    Uma primeira forma punha todos os pontos cegos do levantamento na raiz: o texto crescia 2.650 caracteres e o hub com `limit` 30 mostrava 14 dependentes em vez de 21;
    por isso os gerais foram para `entryPoints.blindSpots`.
  - **Mudanças de comportamento:** `include` com `entryPoints` ou `capabilities` deixa de ser erro (dois casos saíram do teste de entrada inválida e o teste da recusa virou o
    da aceitação); a mensagem de `include` inválido lista os quatro valores; a descrição da ferramenta, o guia (`McpToolGuide`) e a fixture da conexão da IDE ganharam a frase
    nova; `versions.json` registra a versão 4; `LIMITATIONS[1]` do `reach` deixou de dizer que pontos de entrada, capacidades e sinais de atenção "não são calculados nesta
    versão" e passou a dizer que a travessia não os diz e qual operação os calcula (`knowledge-reach.json` acompanha); a busca aceita a operação nova. Nada mudou na extração,
    em `surface.py`, em `knowledge/extract/`, em `REVISION`, em `ExtractorRevision` nem no esquema do índice.
  - **Limites conhecidos:** a lista por arquivo corta os pontos de entrada mais distantes primeiro, e a resposta inteira lista no máximo 40 distintos; o levantamento é refeito
    quando sai do cache de `analysis_results` (ele divide o orçamento com `reach` e `attention`); `stale` do `entryReach` confere a declaração dos pontos de entrada listados,
    não o caminho até o arquivo; o texto da seção nomeia até 3 pontos de entrada por arquivo e até 12 arquivos (o JSON traz todos); a tela não mostra o campo (o
    `ImpactReport` que ela lê não muda sem o pedido).
  - **Verificado:** suíte Python inteira (1.420 testes, 8 ignorados) e `ruff check` limpos; do motor, os filtros de impacto, mapa, contratos MCP, Registro, conhecimento,
    paridade e tipografia (2.385 testes: 2.368 aprovados, 16 ignorados e 1 falha em `AssessmentScreenshotEvidenceTests.Apagar_a_avaliacao_apaga_as_imagens`, de captura de
    tela e fora desta entrega, que passou três vezes rodado sozinho); o teste de contrato da tela que lê as fixtures alteradas (196). A suíte inteira do motor fica com o CI.
  - **Não verificado e fora desta entrega:** nenhuma IDE real chamou a ferramenta na versão 4; nada foi visto no aplicativo instalado; o par real não foi medido (em projeto
    de rota por arquivo, como Next.js, os pontos de entrada vêm da 5.2); o caminho com endpoint ASP.NET lido e o de origem pelo arquivo que declara só foram provados em
    teste, porque o Spock não tem endpoint lido; o teto de 40 pontos de entrada distintos e o corte por regra de conhecimento só foram exercitados com motor falso. Bordas
    (5.3), casamento (5.7), tela, ferramenta MCP nova e relação de chamada não entraram.
- **Entrega 5.3, levantamento do par e pisos fixados antes da medida (2026-12-24).** Este item entra num commit anterior ao do leitor e ao de qualquer número; os pisos não
  mudam depois de medir.
  - **Levantamento no par real** (leitura somente, nada do par no repositório; contagem por busca de texto, antes de existir leitor):
    - **Frontend legado (Flutter):** o cliente HTTP é o `dio` (e o pacote `http` em 2 lugares), atrás de **um invólucro próprio do projeto**: uma classe com os métodos `get`,
      `post`, `put`, `remove` e `upload`, que recebem o caminho no argumento nomeado `url:`. São cerca de 130 chamadas ao invólucro, em 13 arquivos (67 `get`, 35 `post`, 15
      `remove`, 9 `put`, 6 `upload`). O caminho é escrito como: literal (cerca de 80, sendo 10 sem a barra inicial e 4 com query literal); literal com interpolação **só na
      query** (`"/a/b?id=$id"`, cerca de 36); interpolação ocupando um segmento (`"/a/b/$id"`, 8); escolha entre dois literais (`cond ? "/a" : "/b"`, 4); nome de parâmetro
      recebido de fora (3); base de execução mais sufixo (`"${base}/a/b"`, 3); URL absoluta de terceiro (2, uma pelo invólucro e uma por `http.get(Uri.parse(...))`) e uma
      constante de outra classe (`Classe.nome` dentro de `Uri.parse`). Dentro do próprio invólucro há perto de 10 chamadas ao `dio` com o caminho recebido por parâmetro, que
      por natureza não têm caminho, e 3 com base mais sufixo. O projeto declara `retrofit` e **não o usa** (nenhuma anotação). Dois métodos do invólucro não têm nome de
      verbo (`remove` e `upload`).
    - **Frontend moderno (Next.js):** o cliente é o `axios`, por **duas instâncias** criadas com `axios.create` (o `baseURL` vem de variável de ambiente) e exportadas com
      nome próprio. São 52 chamadas em 9 arquivos, todas `instância.verbo<T>(caminho, ...)` com o caminho no primeiro argumento: 29 literais e 23 em template com
      interpolação ocupando um ou dois segmentos (`/a/${id}`), 5 delas com o argumento na linha seguinte. Mais 2 `fetch` (um com constante do projeto, um com base de
      execução mais sufixo) e 2 `instância.request(config)` dentro de interceptadores, que repetem uma chamada e não têm caminho. Nenhum cliente gerado, GraphQL nem hook
      de dados com URL na chave. No mesmo código há dezenas de `.get(` que não são HTTP (`Map`, `URLSearchParams`, cabeçalhos, cookies).
    - **O que isso decide:** o leitor precisa (1) ler o caminho no argumento nomeado `url:` e aceitar método de invólucro sem nome de verbo, senão perde 21 chamadas do
      legado; (2) cortar a query antes de julgar o caminho, senão um quarto do legado sai como não resolvido; (3) tratar a interpolação que ocupa um segmento como parâmetro
      do caminho (`/a/{id}`), senão quase metade do moderno sai sem caminho; (4) separar `get` de HTTP de `get` de coleção pelo que é escrito no argumento, não pelo nome do
      método.
  - **Decisões de desenho tomadas com o levantamento:**
    - **Parâmetro de caminho não é "caminho montado em tempo de execução".** `/a/${id}`, `"/a/$id"` e `$"/a/{id}"` saem resolvidos como `/a/{id}`, com o nome escrito entre
      chaves e a contagem de parâmetros: o contrato que o backend expõe é esse. Não resolvido fica o que não tem um literal começando o caminho (parâmetro recebido de fora,
      chamada de função, variável).
    - **A query não faz parte do caminho:** tudo depois de `?` sai da identidade da borda.
    - **Base de execução mais sufixo literal** sai com o caminho do sufixo e `partial` verdadeiro, com a base como foi escrita.
    - **URL absoluta** sai com `host`: servidor de terceiro entra na lista e não se confunde com o backend do projeto. URL de terceiro fora de uma chamada (link, imagem)
      não é borda.
    - **Escolha entre dois literais** vira duas bordas, uma por alternativa.
    - **Método sem nome de verbo** sai com `method` nulo e o nome chamado: nada é adivinhado (`remove` não vira `DELETE`).
    - **Arquivo de teste e arquivo gerado não são lidos**, como no leitor de pontos de entrada.
  - **Pisos do gabarito sintético** (`evaluations/datasets/external-calls-corpus/`, 58 chamadas esperadas em 3 famílias, 4 lacunas conhecidas e 20 armadilhas): por família,
    recall 1,0 e precisão 1,0; caminho certo sobre o que o código permite saber de 0,95 em TypeScript (21 conhecíveis, 1 que o leitor declara não resolver: constante com o
    mesmo nome em dois arquivos, importada de fora) e 1,0 em Dart e C#; recall contando as lacunas de 0,92 em TypeScript, 0,96 em Dart e 0,90 em C#.
  - **Pisos no par real, conferido à mão** (a verdade é toda chamada HTTP escrita em arquivo de produção, fora de teste e de arquivo gerado, contada a partir do levantamento
    por busca de texto e lida linha a linha): em cada lado, precisão de 0,95, recall de 0,90 e caminho certo em 0,90 das chamadas cujo caminho o código permite saber.
    Abaixo disso a nota diz que não passou e por quê.
- **Entrega 5.3 feita (2026-12-24): bordas (chamada HTTP externa) no índice e na capacidade candidata.** Os pisos são os do item acima, que entrou num commit anterior
  (`5ccf50651`).
  - **O que foi construído (Python):** leitor em Python puro (`knowledge/external/`, um módulo por responsabilidade: expressão escrita, sinal de cliente, lugar da
    chamada, um leitor por linguagem e a ligação) e a camada `external-calls` (versão 1) em `knowledge/extract/`, no molde da `entry-points`. Cada chamada vira o nó
    `external_api` (chave `xa:` mais o verbo, ou o nome chamado, e a URL como foi escrita) e a aresta `calls_external` do arquivo para o nó, classe `inferred`, com arquivo
    e linha na evidência. A leitura tem duas fases: por arquivo, na extração, e a ligação na consulta, que resolve a URL com as constantes de texto do projeto (as que o
    leitor de superfície já guarda e as `const string` de C# dos arquivos que têm chamada). Lê `fetch`, `axios` e instâncias, e invólucro com método de nome de verbo
    (TypeScript e JavaScript); `dio`, pacote `http`, anotações do Retrofit e invólucro com `url:` nomeado ou `path:` literal (Dart); `HttpClient` e `HttpRequestMessage`
    (C#). Teto de 100 chamadas por arquivo. Os dois leitores (superfície e bordas) passam a dividir a leitura mascarada do mesmo arquivo.
  - **Esquema do índice: continua 12, decidido pelo número.** O que o leitor tira de cada arquivo fica em linhas do `index_meta` (`external:<arquivo>`), como as do leitor
    de superfície: 16 linhas e 16,8 KB no frontend legado, 13 linhas e 5,2 KB no moderno, 33 linhas e 5,9 KB no próprio Spock. Não há tabela nova.
  - **Como a borda chega a quem consome:** pela capacidade candidata da 5.4, sem operação de grafo nova, sem ferramenta MCP e sem tela. `capabilities` junta a cada fecho
    as chamadas escritas nos arquivos dele, com a faixa do arquivo que as escreve: o resumo traz as contagens (`total`, `exclusive`, `shared`, `core`, `unresolved`), o
    detalhe a lista (até 200, as dos arquivos próprios primeiro, com `band` e `distance`, e `boundariesCut`), e `counts` ganha `boundaries` (as que o índice lê no projeto)
    e `boundariesReached` (as que caem em algum fecho). `stale` do detalhe passa a conferir o trecho de cada borda listada. O cliente C# (`CapabilityWire`) lê a forma nova
    em registros tipados e recusa a resposta inteira se a borda vier de outro tipo, de outra classe ou com caminho e texto escrito ao mesmo tempo. A lista inteira das
    bordas (`analysis/external_calls.py`) existe para a régua e não é operação.
  - **Honestidade da resposta:** o que fica de fora vem sempre em `blindSpots`, inclusive sem índice, e nunca como "sem bordas": `boundary_readers_only` (o que é lido;
    acesso a dados com `DbSet` e SQL, filas, arquivos, GraphQL, gRPC, WebSocket e chamada remota por nome de operação não são), `boundary_client_sign` (a chamada só entra
    com sinal de cliente HTTP no arquivo; função de invólucro com nome próprio, hook de dados, cliente gerado, Refit e RestSharp ficam de fora), `boundary_server_unknown`
    (o caminho relativo não diz o servidor), `boundaries_by_file` (a borda é do arquivo do fecho, não da tela) e, quando há, `boundary_unresolved_paths`,
    `boundary_partial_paths`, `boundary_without_verb`, `boundary_language_without_reader`, `boundary_calls_cut` e `boundaries_unreached` (chamada em arquivo que nenhum
    fecho alcança). Nenhum campo é probabilidade, nota ou percentual.
  - **Gabarito sintético** (`python intelligence/evaluations/external_calls.py`, travado por `tests/test_external_calls_gate.py`). Primeira medida, com o corpus do commit
    dos pisos e antes de qualquer ajuste: TypeScript recall 1,0, precisão 1,0, recall com lacunas 0,92, caminho certo 20 de 21 (0,95); Dart recall 1,0, precisão 1,0,
    recall com lacunas 0,96, caminho certo 20 de 20; C# recall 1,0, precisão 1,0, recall com lacunas 0,91, caminho certo 8 de 8. Todos os pisos atingidos na primeira
    medida. **O gabarito cresceu depois de ver o par e o Spock, e isso é dito:** entraram 4 chamadas esperadas em Dart e 1 em TypeScript e 2 arquivos de armadilha (hoje 63
    esperadas, 4 lacunas e 22 armadilhas), com os pisos como estavam. Medida final: TypeScript 24 de 24, precisão 1,0, recall com lacunas 0,92, caminho 21 de 22 (0,95);
    Dart 29 de 29, precisão 1,0, recall com lacunas 0,97, caminho 23 de 23; C# 10 de 10, precisão 1,0, recall com lacunas 0,91, caminho 8 de 8. A leitura pelo índice e a
    dos arquivos juntos dão a mesma lista.
  - **No par real, conferido à mão** (leitura somente; a verdade é a chamada HTTP escrita ao cliente ou ao invólucro do projeto, em arquivo de produção, contada pelo
    levantamento por busca de texto e lida linha a linha; recall por lugar de chamada, precisão por item):

    | Lado | Medida | Itens listados | Precisão | Recall | Caminho certo (do que o código permite saber) |
    |---|---|---|---|---|---|
    | Frontend moderno | primeira e final (iguais) | 56 | 1,0 (56 de 56) | 1,0 (56 de 56) | 1,0 (54 de 54) |
    | Frontend legado | primeira | 140 | 1,0 (140 de 140) | 0,94 (143 de 152) | 0,94 (123 de 131) |
    | Frontend legado | final | 146 | 1,0 (146 de 146) | 0,98 (149 de 152) | 1,0 (131 de 131) |

    Os pisos (0,95, 0,90 e 0,90) foram atingidos na primeira medida nos dois lados. **A medida final do legado veio depois de ajustar o leitor com o que a primeira
    mostrou, e por isso não é uma medida cega:** `Uri.parse` em várias linhas com vírgula final, duas strings vizinhas formando a URL, `path:` com literal que começa por
    barra num método sem nome de verbo (o `upload` do invólucro) e o veto a repositório e caso de uso como receptor (num repositório de clientes, o cliente é o freguês).
    Uma regra tentada (argumento sem nome chamado `url`) deu um falso positivo no legado e foi retirada. No legado ficam 3 chamadas sem listar (delegação interna do
    invólucro: método sem nome de verbo com o endereço passado sem nome) e 2 num arquivo com nome de teste dentro da pasta de código, que a regra de arquivo de teste não
    lê (contando essas, o recall é 0,97, 149 de 154). No moderno, 3 chamadas numa pasta de testes ficam de fora pela mesma regra. Das 146 do legado, 15 saem sem caminho,
    5 parciais, 23 sem verbo e 1 com servidor.
  - **A borda não separa as capacidades onde o fecho não separa.** Com o fecho por arquivo (DD-PBI-14, medida acima): no frontend legado as 146 bordas caem no núcleo
    comum das 11 capacidades (toda capacidade tem as 146, nenhuma própria); no moderno, as 56 estão em algum fecho, 34 das 35 capacidades têm borda (mediana de 14, máximo
    de 40) e só 1 tem borda própria; no próprio Spock, 3 das 48 estão em algum fecho (as outras 45 são do motor em C#, que nenhuma tela alcança por importação) e nenhuma
    capacidade tem borda própria. A faixa diz isso em cada resposta; a lista de bordas de uma capacidade, hoje, não é o contrato dela com o backend.
  - **No próprio Spock, lido à mão e sem gabarito:** a primeira leitura listou 398 itens, dos quais 350 eram a chamada da interface ao motor por nome de operação
    (`cliente.request('nome.da.operacao')`), com o nome tratado como caminho. **Era falso positivo e foi corrigido:** método sem nome de verbo (`request`, `download`) só
    entra com endereço escrito (literal que começa por barra ou por esquema) ou recebido de fora; o gabarito ganhou a armadilha e a leitura do par não mudou em nenhum
    item. Ficam 48 itens em 33 arquivos: 45 são chamadas HTTP do motor e de fixtures de avaliação (39 sem caminho, porque o motor monta o endereço em execução) e 3 são a
    mesma chamada ao motor com o nome numa variável, que o leitor não distingue de HTTP. Recall no Spock não foi medido.
  - **Custo, antes e depois intercalados na mesma máquina** (mediana de 5 rodadas no par e de 3 no Spock, duas vezes cada; a máquina tinha outra sessão em uso e a
    variação entre rodadas iguais chega a 0,5 s no par). Medido antes da regra do método sem nome de verbo, que só tira itens:

    | Onde | Fontes | Sync inteiro antes (s) | Sync inteiro depois (s) | Leitor de bordas sozinho (s) |
    |---|---|---|---|---|
    | Frontend legado | 669 | 1,34 e 1,82 | 1,35 e 1,32 | 0,10 a 0,11 (637 arquivos) |
    | Frontend moderno | 622 | 0,91 e 1,01 | 1,01 e 1,15 | 0,08 (431 arquivos) |
    | Spock | 5.987 | 20,40 e 19,32 | 20,51 e 19,19 | 0,57 a 0,62 (3.954 arquivos) |

    Leitura: no moderno o sync sobe de 0,10 a 0,14 s (11% a 14%); no legado e no Spock a diferença fica dentro da variação da máquina. `capabilities` com as bordas,
    medida só depois: fria 0,50 s e repetida 13 ms no legado, 0,38 s e 11 ms no moderno, 0,9 a 1,6 s e 26 a 39 ms no Spock.
  - **Mudanças de comportamento:** (1) a camada nova muda a revisão dos extratores (`REVISION` e `ExtractorRevision`, `5eee8d349706`, no mesmo commit): todo índice é
    reextraído na próxima atualização. (2) `ai.knowledge.capabilities.v1` muda de forma no lugar: `boundaries` deixa de ser `{read, items}` e vira as contagens, o detalhe
    ganha `boundaries` e `boundariesCut` e `counts` ganha dois campos; a capacidade citada em `ai.knowledge.entryreach.v1` muda igual. Motor e inteligência sobem juntos, e
    o cliente C# antigo recusaria a resposta nova. (3) O ponto cego `boundaries_not_read` deixa de existir; no `spock_impact`, os pontos cegos do levantamento dentro de
    `entryPoints` passam a trazer os tipos novos, e o contrato da ferramenta (versão 4) não muda. (4) O levantamento guardado das capacidades é refeito uma vez (a pergunta do
    cache ganhou `boundaries`). (5) A aresta `calls_external` não vira dependência de arquivo: fecho, alcance e ciclos não mudam.
  - **Fixtures regravadas:** as 3 válidas de `capabilities`, as 2 de `entryReach` que a operação escreve e as inválidas derivadas delas; `com-borda-lida` deu lugar a
    `bordas-no-formato-antigo`, `borda-como-fato-extraido` e `borda-sem-caminho-dita-resolvida`. O corpus das capacidades ganhou uma chamada própria de uma tela.
  - **Não verificado:** no aplicativo instalado e com IDE real; o cliente C# com o índice de verdade do par (só com as fixtures do contrato e com os dois testes que
    sobem o runtime Python); o leitor de C# num backend real (não há par de backend: só o gabarito sintético e a leitura à mão do Spock); recall no Spock; a conferência
    do par foi feita pela mesma sessão que escreveu o leitor, a partir de busca de texto, e não por uma segunda pessoa; os tempos têm a variação dita acima; as suítes
    inteiras do motor e da interface ficaram para o CI (rodados os testes do motor que a entrega toca).
  - **Lacunas conhecidas, para uma próxima rodada:** `new Uri(base, "/caminho")` em C# sai sem caminho (3 no Spock); invólucro que delega com o endereço sem nome;
    arquivo com nome de teste dentro da pasta de código; "client" como freguês só é tratado pelo veto a repositório.
- **DD-PBI-14 decidida (2026-12-24, pelo dono): o fecho de um ponto de entrada fica por arquivo.** É a opção (a) da nota "Medida do fecho no par real": manter o grafo de
  hoje, sem construção nova.
  - **O que a decisão deixa de fora:** o fecho por chamada (opção (c), que pede a camada semântica da DD-PBI-5, e que continua aberta e opcional) e o seguir o nome importado
    através do arquivo que só reexporta (opção (b)). Nenhum dos dois é construído agora, e nenhum foi medido.
  - **O que ela custa, e fica dito:** o fecho por arquivo não separa as capacidades em nenhum dos três projetos medidos. Ele continua sendo informação de alcance (o que uma
    tela pode puxar), não o que identifica a capacidade. O casamento da 5.7 não pode se apoiar no fecho para distinguir uma tela da outra: apoia-se no contrato (a rota da
    tela e as chamadas externas), e onde o contrato também não distinguir a resposta diz isso em `blindSpots`, sem compensar com semelhança de nome.
  - **Condição para voltar ao fecho por chamada ou à reexportação:** o gabarito da 5.7 ou o par real mostrarem que o contrato não basta para casar as telas. A 5.7 publica
    os números que servem a essa revisão (quantas correspondências saem por cada evidência e quantas capacidades ficam sem par de cada lado).
  - **O que não muda:** a régua da 5.4 (`evaluations/closures.py`) e o limiar continuam como estão e medem qualquer fecho novo sem alteração; a regra do desenho "se o fecho
    por arquivo não separar, a decisão volta ao dono antes do casamento" foi cumprida: a decisão voltou, e é esta.
- **Entrega 5.7, medida do contrato no par, recorte e pisos fixados antes do casador (2026-12-24).** Este item entra num commit anterior ao de qualquer código de casamento;
  o recorte, as regras e os pisos não mudam depois de medir.
  - **Medida no par real, por papel** (leitura somente, índices em pasta temporária fora do par e do repositório, nada do par no repositório; a pergunta é quanto cada
    evidência distingue uma tela da outra **dentro de cada lado**, antes de comparar os lados):
    - **Frontend legado:** 11 capacidades, todas telas. **A rota distingue as 11** (11 rotas diferentes, nenhuma sem caminho). São 146 bordas (15 sem caminho resolvido, 23 de
      método sem nome de verbo, 5 com base de execução) e 117 chamadas resolvidas diferentes. **O conjunto de chamadas não distingue nenhuma:** no fecho inteiro as 11 têm o
      mesmo conjunto (1 conjunto, 55 pares de telas iguais em 55). Restrito à faixa exclusiva ou à faixa exclusiva mais a compartilhada (fora do núcleo comum), **nenhuma tela
      fica com chamada alguma**. Pela distância do arquivo da tela: até 2 passos, nada; a 3 passos, 10 das 11 recebem de uma vez o mesmo conjunto de 114 chamadas (a tela
      importa o arquivo de injeção, que importa o registro gerado, que importa todos os repositórios); a 5 passos, 117. Em nenhum corte por arquivo uma tela tem um conjunto
      só dela.
    - **Frontend moderno:** 35 capacidades (30 telas, 4 layouts, 1 endpoint). **A rota distingue as telas** (31 rotas diferentes em 35; as 4 repetidas são os layouts, que
      não têm rota própria, e a tela da raiz). São 56 bordas (2 sem caminho, 2 sem verbo, 1 com base de execução) e 54 chamadas resolvidas diferentes. No fecho inteiro, 34
      de 35 têm conjunto, em **9 conjuntos diferentes, só 1 de uma tela só** (66 pares iguais; tamanho mediano 12, máximo 38). Fora do núcleo comum: 29 de 35 com conjunto,
      8 diferentes, 1 de uma tela só (mediana 8, máximo 34). Pela distância: até 3 passos, 16 de 35 e 6 conjuntos; até 4 passos, 30 de 35, 10 conjuntos, 2 de uma tela só
      (mediana 5); mais longe não melhora. Em qualquer corte o conjunto separa **cerca de um grupo por funcionalidade** (8 a 10 grupos para 30 telas), não uma tela da outra.
    - **Leitura:** a rota é a única evidência que distingue tela de tela nos dois lados. O conjunto de chamadas distingue funcionalidades no moderno e nada no legado.
      Restringir pela distância não acrescenta nada que a faixa já não dê (no legado as chamadas chegam todas no mesmo passo), então a distância não entra no recorte.
  - **O que já tinha sido visto do par quando os pisos foram escritos, para ficar dito:** a lista de rotas e a de chamadas de cada lado; a interseção das chamadas entre os
    lados (117 no legado, 54 no moderno, **6 iguais por verbo e caminho e 7 só por caminho**, quase todas de uma funcionalidade); e o rótulo feito à mão, tela a tela, com as
    telas dos dois lados abertas (7 pares verdadeiros: 4 claros, 2 parciais e 1 de tela com layout; 3 coincidências que não são par, entre elas **duas telas de rota igual e
    função diferente**). Nenhum casador existia. Os pisos do par abaixo foram escritos sabendo disso, e a expectativa honesta é que o par **não os alcance**.
  - **Recorte (o conjunto de chamadas de uma capacidade):** as chamadas com caminho resolvido escritas nos arquivos do fecho que estão **fora do núcleo comum** do lado (faixa
    exclusiva ou compartilhada, a regra da 5.5). Chamada do núcleo comum e chamada sem caminho ficam fora da conta, e a resposta diz quantas. Lado em que nenhuma capacidade
    tem chamada fora do núcleo: a evidência de chamadas **não existe** para o lado, dito em `blindSpots` (`calls_not_distinguishing`), e o casamento desse par sai só pela
    rota.
  - **Identidade de uma chamada:** verbo em maiúsculas, caminho em minúsculas com barra inicial e sem barra final, e todo parâmetro de caminho como `{}` (o nome do
    parâmetro não é contrato); o servidor entra quando escrito; a query não entra. Chamada de método sem nome de verbo casa **só pelo caminho**, uma com uma, depois das
    iguais por verbo, e a evidência diz que o verbo não foi comparado. Identidade de uma rota: minúsculas, `:id`, `[id]` e `{id}` como `{}`, resto de caminho como `{*}`.
  - **Regras do casamento, na ordem do documento 5:**
    - **Rota e verbo:** tela com tela (rota igual) e endpoint com endpoint (rota e verbo iguais). Layout não tem rota própria e não casa por rota.
    - **Conjunto de chamadas** (tela e layout comparam entre si; endpoint só com endpoint): com as chamadas em comum, o par sai **igual**, **contido** (um conjunto dentro do
      outro) ou **sobreposto** (em comum pelo menos a metade do menor conjunto, pela conta inteira `2 x comuns >= menor`). Em comum abaixo disso só abre candidato. Nada em
      comum, com os dois conjuntos preenchidos, é evidência contrária. As chamadas que sobram de cada lado entram sempre como evidência contrária, contadas.
    - **Rival:** outra capacidade do mesmo lado cujas chamadas em comum com a contraparte cobrem as mesmas chamadas do par. Havendo rival, as chamadas apontam um grupo.
    - **Forma do conjunto** (o que este índice consegue dar de impressão digital, e fica dito que **não é** a do documento 5, que pede tipos de operação e desvios): o
      multiconjunto de (verbo, número de segmentos, número de parâmetros) das chamadas do recorte. Só vale quando tem duas chamadas ou mais e é única nos dois lados; é
      evidência fraca e só abre candidato.
    - **Nome:** palavras da rota e do arquivo da tela, sem acento, sem plural simples e sem palavras de moldura (`page`, `screen`, `tela`, `novo`, `id` e afins); palavra
      presente em metade ou mais das capacidades do lado não conta. **Só abre candidato e nunca confirma.**
    - **Dados tocados:** não há leitor. Ponto cego (`data_not_read`), em toda resposta.
  - **Tipos de correspondência** (sem probabilidade, sem pontuação e sem percentual de migração; todo número da resposta é uma contagem inteira):
    - **`matched`:** o contrato aponta este par e nenhum outro. Rota igual (com as chamadas concordando, ou sem o que comparar, e aí `notCompared` diz); ou rota diferente e
      chamadas iguais, contidas ou sobrepostas **sem rival**, com a rota diferente como evidência contrária.
    - **`grouped`:** as chamadas concordam e há rival em algum dos lados, sem rota igual. Classe `ambiguous`. A resposta lista os rivais.
    - **`conflicting`:** rota igual e chamadas sem nada em comum.
    - **`candidate`:** só nome, só forma, ou chamadas em comum abaixo da metade. Classe `ambiguous`.
    - **Não casada:** capacidade sem correspondência `matched` nem `grouped`, listada em cada lado com a contagem de candidatos e de conflitos.
    - Cada correspondência guarda as evidências a favor, as contrárias e a menor classe entre as que a sustentam e as que a contrariam. Uma capacidade pode ter mais de um par.
  - **Gabarito** (`evaluations/datasets/parity-corpus/`, três lados sintéticos e a verdade em `manifest.json`, escritos antes do casador; os leitores de pontos de entrada,
    de fecho e de bordas já foram conferidos neles e veem o que o desenho pede):
    - **Par "fechos que separam"** (legado Flutter com `auto_route`, 14 telas, cada uma importando o repositório dela; moderno Next.js, 16 telas, 1 layout e 1 endpoint): 15
      pares verdadeiros. Armadilhas: nome e rota iguais com contratos diferentes; uma tela que virou duas e uma que virou três (com índice de pasta que reexporta); duas
      telas que viraram uma; rota e nome renomeados com chamadas iguais; tela sem chamada externa; chamadas sem caminho resolvido; método sem nome de verbo; duas telas que
      chegam às chamadas uma da outra por um registro comum; duas telas que dividem só uma chamada de parâmetros; rota, nome e endereços renomeados de uma vez.
      **Esperado, exato:** 8 `matched` (os 8 verdadeiros), 7 `grouped` (5 verdadeiros), 1 `conflicting` (falso, a armadilha do nome igual), 4 `candidate` (2 verdadeiros), 4
      não casadas no legado e 6 no moderno. **Pisos:** precisão das `matched` 1,0 (8 de 8); recall das `matched` 8 de 15; cobertura (par verdadeiro em `matched` ou
      `grouped`) 13 de 15.
    - **Par "núcleo comum"** (o mesmo produto com toda tela chegando às chamadas por um registro de injeção, como no legado medido; 7 telas, contra o mesmo moderno): 7 pares
      verdadeiros. **Esperado, exato:** 4 `matched` pela rota, sendo **1 falso conhecido e declarado** (rota igual, contratos diferentes, e nada que compare as chamadas); 2
      `candidate` pelo nome (verdadeiros); 2 pares verdadeiros fora do alcance (sem rota, sem chamada comparável e sem nome); o ponto cego `calls_not_distinguishing` na
      resposta. **Pisos:** precisão das `matched` 3 de 4; recall das `matched` 3 de 7; cobertura 3 de 7. Este par existe para o portão provar que o casador **não compensa**
      a falta de contrato com nome.
  - **Pisos no par real, conferidos contra o rótulo feito à mão:** precisão das `matched` de 0,90 e recall das `matched` de 0,50 sobre os 7 pares verdadeiros. Abaixo disso a
    nota da entrega diz que não passou, com os números por evidência, e o casador **não muda** para alcançar o piso: é o dado que o dono usa para rever a DD-PBI-14.

- **Entrega 5.7 feita (2026-12-24): casamento determinístico por contrato, sem tela e sem ferramenta MCP.** O recorte, as regras e os pisos são os do item acima, que entrou
  num commit anterior ao de qualquer código de casamento, e não mudaram depois de medir. No gabarito sintético o casador entrega exatamente o esperado; **no par real não
  alcança os pisos**, e o motivo é o medido antes: o contrato visível pelo fecho por arquivo não distingue as telas do legado.
  - **Casador (Python puro, `knowledge/parity/`, um módulo por responsabilidade):** `identity.py` (a identidade de uma rota e de uma chamada e as palavras de um nome),
    `signals.py` (o que o levantamento da 5.4 dá de cada capacidade: rota, conjunto de chamadas do recorte e palavras), `evidence.py` (a comparação de um par de
    capacidades, com o que concorda, o que contraria e o que não pôde ser comparado), `matcher.py` (as regras e os quatro tipos), `match_store.py` (leitura e gravação no
    espaço do par), `match_report.py` (estados, pontos cegos e limitações) e `matching.py` (o fluxo de ler e de calcular). Lê os dois índices pela abertura somente leitura
    da 5.6 e grava só no arquivo do espaço do par, numa transação que confere se o espaço ainda é o das revisões lidas. Nenhuma dependência nova, nenhum modelo, nenhum
    texto de código na resposta.
  - **Evidências, na ordem do documento 5:** rota e verbo (tela com tela, endpoint com endpoint de mesmo verbo; layout não tem rota própria); conjunto de chamadas externas
    (verbo e caminho normalizados, só as de caminho resolvido e fora do núcleo comum; as sem caminho e as do núcleo ficam fora da conta, contadas na resposta); a forma do
    conjunto de chamadas no lugar da impressão digital do fecho, que este índice não dá, como evidência fraca que só abre candidato; e o nome, que só abre candidato e nunca
    confirma. **Dados tocados não têm leitor:** nenhuma correspondência usa essa evidência, e isso sai em `blindSpots` (`data_not_read`) em toda resposta.
  - **Cada correspondência** traz o tipo (`matched`, `grouped`, `conflicting` ou `candidate`), as evidências que sustentam o tipo (`basis`), as evidências a favor e as
    contrárias com a classe de cada uma, a menor classe entre elas (`confidence`), quantas capacidades rivais cobrem as mesmas chamadas em cada lado e o que não pôde ser
    comparado (`notCompared`), para a falta de evidência contrária não passar por concordância. Uma capacidade pode ter mais de um par, e a que fica sem `matched` nem
    `grouped` aparece como não casada no lado dela, com a contagem de candidatos e de conflitos. **Não existe** campo de probabilidade, de pontuação nem percentual de
    migração, todo número é contagem inteira, e nenhum tipo diz "equivalente": o schema fecha os campos, e há teste em Python e em C# que falha se um campo desses aparecer
    no schema, na resposta ou no relatório do motor. Estados de paridade, declaração humana e relatório são da 5.8 e não entraram.
  - **Guarda e invalidação:** o casamento fica no espaço de comparação do par (`parity/<par>/space.sqlite`, esquema 2 do espaço, tabelas `match_meta`, `correspondences` e
    `unmatched`). Mudou a revisão do grafo de um lado, o espaço fica `stale` e o casamento também: ler devolve o estado sem correspondência nenhuma, e calcular refaz o
    espaço e o casamento. O mesmo vale para um casamento guardado por outra versão das regras (`rules`, hoje 1). Índice que muda no meio do cálculo não deixa nada guardado
    (`MATCH_INDEX_CHANGED`).
  - **Contrato:** `ai.parity.match.start.v1` (ações `read` e `run`, os dois ids, a raiz dos índices e o limite de itens por resposta, de 1 a 500, padrão 200) e
    `ai.parity.match.ack.v1`, com 12 fixtures válidas escritas pelo fluxo de verdade e 23 inválidas; rota `POST /v1/parity-matches`; transporte em `LoopbackAiRuntime`,
    porta `IParityMatchRuntime`, `ParityMatchClient` e leitor estrito `ParityMatchWire`, que recusa a resposta inteira diante de campo fora do contrato, contagem
    fracionada, tipo ou classe fora do vocabulário, correspondência confirmada por nome ou pela forma, candidato com classe firme, conflito sem evidência contrária,
    casamento pronto sem contagens ou sobre espaço desatualizado, e resposta sem os quatro pontos cegos fixos; toda fixture que o schema recusa o leitor também recusa.
    `ModernizationPairService` ganhou `MatchAsync` (só lê, aceita o escopo de quem pede) e `RunMatchAsync` (só a pessoa), com a mesma exigência de dois projetos
    autorizados. **Não há método de protocolo, tela nem ferramenta MCP:** nada no aplicativo chama o casamento ainda.
  - **Pontos cegos da resposta:** quatro fixos em todo estado (`data_not_read`, `not_equivalence`, `calls_outside_core`, `shape_not_fingerprint`) e os observados no par:
    `calls_not_distinguishing` (lado sem chamada fora do núcleo comum: o casamento sai só pela rota), `calls_unresolved`, `calls_without_verb`, `layouts_without_route`,
    `route_only` (quantas casadas não tiveram chamada que confirmasse ou negasse), `groups_not_separated`, `survey_blind_spots` (os do levantamento de cada lado) e os do
    espaço. O ponto cego `no_matching` da 5.6 mudou de texto: a resposta do espaço agora aponta para o casamento.
  - **Gabarito** (`evaluations/parity_matching.py` e `tests/test_parity_matching_gate.py`, sobre `datasets/parity-corpus/`; toda razão é um par de inteiros, comparada sem
    divisão): no par "fechos que separam", 8 `matched` (8 verdadeiras), 7 `grouped` (5 verdadeiras), 1 `conflicting` (a armadilha de nome e rota iguais com contratos
    diferentes), 4 `candidate` (2 verdadeiras), 4 não casadas no legado e 6 no moderno; **precisão das `matched` 8 de 8, recall 8 de 15, cobertura 13 de 15, iguais aos
    pisos**; por evidência, rota em 4 correspondências, chamadas em 16, forma em 1 e nome em 1. A tela que virou duas e as duas que viraram uma saem `matched`; a que virou
    três sai `grouped` com os rivais contados (o contrato aponta as três sem separar uma da outra), como as duas telas que chegam às chamadas uma da outra por um registro
    comum (4 pares, 2 verdadeiros); e os dois verdadeiros que ficam em candidato são o da chamada sem caminho resolvido e o de rota, nome e endereços renomeados de uma vez.
    No par "núcleo comum", 4 `matched` pela rota (**3 de 4 verdadeiras; a falsa é a conhecida**, rota igual com contratos diferentes e nada que compare as chamadas), 2
    `candidate` pelo nome (os dois verdadeiros), 2 verdadeiros fora do alcance e o ponto cego `calls_not_distinguishing`; **precisão 3 de 4, recall 3 de 7, cobertura 3 de
    7, iguais aos pisos**. O portão trava os pisos, o tipo exato de cada correspondência, quem fica sem par e os pontos cegos, e um teste à parte prova que tirar todas as
    palavras de nome não muda nenhum tipo que não seja candidato.
  - **Par real, por papel** (leitura somente, índices em pasta temporária fora do par e do repositório, nada do par no repositório; conferido contra o rótulo feito à mão
    antes do casador, 7 pares verdadeiros: 4 claros, 2 parciais e 1 de tela com layout):
    - **Frontend legado:** 11 capacidades (11 telas), as 11 com rota e **nenhuma com chamada no recorte** (117 chamadas diferentes, todas no núcleo comum; 15 bordas sem
      caminho resolvido). 2 casadas e 9 sem par, 1 delas com 3 candidatos.
    - **Frontend moderno:** 35 capacidades (30 telas, 4 layouts, 1 endpoint), 31 com rota, 29 com chamada no recorte (50 chamadas diferentes no recorte, 4 no núcleo comum,
      2 bordas sem caminho). 2 casadas e 33 sem par, 3 delas com 1 candidato cada.
    - **Correspondências: 5.** Pela rota, 2 `matched` (as duas só pela rota, sem chamada que confirmasse ou negasse); pelas chamadas, 0; pela forma, 0; pelo nome, 3
      `candidate`. Nenhuma `grouped` e nenhuma `conflicting`.
    - **Contra o rótulo: precisão das `matched` 1 de 2 (piso 0,90) e recall 1 de 7 (piso 0,50). Não passou.** Só com os 4 pares claros o recall é 1 de 4. A casada falsa é o
      par de telas de rota igual e função diferente que o rótulo já apontava: o legado não tem chamada no recorte e a tela do moderno também não, então nada contraria a
      rota. Os 3 candidatos pelo nome são os 3 pares claros que faltam (uma tela do legado que virou três no moderno) e ficam candidatos, porque nome não confirma. Os 3
      verdadeiros que não aparecem são os 2 parciais (rota e nome diferentes nos dois lados, outro backend) e o de tela com layout (layout não tem rota própria). Das outras
      duas coincidências de nome que o rótulo marcou como não par, nenhuma virou correspondência.
    - **Leitura para a DD-PBI-14:** neste par o conjunto de chamadas não entra no casamento porque, com o fecho por arquivo, toda chamada do legado cai no núcleo comum
      (`calls_not_distinguishing` no legado, dito na resposta). O casador **não foi ajustado** para alcançar o piso e o nome não foi promovido, embora os 3 candidatos pelo
      nome sejam verdadeiros aqui: no gabarito o mesmo nome igual aponta par falso. Um limite que o fecho por chamada não remove: entre os dois lados só 6 chamadas
      coincidem por verbo e caminho e 7 só pelo caminho (medida do item acima), quase todas de uma funcionalidade, porque os backends são outros. O que falta para casar
      este par por contrato é o que a 5.8 traz (declaração da pessoa) e o que as bordas ainda não leem (dados tocados).
  - **Medido (Windows, Python 3.14, no processo do Python, sem o HTTP de loopback nem a subida do runtime):** as regras sozinhas levam 2 ms no par sintético maior (14 por
    18 capacidades) e 1 ms no par real (11 por 35). Calcular pelo fluxo (abrir o espaço, levantar os dois lados, casar e gravar) leva 0,07 a 0,08 s nos pares sintéticos e
    0,43 s no par real (1,1 s na primeira execução, com os índices de 13,9 MB e 12,2 MB frios): quase tudo é o levantamento da 5.4. Ler o casamento guardado leva 6 ms. O
    arquivo do espaço fica com 65.536 e 45.056 bytes nos pares sintéticos e 53.248 bytes no par real, e a resposta do par real tem 19,8 KB (5 correspondências e 42
    capacidades sem par). Teto de 5.000 correspondências guardadas por par, com o excedente contado (`MATCH_CEILING`); nenhum par medido chega perto.
  - **Mudanças de comportamento:** o espaço de comparação passou ao esquema 2, então um arquivo de espaço criado pela 5.6 é lido como de outra versão
    (`PARITY_STORE_UNAVAILABLE` ao ler) até ser aberto ou calculado de novo, o que o refaz; o texto do ponto cego `no_matching` da resposta do espaço mudou (o código
    ficou); `ModernizationPairService` passou a receber o cliente do casamento; e a resposta do casamento traz o id da capacidade como está no índice, que inclui o caminho
    relativo do arquivo que declara o ponto de entrada (fica dentro do motor: não há tela nem MCP nesta entrega). Nenhuma resposta existente mudou de forma.
  - **Não verificado:** o aplicativo instalado e o caminho inteiro do motor ao runtime de IA de verdade (os testes do motor leem as fixtures que o fluxo em Python escreve,
    e a rota foi exercitada pelo servidor de teste, não pelo `LoopbackAiRuntime` com o processo real); outro par além deste; o rótulo do par, feito por leitura e ainda não
    confirmado pelo dono; `grouped`, `conflicting`, a forma e o método sem nome de verbo, que só ocorreram no gabarito sintético; pares grandes (tempo e teto); backend como
    lado do par (endpoint com endpoint só tem teste de regra); Linux e macOS; e a suíte inteira do motor nesta máquina (sem os pacotes do Python no worktree os testes que
    sobem o runtime de IA esperam o prazo): rodaram os testes focados da paridade, dos contratos, da tipografia, da estrutura e da composição, e a inteira fica com o CI.
- **Levantamento das chamadas do par (2026-12-24, depois da 5.7): os dois frontends chamam coisas diferentes; não é diferença de escrita do caminho.** Pedido do dono antes
  de rever a DD-PBI-14: saber se as chamadas externas dos dois lados quase não coincidem (6 por verbo e caminho, 7 só pelo caminho) por causa da escrita, que uma
  normalização barata resolveria, ou porque são outras chamadas, caso em que nem o fecho por chamada as faria casar. Leitura somente, roteiros fora do repositório, nada do
  par aqui; o casador, os pisos e o gabarito sintético **não mudaram**. O rótulo dos 7 pares é o mesmo da nota acima: feito por leitura e ainda não confirmado pelo dono.
  - **Quantas chamadas.** Frontend legado: 146 bordas lidas, 15 sem caminho resolvido (9 dentro do próprio cliente HTTP genérico e 6 que repassam um caminho recebido em
    variável), **117 chamadas diferentes** (20 sem verbo lido, 4 de caminho parcial); **111 ficam sem par** no outro lado por verbo e caminho e 110 pelo caminho. Frontend
    moderno: 56 bordas, 2 sem caminho (o reenvio de requisição dos dois clientes HTTP), **54 chamadas diferentes**; **48 ficam sem par** por verbo e caminho e 47 pelo
    caminho.
  - **Causa de cada chamada, cada uma numa causa só:**

    | Causa | Frontend legado (117) | Frontend moderno (54) |
    |---|---|---|
    | Coincide por verbo e caminho | 6 | 6 |
    | (a) Mesmo endpoint escrito de outro jeito | 0 | 0 |
    | (b) Mesmo recurso, outro endpoint do mesmo backend | 0 | 0 |
    | (c) Mesma função, outro backend | 5 | 6 |
    | (d) Função que só existe neste lado | 105 | 39 |
    | (e) Limite do leitor | 1 | 2 |
    | (f) Rota do próprio frontend (categoria nova) | 0 | 1 |

    - **Por backend, no moderno:** 8 chamadas vão ao backend antigo, 45 a um backend novo que o legado nunca chama e 1 a uma rota do próprio frontend. As 8 do backend
      antigo existem todas no legado **com o caminho escrito igual, letra por letra**: 6 coincidem, 1 tem o verbo não lido no legado e 1 está, no legado, num arquivo de
      dados que o leitor não lê. Sete são de uma funcionalidade de cadastro só, a única que o moderno refez sobre o backend antigo, e 1 é o pedido do token técnico.
    - **(c)** é a autenticação (entrar e renovar a sessão) e o cadastro de contas de acesso, que o moderno faz no backend novo, com outros caminhos e outro modelo: no
      legado, 1 de autenticação e 4 de contas; no moderno, 2 e 4.
    - **(d)** no legado são 103 chamadas de funções que o moderno não tem (7 das 11 telas do legado não têm par no rótulo) e 2 a serviços de terceiros (mapa e cálculo
      de rota); no moderno são 39 do backend novo (controle de acesso e os fluxos de conta) sem função correspondente no legado.
    - **(e)** no legado é a chamada de exclusão da funcionalidade em comum: ela passa por um método do cliente genérico cujo nome não é um verbo, então o leitor a deixa
      sem verbo (pela leitura do cliente, ele envia DELETE), e por isso coincide só pelo caminho. No moderno são o par dela e a chamada cujo caminho o legado guarda num
      arquivo de configuração de tela.
    - **(f)** é uma rota de servidor do próprio frontend moderno, que busca no backend antigo o token técnico; a chamada que ela faz ao backend antigo é uma das 6 que
      coincidem.
    - **Fora das 117:** a leitura acha no legado outros 22 caminhos diferentes que o leitor não vê (15 só em arquivos de configuração de tela, 1 só como texto repassado
      por variável, 6 nos dois) e 3 endereços com o servidor escrito, de outro serviço. Dos 22, 1 coincide com o moderno (o da causa (e)); os outros 21 não coincidem com
      nenhuma chamada do moderno.
  - **Normalização para a causa (a): não há o que normalizar.** Os 7 caminhos em comum estão escritos iguais nos dois lados, e a identidade da chamada já ignora caixa,
    consulta e nome de parâmetro. Uma normalização mais frouxa foi medida para saber o que ela traria (tirar o prefixo de caminho do backend antigo e igualar os dois nomes
    da consulta de lista): 5 chamadas do moderno (3 caminhos) passariam a coincidir pelo caminho com 3 do legado, 1 delas por verbo e caminho, **e as 5 são falsas**: vão a
    backends diferentes e são do recurso que o rótulo já tinha marcado como coincidência de nome. Ela ainda funde duas chamadas diferentes do próprio moderno (recorte de
    50 para 49).
  - **Efeito no casamento, medido com o casador como está, sobre sinais alterados por um roteiro fora do repositório:**
    - **Com a normalização frouxa: nada muda.** As mesmas 5 correspondências, precisão das `matched` 1 de 2, recall 1 de 7 e cobertura 1 de 7. O legado segue sem nenhuma
      chamada no recorte, então nenhuma regra de escrita chega ao casamento.
    - **Com um fecho mais fino simulado no legado** (aproximação por leitura: as importações da pasta de cada tela até o arquivo da fonte de dados, sem o arquivo de
      injeção, o cliente genérico e os componentes compartilhados; é por arquivo de fonte de dados, **não é o fecho por chamada**): 9 das 11 telas do legado passam a ter
      chamada (50 no recorte) e saem 1 `matched`, 1 `conflicting`, 6 `grouped` e 3 `candidate`. **Precisão das `matched` 0 de 1, recall 0 de 7, cobertura 3 de 7** (era 1
      de 7), `grouped` verdadeiras 3 de 6. As 3 verdadeiras são a tela que virou três, com 3 chamadas iguais por verbo e caminho e 1 só pelo caminho (4 e 1 quando se
      soma o caminho do arquivo de configuração); saem `grouped` porque as três telas do moderno têm as mesmas chamadas. As 3 `grouped` falsas são a casca do legado, que
      alcança as chamadas de todas as telas. **O par verdadeiro da tela de autenticação passa de `matched` a `conflicting`**: rota igual e chamadas sem nada em comum,
      porque a autenticação foi para outro backend. Os 2 pares de contas de acesso e o de tela com layout continuam fora do alcance.
  - **Resposta para a DD-PBI-14:** são chamadas diferentes. O fecho por chamada traria as chamadas para o casamento em uma funcionalidade só (3 dos 7 pares do rótulo, e
    como `grouped`), não confirmaria os pares que mudaram de backend e ainda marcaria o da autenticação como conflito. O que casa este par por contrato continua sendo a
    rota, a declaração da pessoa (5.8) e os dados tocados, que as bordas ainda não leem. A decisão é do dono.
  - **Não determinado só por leitura:** se as duas bases configuradas no moderno são servidores diferentes (elas vêm de variáveis de ambiente, que não foram lidas; a
    leitura mostra duas bases e famílias de caminho sem nada em comum); se o backend novo serve os mesmos dados do antigo nas funções da causa (c); os caminhos que o
    legado recebe do servidor em tempo de execução (parte da configuração dos formulários); se a edição do próprio cadastro no legado e a troca de senha no moderno são a
    mesma função (contadas em (d)); o verbo das outras 19 chamadas sem verbo do legado; o fecho por chamada de verdade (a simulação é por arquivo); e nada foi observado
    em execução, só o código.
- **Entrega 5.8, levantamento por estado e tabela de decisão fixados antes do classificador (2026-12-24).** Este item entra num commit anterior ao de qualquer código de
  classificação e ao de qualquer rodada no par real: a tabela e o gabarito não mudam depois de medir. O que já era conhecido do par quando a tabela foi escrita, para ficar
  dito: os números da 5.7 e do levantamento das chamadas (2 `matched` só pela rota, uma delas falsa pelo rótulo; 3 `candidate` pelo nome; 9 capacidades do legado sem par).
  - **Levantamento: que evidência o projeto produz hoje para cada estado do documento 5, seção 6.**

    | Estado | O que existe hoje | O que não existe |
    |---|---|---|
    | Implementado | correspondência `matched` da 5.7 (rota; chamadas sem rival) e a confirmação da pessoa, desta entrega | comportamento observado: sem ele a validação é sempre "não validado" (5.11, DD-PBI-16) |
    | Implementado parcialmente | as chamadas do legado que nenhuma correspondência que sustenta o estado cobre (`calls_only_legacy`) | parte do fecho além de chamada HTTP; o conjunto vem do fecho por arquivo e a lista guardada é cortada em 10 |
    | Não implementado | capacidade do legado sem correspondência nenhuma, ou com todas recusadas pela pessoa | nada |
    | Implementado com comportamento diferente | nada | divergência observada (teste, dados escritos, tratamento de erro): não há leitor |
    | Substituído por outra solução | declaração da pessoa, desta entrega | nada |
    | Dependência não migrada | nada | comparação de pacotes, serviços, tabelas e filas entre os dois lados: as bordas leem só chamada HTTP, e os manifestos são lidos por projeto, não comparados |
    | Regra de negócio não identificada | as regras `business-rule` aprovadas do Registro, que o motor junta ao fecho de **uma** capacidade por vez (`CapabilityKnowledgeService`) | regra candidata tirada do código (5.16, DD-PBI-15) e o vínculo entre uma regra do legado e o que a cumpre no destino; com o fecho por arquivo, regra ancorada no núcleo pertence a todas as capacidades |
    | Necessita validação humana | correspondências `conflicting`, `grouped` e `candidate` da 5.7 | nada |
    | Não aplicável ao destino | declaração da pessoa, desta entrega | nada |

    Três insumos, então, não têm leitor: comportamento observado, dependência ausente no destino e regra sem correspondente. O classificador recebe os três, a regra de cada um
    é testada com evidência em fixture, e a resposta diz em `blindSpots` quando um deles não foi lido. **Com dado de verdade, hoje, só seis resultados são alcançados:**
    implementado (não validado), parcial, não implementado, necessita validação humana e os dois que saem de declaração (substituído e não aplicável).
  - **"Implementado, não validado" é o estado "implementado" com o qualificador de validação "não validado" (item 2 do pedido).** Os estados continuam nove. A validação
    é um eixo próprio, com dois valores (`validated`, `not_validated`), e existe nos três estados que afirmam que a responsabilidade está no destino (implementado, parcial
    e substituído); nos outros seis é nula. "Implementado e validado" do documento 5 passa a ser o estado "implementado" com a validação "validado". Motivo: os nove estados
    dizem **o que existe** no destino e a validação diz **como se sabe**; um décimo estado "implementado, não validado" deixaria "parcial" e "substituído" sem poder dizer
    se foram observados, ou obrigaria a multiplicar estados. O próprio documento 5 já escrevia a forma composta ("implementado, parcialmente validado"). O valor
    "parcialmente validado" não entra: nenhuma evidência diz o que **faltou** observar; o item traz a contagem dos cenários observados. A resposta nunca traz o estado sem
    a validação ao lado, e a distribuição conta os dois juntos.
  - **Declaração.** Quatro veredictos: `confirm` e `refuse` sobre uma correspondência (uma capacidade do legado e uma do moderno), `replaced` e `not_applicable` sobre
    uma capacidade do legado, os dois últimos com motivo obrigatório. O assunto é o **par de ids de capacidade**, não o id da correspondência: a pessoa pode confirmar um
    par que o casador não achou, e a declaração não depende de o casador continuar achando. Vale a declaração mais nova de cada assunto. Entre a declaração sobre a
    capacidade e uma confirmação posterior de correspondência da mesma capacidade, vale a mais nova.
  - **Tabela de decisão, por capacidade do legado, na ordem (a primeira linha que vale decide).** "Sustenta" quer dizer: correspondência `matched` que a pessoa não
    recusou, ou qualquer par que a pessoa confirmou.

    | # | Condição | Estado | Validação | Sustentado por |
    |---|---|---|---|---|
    | 1 | declaração `not_applicable` em vigor | não aplicável ao destino | nula | declaração |
    | 2 | declaração `replaced` em vigor | substituído por outra solução | não validado | declaração |
    | 3 | alguma correspondência `conflicting` sem declaração | necessita validação humana | nula | contrato |
    | 4 | há quem sustente e um cenário observado falhou num par que sustenta | implementado com comportamento diferente | nula | comportamento |
    | 5 | há quem sustente e a capacidade tem regra aprovada sem correspondente no destino | regra de negócio não identificada | nula | regra |
    | 6 | há quem sustente, todo par que sustenta tem chamadas que concordam, e sobra chamada do legado que nenhum deles cobre | implementado parcialmente, com a lista do que falta | validado só com cenário verde e nenhum vermelho | comportamento, contrato ou declaração |
    | 7 | há quem sustente | implementado | idem | idem |
    | 8 | ninguém sustenta e há dependência do legado ausente no destino | dependência não migrada | nula | dados |
    | 9 | ninguém sustenta e sobra correspondência `grouped` ou `candidate` sem declaração | necessita validação humana | nula | contrato, estrutura ou texto, o mais forte que houver |
    | 10 | nada disso | não implementado | nula | nenhum, ou declaração quando tudo foi recusado |

    - **Classe `ambiguous` nunca sustenta um estado que afirma presença.** `grouped` é contrato, mas aponta um grupo e não um par: quem escolhe é a pessoa (linha 9).
      Nome e forma só abrem candidato e também caem na linha 9. Só `matched` e a confirmação da pessoa sustentam.
    - **A declaração vence a evidência e a evidência continua à vista.** Recusar uma `matched`, confirmar uma `conflicting`, ou declarar `replaced` ou `not_applicable`
      numa capacidade que tem `matched` decide o estado, e o item sai marcado `contested`, com a evidência contrária listada. É o caso do par real: rota igual e função
      diferente só a pessoa desfaz.
    - **O que falta só é dito onde as chamadas foram comparadas e concordam** (iguais, contidas ou sobrepostas). Um par que sustenta sem isso (só pela rota, confirmado sem
      correspondência do casador, ou confirmado com chamadas que não coincidem) não diz o que falta: o estado fica na linha 7 e a evidência contrária sai listada. A
      confirmação da pessoa decide o **par**, não que ele está completo: um par confirmado com chamadas que concordam e sobra continua parcial.
    - **Dependência ausente não rebaixa o que o contrato sustenta** (linha 8 só vale sem quem sustente): num par de tecnologias diferentes todo pacote do legado está
      ausente no destino, e a regra contrária marcaria tudo. Com quem sustente, a dependência fica listada no item.
    - **Sustentado por** é a "classe de evidência" do documento 5, seção 5.2 (comportamento, contrato, dados, estrutura, texto, declaração, mais regra e nenhum), uma por
      item. Em 6 e 7: comportamento quando validado; senão contrato quando algum par que sustenta é `matched`; senão declaração.
    - **Menor classe:** a de cada par que sustenta é a da correspondência `matched`, ou `approved` quando só a declaração o sustenta; a do item é a menor entre eles. Na
      linha 3 é a da correspondência em conflito; na 9, `ambiguous`; em 1 e 2, `approved`; na 8, a da dependência; na 10, nenhuma (ou `approved` com tudo recusado).
    - **Declaração cujo assunto sumiu.** Se uma das duas capacidades não existe mais na revisão lida, a declaração fica **órfã**: não decide estado nenhum, sai listada
      com o lado que sumiu, e uma limitação diz quantas são. Não é apagada: se a capacidade voltar com o mesmo id, volta a valer. Se as duas capacidades existem e o
      casador só deixou de propor o par, a confirmação continua valendo (o par sustenta por declaração) e a recusa fica sem efeito, contada como ociosa.
    - **Nada disso é equivalência nem percentual.** Não há nota, pontuação nem "porcentagem migrada"; o relatório traz contagens por estado com a validação, por classe
      de evidência e por menor classe.
  - **Gabarito** (`evaluations/datasets/parity-corpus/states.json`, sobre os dois pares sintéticos da 5.7, que não mudam; escrito antes do classificador). Cada par tem o
    estado esperado de cada capacidade do legado **sem declaração nenhuma** e num cenário **com declarações e fatos**, que juntos cobrem os nove estados e as armadilhas:
    - **"Fechos que separam", como está (14 capacidades):** 7 implementadas e não validadas (entre elas a tela que virou duas, com os dois pares e nada faltando), 6 em
      necessita validação humana (a de nome e rota iguais com contratos diferentes, que é o conflito de evidências; as duas do registro comum e a que virou três, que são
      `grouped`; as duas que só têm candidato) e 1 não implementada.
    - **"Fechos que separam", com declarações e fatos:** validado (cenário verde), comportamento diferente (cenário vermelho), parcial (a pessoa recusa uma das duas
      telas, **contradizendo a evidência**, e sobram chamadas sem cobertura), regra não identificada, dependência não migrada, substituído, não aplicável, não
      implementado por recusa, implementado só por declaração (um candidato confirmado), uma declaração órfã e uma ociosa.
    - **"Núcleo comum", como está (7 capacidades):** 4 implementadas e não validadas só pela rota, **uma delas falsa e conhecida**; 1 em necessita validação humana (dois
      candidatos pelo nome); 2 não implementadas, que na verdade têm par fora do alcance do casador. É o retrato do par real.
    - **"Núcleo comum", com as declarações que a pessoa daria:** a falsa recusada (não implementada, `contested`), os dois candidatos confirmados e os dois pares fora do
      alcance confirmados sem correspondência do casador (implementadas por declaração, classe `approved`).
    - **Pisos, exatos:** o estado, a validação e o "sustentado por" de cada capacidade têm de sair como escritos; nenhuma capacidade do legado sem par verdadeiro pode
      sair implementada sem declaração, além da falsa conhecida do "núcleo comum".
- **Entrega 5.8 feita (2026-12-24): estados de paridade, declaração da pessoa e relatório, sem tela e sem ferramenta MCP.** A tabela de decisão e o gabarito são os
  do item acima, que entrou num commit anterior ao de qualquer código de classificação, e não mudaram depois de medir. O classificador entrega exatamente o gabarito nos
  quatro cenários. **No par real, sem declaração, 8 das 11 capacidades do legado saem "não implementado" e 1 sai "necessita validação humana"**, e isso é o retrato do
  casamento da 5.7, não um defeito do classificador: o estado não pode afirmar mais do que a correspondência afirma.
  - **Validação é qualificador, não décimo estado.** Os estados são os nove da seção 6 do documento 5. "Implementado, não validado" é `implemented` com a validação
    `not_validated` ao lado; a validação só existe nos três estados que afirmam presença no destino (implementado, parcial, substituído) e é nula nos outros. O porquê:
    um décimo estado obrigaria a dobrar também "parcial" e "substituído" (que também podem ou não ter cenário verde), e a pergunta "quanto do que está no destino foi
    observado" ficaria espalhada em três nomes. O documento 5 foi corrigido na seção 5.2 e na seção 6. Sem cenário verde, nenhum estado diz "validado": o contrato do
    runtime de IA recusa por esquema, e o leitor do motor recusa de novo.
  - **Classificador (Python puro, `knowledge/parity/states.py`, sem banco e sem rede):** recebe as correspondências da 5.7 com as evidências, as declarações em vigor e
    os fatos (cenários observados, dependências, regras) e devolve, por capacidade do legado, o estado, a validação, a linha da tabela que decidiu, a classe de evidência
    que sustenta, a menor classe, os pares do moderno com as evidências a favor e contra e o papel de cada um (sustenta, aberto, recusado), as chamadas do legado que
    nenhum par que sustenta cobre e se a declaração contradiz a evidência. `state_report.py` monta o relatório, `state_reading.py` junta a leitura dos dois índices, do
    espaço e do casamento guardado, e `workflows/parity/state.py` é o fluxo (`POST /v1/parity-states`). **Os estados não são guardados**: são recalculados a cada leitura.
  - **Relatório:** contagem por estado (com quantas validadas e não validadas), por classe de evidência (comportamento, contrato, dados, estrutura, texto, declaração,
    regra, nenhuma) e por menor classe; lista por estado com a evidência de cada item; capacidades que só existem no moderno; o que cada declaração fez (aplicada, sem
    efeito, vencida por outra mais nova, órfã). Não há nota, pontuação, total "migrado" nem percentual, e o esquema recusa um campo assim. Pontos cegos sempre ditos:
    comportamento não observado, dependências não lidas, regras não lidas, "o que falta" medido só por chamada HTTP, e o que só a declaração sustenta.
  - **Declaração da pessoa, no motor.** Confirmar e recusar são sobre um par de capacidades; "substituído por outra solução" e "não aplicável ao destino" são sobre a
    capacidade do legado e exigem o motivo (até 2000 caracteres, guardado sem o que tiver cara de segredo). Cada declaração é um arquivo próprio
    (`parity-declarations/<par>/<id>.json` na raiz dos dados do motor), com autor (`person`), data, ordem de gravação e a anterior do mesmo assunto em `supersedes`;
    o armazenamento só acrescenta e recusa um id que já existe. **Por que no motor e não no espaço do par:** o espaço é refeito do zero quando a revisão do grafo de um
    lado muda, e a decisão da pessoa iria junto; "só a pessoa" é garantia do motor (`MethodRoles`), não do runtime de IA; e as outras decisões da pessoa já moram no
    motor. O assunto são os ids das capacidades, não o id da correspondência: a declaração sobrevive a recalcular o casamento e a refazer o espaço. Ao runtime de IA vão
    só o id, o veredicto e as duas capacidades das declarações em vigor; o motivo não viaja.
  - **Quando o assunto deixa de existir.** Se a capacidade declarada some na revisão lida, a declaração volta como órfã, com o lado que sumiu e uma limitação que conta
    quantas são; continua guardada e volta a valer se a capacidade reaparecer com o mesmo id. Se as duas capacidades existem e o casador só deixou de propor o par, a
    confirmação continua sustentando e a recusa fica sem efeito. Declarar sobre capacidade que não existe na revisão lida, ou sem casamento válido, é recusado e nada é
    gravado. Remover o par apaga as declarações dele.
  - **Protocolo:** `modernization.parity.get` (aberto, só lê: estados, relatório e declarações), `modernization.parity.compute` (só a pessoa: calcula o casamento e
    devolve os estados; é o primeiro método que dispara o casamento da 5.7 pelo aplicativo) e `modernization.parity.declare` (só a pessoa). Os três estão em
    `MethodRoles`, na lista de pedidos lentos, no host e no cliente da interface. Nenhuma ficha do Boot os oferece e não há ferramenta MCP: um teste tenta declarar e
    calcular por canal sem credencial, com credencial errada, com `actor` forjado, pelo Boot e pela rotina, e confere que nada foi gravado nem chegou ao runtime de IA.
    Contratos `ai.parity.state.start.v1` e `ai.parity.state.ack.v1` (13 fixtures válidas e 47 inválidas), duas fixtures de protocolo
    (`modernization-parity.json` e `modernization-parity-declare.json`) e o esquema `zod` com o cliente tipado na interface, sem tela.
  - **Leitor do motor, estrito.** Além do que o esquema trava, o motor recusa qualquer resposta com cenário observado, dependência ou regra, porque ele ainda não manda
    nenhum dos três: hoje, pelo aplicativo, "validado", "comportamento diferente", "dependência não migrada" e "regra não identificada" não têm como sair. Esses quatro
    existem no classificador, no contrato e no gabarito, à espera dos leitores da 5.11 e da 5.16.
  - **Resultados medidos.**
    - **Gabarito sintético, igual ao esperado nos quatro cenários.** "Fechos que separam", como está (14 capacidades): 7 implementadas e não validadas, 6 em necessita
      validação humana, 1 não implementada. Com declarações e fatos: 5 implementadas (1 validada), 1 parcial, 1 não implementada, 1 comportamento diferente, 1
      substituída, 1 dependência não migrada, 1 regra não identificada, 2 em necessita validação humana e 1 não aplicável; das 7 declarações, 5 aplicadas, 1 sem efeito e
      1 órfã. "Núcleo comum", como está (7): 4 implementadas (uma falsa e conhecida), 1 em necessita validação humana, 2 não implementadas. Com as declarações da pessoa:
      6 implementadas (4 por declaração) e 1 não implementada, marcada como contestada.
    - **Par real, sem declaração (somente leitura; índices em pasta temporária).** Frontend legado, 11 capacidades: **2 implementadas e não validadas** (sustentadas por
      contrato, menor classe `inferred`), **1 em necessita validação humana** (três candidatos pelo nome, classe `ambiguous`) e **8 não implementadas** (sem
      correspondência nenhuma). Frontend moderno: 30 capacidades que nenhum par em pé aponta. Por classe de evidência: contrato 2, texto 1, nenhuma 8. Nenhuma parcial:
      no legado toda chamada cai no núcleo comum, e "o que falta" não tem o que contar.
    - **O mesmo resultado contra o rótulo.** O rótulo tem 7 pares verdadeiros sobre 4 capacidades do legado, **foi feito por leitura e não foi confirmado pelo dono**.
      Por ele: das 2 implementadas, 1 é sustentada pelo par verdadeiro e 1 por um par falso (mesma rota, função diferente); os 3 candidatos da que pede validação humana
      são os 3 verdadeiros; das 8 não implementadas, 7 concordam com o rótulo e **1 tem dois pares verdadeiros que o casador não propõe**. "Não implementado", aqui, quer
      dizer "o casamento não achou par", e o relatório diz isso na evidência (classe "nenhuma").
    - **Simulação do efeito das declarações (fora do repositório, sem gravar nada em nome do dono).** Com as 8 declarações que o rótulo daria (confirmar os 7 pares e
      recusar o par falso), todas aplicadas: 4 implementadas e não validadas (1 por contrato e 3 por declaração, classe `approved`; 1 contestada, a que troca o par falso
      pelo verdadeiro), 7 não implementadas e nenhuma em necessita validação humana; as capacidades só do moderno caem de 30 para 28. É simulação sobre um rótulo não
      confirmado, não o estado do par.
  - **Custo medido.** Classificar e montar o relatório, pelo fluxo inteiro (abrir os índices e o espaço, ler o casamento guardado, classificar): 0,006 a 0,010 s nos
    quatro cenários do gabarito e 0,01 a 0,07 s no par real. Resposta: 14 a 34 KB no gabarito e 20 a 21 KB no par. Nada dos estados é guardado; o que se guarda é a
    declaração, cerca de 330 a 360 bytes por arquivo sem motivo longo. O teto é de 2000 declarações em vigor por par. O tempo pelo motor (processo do runtime de IA de
    verdade) não foi medido.
  - **O que muda para quem já lê o espaço do par.** O arquivo do espaço e o contrato `ai.parity.match` não mudaram, e o casador, os pisos e o gabarito da 5.7 não foram
    tocados. Mudou: `ModernizationPairService` passou a receber o armazenamento das declarações, e remover o par agora apaga também as declarações dele; no contrato
    Python, a leitura do limite foi extraída para uma função que o casamento e os estados usam, sem mudar o comportamento.
  - **Limites declarados.** (1) "Parcial" conta só chamadas HTTP do fecho por arquivo, e a lista guardada pela 5.7 é cortada em 10: quando corta, o item diz
    `truncated`. (2) Não existe veredicto para retirar uma declaração nem para dizer que um "parcial" está completo: hoje só se declara de novo o mesmo assunto com outro
    veredicto. (3) O autor é o papel (`person`), porque o produto não tem usuário nomeado. (4) Risco e criticidade não entram no relatório. (5) Comportamento observado,
    dependências e regras não têm leitor (5.11, 5.16). (6) O fluxo do casamento escreve no erro padrão que o cache de análise não foi gravado ("readonly database") ao
    ler o índice somente leitura: não muda o resultado, e fica relatado sem mexer no casador.
  - **Não verificado.** O aplicativo instalado; o caminho motor, runtime de IA e Python de ponta a ponta com o processo de verdade (os testes do motor usam as fixtures
    do contrato); a tela, que é da 5.9.
- **Entrega 5.11, levantamento de como um resultado de teste chega ao Spock e escolha do mecanismo, fixados antes de qualquer código (2026-12-24).** Este item entra num
  commit anterior ao de qualquer código da entrega: a escolha e a definição de "comportamento observado verde" não mudam depois de medir. Feito por leitura do código, sem
  executar nada.
  - **Levantamento: os três caminhos por onde um resultado de teste chega ao Spock hoje.**

    | Caminho | Quem escreve | Quem executa | O que fica guardado | Serve à paridade? |
    |---|---|---|---|---|
    | Verificações do projeto (`QualityGateCatalog`, `QualityGateRunner`; pelo agente, `spock_run_checks` e `CheckRunService`) | ninguém: o Spock descobre o comando no projeto (scripts do `package.json`, .NET, Python e outros) e o agente só pede a categoria | o Spock, num processo filho, com autorização da pessoa presa à impressão do comando | `GateResult` na revisão e `CheckEvidence` em `checks/evidence.json`: estado pelo código de saída, preso ao commit e ao conteúdo da pasta | **Não.** Roda a suíte de **um** projeto na tecnologia dele, e o teste do legado não roda no moderno (DD-PBI-16). O resultado é um código de saída por comando, sem unidade por funcionalidade |
    | Portões de entrega (`DeliveryGates`, DG-004 e DG-007; passo "Testes" do ciclo) | não se aplica | **nada**: leem o que as verificações gravaram | a avaliação é calculada na hora; o ciclo guarda referência e hash do artefato, com `basis` `observed` ou `declared` | **Não como fonte.** São consumidores. O que ensinam: a declaração do agente fecha o passo "Testes" mas nunca o DG-004, e as duas origens ficam marcadas. O portão da 5.12 vai consumir o que esta entrega guarda |
    | Cenários da avaliação do sistema (`Quality/Assessment`) | o agente, no plano `quality.plan.v1` (`.spock/assessment-plan.json`), com vocabulário fechado de passos de navegador e de API | o Spock: `ScenarioExecutor` (navegador num processo à parte, API pelo próprio motor), contra o ambiente que a pessoa declarou e o motor conferiu (produção é recusada, o IP é fixado); só a pessoa manda rodar (`quality.assessment.run`), aprovando o hash do plano | `ExecutionRecord` por avaliação, com o estado de cada cenário decidido por regra (`ScenarioJudge`: `passed`, `failed`, `blocked`, `inconclusive`, `not_run`) e a evidência com hash, em `projects/<projeto>/assessments/<avaliação>/` | **Sim.** É de caixa-preta, não depende da tecnologia, é por projeto (cada lado do par é um projeto autorizado) e o resultado vem da execução, não de quem escreveu o plano |

    Os pares MCP `prepare` e `check` que existem são seis (avaliação de arquitetura, plano da avaliação do sistema, plano de modernização, desenho e esqueleto de projeto
    novo, desenho de infraestrutura). Em todos o agente grava um arquivo no projeto, o `check` lê e confere com o mesmo validador da tela, e **nenhum executa nem grava
    no motor**: a tela lê a mesma proposta por um serviço, e aprovar ou mandar rodar é método só da pessoa. Devolvem texto e um JSON plano com esquema fechado, sem o
    envelope das ferramentas `spock_brain_*`. Nenhuma ferramenta MCP executa cenário hoje.
  - **Mecanismo escolhido: o par MCP confere, a pessoa manda executar, e quem executa é a avaliação do sistema de cada lado.**
    1. **Par MCP `spock_parity_scenarios_prepare` e `spock_parity_scenarios_check`, só leitura.** O agente grava os cenários do par em
       `.spock/parity-scenarios.json`, **no projeto moderno** (é onde a migração acontece), no contrato `parity.scenarios.v1`: cada cenário aponta uma funcionalidade do
       legado e uma do moderno pelos ids das capacidades e traz os passos no vocabulário do `quality.plan.v1`. O `check` monta o plano de cada lado e o confere com o
       `PlanValidator` que a avaliação do sistema usa, e confere os ids contra a leitura da paridade. Os dois projetos precisam estar no vínculo da IDE, como o par já exige.
    2. **O `check` não executa** (o texto da entrega dizia "o Spock confere e o executa"). Executar abre conexão com um ambiente, pode escrever nele e usa credencial de
       teste: no produto isso é ato da pessoa, que aprova o hash do que vai rodar. A execução é o método `modernization.parity.observe`, **só da pessoa**: ela indica uma
       avaliação do sistema de cada lado (é nela que o ambiente foi declarado e conferido e que a credencial de teste mora) e o hash dos cenários que leu.
    3. **Nenhum executor novo.** O motor grava em cada avaliação o plano daquele lado e inicia a execução pelo `AssessmentExecutionService`, com tudo o que ele já faz
       (conferência de rede refeita, aprovação do plano, diário, auditoria, evidência, relatório, descarte da credencial). Os dois lados rodam os mesmos passos.
    4. **Guarda do resultado.** O motor guarda o **vínculo** da observação (`parity-observations/<par>/<id>.json`, só acrescenta, com autor e data): o hash dos cenários,
       que capacidades cada cenário liga e, de cada lado, o projeto, a avaliação e o hash do plano. O resultado de cada cenário continua onde a execução o grava, e a
       leitura o **deriva** dos dois registros de execução: nada do que o agente escreveu vira resultado.
    5. **Evidência na 5.8.** A leitura da paridade passa a mandar ao classificador o fato `observations` (por par de capacidades, quantos cenários concordam e quantos
       divergem) e o leitor do motor deixa de recusar a resposta com cenário observado. Dependência e regra continuam como estão.
  - **Caminhos descartados, com o motivo.** (a) `check` que executa: rompe a regra de que só a pessoa manda rodar contra um ambiente. (b) Chamar o `ScenarioExecutor`
    direto, com ambiente e armazenamento próprios da paridade: repetiria a conferência de ambiente, a guarda de credencial, o diário, a auditoria e a evidência que a
    avaliação já tem. (c) Verificações do projeto como fonte: o teste do legado não roda no moderno. (d) Resultado registrado pelo agente (o `basis=declared` do
    ciclo): o resultado tem de vir da execução.
  - **O que conta, fixado antes de medir.**
    - **A unidade é o cenário de um par de capacidades**, com os **mesmos passos** nos dois lados. Só o endereço de entrada pode mudar por lado (`routes` e o marcador
      `{{route}}`), porque a mesma funcionalidade costuma ter rota diferente no legado e no moderno. O que o cenário afirma é igual nos dois.
    - **Por lado**, o estado é o do juiz da avaliação do sistema: `passed` é verde, `failed` é vermelho e todo o resto (`blocked`, `inconclusive`, `not_run`, execução em
      andamento, execução ausente ou de outro plano) é **"Sem dado"**.
    - **Desfecho do cenário:**

      | Legado | Moderno | Desfecho | Entra na 5.8 como |
      |---|---|---|---|
      | verde | verde | concorda | 1 cenário em `passed` |
      | verde | vermelho | diverge | 1 cenário em `failed` |
      | vermelho | verde | diverge | 1 cenário em `failed` |
      | vermelho | vermelho | Sem dado: o cenário não descreve o legado, então não confirma nem contradiz | nada |
      | Sem dado em qualquer lado | | Sem dado, com o lado e o código do motivo | nada; vira ponto cego |

    - **"Comportamento observado verde" de uma funcionalidade:** pelo menos um cenário verde no legado **e** no moderno, num par que sustenta o estado, e nenhum cenário
      divergente. É a regra da tabela da 5.8 (linhas 4, 6 e 7), que não muda: sem isso nenhum estado diz "validado"; um divergente leva a "comportamento diferente", não a
      confirmação; cenário que não rodou não reprova nem valida. O documento 5 dizia "verde no moderno" e passa a dizer "verde nos dois lados".
    - **Cenário verde não confirma par.** Num par que só é candidato o resultado fica à vista e o estado continua "necessita validação humana": quem confirma é a pessoa.
      O modelo nunca confirma, e quem escreve o cenário não escreve o resultado.
    - **Validade.** Só conta a execução cujo hash de plano é o do vínculo: se a avaliação rodou outro plano depois, aquele lado volta a "Sem dado". Vale a observação
      mais nova do par. O Spock não sabe que versão do código estava publicada em cada ambiente, e isso sai dito como ponto cego em toda leitura.
  - **Tamanho: duas entregas.** A primeira (esta) leva o contrato dos cenários, o par MCP, o ato de observar, a guarda, a evidência chegando à 5.8 e o gabarito, sem tela.
    Fica para a segunda: a tela (escolher as duas avaliações, ler os cenários, aprovar e ver o desfecho de cada um), passos diferentes por lado além do endereço de
    entrada, e a prova num par real em pé.
  - **Limite conhecido.** O par real é somente leitura e não pode ser instalado, compilado nem executado: o comportamento observado **não** será provado nele nesta
    entrega. A prova fica no par sintético do gabarito.
- **Entrega 5.11, gabarito do comportamento observado fixado antes do código (2026-12-24).** Este item e o arquivo `evaluations/datasets/parity-corpus/observed.json`
  entram num commit anterior ao do código que deriva o desfecho e ao do motor que manda o cenário observado: a tabela não muda depois de medir. O par é o sintético
  "fechos que separam" da 5.7, sem declaração nenhuma (o ponto de partida é o cenário "como está" da 5.8: 7 implementadas e não validadas, 6 em necessita validação
  humana, 1 não implementada).
  - **Duas metades que se encontram no fato `observations`.** A do motor: cada cenário roda de verdade nos dois lados (duas aplicações de mentira, uma por lado, pelo
    executor da avaliação do sistema), e o desfecho derivado tem de ser o da tabela. A do classificador: com os `observations` da tabela no pedido dos estados, sobre o
    par indexado e casado de verdade, cada capacidade tem de sair com o estado, a validação e a classe de evidência escritos.

    | Cenário | Par de capacidades (legado e moderno) | Legado | Moderno | Desfecho esperado | Estado esperado da capacidade do legado |
    |---|---|---|---|---|---|
    | `entrar` | `/entrar` e `/entrar` | verde | verde | concorda | implementado, **validado**, por comportamento |
    | `painel` | `/painel` e `/painel` | verde | vermelho | diverge | **comportamento diferente** |
    | `ajuda` | `/painel/ajuda` e `/painel/ajuda` | verde | não roda (`blocked`) | Sem dado, moderno não observado | implementado, não validado, por contrato |
    | `entregas` | `/painel/entregas` e `/logistica` | vermelho | vermelho | Sem dado, vermelho nos dois | implementado, não validado, por contrato |
    | `rotas-lista` e `rotas-mapa` | `/painel/rotas` e `/logistica` | vermelho e verde | verde e verde | um diverge e um concorda | **comportamento diferente**: o verde não apaga o divergente |
    | `pedidos-lista` | `/painel/pedidos` e `/pedidos` | verde | verde | concorda | implementado, **validado**, por comportamento |
    | `pedidos-detalhe` | `/painel/pedidos` e `/pedidos/[id]` | não roda (`blocked`) | verde | Sem dado, legado não observado | (a mesma capacidade de cima: o "Sem dado" não derruba a validação que a lista deu) |
    | `cupons` | `/painel/cupons` e `/cupons`, par só candidato pelo nome | verde | verde | concorda | **necessita validação humana**: o cenário não confirma o par |
    | `auditoria` | `/painel/auditoria` e `/painel/ajuda`, par que ninguém propôs | verde | verde | concorda | **não implementado**: o cenário não cria correspondência, e o fato sai contado como sem uso |
    | (nenhum) | `/painel/clientes` | | | funcionalidade sem cenário | implementado, não validado, por contrato |

    As outras cinco capacidades (`/painel/fiscal`, `/painel/financeiro`, `/painel/produtos`, `/painel/estoque` e `/relatorios`) não têm cenário e ficam como na 5.8, em
    necessita validação humana.
  - **Pisos, exatos.** (1) O desfecho e o motivo de cada um dos 10 cenários saem como escritos. (2) Os `observations` que o motor monta são os 6 do arquivo, com as
    mesmas contagens: os 3 cenários "Sem dado" não entram em nenhuma. (3) O estado, a validação e a classe de evidência das 14 capacidades saem como escritos: 2
    implementadas e validadas, 3 implementadas e não validadas, 2 com comportamento diferente, 6 em necessita validação humana e 1 não implementada. (4) Nenhuma
    capacidade sai validada sem um cenário verde nos dois lados num par que sustenta. (5) A resposta dos estados deixa de dizer `behavior_not_observed`, passa a dizer
    `behavior_by_scenario` e traz a limitação do fato sem uso.
  - **O que o gabarito não cobre.** Os estados `inconclusive` e `not_run` do juiz e a execução ausente, em andamento ou de outro plano são conferidos em teste de
    unidade da derivação, não aqui: uma aplicação de mentira não os produz de forma estável. O gabarito roda cenários de API; o de navegador usa o mesmo executor e o
    navegador de mentira dos testes da avaliação.
- **Entrega 5.11 feita, primeira de duas: o comportamento observado chega aos estados de paridade (2026-12-24).** Sem tela. O código entrou depois do levantamento e do
  gabarito acima, em commits separados.
  - **O que entrou.**
    1. **Contrato dos cenários, `parity.scenarios.v1`.** Um arquivo no projeto moderno (`.spock/parity-scenarios.json`, rascunho local como o plano de testes: entra no bloco
       local do `.gitignore` gerenciado). Cada cenário é de um par de capacidades (`legacy` e `modern`, os ids da leitura da paridade) e tem os passos do plano de testes da
       avaliação do sistema, com o mesmo vocabulário fechado. O motor monta **um plano por lado** e confere cada um com o `PlanValidator`; o hash que a pessoa aprova sai dos
       dois planos e do par de capacidades de cada cenário. Campo desconhecido recusa o arquivo inteiro: não há onde o agente escrever resultado.
       Como o arquivo entrou no bloco gerenciado do `.gitignore`, a fixture do contrato de criação de projeto (`scaffold.json`), que traz esse bloco, foi regravada com as
       duas linhas novas; o `zod` não muda, porque o bloco é um texto. Quem pegou a falta foi o CI do PR: o filtro local não tinha os testes do esqueleto.
    2. **Par MCP, só leitura.** `spock_parity_scenarios_prepare` devolve os pares de capacidades que sustentam presença (com os cenários já observados em cada um), o
       formato, as regras e onde gravar. `spock_parity_scenarios_check` confere o arquivo e avisa, sem recusar, quando o par de um cenário não sustenta presença, não foi
       proposto pelo casamento ou cita uma capacidade que sumiu. Nenhuma das duas executa, grava ou chama modelo, e o par só aparece com os dois projetos no escopo da
       conexão.
    3. **O ato de observar é da pessoa.** `modernization.parity.observe` (papel da pessoa; canal de agente, Boot e rotina recusados em teste) recebe o hash dos cenários que
       ela viu e a avaliação do sistema de cada lado. `modernization.parity.observation` lê. Nenhuma ficha do Boot oferece os dois.
    4. **Nenhum executor novo.** O motor grava o plano de cada lado na avaliação dele e inicia a execução pelo `AssessmentExecutionService`, que já refaz a conferência de
       rede, guarda a aprovação do plano, o diário, a auditoria e a evidência. Os dois planos são gravados antes de qualquer execução: se um lado recusa, nenhum roda.
    5. **Guarda.** O vínculo (`parity-observations/<par>/<id>.json`, contrato `parity.observation.v1`, só acrescenta, com autor e data) guarda o hash dos cenários, o par
       de capacidades de cada cenário e, de cada lado, o projeto, a avaliação, o hash do plano e o **id da execução** que a observação iniciou. O arquivo não tem estado nem
       desfecho: o resultado é sempre **derivado** dos dois registros de execução (`ParityObservationReading`). Remover o par apaga os vínculos e não toca nas avaliações.
    6. **Evidência na 5.8.** A leitura da paridade manda `observations` ao classificador quando há pelo menos um fato, e o leitor do motor (`ParityStateWire`) deixou de
       recusar a resposta com cenário. Em troca, confere cada par da resposta contra o que mandou: os cenários de cada par têm de ser exatamente os mandados; "validado" só
       com cenário verde nos dois lados num par que sustenta e nenhum divergente; "comportamento diferente" só com divergente; "sustentado por comportamento" só nesses dois
       casos; "substituído" nunca validado. Dependência e regra continuam sem leitor: o estado que sai delas segue recusado.
    7. **Lado Python.** O classificador não mudou. O relatório ganhou o ponto cego `behavior_by_scenario` (só o que os cenários exercitam foi observado), que entra no
       lugar de `behavior_not_observed` quando há cenário no pedido. A descrição de `observations` no schema passou a dizer o que os dois números contam. Fixtures novas,
       geradas pelo fluxo: `ai.parity.state.start.v1--com-cenario-observado` e a resposta dela; a `com-fatos` foi regravada com o ponto cego novo.
  - **Encontro com a 5.13, que entrou na master no mesmo dia.** A leitura do agente (`spock_brain_parity`) e as duas ferramentas novas passam pelo mesmo
    `ModernizationParityReader`, montado uma vez só em `McpEntry`, e ele agora leva o leitor de observações: sem isso a ferramenta diria "não validado" do que a tela já
    mostra validado. O leitor de observações virou parâmetro obrigatório de `ModernizationParityService` (e o armazenamento dos vínculos, de `ModernizationPairService`),
    para que nenhuma composição futura leia a paridade sem ele. As ferramentas novas escolhem o par por `ReadableWith`, da 5.13: os dois projetos no escopo e autorizados.
    A saída do `spock_brain_parity` com um item validado não ganhou teste próprio nesta entrega.
  - **Mudou em relação ao levantamento.** A nota do levantamento dizia que só conta a execução cujo hash de plano é o do vínculo. Não bastava: a avaliação guarda um
    resultado por vez e o anterior só some quando a execução nova começa a gravar, então o resultado velho do mesmo plano contaria por um instante como se fosse da observação
    nova, e observar de novo os mesmos cenários na mesma avaliação não distinguiria uma execução da outra. O vínculo passou a guardar o id da execução que iniciou, e só
    ela conta; qualquer outra, de antes ou de depois, deixa o lado em "Sem dado" com o código `other_execution`. O teste que achou isso está na suíte.
  - **Gabarito, igual ao escrito.** Metade do motor: os 10 cenários rodaram de verdade nos dois lados (duas aplicações de mentira, uma por porta, pelo executor da avaliação
    do sistema) e saíram com o estado de cada lado, o desfecho e o motivo do arquivo: 5 concordam, 2 divergem e 3 ficam "Sem dado"; os fatos derivados são os 6 do arquivo,
    com 7 cenários contados. Metade do classificador: com esses 6 fatos sobre o par indexado e casado, as 14 capacidades saem como escritas (2 implementadas e validadas,
    3 implementadas e não validadas, 2 com comportamento diferente, 6 em necessita validação humana e 1 não implementada), nenhuma validada sem verde nos dois lados, o
    fato do par que ninguém propôs sai contado como sem uso, e a resposta diz `behavior_by_scenario` no lugar de `behavior_not_observed`. O que o gabarito não produz de
    forma estável (`inconclusive`, `not_run`, execução ausente, em andamento ou de outra rodada) está em teste de unidade da derivação.
  - **O que foi conferido.** Nesta máquina (Windows), sobre a master já com a 5.13: `ruff check` limpo e a suíte inteira do Python (1.602 testes, 8 pulados, nenhuma
    falha); do motor, por filtro, os testes de paridade, par, protocolo, MCP, contratos, catálogo de capacidades, autenticação de ator, política de arquivos locais,
    tipografia, estrutura do código e avaliação do sistema (2.679 aprovados de 2.686, 7 ignorados, nenhuma falha); da interface, os testes de `shared/schema` e
    `shared/api` (308), `tsc`, e `eslint` e `prettier` nos arquivos tocados; `cargo fmt --check` do host; nenhum travessão nas linhas adicionadas. **Ficou para o CI:** a
    suíte inteira do motor, a suíte inteira e o build da interface, os testes do host em Rust e a rodada no Ubuntu. **Não conferido:** nada foi visto no aplicativo
    instalado nem numa IDE real, nenhum cenário de navegador rodou nos dois lados e nenhum par real foi observado.
  - **Limites, ditos.**
    - **O par real não foi observado.** Ele é somente leitura e não pode ser instalado, compilado nem executado: o comportamento observado foi provado só no par sintético.
      No par real, tudo continua "não validado".
    - **A pessoa ainda não tem botão.** O ato de observar existe no motor e está coberto por teste, mas nenhuma tela o chama: até a segunda entrega ele só é alcançável pelo
      protocolo. O par MCP já funciona para o agente escrever e conferir os cenários.
    - **Só cenário de API rodou nos testes desta entrega.** O cenário de navegador usa o mesmo executor e o mesmo validador, e não foi executado aqui nos dois lados.
    - **Avaliação com plano de dados de teste não serve ainda:** a observação não leva a aprovação dos dados, e a execução é recusada. A credencial é a de cada avaliação.
    - **Se o segundo lado não começa** (outra execução em andamento naquele projeto, por exemplo), o primeiro segue rodando na avaliação dele e nenhum vínculo é gravado:
      nada conta como observação, e a pessoa manda de novo.
    - **Entre o pedido e o primeiro registro da execução** o lado aparece como sem execução, não como em andamento.
    - **Um cenário verde valida o que ele exercita, não a capacidade inteira,** e o Spock não sabe que versão estava publicada em cada ambiente: as duas coisas saem como
      ponto cego em toda leitura da observação. A regra da 5.8 valida a capacidade com um só dos pares que a sustentam observado.
    - O `prepare` lista até 50 pares, primeiro os sem cenário observado, e diz quantos ficaram de fora.
  - **Fica para a segunda entrega.** A tela (escolher a avaliação de cada lado, ler os cenários, aprovar, acompanhar e ver o desfecho de cada um); passos diferentes por
    lado além do endereço de entrada; a aprovação dos dados de teste na observação; e a prova num par real em pé, que depende de o dono ter um par que possa ser executado.
- **Entrega 5.9 feita (2026-12-24): tela de revisão da paridade, em Arquitetura.** É a tela em que a revisão humana do aceite acontece. Tabela e texto, sem mapa.
  - **Onde fica.** Área nova "Paridade" na lista lateral de Arquitetura, no grupo "Evolução", logo depois de "Plano de modernização". Nada dela é lido ao abrir
    Arquitetura: os dois pedidos (`modernization.pair.list` e `modernization.parity.get`) só saem quando a pessoa abre a área, por isso o item da lista não traz resumo.
    "Ler de novo" relê os pares e a paridade.
  - **O par.** A tela mostra o par do projeto aberto (o legado e o moderno, o id e a data); com mais de um par, a pessoa escolhe. Sem par, a tela diz que isso não
    fala da migração e deixa criar: a pessoa diz se o projeto aberto é o legado ou o moderno e escolhe o outro lado entre os projetos autorizados. Remover o par pede
    confirmação e diz que o espaço de comparação e todas as declarações do par são apagados. Par com um lado fora das pastas autorizadas é avisado e a paridade dele
    não é pedida ao motor.
  - **Em que pé está o cálculo.** Cinco situações, cada uma com o seu texto: sem resposta do runtime de IA, ainda não calculada, resultado desatualizado (com o lado
    cujo índice mudou), não conferida e calculada. Fora da última nada é listado, e a tela diz que isso não quer dizer "nada migrado". Quando o motor manda a frase
    que explica o porquê, a tela mostra a do motor e não repete a dela. "Calcular a paridade" chama `modernization.parity.compute`.
  - **O relatório.** Quatro números (funcionalidades do legado, necessitam validação humana, contestadas, só no moderno), a tabela dos nove estados com validadas e
    não validadas ao lado (nos estados sem qualificador a coluna diz "Não se aplica"), e as contagens por classe de evidência e por menor classe. Nenhum percentual
    e nenhum total "migrado": um teste falha se aparecer um número seguido de `%` na tela.
  - **As funcionalidades do legado.** Uma linha por funcionalidade, com o estado, o qualificador de validação ao lado, a evidência que sustenta, a menor classe e os
    correspondentes; filtro por estado. A linha abre e mostra o motivo do estado, as chamadas sem cobertura, e cada correspondente com o papel (sustenta, em aberto,
    recusado), como foi achado, a evidência a favor, a evidência contra (cada uma com a classe) e o que não foi comparado. As funcionalidades só do moderno ficam
    numa lista recolhida.
  - **A declaração.** Na linha aberta a pessoa confirma ou recusa cada correspondente, aponta um correspondente que o casamento não achou, ou declara "substituído
    por outra solução" e "não aplicável ao destino". Escolher não grava: abre a confirmação, que diz em uma frase o que será gravado e que a declaração não se edita
    nem se apaga; só "Gravar declaração" chama `modernization.parity.declare`. Nos dois últimos o motivo é obrigatório e o botão fica desabilitado sem ele. A recusa
    do motor aparece e a confirmação continua aberta. As declarações gravadas ficam numa tabela com o veredicto, os dois lados, o motivo, quem e quando, e o que cada
    uma fez nesta leitura (aplicada, sem efeito, vencida, substituída por qual, órfã e de que lado).
  - **O que a tela não promete.** Os estados que esta leitura não tem como dar saem da resposta do motor, não de uma lista fixa na tela: enquanto os pontos cegos
    `behavior_not_observed`, `dependencies_not_read` e `rules_not_read` vierem, a linha de "comportamento diferente", "dependência não migrada" e "regra não
    identificada" diz "Não sai nesta leitura" e a contagem é "Sem dado", e o relatório diz que nenhum estado sai validado. Quando a 5.11 passar a ler o comportamento,
    o aviso some sozinho (há teste). "Não implementado" vem explicado nos três lugares em que aparece: o casamento não achou correspondente, o que não prova a falta.
    Todos os pontos cegos e os cortes do motor são listados.
  - **O que mudou no motor.** A interface não tinha como saber quais projetos podem formar um par. `modernization.pair.list` passou a devolver, além de `pairs`, a
    lista `projects` com o id e o nome dos projetos autorizados (sem o caminho: teste), por `ModernizationPairService.Candidates()`. É o mesmo que o
    `modernization.destination.get` já devolvia. Os três métodos do par ganharam fixture de protocolo gerada pelo teste do motor
    (`modernization-pairs.json`, `modernization-pair-create.json`, `modernization-pair-remove.json`), `zod` em `shared/schema/parity.ts` e teste de contrato. Nenhum
    método novo, nenhuma mudança em `MethodRoles`, no host nem no contrato Python.
  - **Nomes (DD-PBI-17).** Na tela, "Funcionalidades" e "Paridade"; "Capacidades" e "lacuna" não aparecem. As frases do motor (pontos cegos, limitações, recusas)
    dizem "capacidade", porque também vão para os agentes: a tela troca a palavra ao mostrar (`screenWording`). Deixar a frase do motor neutra é follow-up.
  - **Limites declarados.** (1) Sem paginação: vale o teto de 200 itens por lista do motor, e o corte é dito na lista e nos pontos cegos. (2) "Apontar um
    correspondente" oferece só as funcionalidades só do moderno desta leitura: uma funcionalidade do moderno que já está em par com outra do legado não é oferecida.
    (3) Continua sem veredicto para retirar uma declaração (limite da 5.8): a tela diz para declarar de novo. (4) O autor aparece como "Você": o produto não tem
    usuário nomeado. (5) Só entra em par projeto já autorizado no Spock; a tela diz para abrir a pasta do outro projeto quando não há nenhum. (6)
    `modernization.pair.list` é método aberto e não é restrito ao vínculo da IDE: agora lista também o nome dos projetos autorizados.
  - **Conferido.** Testes de componente da tela (27: par, situações, relatório, lista, evidência, declaração com confirmação, declarações gravadas, pontos cegos,
    acessibilidade), testes de domínio (15), a área na página de Arquitetura e o contrato das três fixtures novas. Na interface: tipos, lint e formatação do pacote
    inteiro; os testes da entrega, do contrato e das rotas (35 arquivos, 650 testes) e a pasta do projeto inteira (93 arquivos, 977 testes), verdes. No motor: os
    testes do par, da paridade, dos papéis dos métodos e do servidor MCP (262, já com a 5.13 trazida da master), verdes. A tela foi vista num navegador, numa página temporária que monta a página de
    Arquitetura com um cliente falso servindo as fixtures do contrato (sem par, ainda não calculada, desatualizada, calculada, com declarações, e o fluxo de declarar
    até gravar): com 1024 px de janela o painel tem 646 px e as tabelas cabem sem rolagem horizontal, depois de encurtar os cabeçalhos que estouravam.
  - **Não verificado.** O aplicativo instalado e o aplicativo de desenvolvimento com o motor de verdade (a tela não foi vista dentro da janela do Spock, só na página
    temporária); o caminho motor, runtime de IA e Python de ponta a ponta; o par real; a tela abaixo de 48 rem (modo cartão das tabelas). A suíte inteira da
    interface não fechou na máquina local: com outras sessões rodando testes ao mesmo tempo, duas tentativas terminaram em tempo esgotado em testes de outras
    telas, que passam sozinhos; ela, a suíte inteira do motor e a do Python ficam com o CI do PR.
- **Entrega 5.13 feita (2026-12-24): `spock_brain_parity`, a leitura da paridade para o agente, versão 1 e só leitura.** A ferramenta devolve o que a 5.8 calcula e a
  tela lê, pelo vínculo da conexão: nada é calculado nela. Detalhe do contrato no documento 8, seção 16.
  - **O que ela devolve.** Para o par de modernização do projeto: cada funcionalidade do legado com o estado, a validação ao lado, o motivo (a linha da tabela da 5.8), a
    classe de evidência que sustenta, a menor classe e os pares do moderno com a evidência a favor e contra e o papel de cada um (sustenta, em aberto, recusado); as chamadas
    do legado que nenhum par que sustenta cobre; as declarações da pessoa em vigor com o efeito (aplicada, sem efeito, vencida, órfã); as pendências de validação humana; e
    as funcionalidades que só existem no moderno. Entradas: `project?`, `pair?`, `capability?` (texto contido no id, no caminho ou na rota), `states?` e `limit?`.
  - **Reuso, sem lógica nova de paridade.** A leitura é a de `modernization.parity.get` (`ModernizationParityService.ReadAsync`, com o mesmo limite de 200 por lista). A
    ferramenta recebe um `ModernizationParityReader`, que só tem "os pares legíveis deste projeto" e "ler": por construção ela não alcança `ComputeAsync` nem
    `DeclareAsync`. `ReadAsync` passou a aceitar o escopo de quem pede (o que a nota da 5.6 já previa para o `Require`), e `ModernizationPairService.ReadableWith` lista os
    pares em que os dois projetos estão no escopo e autorizados. A composição fica em `McpEntry`.
  - **Divergência do documento 8, declarada.** O documento pedia as entradas `legacy` e `modern`. Entregue: `project?` e `pair?`. O par é uma entidade que só a pessoa cria
    (5.6), com o legado e o moderno já fixados; a ferramenta não compara dois projetos quaisquer, e aceitar dois projetos soltos sugeriria que ela calcula. O documento 8 foi
    corrigido na tabela e ganhou a seção 16. "Estado de GAP" do documento virou "estado de paridade", o nome da 5.8.
  - **Nunca calcula nem declara.** Um teste faz seis leituras em três cenários e confere que todo pedido ao runtime de IA é `ai.parity.state.start.v1` com `action: read`,
    que nenhum pedido vai ao espaço nem ao casamento, e que nenhum arquivo é criado ou alterado na pasta de dados (fora a trilha) nem nos projetos. O contrato de entrada é
    fechado e não tem argumento de veredicto. Sem o casamento calculado (`absent`), com ele desatualizado (`stale`, com o lado que mudou em `staleSides`), não conferido
    (`unverified`) ou não lido (`unknown`), a resposta traz o estado, as limitações que o motor deu e a instrução "peça à pessoa para calcular na tela do Spock; esta
    ferramenta não calcula"; o resumo sai nulo e nenhuma funcionalidade é listada como ausente. As declarações guardadas continuam à vista, com o efeito nulo.
  - **Sem par não é "sem funcionalidades".** Quando a conexão não lê par nenhum do projeto, a resposta é um estado (`matching.state` `no_pair`), com o ponto cego `no_pair` e
    a instrução de pedir à pessoa que crie o par. Três motivos caem aqui e saem na mesma frase, de propósito: a pessoa não criou o par, o outro projeto está fora do escopo
    da conexão ou saiu das pastas autorizadas. Separar os três revelaria a existência de um projeto que a conexão não pode ver; pedir o `pair` de um par assim responde
    `ITEM_NOT_FOUND`, sem o nome do outro lado. O runtime de IA nem é chamado. Framework sem leitor: os pontos cegos do relatório da 5.8 passam inteiros para `blindSpots[]`,
    e quando o casamento vale e o legado tem zero funcionalidades lidas entra na frente o ponto cego `no_capabilities_read`.
  - **Política por lado.** Cada funcionalidade passa pelas regras de conhecimento do projeto do seu lado (o arquivo do ponto de entrada): a barrada some da lista, dos pares,
    das declarações e de "só no moderno", e `withheld` conta. O resumo por estado continua contando o par inteiro: são contagens, sem caminho nem nome.
  - **Envelope.** `confidence` da raiz é a menor classe do que foi mostrado, no vocabulário do envelope (`approved` vira `declared` e `resolved` vira `extracted`; a classe
    exata fica em cada item). `evidence[]` são os arquivos dos pontos de entrada mostrados, dos dois lados, sem linha (a capacidade guarda o arquivo e a declaração, não a
    linha). `graphRevision` é a do lado do projeto pedido. `stale.checked` diz se o espaço conferiu as revisões; `stale.files` fica vazio, porque aqui o que envelhece é a
    revisão do índice e quem diz é `matching.state`. `cut.byTotal` soma o que passou do teto da leitura do motor e dos limites das listas; `cut.byOutput`, o que o teto de
    texto tirou.
  - **Corte.** `limit` de funcionalidades: padrão 20, máximo 50. Pendências, declarações e "só no moderno": até 30 cada. Na lista, cada funcionalidade traz até 3 pares, 4
    evidências de cada lado por par e 3 chamadas; **uma funcionalidade só** (pelo `capability`) sai em detalhe (10 pares, 8 evidências, 10 chamadas). O texto tem o teto de
    10.000 caracteres, repartido entre as quatro listas, e o JSON só traz o que o texto mostrou.
  - **Medido (gabarito do contrato da 5.8, pelo servidor MCP, com o runtime de IA simulado pelas fixtures).** Sem par: 747 caracteres de texto e 1,2 KB de JSON compacto.
    Casamento desatualizado: 2.236 e 4,4 KB. Par calculado com 4 funcionalidades, 5 declarações e 2 só no moderno: 5.840 e 14,6 KB. Uma funcionalidade em detalhe: 3.148 e
    7,7 KB. Caso sintético com 154 funcionalidades e `limit` 50: 9.603 caracteres e 30,4 KB, com **17 funcionalidades no texto** e 137 contadas em `cut` (104 pelo limite e
    33 pelo teto de texto). Com um par por funcionalidade cabem, portanto, cerca de 17 por resposta; o padrão de 20 já encosta no teto de texto, e o caminho para o resto
    é o filtro. A resposta da 5.8 para os mesmos cenários tem de 14 a 34 KB.
  - **Sem nota e sem total.** O esquema de saída é fechado: não há percentual de migração, total "migrado" nem probabilidade, e as contagens são inteiras. O teste das outras
    ferramentas (nenhuma chave com cara de nota, nenhum número fracionário) roda em toda resposta, com mais um que recusa chave de percentual, taxa ou progresso; cinco
    fixtures inválidas provam que o contrato recusa percentual de migração, probabilidade num par, estado e validação fora do vocabulário e resposta sem pontos cegos.
  - **Guia e contrato.** Entrada de situação em `McpToolGuide` (317 caracteres): quando usar, que `not_implemented` é o casamento não achar par, que nada sai `validated` sem
    comportamento observado e que calcular, confirmar e recusar são da pessoa. Esquemas `spock_brain_parity.input` e `.output` na versão 1 em `contracts/schemas/mcp/`,
    impressão em `versions.json`, cinco fixtures válidas (respostas inteiras que o teste gera e compara a cada execução) e cinco inválidas em `contracts/fixtures/mcp/`,
    `ide/connection.json` regenerado e a lista de ferramentas do teste de contrato da interface.
  - **Testes (`McpBrainParityTests`, 32 casos, pelo servidor MCP):** contrato e guia; par calculado com estado, validação, menor classe e evidência a favor e contra;
    declarações com a órfã e com motivo hostil saindo como citação; pendências; só no moderno; o projeto moderno vendo o mesmo par; filtros e detalhe; limite, teto do
    motor e teto de texto; sem par; outro projeto fora do escopo e fora das pastas autorizadas, sem vazar nome, id nem caminho; casamento não calculado, desatualizado e
    runtime fora do ar; só leitura; política de arquivos; legado sem funcionalidade lida; mais de um par e argumento errado; trilha; fixtures.
  - **Não entregue.** A tela (5.9); comportamento observado, dependências e regras na saída (o leitor do motor recusa os três hoje: quando a 5.11 abrir o leitor, a
    ferramenta sobe de versão para mostrá-los); qualquer escrita; comparar dois projetos sem par.
  - **Não verificado.** IDE de verdade chamando a ferramenta; o aplicativo instalado; o caminho motor, runtime de IA e Python com o processo de verdade (os testes usam as
    fixtures do contrato da 5.8); o par real (esta entrega não o usou: o tamanho da resposta nele não foi medido); o tempo de resposta. A suíte inteira do motor, a do
    Python e a rodada no Ubuntu ficam para o CI.

## Fase 6: Integração com agentes

- **Objetivo:** o conhecimento chega a quem decide e implementa.
- **Escopo:** ferramentas MCP do documento 8; intenção `architecture` do `ContextEngine` com subgrafo e impacto; Harness
  planejando com impacto (testes a rodar, pontos cegos); juízes e revisão com o resumo de impacto; fluxos LangGraph de engenharia
  reversa e de impacto de mudança grande; a tela passa a pedir foco ao motor (fim do texto de 1.200 caracteres).
- **Componentes:** `APP/Mcp`, `APP/Context`, `APP/Harness`, `APP/Quality`, `intelligence/workflows`.
- **Dependências:** fases 3 e 4 (5 para `parity`).
- **Aceite:** contratos e fixtures; compatibilidade de `spock_impact`; rodada real com uma IDE de verdade chamando as ferramentas
  (ainda não feita para as atuais); medição de se o impacto entregue muda o plano do agente.
- **Riscos:** contexto grande demais; agente ignorando os pontos cegos.
- **Entrega 6.11, fluxo de impacto de mudança grande (feita em 2026-12-22, #939).** Fluxo LangGraph `engineering.change_impact` (`intelligence/workflows/impact/`) com nós determinísticos sobre
  `reach` (3 saltos, uma travessia), `attention` e `boundaries` e o modelo só para explicar e ordenar; contratos `ai.impact.start.v1` e `ai.impact.ack.v1` com schemas e fixtures, rota
  `POST /v1/impact-analyses` em `server.py`, cliente C# (`ChangeImpactClient`) e esquema `changeImpactAckSchema` em `workflow.ts`. Sem modelo o resultado sai inteiro, sem narrativa e com o aviso.
  Sem tela, sem método do protocolo e sem serviço: o consumo é da 6.12 e da 6.10. Contrato, custo medido no índice do Spock (1,2 s frio e 0,14 s quente para um arquivo; ack de 26 a 59 KiB) e o que
  ficou de fora estão no [documento 6](06_IMPACT_ANALYSIS_SPEC.md), seção 6.1.

- **Complexidade:** M a G. **Benefício:** o Brain passa a influenciar o trabalho, não só a tela.
- **Estado real do código antes da fase (mapeado em 2026-12-21):**
  - **Ferramentas MCP:** o catálogo (`McpCatalog.cs`) tem as ferramentas atuais, com `spock_impact` e `spock_architecture_state` em versão 2 e as demais
    em versão 1; **nenhuma `spock_brain_*` do documento 8 existe**. Do lado do motor C#, `ProjectStructureMap` tem cliente para `reach` e `boundaries`,
    mas **não para `attention`**, que só existe em Python. `spock_impact` recusa de propósito `seeds[]`, `diff` e `include` de pontos de entrada e capacidades.
  - **`ContextEngine`:** a intenção `architecture` existe, mas é mínima (identidade, pilhas, versões, referências, avisos; sem mapa, fronteiras, ciclos nem impacto)
    e fica fora do MCP (`ForMcp` a exclui). `focus` só vale em `development` e `investigation`. O mapa entra só pela seção `relations`, de um salto, sem força
    nem pontos cegos. Falta uma fonte do mapa em `ContextSources`.
  - **Planejamento e Harness:** `TaskContextService`, `ProjectPlanningSignals` e `PipelineEvidenceReader` olham um salto (limite 8) e **nenhum carrega
    ponto cego, força nem lista de testes a rodar**; em `PlanningCodeSignals` testes e dependentes saem misturados. O brief do `spock_boot` recomenda
    `spock_impact` só com o alvo, sem `depth` nem testes.
  - **Juízes e revisão:** `DependencyImpact` e a seção `<callers>` (4.7) já usam dois saltos. Os demais juízes (`ReviewJudges`) e a entrega (`Delivery/*`) não
    recebem impacto; a revisão em modo commit roda sem impacto; `spock_review_changes` e `spock_delivery_check` não devolvem resumo de impacto; ninguém usa `attention`.
  - **Fluxos Python:** só há `engineering.request` e `management.investigation`; não existe fluxo de engenharia reversa nem de impacto de mudança grande.
  - **Tela:** o texto de 1.200 caracteres é `askText` em `brain-ask.ts`, montado no cliente a partir do grafo carregado; nenhum método do protocolo serve de foco
    (`context.taskContext` usa a chave da tarefa e `engineering.knowledge.reach` é só alcance).
  - **Medição:** há régua da qualidade do impacto (`evaluations/impact*`), não de se o impacto muda o plano do agente; a rodada real com uma IDE de verdade
    **nunca foi feita** (BP-03, BP-05 e DD-PB-8 seguem abertos em `docs/decisoes-pendentes.md`).
- **Decisões de desenho da fase (propostas, sem bloquear):**
  - **Reaproveitar antes de criar** (regra 2 do documento 8): nada de segunda travessia. Toda entrega nova consome `reach`, `attention` e `boundaries` pelo cliente C#
    e pela `ImpactQuery` que a 4.6 e a 4.7 já criaram; o que faltar de operação (caminhos entre dois arquivos, sentido de saída na travessia) nasce no motor Python,
    uma vez, e é consumido pelos demais.
  - **O impacto informa, não reprova** (a regra da 4.7 continua): "dependente sem teste" e pontos cegos entram no plano, na revisão e na entrega como fato e aviso
    com o texto da regra; nenhum juiz passa a reprovar por impacto sem uma decisão do dono (DD-PBI-13).
  - **Pontos de entrada e capacidades não entram nesta fase.** O motor não os extrai (é escopo da fase 5) e `spock_impact` continua recusando o pedido. A engenharia
    reversa de um sistema que dependa deles fica condicionada (6.13).
  - **Menos ferramentas, bem guiadas.** O documento 8 lista dez ferramentas novas; o risco é o agente não usá-las ou se perder no catálogo. Entram em quatro
    grupos, na ordem de uso do fluxo recomendado (documento 8, seção 4), e `McpToolGuide` e o bootstrap ensinam quando usar cada uma. A medição da 6.12 diz
    quais o agente de fato chama; as que ninguém chamar não ganham mais trabalho.
  - **Contrato versionado em tudo que muda**: ferramenta nova nasce em versão 1 com schema, fixture e `versions.json`; ferramenta atual que ganha campo sobe versão
    e o comportamento antigo continua valendo sem o campo (teste de regressão), como na 4.6.
- **Padrões obrigatórios em toda entrega da fase:** os da fase 4 (Python puro, um módulo por responsabilidade; C# com serviços `sealed`, portas em `Ports/` e composição
  manual em `Program.cs`; `zod` em `shared/schema`; saída sem campo numérico de probabilidade, faixas nomeadas com o texto da regra, pontos cegos em 100% das respostas)
  mais: todo retorno de ferramenta com o envelope do documento 8, seção 3 (`graphRevision`, `generatedAt`, `evidence[]`, `confidence`, `blindSpots[]`, `cut`, `stale`);
  somente leitura; política por vínculo e sem segredo; **ferramenta nova sem entrada em `McpToolGuide` falha no teste**; p95 abaixo de 1 s em 10.000 arquivos
  para as de travessia até a profundidade 3; a entrega publica no PR o tempo e o tamanho da resposta medidos no Spock.
- **Divisão em entregas (proposta, cada uma um PR coeso):**
  - **Trilha A, ferramentas MCP do documento 8** (as quatro mexem no catálogo, no guia, em `versions.json` e em `connection.json`: **uma de cada vez, na ordem**):
    - **6.1 Atenção e dívida.** Cliente `AttentionAsync` em `ProjectStructureMap` (a operação já existe em Python), `spock_brain_critical` (ordem de atenção com sinais e
      texto da regra) e `spock_brain_debt` (a mesma fonte, só as regras determinísticas: ciclo, violação, sem teste, tamanho, complexidade), e `attention[]` por item de
      `spock_impact` (versão 3, com o campo opcional). Dependência vulnerável segue como ponto cego `quality_dependencies`.
    - **6.2 Dependências e caminhos.** Operação nova do motor para o caminho mais curto e os caminhos curtos entre dois arquivos e sentido de saída na travessia
      (`direction` de `in`, `out` ou `both`); `spock_brain_dependencies` (arestas, caminhos e os ciclos que passam pelo alvo) e `spock_brain_explain` ("sem caminho
      conhecido" com pontos cegos quando não houver). Cliente C#, schema e fixture.
    - **6.3 Visão geral e revisão do grafo.** `spock_brain_overview` (estende o relatório persistido da 4.9, níveis `system` e `module`, saúde com violações e ciclos,
      cobertura de linguagem) e `spock_brain_revision` (revisão atual, diferença de arestas desde uma revisão por `edge_events`, estado do índice e das camadas).
    - **6.4 Conhecimento aprovado.** `spock_brain_find_rule` e `spock_brain_knowledge` (junta `spock_decisions` e o registro): só regras **aprovadas** com âncora `fresh` ou
      `stale`, candidatas marcadas como tal. **Começa por um levantamento** do Registro de conhecimento (esta frente ainda não o mapeou) e pode virar duas entregas.
  - **Trilha B, `ContextEngine`** (as duas mexem nos mesmos arquivos de `Context/`: **em sequência**):
    - **6.5 Intenção `architecture` com mapa.** Fonte nova do mapa em `ContextSources` (ligada em `EngineComposition`, `LocalEngine`, `Program` e `ContextComposition`),
      seções de fronteiras, ciclos e atenção; a intenção passa a poder sair pelo MCP (muda os enums de `spock_context_bootstrap`, versão nova e esquema regenerado).
    - **6.6 Relações com impacto.** A seção `relations` de `development` e `investigation` passa de um salto para o resumo de impacto com força, pontos cegos e corte
      (mesma peça de texto da `spock_impact`), com o orçamento por canal; resolve que `Fit()` corta tudo de prioridade menor depois do primeiro candidato que não cabe.
  - **Trilha C, Harness planejando com impacto** (6.7 e 6.8 não dividem arquivo: **em paralelo**):
    - **6.7 Plano da tarefa com impacto.** `TaskContextService` passa a usar `ImpactQuery` com profundidade e testes: `TaskContext` ganha distância, força, **testes a rodar**,
      pontos cegos, corte e `stale`; `context-task.ts`, `agent-handoff.ts` e a fixture acompanham; o brief do `spock_boot` recomenda `spock_impact` com `depth` e testes.
    - **6.8 Planejamento e pipeline com impacto.** `ProjectPlanningSignals` separa testes de dependentes e carrega os pontos cegos; `PlanFiles` e os golden `planning-*`
      acompanham; `PipelineEvidenceReader` deixa de entregar só contagens e leva a lista concreta de testes a rodar e os pontos cegos.
  - **Trilha D, juízes e revisão:**
    - **6.9 Revisão e entrega com impacto.** Revisão em modo commit com impacto; juiz que diz "dependente sem teste" como fato, sem reprovar; `attention` como sinal
      informativo; resumo de impacto em `spock_review_changes` e `spock_delivery_check` (versão 3, campo opcional); `seeds[]` e `diff` como alvo de `spock_impact`
      (hoje não entregues). Orçamento de tempo do diff grande, declarado na 4.7, entra como critério.
  - **Trilha E, tela:**
    - **6.10 A tela pede o foco ao motor.** Método novo do protocolo (`context.focus`), pelo percurso de `engineering.knowledge.reach` (`ProtocolMethods`, `ContextRequestHandler`,
      `MethodRoles`, `protocol.rs`, `engine-client.ts`, `zod`, fixture); o texto do foco sai do motor com subgrafo e impacto, e `askText` e o limite de 1.200 caracteres
      deixam de existir na tela, sem fallback. **Depende da 6.5 e da 6.6.**
  - **Trilha F, fluxos Python:**
    - **6.11 Fluxo de impacto de mudança grande.** Fluxo LangGraph novo (`workflows/<nome>/`), com nós determinísticos sobre `reach`, `attention` e `boundaries` e o modelo só
      para explicar e ordenar; contrato de início e de ack com schema e fixtures, rota em `server.py`, cliente C#, leitura em `workflow.ts`. Independente das demais.
  - **Medição e fechamento:**
    - **6.12 Medição do efeito e rodada real em IDE.** Régua de se o impacto entregue muda o plano do agente (planos com e sem o resumo, com o mesmo modelo e a mesma tarefa,
      comparando arquivos tocados, testes listados e pontos cegos citados; declarar que não é causa), e a rodada real com uma IDE de verdade chamando as ferramentas
      (**precisa de uma pessoa e de uma IDE**; registra quais ferramentas o agente chama e se ele cita os pontos cegos). Depende de 6.1, 6.7 e 6.9.
    - **6.13 Engenharia reversa (condicionada, DD-PBI-12).** Fluxo de engenharia reversa de um sistema. Sem pontos de entrada e capacidades do motor ele só descreve módulos,
      fronteiras e ciclos, que as 6.3 e 6.5 já devolvem; por isso **a recomendação é fazê-la depois da fase 5**, que extrai os pontos de entrada.
  - **Ordem:** onda 1, em paralelo: 6.1 (trilha A), 6.5 (trilha B), 6.7 e 6.8 (trilha C), 6.9 (trilha D) e 6.11 (trilha F), com conflito esperado só em `versions.json` e
    `McpToolGuide.cs` entre 6.1 e 6.9, e em docs. Onda 2: 6.2 (trilha A, depois da 6.1) e 6.6 (trilha B, depois da 6.5). Onda 3: 6.3 (trilha A, depois da 6.2) e 6.10 (depois da 6.5 e
    da 6.6). Onda 4: 6.4 (trilha A, depois da 6.3, a começar pelo levantamento do Registro). Por último a 6.12 e, condicionada, a 6.13. A trilha A é a única que serializa
    a si mesma; as outras trilhas andam ao lado dela.
  - **Cuidados:** contexto grande demais é o risco principal (cada entrega publica o tamanho da resposta e respeita o orçamento do canal); mudança de contrato MCP é versionada e
    o comportamento antigo vale sem os campos novos; `spock_context_bootstrap` muda de hash na 6.5; as ferramentas de leitura nunca gravam; o que o agente aprende volta por
    `spock_knowledge_propose`, como hoje.
- **Entrega 6.9, revisão e entrega com impacto (feita, #942).** A revisão em modo commit passa a ter impacto (os arquivos do commit são as sementes do mesmo `ReviewImpactReader`, com a
  limitação de que o índice descreve a pasta de trabalho de hoje). O juiz `DependencyImpact` diz como fato, sem reprovar, quais dependentes alcançados não têm teste direto, com a regra
  e o que ela não enxerga (DD-PBI-13: o impacto informa, não reprova; um teste percorre as combinações e prova que o veredito do juiz e o final não mudam).
  `spock_review_changes` e `spock_delivery_check` na versão 3 do contrato, com `impact` opcional (distância, força, rota, corte, pontos cegos, `stale`); a revisão grava o resumo e a entrega o lê,
  sem outra travessia, e o risco residual ganha `dependents_without_test`, informativo, sem mudar gate nem estado. Sem `impact` o comportamento é o de antes (teste de regressão).
  Não entregue: `attention` na revisão (o cliente C# da 6.1 ainda não estava na `master` quando a 6.9 foi fechada, e a regra é não criar outro); `seeds[]` e `diff` como alvo de `spock_impact` (documento 8, seção 7),
  que ficam para a entrega seguinte junto com o contrato 3 daquela ferramenta; os outros juízes de `Delivery/*`. Medido: o resumo custa cerca de 0,18 ms e não há consulta nova ao mapa, mas a revisão de commit passa a fazer a pergunta do juiz; o diff de 100 arquivos, frio, segue acima de 1,5 s, e limitar as sementes fica proposto, não aplicado. Detalhes: documento 8, seção 10, e documento 6, seção 6.
- **Entrega 6.1 feita (atenção e dívida):** `spock_brain_critical` e `spock_brain_debt` (versão 1) e `attention[]` opcional em `spock_impact` (versão 3), sobre o cliente C# `ProjectStructureMap.AttentionAsync`, com o envelope comum do documento 8 (pontos cegos sempre, `cut`, `stale`, política por vínculo) e sem campo de probabilidade. Dependência desatualizada ou vulnerável segue como ponto cego; `seeds[]` e `diff` como alvo do impacto não entram. Números e decisões no documento 8, seção 11.
- **Entrega 6.7 (plano da tarefa com impacto), feita em 2026-12-21:** `TaskContextService` passou à `ImpactQuery` (dois saltos e testes) por um leitor próprio,
  `TaskImpactReader`, sobre o mesmo `ProjectImpact` da `spock_impact`. O `context.taskContext` leva, por dependente e por teste, distância e faixa de força, e na raiz
  os testes a rodar (à parte dos dependentes), `impactDepth`, `cut`, `stale` e `blindSpots` (sempre); `impactChecked` falso e o ponto cego `not_indexed` quando o mapa
  não responde, nunca erro (`ImpactReach.Answered` separa "mapa mudo" de "ninguém usa"). Contrato `zod` com os campos novos opcionais (quem lia a versão antiga
  continua lendo), golden `context-task-context`, `agent-handoff.ts` com distância e força em palavras, testes a rodar e pontos cegos fora do corte de caracteres,
  e o brief do `spock_boot` recomendando `spock_impact` com `depth` e testes. No Spock o acréscimo de mediana é de cerca de 0,3 a 0,4 s sobre o de um salto e o
  JSON tem de 6 a 7 KB (documento 6, seção 6). Fora desta entrega: `PlanningCodeSignals`, `PipelineEvidenceReader` (6.8), `ContextEngine` (6.5) e a prova de se o
  agente passa a citar os pontos cegos (6.12).
- **Entrega 6.8, planejamento e pipeline com impacto (feita).** `PlanFiles` e o plano passam a trazer os testes a rodar, os pontos cegos e o
  alcance (campos opcionais, hash e leitores antigos intactos); `ProjectPlanningSignals` e `PipelineEvidenceReader` deixam o um salto e leem o
  `ImpactReport` a dois saltos com testes à parte, por `ImpactReading`; o artefato `impact` do ciclo guarda a lista (`PipelineArtifact.Impact`) e o
  `tech_plan` vira `rules/2`; sem índice, o comportamento de antes com aviso visível. Medida no Spock inteiro: plano cerca de duas vezes maior (de 3,3 a 4,2 KB a mais
  por tarefa) e planejar de 2 a 5 vezes a leitura de um salto, abaixo de 1,2 s. Detalhes na nota da 6.8 no
  [documento 6](06_IMPACT_ANALYSIS_SPEC.md). O contrato de planejamento é do protocolo, não do MCP: o documento 8 não muda.
- **Entrega 6.2 feita (dependências e caminhos):** operações `between` e `cycles` no motor e `direction` (`in`, `out`, `both`) no `reach`, sobre a mesma travessia; cliente C# `BetweenAsync` e `CyclesAsync`; `spock_brain_dependencies` (arestas com trecho, rota e faixa, e os ciclos que passam pelo alvo) e `spock_brain_explain` (menor caminho e caminhos curtos nos dois sentidos, "sem caminho conhecido" com pontos cegos), as duas na versão 1, com o envelope comum, sem campo de probabilidade, só leitura. Caminho por membro e caminho maior que o menor mais dois saltos não entram. Números e decisões no documento 8, seção 12.
- **Entrega 6.6, relações com impacto (feita em 2026-12-22).** Com foco em arquivo ou pasta, a seção `relations` de `development` e `investigation` sai da mesma travessia da `spock_impact`
  (`ImpactTravel`, dois saltos e testes) e da mesma peça de texto (`ImpactRendering`); não há segunda travessia. Ordem: resumo (quantos dependem, quantos testes e quantos aparecem), pontos
  cegos (sempre, a fatia da seção não os corta), dependentes diretos, testes a rodar, o que o foco usa (um salto, do mapa do índice, sentido em que o impacto não anda) e dependentes
  indiretos. A força é uma faixa em palavras; nenhum número é probabilidade. O `TaskImpactReader` da 6.7 não serviu: ele junta até três evidências por arquivo e perde a rota.
  A seção leva até 25% do orçamento já limitado pelo teto do canal, e o que passa sai em `skipped` com o código de limite. De uma pasta, as sementes são os arquivos de código dela (até 100,
  o resto declarado) e só conta quem é de fora. Sem resposta do mapa (montagem sem ele, fora do ar ou fora do prazo) ficam as relações diretas de antes, com aviso, e o pacote não é guardado
  no cache quando a falha é passageira; sem índice, o aviso de antes, sem consultar o impacto. O contrato de `spock_context_bootstrap` não muda (versão 2, mesmo esquema): mudam os textos e
  as referências dos itens.
  - **Mudança de comportamento em `Fit()`, para todas as intenções:** o primeiro item que não cabe fecha só a seção dele; as seções seguintes continuam com o que sobrou, menos as que só
    se leem junto com outra (indicadores e fontes, riscos e indicadores, itens e riscos, marcos e fontes, apurado e estado da entrega, ciclos, módulos, fronteiras e pontos cegos do mapa).
    Com folga o pacote é o mesmo; apertado, leva o que levava e mais o que coube (teste de regressão nas sete intenções, em muitos orçamentos).
  - **Medido no Spock** (índice de 5.495 documentos, máquina carregada, CPU entre 57% e 67% com outras sessões rodando; chamada sem cache). "Antes" é o mesmo código sem o mapa na
    montagem, que cai nas relações diretas de antes com o aviso a mais.

    | Foco, intenção e canal | Antes | Depois |
    | --- | --- | --- |
    | `ImpactRendering.cs`, `development`, ferramenta (6.000) | 963 tokens, 3.753 caracteres, 0,8 s | 2.250 tokens, 8.848 caracteres, 0,5 s |
    | `ContextPackage.cs`, `investigation`, ferramenta (8.000) | 1.159 tokens, 4.929 caracteres, 0,4 s | 2.016 tokens, 8.156 caracteres, 1,2 s |
    | pasta `runtime/Mariliz.Application/Context`, `development` | 728 tokens, 2.840 caracteres, 1,2 s | 1.520 tokens, 5.879 caracteres, 2,5 s (1,3 s na segunda) |
    | pasta `desktop/ui/src`, `development` | 637 tokens, 2.596 caracteres, 0,4 s | cerca de 560 tokens, 2.100 caracteres, 1,0 s |
    | `ContextPackage.cs`, `development`, gancho de sessão (2.000) | 899 tokens, 3.783 caracteres, 0,3 s | 1.177 tokens, 4.612 caracteres, 0,7 s |

    Na pasta `desktop/ui/src`, 1.850 arquivos de código passam do teto de 100 sementes: o resumo diz isso e não afirma que ninguém depende dela.
  - **Não entregue:** o que o foco usa continua em um salto (o sentido contrário é da 6.2); a atenção não entra na seção; a ferramenta `spock_impact` não muda.
- **Entrega 6.3 feita (visão geral e revisão do grafo):** `spock_brain_overview` (sistema e módulo, sobre o relatório persistido da 4.9, com saúde, violações, ciclos e cobertura de linguagem) e `spock_brain_revision`
  (revisão atual, saldo de arestas desde uma revisão, estado do índice e das camadas), as duas na versão 1, com o envelope comum, o tamanho publicado na resposta e só leitura; no motor, as operações
  `composition` e `revision`. Números, decisões e o que ficou fora no documento 8, seção 13.
- **Entrega 6.10, a tela pede o foco ao motor (feita em 2026-12-23).** Método `context.focus` (`{projectId, kind: file|module|knowledge, target}`), pelo percurso de
  `engineering.knowledge.reach`, com a resposta `{state, text, characters, maxCharacters, tokens, omitted, complete, blindSpots, limitations}`. `askText` e o teto de 1.200
  caracteres saíram da tela, sem reserva: sem índice ou sem inteligência local ela diz o motivo e não oferece destino. O texto é montado em `ContextEngine.FocusText.cs`
  sobre a mesma travessia e a mesma peça de texto da 6.6 (`ImpactTravel` e `ImpactRendering`): resumo, dependentes diretos, testes a rodar, o que o foco usa, dependentes
  indiretos, pontos cegos e limites. De um módulo e de um conhecimento (as âncoras) as sementes são os arquivos (até 100) e só conta quem é de fora.
  - **Teto:** 3.200 caracteres, para caber no objetivo do pedido (4.000) com espaço para a pergunta. Passando dele saem primeiro os indiretos, o que o foco usa, os testes e
    os diretos além dos três primeiros de cada, depois o resto deles, e o que ficou de fora é contado no texto e em `omitted`. Os pontos cegos são os últimos a sair.
  - **Testes num foco grande:** no motor, um décimo das vagas de cada teto do `reach` é dos testes (um mínimo, não um teto); sem isso o desempate por caminho tirava a
    pasta de testes inteira. No texto e na fatia do pacote, os três primeiros diretos e os três primeiros testes têm a vez antes do resto.
  - **Privacidade:** só caminhos, contagens e limites do mapa; nenhum conteúdo de arquivo nem título ou texto de conhecimento (testado com segredo falso).
  - **Mapa sem resposta:** `complete` falso (o impacto estourou o prazo de 20 s ou o mapa não respondeu o que o foco usa); a tela avisa junto dos destinos e oferece tentar
    de novo, e o texto de um módulo ou de um conhecimento diz que não sabe quem depende do foco.
  - **Sem entrega registrada:** nada sai do Spock quando o texto é montado; quem envia é a pessoa, na tela de destino.
  - **Não entregue:** a atenção não entra no texto; decisão, biblioteca compartilhada e Harness seguem sem a pergunta.
- **Entrega 6.4 feita (conhecimento aprovado):** `spock_brain_find_rule` (as regras aprovadas do Registro que casam com o pedido, com âncora `fresh` ou `stale`) e `spock_brain_knowledge` (o conhecimento aprovado e as
  decisões numa resposta só, por assunto, âncora ou estado), as duas na versão 1, só leitura, com o envelope comum, o tamanho publicado na resposta e os pontos cegos. O levantamento do Registro (documento 8, seção 14)
  mostrou que era **uma entrega, não duas**: tudo é leitura no C#, sem operação nova no motor Python e sem mudar o formato gravado. Candidato sai marcado, só com a posição no código, **sem título e sem texto**; aprovado com
  âncora ausente não sai como regra e pede revisão; a busca é por palavras (sem sinônimo, dito na resposta); a ligação com o grafo é a contagem de dependentes diretos de cada arquivo ancorado.
  - **Não entregue:** âncora por símbolo ou nó do grafo, a aresta `anchors` do documento `@knowledge/` no índice, regra candidata extraída do código (fase 5), biblioteca compartilhada e fontes externas.
  Números, decisões para o dono conferir e o que ficou fora no documento 8, seção 15.
- **Estado (2026-12-23):** divisão 6.1 a 6.13 aprovada pelo dono (#937); onda 1 feita (6.1, 6.5, 6.7, 6.8, 6.9 e 6.11, #938 a #943); onda 2 feita (6.2 e 6.6); onda 3 feita (6.3 e 6.10); onda 4 feita (6.4). Restam a 6.12 (medição e rodada real em IDE) e a 6.13 (condicionada à fase 5). A 4.11 (comunidades, opcional) segue aberta e independente.
  Decisões novas: DD-PBI-12 (ordem da engenharia reversa) e DD-PBI-13 (juiz reprovar por impacto), ver a tabela, sem bloquear as entregas.

## Fase 7: Experiência visual 2.0

- **Objetivo:** painel de saúde, lentes, hierarquia macro para micro, comparação, acessibilidade.
- **Escopo:** documento 7; correções de acessibilidade do mapa atual (podem entrar **antes**, são independentes); teste de uso
  com roteiro para decidir entre grafo de força, mapa hierárquico e DSM.
- **Componentes:** `desktop/ui/src/features/project`.
- **Dependências:** fases 4 e 5 para as lentes de qualidade, impacto e comparação; as correções de acessibilidade não dependem.
- **Aceite:** documento 7, seção 10.
- **Riscos:** desempenho de desenho no teto; escopo de design.
- **Complexidade:** G. **Benefício:** compreensão sem ler centenas de nós.
- **Estado real do código antes da fase (mapeado em 2026-12-24, na `master` `135631c34`):**
  - **Onde o mapa mora e o que ele é.** Conhecimento, área "Mapa do projeto" (`desktop/ui/src/features/project/components/brain` e `domain/brain`). Um só `BrainGraph` com quatro
    vistas (`BrainViewKind` em `brain-toolbar.tsx`): Mapa (grafo de força em canvas 2D com câmera própria, `d3-force-3d` só para o layout), Lista (`TreeView`), Tabela e Evolução
    (commits por mês e marcos). Há cinco recortes (`VIEW_MODES` em `brain-filters.ts`: Visão geral, Módulos, Dependências, Arquivos, Rede completa), que são combinações de filtro,
    **não lentes**: nenhum muda a pintura. A porta de entrada de Conhecimento é "Visão geral" (índice, curadoria, fontes), e a de Arquitetura é "Avaliação do agente".
  - **Níveis.** Projeto, módulo (pasta de primeiro nível) e arquivo (até 300 por módulo, os de maior grau). **Não há símbolo:** `engineering.knowledge.graph` devolve só módulos e
    arquivos, e nenhuma operação do motor lista os símbolos de um arquivo. Tetos em `SCENE_LIMITS` (`brain-scene.ts`): 1.500 nós e 6.000 arestas; passou, a cena recolhe sozinha o
    módulo aberto há mais tempo e avisa. Não há trilha de nível nem "subir um nível"; `Esc` limpa a escolha.
  - **Pintura.** Uma regra só (`nodeTone` e `nodeMark`): escolhido, com violação (disco com exclamação), desatualizado (relógio), fonte externa, neutro. A "violação" é de
    arquitetura: cada arquivo citado na evidência de um achado de gravidade `warning` da análise (`dependency-direction`, `framework-in-domain`,
    `infrastructure-in-application`, `feature-cross-import`, `shared-imports-feature`) vira uma aresta `violates` no índice, e o mapa recebe só a **contagem** por arquivo e por
    módulo, sem dizer qual regra nem qual relação viola.
  - **Impacto.** O painel do arquivo chama `engineering.knowledge.reach` (a travessia da `spock_impact`: até 30 dependentes, distância, faixa de força, rota, testes, corte, pontos
    cegos) e mostra uma lista. **O mapa não pinta o alcance:** a profundidade que o desenho usa (`sceneDepths`) é uma busca feita na tela sobre o que está carregado, até 6
    saltos, sem força nem pontos cegos. Só o sentido "quem depende"; o sentido "o que este arquivo usa" e o caminho entre dois arquivos (`between`) só saem pelo MCP.
  - **O que o motor calcula e a tela não recebe.** `ProjectStructureMap` tem cliente para `boundaries`, `attention`, `cycles`, `between`, `composition`, `revision`, `entryPoints` e
    capacidades, e **nenhum deles tem método do protocolo**: chegam só ao agente, pelas ferramentas `spock_brain_*` da fase 6, e ao texto do `ContextEngine`. Pelo protocolo a tela
    tem `engineering.knowledge` (arquivos e estado no índice), `.map` (totais), `.graph`, `.series` (commits por mês), `.reach`, `.search`, `.excerpts`, `context.focus` (texto),
    `project.architecture` (achados da análise) e os métodos `modernization.*`. Ordem de atenção com os sinais (centralidade, ciclo, churn, violação, sem teste, tamanho,
    complexidade), ciclo por arquivo, "sem teste direto" por arquivo e as métricas de tamanho e complexidade da 4.8 **não chegam à tela**.
  - **Duas leituras de violação.** A área "Análise do Spock" lê `project.architecture`; as ferramentas da fase 6 leem o relatório guardado por revisão do grafo
    (`ArchitectureReportService`). O levantamento indica que são caminhos diferentes de cálculo; se os números divergem no mesmo projeto não foi medido.
  - **Séries de arquitetura.** Não existem. `graph_revisions` guarda totais de nós e arestas, `edge_events` guarda a diferença de arestas (detalhe nas últimas 200 revisões, depois
    contagem por mês), `analysis_results` é cache apagado a cada escrita no índice e o relatório de arquitetura guarda as 3 últimas revisões. Acoplamento, ciclos e violações por
    revisão não são gravados em lugar nenhum.
  - **Paridade.** Arquitetura, área "Paridade" (5.9), em tabela e texto. A capacidade vem como `{id, kind, method, path, route}`, e `path` é a rota: **o arquivo do ponto de entrada
    só aparece dentro do `id`**, e os arquivos do fecho não vêm. O grafo é lido de um projeto por chamada; a tela pode chamar duas vezes, com os dois projetos autorizados e indexados.
  - **Acessibilidade.** A DD-PBI-10 está feita (canvas como apresentação, câmera por botões, marcas de estado, contraste medido por cálculo, `prefers-contrast`,
    `forced-colors`, `prefers-reduced-motion` em tempo de execução). O que o código ainda deixa, conferido arquivo a arquivo, está na lista "O que pode começar já", abaixo.
  - **Desempenho.** A referência (6,4 ms de p95 no teto) é da B3D-5: medida uma vez, à mão, por um roteiro de console que **não está no repositório**, num monitor de 144 Hz, e
    **antes** de a DD-PBI-10 subir o piso de opacidade para 0,7 e acrescentar as marcas de estado. Não há trava automática: uma lente que dobre o custo do quadro passa na CI.
  - **Bibliotecas.** `@mui/x-charts` já é dependência (gráficos da área Busca). Nada de mapa hierárquico nem de matriz.
- **Onde o documento 7 e o código divergem, e o caminho proposto:**
  - **Nível símbolo** (documento 7, seção 4): o motor não o entrega. Caminho: os níveis da fase são sistema, módulo e arquivo; símbolo fica fora, declarado (DD-PBI-19).
  - **Cartão "Evolução" e linha do tempo de arquitetura** (seções 3 e 7): não há série por revisão e ela não se reconstrói com segurança do que existe. Caminho: gravar um registro
    pequeno de números por revisão **a partir da entrega** (7.7), o que reabre a DD-B3D-11 (DD-PBI-20). A série começa no dia em que for ligada, e a tela diz isso.
  - **Cartão "Dependências" com desatualizadas e com aviso** (seção 3): dependência desatualizada ou vulnerável é ponto cego do motor (`quality_dependencies`, 6.1). Caminho: o
    cartão mostra as dependências internas (entre módulos, do `boundaries`) e diz "Sem dado" para as externas, com o ponto cego escrito. Não se constrói leitor novo nesta fase.
  - **"O que rende mais" por esforço estimado** (seção 5): o projeto não informa esforço. Caminho: ordenar só pela redução de violações e de ciclos, como o próprio documento permite.
  - **Busca em linguagem natural que vira foco** (seção 4): não existe; existem busca por nome e por conteúdo. Fica fora, declarado.
  - **Histórico do nó, "revisões em que mudou"** (seção 4): o mapa tem a contagem de commits do arquivo; a lista de revisões do grafo em que o nó mudou pediria operação nova. Fica fora.
  - **Destaque de caminho entre dois nós** (seção 4): `between` existe e só sai pelo MCP. Caminho: método do protocolo sobre o mesmo cliente (7.6).
  - **Lente Impacto "pinta alcance por distância"** (seção 4): a travessia do motor devolve arquivos que podem estar em módulos fechados. Caminho: o arquivo carregado é pintado;
    o que está em módulo fechado soma no nó do módulo, com a contagem, e a lista traz todos.
  - **Comparação em duas colunas de mapas** (seção 6): a 5.4 mediu que o fecho por arquivo não separa as capacidades (no legado do par, 0 de 11 com parte própria), então pintar "os
    arquivos da capacidade" pintaria quase tudo. Caminho: a comparação marca **o arquivo do ponto de entrada** e soma no módulo; a tabela da 5.9 continua a visão padrão. No par real
    o casamento fica abaixo dos pisos e 8 de 11 capacidades do legado saem "não implementado": dois mapas mostrariam sobretudo "sem correspondência". Por isso a entrega é a
    última e fica condicionada (DD-PBI-23).
  - **"Esc sobe nível"** (seção 8): hoje `Esc` limpa a escolha. Caminho: com item escolhido, `Esc` limpa a escolha; sem item, sobe um nível. O botão "subir um nível" não depende de tecla.
  - **Aceite "p95 abaixo de 16 ms"** (seção 10): o número de referência não é reproduzível hoje. Caminho: a régua entra no repositório antes de qualquer lente (7.3).
- **Decisões de desenho da fase (propostas, sem bloquear):**
  - **Reaproveitar antes de criar.** Nenhum cálculo novo de saúde, atenção, ciclo ou caminho: os métodos do protocolo desta fase passam pelos clientes de `ProjectStructureMap` que as
    ferramentas `spock_brain_*` já usam. A tela e o agente leem o mesmo número.
  - **Uma fonte só para "violação".** A 7.4 começa medindo, no Spock, se `project.architecture` e o relatório por revisão do grafo dão a mesma contagem; se não derem, o painel de saúde,
    a lente Qualidade e a "Análise do Spock" passam a ler a mesma fonte, ou a diferença é escrita na tela.
  - **Lente é pintura sobre o `BrainGraph`, não sobre o canvas.** Cada lente define de uma vez a cor e a marca no desenho, o marcador na lista, as colunas na tabela e a legenda. É o
    que sustenta o aceite "todas as lentes têm equivalente em árvore e tabela" e o que deixa a visão que ganhar o teste de uso herdar as lentes sem refazê-las.
  - **O dado da lente chega depois do mapa.** O mapa abre com o que abre hoje; qualidade e impacto vêm em chamada própria e pintam quando chegam, com o estado "lendo" visível.
    Trocar de lente nunca recalcula o layout.
  - **O canvas continua apresentação (DD-PBI-10).** Mapa hierárquico e matriz seguem a mesma regra: nada focável dentro do desenho, tudo na lista e na tabela. A matriz já é uma tabela.
  - **Protótipo mínimo antes do teste, acabamento depois.** O mapa hierárquico e a matriz nascem com o bastante para o roteiro, marcados "em avaliação". Só a visão que o teste
    escolher recebe mapa de calor, trilha de níveis e polimento.
  - **Sem nota única.** Painel de saúde e lente Qualidade mostram contagens e faixas nomeadas com o texto da regra; um teste falha se a resposta do método de saúde tiver campo de nota.
- **Padrões obrigatórios em toda entrega da fase:** os das fases 4 a 6 no que toca o motor (método só de leitura, envelope com `evidence[]`, `blindSpots[]`, `cut` e `stale`, `zod` em
  `shared/schema`, fixture e teste de contrato dos dois lados, `MethodRoles`, sem campo numérico de probabilidade) mais: toda vista nova com `expectNoA11yViolations` no teste de
  componente; toda cor nova do desenho no medidor `render/brain-contrast.ts`, nos dois temas (3:1 para gráfico, 4,5:1 para texto); nenhum estado só por cor (forma, ícone ou padrão, e
  rótulo em texto); toda lente com as quatro saídas (desenho, lista, tabela, legenda), e um teste falha se faltar uma; dado ausente é "Sem dado"; nenhum conteúdo de arquivo na
  interface; toda entrega que mexe no desenho publica no PR a tabela da régua da 7.3 (antes e depois) e respeita o orçamento abaixo; a entrega diz, com estas palavras, o que foi
  "visto no aplicativo" e o que não foi; captura de tela de projeto privado não entra no repositório.
- **Orçamento de desempenho de desenho (o risco declarado da fase):**
  - **Condições da medida**, as da B3D-5, para o número ser comparável: aplicativo Tauri real (WebView2), janela de 1200 x 800, palco de 1100 x 650, giro ligado, as três cenas
    sintéticas (53 itens e 160 ligações; 341 e 1.273; no teto, 1.481 e 5.750) e, no aceite, um projeto real. A máquina e a taxa do monitor vão escritas junto do número.

    | O que | Orçamento | Hoje |
    | --- | --- | --- |
    | Desenho por quadro no teto, em qualquer lente | p95 de até 8 ms (alvo de trabalho); p95 abaixo de 16 ms é o limite do aceite | 6,4 ms de p95 e 12,2 ms de máximo, medidos antes da DD-PBI-10; a 7.3 refaz |
    | Custo de uma lente sobre a Estrutura | até 25% a mais no p95 do quadro e nas operações de desenho por quadro | não há lente |
    | Troca de lente | zero iteração de layout; primeiro quadro pintado em até 100 ms no teto | não se aplica |
    | Tarefas longas (acima de 50 ms) ao girar, escolher, filtrar e trocar de lente | zero | zero ao girar; o resto não foi medido |
    | Convergência do layout no teto | nenhum quadro acima de 50 ms enquanto converge | 3,7 s de CPU e pior iteração de 16 ms para uma fatia de 10 ms; a resposta da janela nunca foi medida |
    | Mapa hierárquico | divisão dos blocos de 10.000 arquivos em até 50 ms, fora do quadro; desenho com p95 de até 8 ms com até 1.500 blocos visíveis, e agrupamento acima disso | não existe |
    | Matriz de dependências | até 200 módulos (40.000 células) com p95 de até 8 ms; acima disso, agrupamento com aviso | não existe |
    | Painel de saúde | primeira pintura sem carregar o desenho nem rodar layout; cartões pintados em até 100 ms depois da resposta; o método com p95 abaixo de 1 s em 10.000 arquivos | não existe |
    | Comparação | o teto de 1.500 nós vale para a soma das duas colunas | não existe |
    | Memória | 30 ciclos de criar, girar e soltar sem crescer mais de 1 MB e sem `canvas` na página | 42,5 MB contra 42,4 MB |

  - **Como medir, em três camadas** (a 7.3 entrega as duas primeiras): (1) **trava na CI, sem relógio:** um contexto de canvas que só conta as operações de desenho por quadro, nas
    três cenas, com teto por cena; pega a lente ou a marca que multiplica o trabalho, e não depende da máquina do runner; (2) **roteiro de medida no repositório**, que roda no
    aplicativo real pelo modo de desenvolvimento, monta as cenas sintéticas com o código do produto e escreve um JSON com média, p95 e máximo do quadro, tarefas longas, tempo de layout,
    pior iteração e heap; cada entrega de desenho roda e publica; (3) **rodada com projeto real** no aceite (7.20). Milissegundo não reprova na CI: runner compartilhado tem ruído
    maior que a folga.
- **Divisão em entregas (proposta, cada uma um PR coeso):**
  - **Trilha A, o mapa de hoje: acessibilidade e régua** (não depende do motor nem de outra fase; **pode começar já**; 7.1 e 7.2 mexem na barra do mapa, **em sequência**; a 7.3 só
    cria arquivos de teste e de medida, **ao lado**):
    - **7.1 Violação na lista e na tabela.** O que entrega: o estado "com violação", que hoje só o desenho e o painel mostram, passa a existir no marcador da lista, na coluna
      Estado da tabela (com ordenação) e num filtro "só com violação", ao lado de "só desatualizados" e "só com lacuna"; as células vazias da tabela trocam o hífen por "Sem dado".
      Onde: `domain/brain/brain-table.ts`, `brain-filters.ts`, `components/brain/brain-outline.tsx`, `brain-table.tsx`, `brain-toolbar.tsx`. Depende de: nada. Confere-se por: teste de
      componente (teclado e axe em `brain-explorer.test.tsx`) e teste de domínio. Tamanho: P.
    - **7.2 Evolução e dicas pelo teclado.** O que entrega: `expectNoA11yViolations` na vista Evolução, a única do mapa sem ele; as dicas que hoje só existem no atributo `title`
      (busca no conteúdo e contador em `brain-toolbar.tsx`, rótulos e restaurar em `brain-camera-controls.tsx`, legenda, menu de pergunta) passam a aparecer também no foco do
      teclado; a lista de atalhos diz o que o duplo clique faz de fato (vai até o item e abre o módulo fechado). Onde: `components/brain/brain-evolution.tsx`, `brain-toolbar.tsx`,
      `brain-camera-controls.tsx`, `brain-legend.tsx`, `brain-ask-menu.tsx`, `brain-canvas.tsx`. Depende de: 7.1 (mesmo arquivo da barra). Confere-se por: teste de componente com
      foco pelo teclado; o que o leitor de tela anuncia fica para o roteiro da 7.20. Tamanho: P.
    - **7.3 Régua de desempenho do desenho.** O que entrega: o gerador das três cenas sintéticas e o roteiro de medida no repositório, a trava de operações de desenho por quadro na CI e
      a **linha de base refeita** no código de hoje (depois da DD-PBI-10), com a resposta da janela durante a convergência do layout, que a B3D-5 não mediu. Onde:
      `desktop/ui/src/features/project/tests/support/` e `tests/components/brain/render/` (teste novo), um roteiro em `desktop/ui/scripts/` (pasta nova), números no `BRAIN_3D.md`, seção 8.5.
      Não muda código de produto. Depende de: nada. Confere-se por: a trava na CI; os números **só se provam no aplicativo**. Tamanho: M.
  - **Trilha B, o que a tela ainda não recebe do motor** (as quatro mexem em `ProtocolMethods.cs`, `MethodRoles`, `EngineeringRequestHandler.cs`, `protocol.rs`, `engine-client.ts` e
    `shared/schema/engineering.ts`: **uma de cada vez, na ordem**):
    - **7.4 Saúde pelo protocolo.** O que entrega: método de leitura (`engineering.knowledge.health`) com composição (módulos, arquivos, linguagens, linguagens sem extrator),
      fronteiras (violações com a regra, ciclos), o topo da ordem de atenção com os sinais e o texto da regra, cobertura de conhecimento (regras aprovadas, âncoras `stale`), revisão do
      grafo e estado do índice e das camadas. Sobre `CompositionAsync`, `BoundariesAsync`, `AttentionAsync` e `RevisionAsync`, os mesmos de `spock_brain_overview`, `spock_brain_critical`
      e `spock_brain_revision`. Começa pela medida das duas leituras de violação. Onde: `runtime/Mariliz.Application/Engineering` e `Protocol`, host, `shared/schema`, fixtures em
      `contracts/`. Depende de: nada. Confere-se por: teste de contrato dos dois lados, fixture, tempo e tamanho medidos no Spock e publicados. Tamanho: M.
    - **7.5 Qualidade por nó.** O que entrega: método próprio (`engineering.knowledge.quality`), por projeto (módulos) e por módulo aberto (arquivos): faixa de atenção, sinais (ciclo,
      violação com o código da regra, sem teste direto, tamanho, complexidade, churn) e pontos cegos. Método separado do `graph` para o mapa abrir sem esperar por ele. Onde: os mesmos
      arquivos da 7.4. Depende de: 7.4. Confere-se por: contrato, fixture e o p95 abaixo de 1 s em 10.000 arquivos. Tamanho: M.
    - **7.6 Caminho e sentido de saída.** O que entrega: método do protocolo sobre `BetweenAsync` (menor caminho, caminhos curtos e a classe do elo mais fraco; "sem caminho conhecido" com
      pontos cegos) e `direction` no `engineering.knowledge.reach`, com o comportamento de hoje valendo sem o campo (teste de regressão). Onde: os mesmos arquivos. Depende de: 7.5.
      Confere-se por: contrato e fixture. Tamanho: P a M.
    - **7.7 Série de arquitetura por revisão (condicionada, DD-PBI-20).** O que entrega: um registro de números por revisão do grafo (pares de módulos ligados, ciclos, violações,
      arquivos, arestas), gravado a partir da entrega, com a retenção da linha do tempo, e a leitura pelo protocolo. **Começa por um levantamento** de quanto dá para reconstruir de
      `edge_events`; a expectativa é pouco, porque o evento guarda a chave do destino e não o arquivo resolvido. Onde: `intelligence/knowledge/` (esquema do índice sobe), cliente C#,
      protocolo. Depende de: 7.6 e da decisão. Confere-se por: gabarito em fixtures de revisões, contrato, custo no sync publicado. Tamanho: M.
  - **Trilha C, painel de saúde** (arquivos próprios; a área em que ele entra é a DD-PBI-18):
    - **7.8 Painel de saúde, primeira entrega.** O que entrega: a porta de entrada com os cartões Componentes, Saúde arquitetural, Componentes críticos, Cobertura de conhecimento e
      Última atualização, cada um com valor, motivo e a lista que o explica (a lista é a forma acessível: o painel não tem desenho); de cada item, "Ver no mapa". Estados de carregamento
      por camada e "resultado parcial" escritos. Em uma coluna na janela estreita. Onde: pasta nova em `components/` (`health/`), `domain/`, `hooks/`, `service/project-api.ts`.
      Depende de: 7.4 e DD-PBI-18. Confere-se por: teste de componente com axe sobre a fixture do contrato; um teste prova que abrir o painel não importa o desenho nem roda layout;
      **só no aplicativo:** a leitura por uma pessoa. Tamanho: M.
    - **7.9 Dívida e riscos.** O que entrega: a área de dívida em linguagem de tarefa ("este módulo é usado por 14 e não tem teste direto"): itens por módulo, as ligações que formam
      ciclo ou violam camada, o que depende do componente, e a ordem por redução de violações e de ciclos; mais os cartões Dependências (internas; externas "Sem dado") e, quando o projeto
      tem par, Modernização (contagem por estado, com o caminho para Paridade). Onde: `components/health/`, `domain/`. Depende de: 7.5 e 7.8. Confere-se por: teste de componente com
      axe; teste de domínio da ordenação. Tamanho: M.
  - **Trilha D, lentes do mapa** (todas mexem em `brain-workspace.tsx`, `brain-toolbar.tsx`, `brain-scene.ts`, `brain-legend.tsx` e `render/`: **uma de cada vez, na ordem**, e depois da trilha A):
    - **7.10 Lentes como conceito.** O que entrega: a porta `BrainLens` (cor e marca, marcador da lista, colunas da tabela, legenda) e o seletor de lente, com a lente Estrutura
      reproduzindo exatamente a pintura de hoje; o teste que reprova lente sem as quatro saídas e o que prova que trocar de lente não chama o layout. Nenhuma mudança visível além do
      seletor. Onde: `domain/brain/` (arquivo novo de lentes), `brain-scene.ts`, `render/canvas-draw-nodes.ts`, `brain-outline.tsx`, `brain-table.ts`, `brain-legend.tsx`. Depende de:
      7.2 e 7.3. Confere-se por: testes de domínio e de componente, a trava de operações da 7.3 sem mudança. Tamanho: M.
    - **7.11 Lente Qualidade.** O que entrega: faixa de atenção e marcas próprias para violação, ciclo e sem teste (forma ou ícone e rótulo, nunca só cor), legenda da lente, colunas de
      faixa e sinais na tabela, marcador na lista, filtro "só com problema" e, no painel do item, os sinais com o texto da regra. Onde: os da trilha, mais `hooks/` e `service/brain-api.ts`.
      Depende de: 7.5 e 7.10. Confere-se por: teste de componente com axe, contraste medido das cores novas nos dois temas, tabela da régua no PR; **só no aplicativo:** se o desenho
      continua legível no teto com as marcas. Tamanho: M.
    - **7.12 Lente Impacto e caminho.** O que entrega: com um arquivo escolhido, o alcance pintado por distância a partir do `reach` do motor (não da busca feita na tela), com a faixa
      de força, o que está em módulo fechado somado no módulo, testes a rodar e pontos cegos sempre visíveis; com dois itens escolhidos, o menor caminho e a classe do elo mais fraco;
      "o que este arquivo usa" no painel. Lista e tabela com distância e força. Onde: os da trilha, mais `brain-impact.tsx`, `domain/brain/brain-reach.ts`. Depende de: 7.6 e 7.11.
      Confere-se por: teste de componente com axe, régua no PR. Tamanho: M.
    - **7.13 Trilha de níveis e densidade.** O que entrega: o caminho sempre visível (sistema, módulo, arquivo), "subir um nível", `Enter` entra e `Esc` sobe quando não há escolha, e
      "mostrar mais" explícito no lugar de só recolher sozinho. Feita **sobre a visão que o teste escolher**. Onde: os da trilha, mais a pasta da visão macro. Depende de: 7.12 e 7.17.
      Confere-se por: teste de teclado e axe. Tamanho: P a M.
  - **Trilha E, teste de uso e visão macro:**
    - **7.14 Mapa hierárquico, protótipo.** O que entrega: vista nova do mesmo `BrainGraph`, blocos proporcionais ao tamanho (arquivos por módulo, depois caracteres por arquivo), cor
      pela faixa de atenção com padrão e ícone, clique mostra o item no painel; a tabela ordenada por tamanho é a forma acessível. Algoritmo próprio de divisão em blocos, sem dependência
      nova (DD-PBI-21). Marcada "em avaliação". Onde: pasta nova `components/brain/treemap/`, `domain/brain/` (arquivo novo); só o registro da vista toca `brain-toolbar.tsx` e
      `brain-workspace.tsx`. Depende de: 7.5 (a cor) e 7.3. Confere-se por: teste de domínio da divisão (áreas somam o todo, ordem estável), axe, régua. Tamanho: M.
    - **7.15 Matriz de dependências, protótipo.** O que entrega: vista nova, módulos nas linhas e nas colunas, a célula com a contagem de relações, ciclo e violação marcados por forma e
      texto, ordem que aproxima quem se liga; uma tabela de verdade (cabeçalhos de linha e de coluna, navegável por teclado) até um tamanho declarado, e desenho acima dele. Usa as
      ligações entre módulos que o `graph` já devolve e os ciclos da 7.4. Marcada "em avaliação". Onde: pasta nova `components/brain/matrix/`, `domain/brain/` (arquivo novo); só o
      registro da vista toca a barra. Depende de: 7.4 e 7.3. Confere-se por: teste de domínio, axe, régua com 200 módulos. Tamanho: M.
    - **7.16 Teste de uso com roteiro.** **Precisa de pessoas** (DD-PBI-22). O roteiro, as medidas e a regra de decisão estão no item "Teste de uso", abaixo, e são fixados antes da
      primeira sessão. Entrega o registro das sessões, sem nome de participante e sem tela de projeto privado, e a recomendação. Depende de: 7.8, 7.11, 7.14 e 7.15. Tamanho: M, de pessoa.
    - **7.17 Visão macro consolidada.** O que entrega: a visão que o teste escolher vira a padrão do nível macro, recebe o mapa de calor de dívida do documento 7, seção 5, e as lentes;
      a que perder sai ou fica como alternativa, por decisão do dono (DD-PBI-24); o grafo de força fica para a vizinhança de um item. Registro da decisão no `BRAIN_3D.md`, seção 9.
      Depende de: 7.16 e DD-PBI-24. Confere-se por: testes de componente, axe, régua. Tamanho: M.
  - **Trilha F, comparação:**
    - **7.18 Comparação visual de legado e moderno (condicionada, DD-PBI-23).** O que entrega: duas colunas com navegação sincronizada, o estado de paridade marcado no arquivo do ponto
      de entrada e somado no módulo (faixa de cor, ícone e rótulo), ligação fina só do item escolhido, contagem por estado sempre visível, filtros por estado, e a tabela da 5.9 como
      visão padrão e forma acessível; aprovar ou recusar a correspondência pelo `modernization.parity.declare` que já existe. **Começa pelo contrato:** campo `file` explícito na
      capacidade (hoje só dentro do `id`), versionado. Pode virar duas entregas (contrato e leitura dos dois grafos; tela). Onde: `components/parity/`, `domain/parity.ts`,
      `intelligence/knowledge/parity/`, `shared/schema/parity.ts`. Depende de: 7.10, da segunda entrega da 5.11 (mesma pasta e o estado "validado") e, pela recomendação, da 5.14.
      Confere-se por: contrato, teste de componente com axe sobre o par sintético, régua com as duas colunas; **só no aplicativo e com o par:** se a leitura serve. Tamanho: G.
  - **Fechamento:**
    - **7.19 Evolução com séries de arquitetura (condicionada à 7.7).** A vista Evolução e o cartão do painel ganham acoplamento, ciclos e violações por revisão, com a tabela ao lado
      do gráfico e o aviso de desde quando a série existe. Onde: `brain-evolution.tsx`, `domain/brain/brain-series.ts`, `components/health/`. Depende de: 7.7 e 7.9. Tamanho: P a M.
    - **7.20 Aceite da fase.** **Precisa de uma pessoa.** A régua no aplicativo com projeto real, no teto, em cada lente e em cada visão; contraste medido nos dois temas e zero violação
      no axe em todas as vistas; o roteiro de leitor de tela (`docs/acessibilidade/ROTEIRO-LEITOR-DE-TELA.md` ganha a parte do mapa, do painel e das lentes) passado com Narrador ou NVDA
      e com o alto contraste do Windows; a pergunta "onde está o maior risco e por quê?" refeita na versão final se a visão mudou depois do teste. Depende de: tudo o que foi feito.
- **O que pode começar já (acessibilidade e medida do mapa atual, conferido no código):**
  - A violação não tem equivalente fora do desenho: `marker` em `brain-outline.tsx` e `BrainRowStatus` em `brain-table.ts` só conhecem "desatualizado" e "com lacuna", e não há
    filtro "só com violação". A nota da DD-PBI-10 diz que cada ação do desenho tem equivalente na lista e na tabela; para este estado, não tem (7.1).
  - A tabela escreve hífen onde não há dado (`brain-table.tsx`, três colunas); a regra do projeto é "Sem dado" (7.1).
  - A vista Evolução é a única do mapa sem o teste de acessibilidade automático (`brain-evolution.test.tsx`) (7.2).
  - Dicas só no atributo `title`, que o foco do teclado não mostra, em quatro componentes do mapa (7.2).
  - A lista de atalhos do palco diz "duplo clique vai até o item" e o duplo clique também abre o módulo (7.2).
  - A régua de desempenho não está no repositório e a referência é anterior às marcas e ao piso de opacidade da DD-PBI-10 (7.3).
  - **Não se corrige por código, é de pessoa:** nada do mapa foi conferido com leitor de tela nem com o alto contraste do sistema, e o desenho depois da DD-PBI-10 não foi visto
    no aplicativo (7.20; o roteiro pode ser escrito junto com a 7.2).
  - **Fica como está, de propósito:** o que o filtro esconde e o que o período esmaece continuam abaixo de 3:1 (estado inativo, dito em texto) e os alvos menores que 24 px do desenho
    valem a exceção da alternativa equivalente, como registrado no `BRAIN_3D.md`, seção 8.9.
- **Teste de uso (7.16): roteiro proposto, o que se mede e onde ele trava a ordem:**
  - **Quem e onde.** De 3 a 5 pessoas, ao menos 2 que nunca viram o código do projeto do teste (a "pessoa nova" do aceite). O projeto é o repositório do próprio Spock (público, cerca
    de 5.700 fontes), para nenhuma tela de projeto privado entrar no registro. Com uma pessoa só, a sessão vale como piloto e a decisão sai registrada como indicação de uma pessoa.
  - **Desenho.** Cada pessoa usa as três visões (grafo de força, mapa hierárquico, matriz), em ordem rodada entre as pessoas, com um conjunto de perguntas equivalente e diferente em
    cada visão, para ninguém responder de memória. O gabarito de cada pergunta é a resposta do próprio motor (`attention`, `boundaries`, `reach`), fixado antes da sessão.
  - **Tarefas.** T1, o aceite: "onde está o maior risco e por quê?", começando do painel de saúde (certo é um dos três primeiros da ordem de atenção com ao menos um dos sinais
    dele). T2: "quais módulos formam um ciclo?". T3: "de quem o módulo X mais depende, e quem mais depende dele?". T4: "o que pode quebrar se o arquivo Y mudar, e que testes rodar?"
    (vizinhança, onde a hipótese é o grafo de força servir melhor). T5: "do módulo M, chegue ao arquivo com violação e diga a regra" (macro para micro). T6: uma pessoa refaz a T1 só
    com o teclado.
  - **O que se mede, por tarefa e por visão:** tempo até a resposta certa (teto de 3 minutos), acerto contra o gabarito, caminhos errados antes de acertar, se precisou de ajuda, a
    facilidade dita pela pessoa numa escala de 1 a 7, e no fim a ordem de preferência com o motivo em palavras. Nenhuma nota única somando as medidas.
  - **Regra de decisão, fixada antes:** uma visão vira a padrão do nível macro se tiver o maior acerto e a mediana de tempo ao menos 20% menor que a do grafo de força em 3 das 4
    tarefas macro (T1, T2, T3, T5); se nenhuma alcançar, o grafo de força continua padrão e os protótipos ficam como alternativa ou saem. O aceite do documento 7 (T1 em menos de um
    minuto) é lido à parte. Com 3 a 5 pessoas o resultado é indicação, não estatística, e o registro diz isso.
  - **Onde trava.** Esperam o teste: 7.17 (visão macro e mapa de calor), 7.13 (trilha de níveis, feita sobre a visão escolhida) e 7.20. **Não esperam:** trilhas A, B e C, as lentes
    7.10 a 7.12 (valem para qualquer visão) e a 7.18. O roteiro pode ser escrito e aprovado pelo dono já, em paralelo com a onda 1.
- **O que depende de entrega que ainda não fechou, e o que não depende:**
  - **5.12 (plano por fatias):** nada da fase 7 depende dela nem mexe nos arquivos dela (`components/modernization/`).
  - **Segunda entrega da 5.11 (tela do comportamento observado):** só a 7.18 espera, porque mexe em `components/parity/` e porque o estado "validado" só existe com ela.
  - **5.14 (medição no par real, de pessoa):** só a 7.18, pela recomendação da DD-PBI-23: pintar dois mapas com um casamento que ainda não foi medido contra a revisão humana é
    desenhar em cima de dado que pode mudar.
  - **6.12, 6.13 e 4.11:** nenhuma dependência.
  - **Não dependem de nada aberto:** 7.1 a 7.17 e 7.19. As fases 4 e 6 já entregaram ao motor tudo o que as lentes de qualidade e de impacto precisam; falta o caminho até a tela (trilha B).
- **Ordem:** onda 1, em paralelo: 7.1 (trilha A), 7.3 (trilha A, só arquivos novos) e 7.4 (trilha B), mais o roteiro do teste de uso, que é documento. Onda 2: 7.2 (depois da 7.1),
  7.5 (depois da 7.4), 7.8 (depois da 7.4 e da DD-PBI-18) e 7.15 (depois da 7.4 e da 7.3). Onda 3: 7.10 (depois da 7.2 e da 7.3), 7.6 (depois da 7.5), 7.9 (depois da 7.5 e da 7.8) e
  7.14 (depois da 7.5). Onda 4: 7.11 (depois da 7.10) e, se a DD-PBI-20 aprovar, 7.7 (depois da 7.6). **Antes da onda 5, o teste de uso (7.16) e a DD-PBI-24.** Onda 5: 7.12 (depois da
  7.11 e da 7.6) e 7.17. Onda 6: 7.13 (depois da 7.12 e da 7.17), 7.19 (depois da 7.7 e da 7.9) e, condicionada, 7.18. Por último a 7.20. As trilhas B e D serializam a si mesmas e
  ditam o calendário. Conflito esperado: no registro de vista em `brain-toolbar.tsx` e `brain-workspace.tsx` (7.14, 7.15 e 7.17 contra a trilha D, poucas linhas cada), em
  `service/project-api.ts` e `shared/schema` entre as trilhas B e C, e em docs; quem entra depois traz a `master`.
- **Cuidados:** o risco principal é o desenho no teto (por isso a régua vem antes de qualquer lente e cada entrega de desenho publica o antes e o depois); o segundo é o escopo de
  design (protótipo mínimo até o teste, acabamento só na visão escolhida, nenhuma visão nova sem a forma em tabela); dois números diferentes para "violação" em duas telas destroem a
  confiança no painel (a 7.4 mede antes de mostrar); a série de arquitetura começa vazia e a tela precisa dizer desde quando existe; a comparação visual em cima de um casamento
  abaixo dos pisos pode parecer mais certa do que é (cada marca leva a classe de evidência e o estado "não validado" quando for o caso); três trilhas tocam a pasta do mapa, e o
  checkout principal é compartilhado: cada entrega em worktree e PR próprios.
- **Fora da fase, declarado:** nível símbolo no mapa; busca em linguagem natural que vira foco; dependências externas desatualizadas ou vulneráveis (ponto cego do motor); esforço
  estimado na ordenação da dívida; histórico de revisões por nó; série de arquitetura anterior ao dia em que a 7.7 for ligada; desenho em 3D ou WebGL; tela para celular (a
  responsividade é a janela estreita do aplicativo); aprovar, renomear ou agrupar capacidades; validação em projeto real grande e no aplicativo instalado (fase 8).
- **Estado (2026-12-24):** divisão 7.1 a 7.20 **proposta, espera a aprovação do dono.** Nada começou e nenhum código de produto mudou. Decisões novas: DD-PBI-18 (onde fica o painel
  de saúde), DD-PBI-19 (nível símbolo), DD-PBI-20 (série de arquitetura por revisão), DD-PBI-21 (dependência nova para as visões), DD-PBI-22 (participantes e regra do teste de uso),
  DD-PBI-23 (comparação visual agora ou depois da 5.14) e DD-PBI-24 (destino das visões depois do teste), ver a tabela.

## Fase 8: Validação e produção

- **Objetivo:** provar precisão, desempenho, escala, segurança e qualidade em projetos reais antes de chamar de pronto.
- **Escopo:** rodada no aplicativo instalado com projeto real; 10.000 arquivos densos; segurança (nenhum conteúdo de arquivo ou
  segredo em respostas, política por vínculo); licenças e SBOM das dependências novas; migração de índices existentes; métricas de
  qualidade do conhecimento (documento 4, seção 8) no painel e na CI; documentação de limites.
- **Dependências:** fases 3 a 7.
- **Aceite:** metas do documento 4 atingidas ou justificadas; auditoria de licenças verde; rodada real registrada.
- **Riscos:** o que só aparece em projeto real; reconstrução de índices em máquinas lentas.
- **Complexidade:** G. **Benefício:** confiança para publicar.

## Decisões que esperam o dono (numeração própria desta frente)

| Id | Decisão | Recomendação |
| --- | --- | --- |
| Id | Decisão | Recomendação | Situação |
| --- | --- | --- | --- |
| DD-PBI-1 | Fonte de verdade do grafo | SQLite do Brain, sem banco de grafos no produto | **Decidida (2026-12-20):** SQLite do Brain |
| DD-PBI-2 | Extrator | tree-sitter próprio, camada semântica opcional, Graphify só como oráculo da fase 2 | **Decidida (2026-12-20), revista pela fase 2:** extrator em camadas que mantém o atual e fecha as lacunas baratas (Dart, alias de TypeScript fora de `src`, membros herdados em C#); tree-sitter só onde houver ganho medido; semântica opcional depois; Graphify fica só como oráculo |
| DD-PBI-3 | Dependências nativas novas (gramáticas) | aceitar sob inventário de licenças e teto de pacotes, ou baixar sob demanda como no PB-8 | **Decidida (2026-12-20):** nenhuma na fase 3; uma futura entra sob inventário de licenças e teto de pacotes |
| DD-PBI-4 | Linha do tempo do grafo | guardar só diferenças de arestas com retenção limitada | **Decidida (2026-12-20):** só diferenças de arestas em `edge_events`, últimas 200 revisões com resumo mensal depois delas |
| DD-PBI-5 | Camada semântica para C# (Roslyn ou SCIP) | medir na fase 2; opcional, nunca pré-requisito | Medida (Roslyn: ~70 s e SDK no projeto medido; SCIP não medido); fica opcional e fora da fase 3 |
| DD-PBI-6 | Limiares de aceite da fase 2 | os propostos acima, ajustáveis | **Decidida (2026-12-20):** os propostos, sem ajuste |
| DD-PBI-7 | Neo4j | adaptador opcional, só com caso medido e compliance de licença | Aberta; não bloqueia a fase 3 |
| DD-PBI-8 | Ordem das fases 5 e 7 | paridade antes da experiência visual de comparação | **Decidida (2026-12-23):** paridade antes, com a aprovação da divisão da fase 5 (#958) |
| DD-PBI-9 | Projetos para o gabarito e a prova da fase 2 e 5 | um serviço .NET real e um par legado e moderno, escolhidos pelo dono | **Decidida (2026-12-19):** serviço .NET, frontend legado Dart e frontend moderno TypeScript |
| DD-PBI-10 | Correções de acessibilidade do mapa atual | fazer já, independentes do resto | **Feita** (#907) |
| DD-PBI-11 | Comunidades: algoritmo próprio em Python puro ou Leiden nativo (`igraph`, dependência nativa nova) | medir na 4.11; até lá vale a partição por módulos da 3.8 e as demais entregas da fase 4 não dependem disso | Aberta; não bloqueia a fase 4 |
| DD-PBI-12 | Engenharia reversa (6.13): antes ou depois da fase 5 | depois: sem pontos de entrada e capacidades, que a fase 5 extrai, o fluxo só repete o que as 6.3 e 6.5 já devolvem | Aberta; não bloqueia a onda 1 da fase 6 |
| DD-PBI-13 | Algum juiz pode reprovar por impacto ("dependente sem teste", ponto cego) | não: informa, com o texto da regra, como o `DependencyImpact` desde a 4.7; reprovar pede gabarito de defeito que a frente não tem | Aberta; não bloqueia a fase 6 |
| DD-PBI-14 | Fecho de um ponto de entrada: por arquivo (o grafo de hoje) ou por chamada (pede a camada semântica da DD-PBI-5) | por arquivo, medido na 5.4 no Spock e no par; por chamada só se o fecho por arquivo não separar as capacidades | **Decidida (2026-12-24):** fecho por arquivo, o grafo de hoje. Fecho por chamada e seguir o nome importado pelo arquivo de reexportação **não** são construídos agora. A decisão foi tomada sabendo o que as medidas mostraram: o fecho por arquivo não separa as capacidades no Spock nem em nenhum dos dois lados do par (legado: 0 de 11 com parte própria e núcleo de 100% do fecho mediano; moderno: 4 de 35 e 84%). Volta à mesa se o gabarito da 5.7 ou o par mostrarem que o contrato (rota e chamadas externas) não basta para casar as telas (item "DD-PBI-14 decidida" da fase 5) |
| DD-PBI-15 | Regras de negócio candidatas extraídas do código (5.16) | não nesta fase: sem árvore sintática a posição de cada condição vira ruído; o estado "regra não identificada" usa as regras aprovadas do Registro | Aberta; não bloqueia a fase 5 |
| DD-PBI-16 | Como observar comportamento num par de tecnologias diferentes (o teste do legado não roda no moderno) | cenário de caixa-preta, de navegador ou de API, no molde da avaliação do sistema; sem ele o melhor estado é "implementado, não validado" | **Decidida (2026-12-24):** cenário de caixa-preta, de navegador ou de API, no molde da avaliação do sistema, executado no legado e no moderno; o teste do legado não é portado. Enquanto a capacidade não tiver cenário verde nos dois lados, o melhor estado dela é "implementado, não validado", e o relatório diz. O mecanismo sai do levantamento que abre a 5.11 |
| DD-PBI-17 | Nomes na tela: "Capacidades" e "lacuna" já têm outro sentido no produto | "Funcionalidades" para capacidade e "Paridade" para o GAP | **Decidida (2026-12-24):** na tela, "Funcionalidades" para capacidade e "Paridade" para o GAP; "Capacidades" e "lacuna" seguem com o sentido que já têm no produto. No código, `Capability` e `ParityState` |
| DD-PBI-18 | Onde fica o painel de saúde, a porta de entrada da experiência 2.0 | em Arquitetura, como área padrão "Saúde" (antes de "Avaliação do agente"), com "Dívida e riscos" ao lado: é onde já estão a "Análise do Spock", o plano de modernização e a Paridade, e evita duas telas contando violação; o mapa segue em Conhecimento e cada item do painel leva a ele. Alternativa: refazer a "Visão geral" de Conhecimento, que hoje fala de índice e curadoria | Aberta; **bloqueia a 7.8** (e a 7.9, que vem depois dela); não bloqueia a onda 1 |
| DD-PBI-19 | Nível símbolo no mapa (documento 7, seção 4) | não nesta fase: o motor não lista os símbolos de um arquivo, e o nó `symbol` só existe para tipos de C#, Java e Kotlin, sem linha; os níveis ficam sistema, módulo e arquivo | Aberta; não bloqueia nenhuma entrega |
| DD-PBI-20 | Gravar um registro de números de arquitetura por revisão do grafo (acoplamento, ciclos, violações), o que reabre a DD-B3D-11 | sim, só números, a partir da entrega, com a retenção da linha do tempo (200 revisões e resumo mensal) e apagado junto com o índice; sem isso o cartão "Evolução" e a linha do tempo de arquitetura do documento 7 não têm de onde sair | Aberta; **bloqueia a 7.7 e a 7.19**; não bloqueia o resto |
| DD-PBI-21 | Dependência nova para o mapa hierárquico e a matriz | nenhuma: algoritmo próprio de divisão em blocos e desenho no canvas que já existe; uma biblioteca só entra se o próprio não couber no orçamento de desenho, sob inventário de licenças | Aberta; não bloqueia (a 7.14 e a 7.15 seguem a recomendação) |
| DD-PBI-22 | Teste de uso: quem participa, em que projeto e com que regra de decisão | de 3 a 5 pessoas, ao menos 2 que nunca viram o código, no repositório do próprio Spock, com a regra fixada antes (maior acerto e mediana de tempo 20% menor que a do grafo de força em 3 das 4 tarefas macro); com uma pessoa só, vale como piloto | Aberta; **bloqueia a 7.16** e, por ela, a 7.17, a 7.13 e a 7.20; não bloqueia as ondas 1 a 4 |
| DD-PBI-23 | Comparação visual de legado e moderno (7.18): agora ou depois da 5.14 | depois: no par real o casamento fica abaixo dos pisos e a concordância com a revisão humana ainda não foi medida; até lá a tabela da 5.9 é a comparação, e a 7.18 marca só o arquivo do ponto de entrada, porque o fecho por arquivo não separa as capacidades | Aberta; **bloqueia a 7.18**; não bloqueia o resto |
| DD-PBI-24 | O que acontece com cada visão depois do teste de uso (grafo de força, mapa hierárquico, matriz) | decidir com o resultado na mão: a que ganhar vira padrão do nível macro, o grafo de força fica para a vizinhança de um item e nunca sai sozinho, e a que perder sai se ninguém a preferiu | Aberta, só se decide depois da 7.16; **bloqueia a 7.17** |

## Riscos transversais

- Cada extrator é um compromisso de manutenção; uma linguagem por vez.
- Dependência nativa aumenta peso, superfície de licenças e matriz de plataformas (Windows, Linux, macOS).
- A frente de paridade é a mais valiosa e a mais incerta; ela só começa depois que o modelo e o impacto estiverem provados.
- O checkout principal é compartilhado com outras sessões: cada fase em worktree e PR próprios, como no arranjo do Project Brain.

## Fase 6, entrega 6.5: intenção `architecture` com mapa (feita)

A intenção `architecture` do `ContextEngine` deixou de ser só identidade, pilhas e referências e passou a trazer o mapa de módulos do índice. Sai também pelo MCP
(`spock_context_bootstrap`, contrato versão 2, só acrescenta valores aos enums `intent` e `section`; os pedidos antigos seguem com o mesmo resultado, com teste de regressão).

- **Fonte:** `ContextSources.Map` (`ProjectStructureMap`), montada em `EngineComposition.ContextSources`; o motor chama só `BoundariesAsync`, o mesmo caminho do painel do mapa
  e de `spock_architecture_state`. Não há segundo cálculo.
- **Seções novas**, nesta ordem: `map` (resumo: revisão do grafo, módulos, ligações, corte do motor e o glossário das classes de confiança), `blindspots`, `cycles`,
  `modules` (os 25 maiores) e `boundaries` (as 20 ligações mais fortes, com a classe de cada uma e uma ligação de exemplo com arquivo e linha). Tetos fixos
  (25 módulos, 20 ligações, 5 ciclos, 8 pontos cegos) e o que ficou de fora vira limitação declarada. Nenhum número parece probabilidade: só contagens e a classe
  (`extracted`, `inferred`, `declared`, `ambiguous`, `broken`).
- **Orçamento:** o padrão da intenção subiu de 1.500 para 4.000 tokens (o mesmo de `delivery`). `Fit()` não mudou: o corte continua estrito por prioridade
  (pilhas, versões e avisos antes do mapa, o mapa antes das referências da Organização); tornar o corte menos binário é a 6.6.
- **Estados, nunca lacuna calada:** projeto sem índice devolve a limitação "o índice ainda não foi montado" e não consulta o motor; mapa fora do ar, sem resposta dentro
  de 20 s ou fora do contrato vira aviso visível e o pacote não é guardado no cache; índice sem grafo de módulos diz isso. Arquivos citados passam pelas regras de conhecimento
  (`KnowledgeSources.EvaluatePaths`); o que a regra esconde não aparece nem como exemplo.
- **Frescor:** a classificação é `calculated`; o índice é `Stale` com atualização pendente ou mais de 24 h e a hora vem do último refresh.
- **Guia e Harness:** `McpToolGuide` volta a citar `architecture`; os componentes `mariliz.ide.claude-bootstrap`, `mariliz.ide.codex-bootstrap` e `mariliz.ide.cursor-rule`
  subiram para 0.1.3, então cada projeto configurado recebe a atualização proposta. O ADR 0016 registra que a decisão de 2026-12-12 (deixar `architecture` fora do MCP) foi superada.
- **Tela:** rótulos das seções novas em `context-labels.ts`.

**Medida (amostra sintética de 3 projetos .NET, Python real, sem perfil, então a maior parte dos itens é a referência da Organização):** 2.730 tokens de 4.000,
10.220 caracteres, 83 itens, 204 ms a frio e 137 ms a quente. É amostra pequena; a medida num projeto real maior fica registrada no PR.

**Follow-ups declarados (nada disso foi feito de propósito):**

- **Seção de atenção:** depende do cliente `AttentionAsync` da 6.1, que não estava mergeado na `master` quando esta entrega foi fechada. Quando a 6.1 mergear, a seção entra
  usando o cliente dela, sem criar outro.
- **`reach` não é usado:** a intenção `architecture` não tem sementes (arquivo ou símbolo); `ReachAsync` entra quando houver foco de arquitetura.
- **Cobertura por pasta ou feature (`Under`)** fica de fora; o mapa sai no modo `modules`.
- **`Compose` síncrono** (sem foco nem pergunta) não consulta o mapa: só `ComposeAsync` o faz. A CLI e o `LocalEngine` passam a subir o Python nesta intenção.
