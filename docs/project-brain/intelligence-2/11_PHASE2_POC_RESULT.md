# 11. Fase 2: resultado da prova de conceito

> Data: 2026-12-20. Medição, não decisão: **o que fazer com estes números é do dono** (DD-PBI-6). Os projetos medidos são
> chamados aqui pelo papel (serviço .NET, frontend moderno, frontend legado); os nomes e os dados deles ficam fora do
> repositório. Scripts em [`intelligence/evaluations/poc/`](../../../intelligence/evaluations/poc/README.md).

## 1. O que foi medido e como

| Projeto | Tamanho | Oráculo (a verdade da comparação) |
| --- | --- | --- |
| Serviço .NET 9, um projeto | 420 arquivos C#, 81 mil linhas | Roslyn com análise semântica (compilou sem erro), 1.414 pares de arquivo |
| Frontend moderno, Next.js e TypeScript | 413 arquivos TS | compilador do próprio projeto (`resolveModuleName`), 1.004 arestas |
| Frontend legado, Flutter e Dart | 636 arquivos `.dart` em `lib/` | analisador de Dart lendo as diretivas, 2.157 arestas |

Os oráculos dão precisão e recall em escala **sem rotular à mão**. Duas ressalvas que valem para tudo abaixo: o oráculo C#
conta referência a membro (um superconjunto do que o extrator procura, que é o nome de tipo), então o recall é medido contra
uma régua mais dura; e o oráculo de Dart lê só diretivas (`import`, `export`, `part`), logo mede extração de importação, não de
uso. Os repositórios foram lidos por `git archive` ou clonados em pasta temporária, nada foi escrito neles.

Cada medida é de uma revisão só (o HEAD no momento da medição), lida dos objetos do git, como na fase 1.

## 2. Linha de base: o extrator atual

| Projeto | Recall | Precisão | Observação |
| --- | --- | --- | --- |
| Serviço .NET | **0,859** | 1,0 | 199 pares perdidos, ver 2.1 |
| Frontend moderno | **0,941** | 1,0 | 59 perdidos, todos em `tests/`, ver 2.2 |
| Frontend legado | **0** | Sem dado | Dart não está entre as linguagens mapeadas: 0 arestas em 667 arquivos |

**2.1 Serviço .NET.** Dos 199 perdidos, 174 não têm o nome de nenhum tipo do destino no arquivo de origem: o uso é de membro
herdado de classe base, de método de extensão ou de classe estática; 17 têm o nome fora da lista de herança (um enum numa
configuração); 8 estão em listas de herança com base genérica. Nome de tipo não alcança esses casos, só resolução de símbolo
alcança.

**2.2 Frontend moderno.** O alias `@/` é resolvido contra a pasta `src` mais próxima **acima do arquivo que importa**
(`structure.py`, `_specifier`). Um arquivo em `tests/`, ao lado de `src/`, não tem `src` acima e o import é descartado em
silêncio. É uma lacuna conhecida e barata: ler o `paths` do `tsconfig.json` resolve. *Fechada na entrega 3.3 (2026-12-20): o alias é ligado
na consulta pelo `tsconfig.json` mais próximo, ver o documento 9.*

**2.3 Defeito do medidor corrigido nesta fase.** `project_sources` decodificava com `utf-8` e deixava a marca de ordem de bytes
no começo do arquivo, o que escondia o primeiro `using` de arquivos feitos no Visual Studio. O motor remove essa marca
(`LocalProjectFiles.ReadText`), o medidor não. Com o defeito o recall C# aparecia como 0,636; o número certo é 0,859. O medidor
agora usa `utf-8-sig` e há teste.

## 3. Tree-sitter

Protótipo de extrator C# (cerca de 170 linhas de Python, `treesitter_cs.py`) com `global using`, alias, `using static`, nome
qualificado e método de extensão, contra o mesmo oráculo:

| Variante | Arestas | Recall | Precisão |
| --- | --- | --- | --- |
| Extrator atual | 899 | 0,859 | 1,0 |
| A: tipos nomeados (tree-sitter) | 1.504 | 0,873 | 0,821 |
| B: A mais ancestrais por herança do próprio arquivo | 1.673 | 0,875 | 0,739 |
| C: A mais ancestrais dos tipos que o arquivo usa | 2.247 | **0,987** | 0,621 |

Leitura: a gramática sozinha **não passa o limiar proposto** (ganho de 0,10 sem perder precisão). A variante A ganha 0,014 de recall
e perde 0,18 de precisão; a C alcança o recall mas com 38% das arestas sem confirmação, porque cruzar nome com namespace em escopo
aproximado cria homônimos. O ganho está em **resolver o símbolo**, não em trocar a regex por árvore. Tempo de parse do projeto
inteiro: 4 a 6 s em Python.

Dart: um extrator de diretivas (`dart_directives.py`, regex mínima) tem recall 1,0 e precisão 0,9995 contra o analisador. Para o
frontend legado o custo de fechar a lacuna é baixo.

**Peso e licença** (instalado, MiB): tree-sitter 0,27; C# 5,19; TypeScript 2,73; Python 0,45; Dart 1,16. Todos MIT.

## 4. Camada semântica

- **C# com Roslyn:** `dotnet build -c Release` em 47 s (restore 27 s), sem erro; a análise semântica pelo `MSBuildWorkspace` em
  cerca de 23 s para 420 arquivos. Exige SDK instalado e restore feito (acesso a rede ao feed de pacotes); sem isso o projeto
  não abre. O projeto tinha `bin/`, `obj/` e `.vs` versionados (226 arquivos), o que confirma que o medidor precisa ignorá-los.
  O pacote traz dois avisos de vulnerabilidade (NU1903, `Microsoft.Build.Tasks.Core`) a tratar antes de qualquer uso no produto.
- **TypeScript:** usar o compilador que o próprio projeto já instala custa zero de ambiente e deu o oráculo; para projeto sem
  `node_modules` não há camada semântica.
- **SCIP:** não medido.

Consequência para o limiar: a camada semântica entrega o recall por construção; o que decide é o custo e a falha de ambiente,
o que aponta para mantê-la **opcional**, com a aresta marcada como provada.

## 5. Graphify, só como oráculo e fora do produto

Apache-2.0, 7,2 MiB instalado mais as gramáticas que ele puxa (dezenas), rodou sem LLM em 31 s, 15 s e 11 s. Comparado ao oráculo
de cada projeto no nível de arquivo (direção contada):

| Projeto | Arestas de arquivo | Recall | Precisão |
| --- | --- | --- | --- |
| Serviço .NET | 2.023 | 0,868 | 0,607 |
| Frontend moderno | 1.720 | 1,000 | 0,583 |
| Frontend legado | 755 | 0,305 | 0,872 |

Não superou o extrator atual em nenhum dos três: no .NET tem recall parecido com precisão muito menor; no frontend moderno acha
tudo mas com 42% de arestas que o compilador não confirma (a causa não foi investigada: pode ser direção invertida ou
reexportação por arquivo de índice); no Dart acha 3,5% das importações. Serve como ponto de comparação, não como extrator.

## 6. Impacto transitivo

**Contra o histórico.** O repositório do serviço .NET não tem PR (73 commits, nenhum de merge), então usei commits que mexem em 2
a 30 arquivos C# como proxy de PR: 51 commits, 436 pares (arquivo semente, outro arquivo do mesmo commit). Para cada semente, que
fração dos outros arquivos do commit o grafo alcança:

| Grafo | Saltos | Recall médio | Arquivos alcançados (média) | Acerto por item |
| --- | --- | --- | --- | --- |
| Extrator atual | 1 | 0,122 | 10,1 | 0,101 |
| Extrator atual | 2 | 0,473 | 82,9 | 0,071 |
| Extrator atual | 3 | 0,684 | 225,6 | 0,037 |
| Roslyn | 1 | 0,140 | 12,5 | 0,093 |
| Roslyn | 2 | 0,598 | 123,6 | 0,056 |
| Roslyn | 3 | 0,851 | 311,9 | 0,031 |

Dois saltos quase quadruplicam o recall do extrator atual (0,12 para 0,47) com o acerto por item caindo 30%; três saltos já
devolvem mais da metade do projeto. Logo a travessia só serve **com limite de profundidade e ordenação** (distância,
centralidade), nunca como lista crua. A amostra é pequena e co-alteração não é dependência (migrações, por exemplo, mudam
junto sem se importar); é um indício, não um gabarito.

**Escala** (grafo sintético de ligação preferencial, com concentradores; a base real não tem 10 mil arquivos densos para medir):

| Nós | Arestas | Maior entrada | CTE profundidade 3 (média, máx.) | CTE profundidade 6 (média, máx.) | BFS em memória |
| --- | --- | --- | --- | --- | --- |
| 10.000 | 39.753 | 1.460 | 18 ms, 66 ms | 69 ms, 187 ms | 105 ms, 1,7 MiB |
| 10.000 | 117.094 | 4.386 | 60 ms, 177 ms | 202 ms, 538 ms | 251 ms, 2,4 MiB |
| 50.000 | 398.418 | 6.868 | 333 ms, 1.055 ms | 1.644 ms, 4.631 ms | 1.163 ms, 9,7 MiB |

A CTE recursiva do SQLite atende 10 mil arquivos densos em tempo interativo até a profundidade 6; a 50 mil arquivos só até a 3.

Algoritmos de análise em memória (networkx, em Python; o `tracemalloc` ligado infla os tempos), 10 mil nós:

| Algoritmo | 40 mil arestas | 117 mil arestas |
| --- | --- | --- |
| PageRank | 7,3 s (inclui carga do scipy) | 0,7 s |
| Componentes fortes (Tarjan) | 0,07 s | 0,09 s |
| Betweenness aproximado (k=100) | 1,1 s | 3,1 s |
| Comunidades (Louvain) | 144 s | 29 s |

O grafo sintético é acíclico, então Tarjan não encontrou ciclo: o tempo vale, o resultado não. Comunidades em Python puro não
são interativas; um Leiden nativo (igraph) **não foi medido** e é o que a fase 4 precisa medir antes de prometer o mapa de
comunidades.

## 7. O que não foi medido

PRs reais (o repositório não tem; o frontend moderno não foi usado para impacto), SCIP, Java e Kotlin (sem projeto real), Leiden
nativo, o frontend legado além das diretivas, e os arquivos Python do frontend moderno (5, sem arestas de saída).

## 8. Leitura para a decisão (proposta, não aprovada)

1. **Trocar o extrator por tree-sitter puro não paga**: o limiar de 0,10 sem perder precisão não foi atingido (seção 3). Vale
   manter o extrator atual e fechar as lacunas baratas e provadas: Dart (recall 1,0 com poucas linhas), alias de TypeScript fora
   de `src`, membros herdados em C#.
2. **A camada semântica é a que muda o patamar** (recall por construção), com custo de ambiente real (SDK, restore, 70 s no
   projeto medido) e portanto opcional, com a aresta marcada como provada.
3. **Graphify não entra** como extrator; fica como ponto de comparação.
4. **Impacto transitivo entra com profundidade 2 ou 3 e ordenação**, em CTE até 10 mil arquivos e com cálculo prévio acima disso.
5. O legado Dart é hoje **invisível** ao Brain (0 arestas): a fase 5 depende do item 1.

## 9. Entrega 3.4: lacunas de C# fechadas, medidas contra o Roslyn

Medido em 2026-12-21 no serviço .NET da seção 1 (1.810 arquivos C#, 9 projetos), com o oráculo do Roslyn lendo a solução inteira (16.992
relações de tipo entre arquivos). O oráculo tem um limite: 415 erros de compilação, 410 deles do gerador de código de expressão regular
(`[GeneratedRegex]`, que o Roslyn avulso não roda) e alguns de sintaxe mais nova que a do pacote usado. Os tipos desses arquivos podem
faltar no oráculo, o que só pode **subestimar** a precisão.

| | Antes | Depois |
|---|---|---|
| Recall | 0,8637 | 0,8794 (+0,0157) |
| Precisão | 0,9872 | 0,9874 |
| Arestas do extrator | 14.866 | 15.132 |
| Arestas a mais que o Roslyn não confirma | 190 | 190 |

Das 266 arestas novas, o Roslyn confirma todas: **229 de nome totalmente qualificado** (`Shop.Domain.Money` escrito por inteiro, sem
`using`) e **37 de método de extensão**; 0 erradas. O `global using` não rendeu nada **neste projeto**, porque ele não tem nenhum
(só usa `ImplicitUsings` e `<Using Include>` nos `.csproj` de teste); o ganho dele está provado no corpus, não aqui.

**Corpus de fixtures (C#)**, o antigo contra o novo, mesmo código novo: recall 0,7647 para 1,0; `recallWithGaps` 0,7222 para 0,9444;
precisão 0,9873 para 0,9903; 75 casos e 102 relações esperadas, 6 lacunas conhecidas restantes. No repositório do Spock na revisão
fixada, C# foi a recall e precisão 1,0 (o piso de `recallWithGaps` era 0,97).

**Custo** na sincronização do mesmo projeto (melhor de 5, máquina parada): antes 7,87 s e 106,1 MB; depois 9,12 s (+16%) e 112,4 MB (+5,9%).
Sem a extensão (só `global using` e nome qualificado): 8,43 s (+7%) e 108,6 MB (+2,3%). A extensão custa +8% de tempo e +3,5% de
tamanho para +0,22 ponto de recall, porque cada chamada num receptor tipado grava uma aresta `csx:` que quase nunca encontra provedor
(cerca de 5.600 linhas, 37 úteis). Ficou, porque a precisão é 1,0 e o desenho já está pronto para o caso em que o projeto usa muito
extensão; é a primeira candidata a sair se o custo pesar mais que o ganho.

**Regras medidas e descartadas** (simulação contra o mesmo oráculo, nenhuma entrou):

| Regra | Arestas novas | Certas | Precisão |
|---|---|---|---|
| Membro herdado, cadeia de herança (profundidade 1, 3 e 6) | 52 | 5 | 0,10 |
| Classes `partial` do mesmo tipo em outros arquivos | 296 | 87 | 0,29 |
| Extensão sem filtro (qualquer receptor) | 133 | 49 | 0,37 |
| Extensão com receptor em minúscula | 66 | 47 | 0,71 |
| Extensão sem colisão de nome | 28 | 28 | 1,0 (menos que a regra adotada) |
| Extensão com receptor de tipo declarado (a adotada) | 38 | 38 | 1,0 |

Não entraram também: `global using static` (sem os nomes dos membros chamados, nada prova quem usa); `enum` fora da lista de herança
(nenhuma amostra separável); base genérica (não reproduzida no projeto medido); `<Using Include>` do `.csproj` e `Directory.Build.props`
(fora do alcance, documentado em `knowledge/csproject.py`). Das 2.316 relações que ainda faltam, cerca de 1.750 a 1.800 não têm nome
de tipo nenhum no texto (`var`, membro herdado, cadeia de propriedades) e só a análise semântica alcança: confirma a leitura da seção 4.

**Correção à seção 8, item 1:** os membros herdados em C# **não** são uma lacuna barata. A leitura pelo texto dá precisão de 0,10.
