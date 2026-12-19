# Project Brain e Spock Intelligence

> **Data:** 2026-12-04 (estado atualizado em 2026-12-06). **Base do diagnóstico:** `master` `d6845c16` (#439). **Estado:** a proposta
> está **em implementação**: PB-1 a PB-7 têm entregas mergeadas e a PB-8 teve a PoC medida, o canal de menção entregue e o canal vetorial deixado de fora por decisão (estado de cada
> etapa na seção 6; o mapa do Brain na tela está em [BRAIN_3D.md](BRAIN_3D.md)). Nada novo entra sem decisão do dono (seção 8); o
> diagnóstico das seções 1 a 3 descreve o que havia em 2026-12-04.
>
> Resposta a dois pedidos do dono: os princípios de arquitetura e evolução do produto (identidade, independência de modelo,
> um cérebro por projeto, inteligência compartilhada) e a evolução do Project Brain (compreensão contínua, histórico de
> engenharia, indexação incremental, engenharia de contexto, recuperação híbrida, ciclo de vida do conhecimento e
> compartilhamento entre projetos). O segundo pede, antes de qualquer código, um diagnóstico das lacunas, uma proposta
> de arquitetura e um plano incremental, sem criar uma segunda infraestrutura de memória. É o que este documento entrega.
>
> Parte do estado conferido na [auditoria estratégica](../auditoria-estrategica/SPOCK_AI_ENGINEERING_STRATEGIC_AUDIT_2026-12.md)
> e do [Context Engine](../engineering-intelligence-hub/CONTEXT_ENGINE.md), e conferiu de novo no código o que sustenta cada
> lacuna (os arquivos estão citados). Nenhum teste, build, modelo ou IDE foi executado.

## 1. Veredito

O Spock já tem a maior parte de um cérebro por projeto. Falta o nome, falta o contrato e faltam cinco peças.

O que existe: um índice por projeto fora do repositório, incremental por hash, sem depender de modelo; recuperação
lexical e por símbolo com fusão; um único montador de contexto com sete intenções, proveniência, frescor e orçamento;
decisões imutáveis como memória; análise de arquitetura determinística; itens e pull requests sincronizados; o mesmo
contexto servido à tela, aos fluxos e a qualquer IDE por MCP; três provedores de modelo com troca sem perda.

O que os dois pedidos acrescentam de verdade:

1. **Ciclo de vida do conhecimento.** Hoje cada tipo de conhecimento guarda os próprios metadados, e nada marca um
   conhecimento como superado, em conflito ou invalidado.
2. **Relações.** O índice sabe o que cada arquivo diz, não o que depende de quê. Não há mapa de módulos, dependências,
   testes e chamadores.
3. **Histórico de engenharia como conhecimento.** Commits não são lidos; item, pull request, arquivo e decisão não se
   ligam; "por que isto mudou" não tem resposta.
4. **Caminho de volta.** Revisão, juízes, investigação e o agente da IDE consomem contexto e não devolvem nada. Só a
   decisão registrada por uma pessoa vira memória.
5. **Conhecimento entre projetos.** Só existe o catálogo da pasta [Organização](../organizacao/README.md), escrito à mão
   e embutido no produto. Um projeto não aprende com outro.

E há uma lacuna que nenhum dos pedidos nomeia, mas que vem antes das cinco: **o índice só é atualizado como efeito
colateral de um fluxo**. Quem usa o Spock só pela IDE consulta um índice que ninguém atualiza (seção 3.2).

O que **não** adotar ao pé da letra: banco de grafos, embeddings como base da recuperação, compartilhamento automático
e memória que o modelo grava sozinho. Os motivos estão na seção 2.

## 2. Leitura dos dois pedidos

O que cada ideia vira no Spock. "Já é" significa que o pedido descreve o que o código faz hoje.

| Ideia do pedido | Posição | Como entra |
| --- | --- | --- |
| O Spock é um ecossistema de engenharia, não um chat, IDE ou gerador | Já é | Tese da [evolução de produto §13.2](../plataforma/SPOCK_PRODUCT_EVOLUTION.md); vira o princípio 16 (seção 5) |
| Independência de modelo e de ferramenta | Já é, com pontas | Três provedores, endpoint compatível, troca automática, modo Sessão, Harness para três ambientes de IA. O modo CLI só roda leituras; faltam o resto dele (MM-1, MM-3, MM-4) e mais adaptadores (A1 do hub) |
| Um cérebro por projeto, que sobrevive à troca de modelo | Adotar | É o nome do que já existe, mais as cinco peças. O critério de troca de modelo vira teste (PB-5) |
| Camada compartilhada que conecta os cérebros | Adaptar | Por promoção explícita e aprovada, nunca por consulta de um projeto ao índice de outro (seção 4.9) |
| Todas as funcionalidades consomem e contribuem por contrato | Adotar | A leitura já é única (Context Engine). A contribuição é nova, e sempre como candidato (seção 4.8) |
| Não duplicar memória, índice, recuperação | Já é regra | Princípio 10 do produto. Há uma duplicação a desfazer (seção 3.3) |
| Compreensão além de indexação textual: relações, responsabilidades, dependências | Adotar | Mapa estrutural determinístico (seção 4.4) |
| Knowledge Graph | Adaptar | Tabelas de nós e arestas no SQLite do índice, derivadas e reconstruíveis. Sem banco de grafos e sem grafo extraído por modelo |
| Commits, pull requests, issues e decisões explicando a evolução | Adotar | Atividade lida do git local e das fontes já sincronizadas (seção 4.5) |
| Não apresentar inferência como decisão confirmada | Já é regra | Classificação `inferred` do Context Engine; passa a valer também para o que entra na memória |
| Indexação incremental com detecção de mudança | Já é, em parte | Hash por documento existe. Faltam atualização própria, propagação e arquivo inteiro (seção 4.6) |
| Reconciliação periódica | Adotar | A varredura por hash de hoje vira a reconciliação; o caminho rápido novo usa o git |
| Camada de engenharia de contexto | Já é | `ContextEngine`, com orçamento por canal, estratégia por tipo de pergunta, registro das fontes e cache por versão (seção 4.7). A estratégia foi medida num dataset em 2026-12-05 e não mostrou ganho consistente (ver "Dataset de perguntas da IDE") |
| Recuperação híbrida: semântica, lexical, metadados, relações, memória | Adaptar | Lexical, símbolo, metadado e memória existem. Entram relações e atividade. O canal semântico continua condicionado à medição (D3 da ADR-0001) |
| RAG e busca vetorial | Não construir agora | O glossário pt↔en levou o Recall@5 de 0,25 para 0,75 sem embedding em 2026-12-04 ([PoC](../auditoria-estrategica/POC_RAG_QUERY_EXPAND_2026-12.md); remedido em 2026-12-11 no repositório maior, de 0,167 para 0,667). A PB-8 mediu o vetor em 62 perguntas e, depois do canal de menção, o ganho é pequeno e não se separa do acaso, com custo grande (ver "PoC do canal vetorial"). Só volta com ganho medido sobre o lexical de então |
| Metadados de ciclo de vida por conhecimento | Adotar | Envelope único sobre o que existe (seção 4.3) |
| Nível de confiança | Adaptar | A classificação de origem mais o estado de validação. Sem nota numérica: um número sem método é estimativa apresentada como fato |
| Compartilhar padrões, soluções e boas práticas entre projetos | Adotar, fechado por padrão | Seção 4.9. Depende de decisão do dono (DD-PB-3) |
| Nunca compartilhar código, documento confidencial ou dado de cliente | Adotar como regra dura | Conferência determinística antes da promoção; dado de integração nunca é promovível |
| Substituir o modelo sem reconstruir nem perder inteligência | Já é | O índice não usa modelo. Se o canal semântico entrar, o lexical continua sendo a base e o vetor é reconstruível |
| Minimizar reindexação, tokens e contexto irrelevante | Adotar com medida | Cada etapa tem um número para comparar antes e depois (seção 6) |
| Memória que aprende sozinha | Não adotar | Decisão vigente ("memória aprendida: fora"). O que entra é candidato proposto e aprovado (DD-PB-2) |
| Nome "Project Brain" na tela | Adaptar | Fica como nome de arquitetura. Na tela continua "Conhecimento": linguagem de tarefa na frente (princípio 7) |

## 3. Diagnóstico

### 3.1 O que existe, por capacidade pedida

| Capacidade | Estado | Evidência no código | Lacuna |
| --- | --- | --- | --- |
| Memória e contexto próprios por projeto | Existe | Índice em `<dados>/projects/<id>/knowledge/index.sqlite` (`intelligence/knowledge/index.py`); decisões por projeto (`Management/DecisionMemory.cs`) | Sem visão única do que o projeto sabe |
| Compreensão do código | Parcial | Trechos por linguagem e tabela `symbols` (`knowledge/chunking.py`, `index.py`); módulo deduzido da pasta | Só declarações. Sem imports, chamadores, testes de quê |
| Arquitetura | Existe | `Analysis/DotnetArchitecture.cs` (referências entre projetos, com camadas) e `FrontendArchitecture.cs` (imports entre features), publicadas como `@analysis/` | Só .NET e React; o grafo é refeito a cada análise e não fica guardado nem consultável |
| Dependências e bibliotecas | Parcial | Perfil do projeto e `VersionPolicy` | Não se ligam aos arquivos que as usam |
| APIs, banco, modelos de dados | Parcial | Conexão de banco local; nada sobre esquema | Fora do índice (I3 do hub) |
| Regras de negócio e requisitos | Parcial | Documentos do repositório; critérios de aceite do item (`Quality/ItemCriteria.cs`) | Não há registro próprio |
| Decisões | Existe | `@decision/`, imutáveis, com o retrato dos fatos | Só as registradas à mão; sem "substitui a decisão X" |
| Issues, backlog, pull requests | Existe | Sincronização GitHub e Jira; `@external/` sob política | Não se ligam a arquivos |
| Commits e alterações de código | Não existe | O git só é lido para o diff da revisão (`Quality/Git/`) | Seção 4.5 |
| Indexação incremental | Parcial | `index.sync`: hash por documento, versão por documento, remoção do que sumiu | Seção 3.2 |
| Reconciliação | Não existe como capacidade | — | Seção 3.2 |
| Engenharia de contexto | Existe | `Context/ContextEngine*.cs`: sete intenções, `ContextItem` com origem, referência, classificação, data e frescor, `omitted[]` | Orçamento por canal e ordem por pergunta (PB-5); fontes entregues registradas e legíveis (tela, MCP). Falta medir o uso |
| Recuperação híbrida | Parcial | `knowledge/retrieval.py`: FTS5 com BM25, símbolos, fusão RRF, glossário, filtro por stack, peso menor para teste, teto por arquivo | Sem relações, sem atividade, sem estratégia por tipo de pergunta |
| Ciclo de vida | Parcial | Classificação e frescor no contexto; `indexed_at` e versão no índice; trecho velho marcado na busca da IDE (`Context/ProjectIndexSearch.cs`) | Sem id estável, estado de validação, substituição ou conflito |
| Compartilhamento entre projetos | Mínimo | `@reference/` da pasta Organização, embutida no motor (`Workflows/OrganizationReferences.cs`), filtrada pela stack | Mão única, igual para toda instalação |
| Independência de modelo | Existe | Índice sem modelo; `ModelGateway` com três provedores e troca; contexto igual para tela e IDE (`Context/ContextConsumer.cs`) | Modo CLI completo; modelos locais |
| Contribuição das funcionalidades | Não existe | O servidor MCP é só leitura; cada área grava o seu (`decision.record`, decisões da revisão, `record-decision` do fluxo) | Seção 4.8 |

### 3.2 A lacuna que vem primeiro

O índice só é atualizado de carona: quando um fluxo de engenharia começa ou a prévia do pedido é aberta, o motor lista
os arquivos, compara os hashes e manda os textos novos junto com o pedido (`Workflows/WorkflowContextBuilder.cs`,
`intelligence/workflows/engineering/preview.py`). O serviço de inteligência não tem rota de atualização: só `manifest`,
`search`, `context/preview`, `workflows` e `investigations` (`intelligence/server.py`). Não há observador de arquivos,
leitura do git nem reindexação periódica.

Consequências:

- Quem usa só a IDE (`search_project`, o foco do Context Engine) lê o índice da última vez que um fluxo ou uma prévia
  rodou no aplicativo. Os trechos saem marcados como velhos, o que é correto, mas ninguém os renova. Num projeto que nunca rodou
  um fluxo, a busca responde que não há índice.
- A atualização concorre com o orçamento da execução: num projeto grande ela fica em várias rodadas (`pending`).
- Um arquivo passa de 24.000 caracteres e só o começo é indexado; o projeto passa de 2.000 arquivos e o resto fica de
  fora (`Workflows/KnowledgeSources.cs`). O limite de arquivos é dito na tela; o corte do arquivo ainda não (W0-1). Não há como passar de nenhum dos dois.
- Nada do que deriva de um arquivo sabe que ele mudou: a análise de arquitetura é recalculada a cada leitura, e uma
  decisão que cita um arquivo que deixou de existir continua valendo sem aviso.

Um cérebro que só pensa quando alguém pede um fluxo não é contínuo. A PB-1 resolve isto antes de qualquer peça nova.

**O que a primeira parte da PB-1 já mudou (dezembro de 2026).** O serviço de inteligência ganhou a rota
`v1/knowledge/sync` (contrato `ai.knowledge.sync.v1`) e o motor o método `engineering.knowledge.refresh`
(`Engineering/KnowledgeRefreshService.cs`). O aplicativo confere o índice quando o projeto é aberto e no botão "Atualizar
agora" da tela Conhecimento, em rodadas, até não sobrar fonte pendente. Com o projeto igual ao da última conferência, um
resumo das fontes dispensa abrir o índice e o processo Python não sobe. A lista de fontes do fluxo e a da atualização saem
da mesma função (`Workflows/KnowledgeFeed.cs`). A tela mostra a última conferência (quando, quantos documentos e trechos,
o que ficou pendente e o que perdeu o fim), e `search_project` devolve em cada trecho a data de indexação e a
classificação.

**O que a segunda parte (PB-1b) mudou (dezembro de 2026).**

- **Um índice por projeto.** A investigação de gestão deixou de manter o índice dela. Antes de investigar, o motor deixa o
  índice do projeto em dia (a mesma atualização, com tempo curto) e manda no pedido só o caminho e o hash das decisões e dos
  itens externos que aquela investigação pode ler (`ai.investigation.start.v3`; o texto não viaja mais). A busca roda no
  índice do projeto com recorte por prefixo no SQL (`@decision/` e `@external/`), e só passa o trecho de um documento que
  está na lista do pedido, com o mesmo hash. Arquivo do projeto continua sem chegar à investigação, agora por três
  barreiras: o contrato só aceita os dois prefixos, a busca filtra por eles, e o motor só transforma em fato o caminho que
  ele mesmo mandou. Se a atualização falhar ou não couber no tempo, a investigação segue com o índice que existe e diz isso
  nas limitações; sem índice nenhum, segue sem a memória e também diz. A pasta `investigation-index` é apagada na
  inicialização do aplicativo.
- **O estado do índice no `bootstrap`.** Um item na seção "Conexões e frescor" diz se o índice de busca nunca foi montado,
  está incompleto, foi conferido há mais de 24 horas ou está em dia, com a data da conferência. É a leitura do registro que
  a atualização grava ao lado do índice, então o hook de sessão continua barato. O estado não entra na versão do pacote,
  como o frescor das integrações.
- **Conferência periódica.** "Atualizar o índice do projeto" virou uma capacidade do Boot (`engineering.knowledge_refresh`,
  preparação: grava só na pasta de dados) e há um modelo de rotina, "Índice de busca em dia", que a pessoa liga com o
  gatilho de intervalo. Não há agendador novo: é o `RoutineScheduler` que já existia. Pelo MCP o Boot executa só esta
  preparação (`McpBootDispatcher` a monta como exceção, só grava na pasta de dados; as demais capacidades de preparação
  seguem indisponíveis), então a IDE também atualiza o índice por este caminho.

**O que a terceira parte mudou (DD-PB-8, dezembro de 2026).** O dono liberou a atualização do índice pelo processo que a
IDE inicia. Antes de buscar, esse processo confere o índice do projeto com a mesma atualização do aplicativo: a mesma
lista de fontes (`KnowledgeFeed`), as mesmas regras de conhecimento, o mesmo registro ao lado do índice
(`Mcp/IdeIndexRefresh.cs`, ligado em `Runtime/McpEntry.cs`). Vale para `search_project`, para o brief do pedido e para a
evidência por foco do Context Engine, porque os três buscam pelo mesmo ponto.

- **Quando confere.** Na primeira busca da sessão e, depois, quando a última conferência daquele processo tem mais de
  10 minutos. O processo da IDE vive enquanto a janela está aberta, às vezes por dias: conferir só na primeira busca
  deixaria o índice velho de novo. Projeto que não mudou não sobe o Python nem grava no índice.
- **Não segura a busca.** A busca espera até 20 segundos. Passado disso, a atualização continua em segundo plano e a busca
  responde com o índice que existe, dizendo que a atualização não terminou. Se a atualização falha (por exemplo, o
  aplicativo ou outra janela gravando o mesmo índice na mesma hora), a busca responde do mesmo jeito, diz que o índice
  não pôde ser conferido, e a próxima tentativa só acontece depois de um minuto.
- **Auditoria.** Cada conferência grava `ide.index_refreshed` com o projeto, o resultado e as contagens, sem caminho nem
  texto. A trilha do projeto mostra "Índice de busca conferido antes de uma busca da IDE".
- **O que continua fora.** O processo da IDE não grava mais nada do conhecimento do projeto. O Boot pelo MCP executa uma única
  preparação, `engineering.knowledge_refresh`; as outras seguem fora. O `bootstrap` e o hook de sessão continuam só lendo o
  registro, para a abertura da sessão ficar barata: quem atualiza é a busca.

**O que a primeira entrega da PB-2 mudou (dezembro de 2026).** O arquivo entra inteiro no índice e a atualização deixou de
reler o projeto todo para descobrir que quase nada mudou.

- **Arquivo inteiro.** O corte de 24.000 caracteres saiu do motor e do Python. O teto por arquivo passou a 400.000
  caracteres (`KnowledgeSources.MaxChars`) e o de trechos por arquivo, de 80 para 8.000 (`MAX_CHUNKS` em
  `intelligence/knowledge/chunking.py`): medido com arquivos de 400.000 caracteres, o formato comum com mais trechos
  (declarações de uma linha) fica entre 6.000 e 7.100, e o teto só corta o arquivo fora do comum. Quem passa do teto de
  caracteres entra pelo começo, e a tela Conhecimento diz quantos são e quais (`cut` em `engineering.knowledge`); é o aviso
  que faltava do W0-1. O formato do índice passou a 4: na primeira atualização depois desta versão o índice de cada projeto
  é refeito, porque um documento indexado com o teto antigo de trechos tem o mesmo hash e não seria refeito de outro jeito.
- **O registro da leitura.** Ao lado do `refresh.json` a atualização grava o `scan.json`: caminho e hash de tudo o que foi
  para o índice, os arquivos que o conteúdo tirou (vazio, binário ou possível segredo), o commit do HEAD e os arquivos
  alterados naquela hora (`Engineering/KnowledgeScan.cs`). Só caminhos e hashes, na pasta de dados. O registro só vale junto
  do estado gravado com ele (o mesmo resumo das fontes), sem fonte pendente e lido com as regras de hoje; fora disso a
  atualização relê tudo.
- **O texto só viaja quando mudou.** A primeira rodada mandava texto de tudo o que cabia em 1,5 milhão de caracteres, e o
  índice descartava pelo hash o que já tinha. Agora a primeira lista parte do registro e leva texto só do que mudou. Se o
  índice não bate com o registro (um fluxo ou outra janela gravou depois), ele acusa o que falta e a rodada seguinte parte
  do que ele tem de verdade. As rodadas seguintes de uma mesma atualização partem do que a primeira leu e só abrem o
  arquivo cujo texto ainda falta, em vez de reler o projeto a cada rodada.
- **Caminho rápido pelo git** (`Quality/Git/GitTrackedReader.cs`, modo `Fast` de `KnowledgeRefreshService`). O git responde
  só pelos arquivos que rastreia e confere: um deles não é relido quando está limpo agora, estava limpo na leitura
  anterior e nenhum commit entre os dois HEADs tocou nele. Todo o resto é relido: o que não é rastreado, o que o git ignora
  e o índice aceita (o índice só lê o `.gitignore` da raiz), e o que foi marcado para o git não conferir
  (`assume-unchanged`, `skip-worktree`). Os arquivos continuam sendo listados e as regras de caminho continuam sendo lidas
  a cada vez, então quem entra, quem sai, a ordem e o limite de arquivos são os mesmos da leitura completa. São três
  comandos de leitura (`rev-parse`, `ls-files`, `status`) e um quarto (`diff --name-only`) quando o HEAD mudou, sem travar
  o índice do git. Sem git, fora de repositório, sem commit, com a saída incompleta ou com o commit anterior
  desconhecido, a atualização relê tudo.
- **A análise de arquitetura** lê arquivos que o índice nem recebe, então só fica a anterior quando a pasta de trabalho
  está limpa nas duas leituras, não houve commit entre elas e nenhum arquivo do índice mudou. Com qualquer arquivo em
  edição ela é refeita.
- **Reconciliação.** A conferência completa (reler todos os arquivos) continua sendo a de quando o projeto abre, a do botão
  "Atualizar agora" e a da rotina. O caminho rápido é usado antes de uma investigação e antes de uma busca da IDE, e vira a
  conferência completa quando a última tem mais de 24 horas: quem usa só a IDE também reconcilia uma vez por dia.

Medido num projeto de 2.000 arquivos (8,5 milhões de caracteres, repositório git de verdade, índice em dublê;
`KnowledgeRefreshTimingTests`, uma máquina com Windows):

| Situação | Antes da PB-2 | Conferência completa | Caminho rápido |
| --- | --- | --- | --- |
| Primeira atualização, índice vazio | 5,6 a 6,0 s; 20.424 leituras de arquivo | 2,9 s; 5.072 leituras | — |
| Nada mudou | 0,76 a 0,84 s; 3.404 leituras | 0,92 s; 3.404 leituras | 0,24 s; 2 leituras |
| Um arquivo mudou, sem commit | 1,5 a 1,6 s; 6.808 leituras; 349 textos enviados (1,5 milhão de caracteres) para gravar 1 documento | 0,84 a 0,91 s; 3.404 leituras; 1 texto enviado | 0,51 s; 1.405 leituras (1 do índice e 1.404 da análise de arquitetura); 1 texto enviado |

No caminho rápido com um arquivo mudado, o único arquivo do índice aberto é o que mudou; as outras leituras são da análise
de arquitetura, refeita porque há arquivo em edição. A conferência completa ficou mais lenta do que era quando nada mudou:
ela passou a perguntar ao git o estado da pasta, que é o que permite o caminho rápido seguinte. Os tempos não incluem o
Python (trechos e gravação no SQLite), e a tela não foi vista no aplicativo.

**O que a segunda entrega da PB-2 mudou (dezembro de 2026).** O índice passou a receber até 10.000 arquivos, e a
atualização de um projeto grande saiu do caminho de quem a pede.

- **Teto de 10.000 arquivos** (`KnowledgeSources.MaxFiles`, era 2.000). O que passa disso continua de fora, dito na tela.
  Não foi a 20.000 porque a listagem da pasta para em 20.000 entradas sem avisar (`LocalProjectFiles.MaxEnumerated`): com o
  teto do índice abaixo dela, o corte é sempre o do índice, que a tela conta.
- **Segundo plano com orçamento próprio** (`KnowledgeRefreshService.StartDetached`). A atualização roda fora do pedido que a
  disparou, com 30 minutos de orçamento e até 400 rodadas de 1,5 milhão de caracteres (eram 40). Dois pedidos para o mesmo
  projeto acompanham o mesmo trabalho em vez de abrir outro. Se o orçamento acabar ou o índice falhar no meio, o que já
  foi gravado fica, o estado diz quantas fontes faltam (`partial`) e a atualização seguinte continua do que o índice tem,
  sem mandar de novo o texto que já entrou.
- **Quem pede não fica preso.** `engineering.knowledge.refresh` espera 20 segundos; passado disso responde `running` com o
  que já entrou e o trabalho continua. A investigação espera o seu prazo e segue com o índice como está, sem cancelar a
  atualização.
- **Progresso na tela.** O método novo `engineering.knowledge.refresh.status` devolve a atualização em curso (etapa
  `reading` ou `writing`, fontes, gravadas, pendentes) e a última terminada, sem abrir arquivo nem índice. A tela
  Conhecimento consulta a cada 2 segundos enquanto há atualização: "lendo os arquivos do projeto" e depois "5.321 de
  10.017 fontes no índice", com o botão desligado até terminar.
- **A execução num projeto grande não lê o projeto.** Acima de 2.000 arquivos que a IA pode ler
  (`KnowledgeSources.InlineFiles`), o fluxo dispara a atualização em segundo plano pelo caminho rápido, espera até 5
  segundos e manda ao índice a lista sem texto: tudo o que o índice tem fica na lista, então a execução não apaga nada, e o
  que a leitura mais recente viu de diferente vai com o hash novo, que o índice conta como pendente (o aviso
  `INDEX_PENDING` de sempre). Sem índice ainda, a execução diz que ele não está pronto em vez de esperar a primeira
  indexação. Até 2.000 arquivos nada mudou: a execução continua mandando o texto do que mudou.
- **Uma gravação por rodada no SQLite.** A medição com o Python de verdade mostrou que a sincronização gravava em disco uma
  vez por documento: 180 segundos para indexar 10.000 arquivos, com rodada de até 12,7 segundos, acima dos 10 que o motor
  espera. `index.sync` passou a abrir uma transação só quando há o que gravar, e a rodada virou atômica: se falhar no meio,
  nada daquela rodada fica e a seguinte refaz. O corpo aceito pelo servidor passou de 4 MB para 16 MB, que cobre a lista de
  10.000 fontes mais o texto de uma rodada.

Medido num projeto de 10.000 arquivos (42,4 milhões de caracteres). O motor com repositório git de verdade e índice em
dublê (`KnowledgeRefreshLargeTimingTests`, que só roda com `MARILIZ_MEASURE_LARGE=1`); o Python com SQLite de verdade
(`intelligence/evaluations/index_scale.py`); uma máquina com Windows, os dois lados medidos em separado:

| Situação | Motor (índice em dublê) | Python (SQLite de verdade) |
| --- | --- | --- |
| Primeira atualização, índice vazio | 23,0 s; 29 rodadas; 26.739 leituras de arquivo | 19,2 s (eram 180 s); rodada mais lenta 1,2 s (eram 12,7 s) |
| Nada mudou | Conferência completa 4,1 s e 17.004 leituras; caminho rápido 0,78 s e 2 leituras | Lista sem texto: 84 ms |
| Um arquivo mudou, sem commit | Caminho rápido 2,1 s; 7.005 leituras (1 do índice, o resto da análise de arquitetura); 1 texto enviado | Rodada típica 0,2 a 0,3 s |
| Contexto de uma execução, com um arquivo mudado | 3,6 s, com a espera da atualização dentro; 13 leituras de arquivo pela execução; 10.017 fontes sem texto num pedido de 1,2 MB | `manifest` 10 ms; busca 0,19 s na mediana e 0,30 s no máximo (0,04 s com 2.000 arquivos) |
| Tela Conhecimento (`engineering.knowledge`) | 2,5 s | — |

O índice de um projeto no teto ocupa cerca de 300 MB em disco (60 MB com 2.000 arquivos). O maior pedido de uma rodada
medido foi de 3,4 MB.

O que a segunda entrega não resolve:

- A soma dos dois lados não foi medida junta: a primeira indexação no teto deve ficar perto de 40 segundos, e a tela não
  foi vista no aplicativo.
- A pasta com mais de 20.000 entradas listadas: a listagem para sem avisar, e a tela conta como "de fora" só o que foi
  listado.
- Sem git, cada execução num projeto grande dispara uma leitura completa em segundo plano; a execução espera 5 segundos e
  segue.
- A análise de arquitetura continua sendo refeita quando há arquivo em edição: no teto são 7.000 leituras e a maior parte
  dos 2,1 segundos do caminho rápido.
- A tela Conhecimento continua lendo todos os arquivos que a IA pode ler para montar o painel, e o botão recarrega o painel
  mesmo quando a resposta é `running`. O progresso só aparece nessa tela.
- O motor espera 10 segundos por rodada do índice. A rodada mais lenta medida foi de 1,2 segundo; num disco muito mais
  lento a rodada falha, o estado fica `partial` e a atualização seguinte continua.

Continua valendo do diagnóstico acima: não há observador de arquivos; a rotina só dispara com o aplicativo aberto e
depois que a pessoa a criou. Dois processos gravando o mesmo índice ao mesmo tempo não se coordenam: a trava de escrita
agora dura a rodada (1 a 2 segundos), o outro processo espera até 5 segundos e, se não conseguir, falha e tenta de novo
depois. Num projeto grande, a lista sem texto de uma execução pode tirar do índice um documento que outro processo
acabou de gravar; a atualização seguinte o repõe. O que o caminho rápido não vê: uma mudança que o git também não vê num
arquivo rastreado (conteúdo trocado com o mesmo tamanho e a mesma data). Fica até a conferência completa seguinte.

### 3.3 Duplicações a desfazer

| O quê | Onde | Proposta |
| --- | --- | --- |
| Dois índices por projeto (desfeita na PB-1b) | Havia o do conhecimento (`<dados>/projects/<id>/knowledge/index.sqlite`) e o da investigação (`<dados>/investigation-index/...`), com as decisões e os itens externos indexados nos dois | Feito: um índice por projeto; a investigação consulta com o recorte por prefixo e a lista do que pode ler. `InvestigationMemory` ainda monta essa lista, que é uma autorização por pedido, não uma segunda lista de fontes do índice |
| Dois montadores de contexto | O `ContextEngine` no .NET, com orçamento, proveniência e política por destino, e os agentes do fluxo no Python, que buscam direto no índice com cinco trechos e sem orçamento (`workflows/engineering/preview.py`, `agents/prompts.py`) | O fluxo passa a receber o pacote composto (PB-5) |
| Quatro lugares para "decisão" | `<dados>/projects/<id>/decisions/*.json` (gestão), `.spock/decisions/*.md` no projeto (o fluxo, depois de aprovado), `reviews/decisions.json` (Qualidade) e as aprovações da modernização | Continuam onde estão; o envelope da seção 4.3 dá a todos o mesmo id, estado e âncoras (PB-6) |
| Metadados de ciclo de vida por tipo | `indexed_at` no índice, `RecordedAt` na decisão, `syncedAt` na integração, data da análise na referência | Um envelope (seção 4.3) |
| Vocabulário | "conhecimento", "memória", "contexto", "inteligência" usados para a mesma coisa em telas e documentos | Glossário da seção 4.1 |

O mecanismo de busca é um só: toda recuperação passa por `retrieval.search`. A checagem de frescor das fontes também
usa uma regra só, embora chamada de dois lugares.

## 4. Proposta de arquitetura

### 4.1 Dois níveis, uma infraestrutura

```text
                       Tela · fluxos · assistentes · Qualidade · IDE por MCP · executor externo
                                              │ lê                  ▲ propõe
                                              ▼                     │
                 ┌────────────────────── Context Engine ────────────┴─────────────┐
                 │   intenção · foco · destino · orçamento · estratégia · registro │
                 └───────┬───────────────────────────────────────────────┬────────┘
                         │                                               │
        ┌────────────────▼─────────────────┐              ┌──────────────▼───────────────┐
        │  Project Brain (um por projeto)   │   promoção   │  Spock Intelligence           │
        │                                   │  aprovada ─► │  (compartilhado)              │
        │  Registro durável                 │              │                               │
        │   decisões · conhecimento aprovado│ ◄─ referência│  catálogo do produto          │
        │  Índice derivado (reconstruível)  │   por stack  │  biblioteca local promovida   │
        │   trechos · símbolos · mapa ·     │              │  (depois) repositório da      │
        │   atividade · fontes externas     │              │   organização                 │
        └───────────────────────────────────┘              └───────────────────────────────┘
                         ▲
        arquivos · git · integrações · análise · execuções · revisões
```

| Termo | O que é | No código hoje |
| --- | --- | --- |
| **Project Brain** | Tudo o que o Spock sabe de um projeto e como mantém isso atual | Índice, decisões, perfil, análise, itens sincronizados, linha do tempo |
| **Registro durável** | O que uma pessoa decidiu ou aprovou. Não se reconstrói | `IDecisionStore`; ganha o conhecimento aprovado |
| **Índice derivado** | Projeção pesquisável de tudo. Apagar e reconstruir não perde nada | `index.sqlite` por projeto |
| **Context Engine** | A única porta de leitura | `Context/ContextEngine*.cs` |
| **Contribuição** | A única porta de escrita de conhecimento | Não existe |
| **Spock Intelligence** | O que vale para mais de um projeto | `@reference/` |

Regra que sustenta o desenho: **o que é derivado mora no índice e se reconstrói; o que foi decidido ou aprovado mora no
registro durável e é projetado no índice.** O índice já declara isso de si ("é reconstruível: se o esquema mudar, ele é
apagado"). Por isso nenhum conhecimento que dependa de aprovação pode existir só nele.

### 4.2 O Project Brain, peça por peça

| Peça | Reaproveita | Acrescenta |
| --- | --- | --- |
| Fontes | Arquivos, `@decision/`, `@external/`, `@reference/`, `@analysis/` | `@activity/` (commits), `@knowledge/` (conhecimento aprovado), `@shared/` (promovido de outro projeto) |
| Índice | `documents`, `chunks`, `chunks_fts`, `symbols` | Tabelas do mapa e da atividade; data de criação separada da de atualização |
| Atualização | `index.sync` por hash | Rota própria, caminho rápido pelo git, reconciliação, propagação de "velho" |
| Leitura | `ContextEngine`, `retrieval.search` | Canais de relação e de atividade; estratégia por tipo de pergunta |
| Escrita | `record-decision` | Contribuição como candidato; aprovação; substituição |
| Estado | Tela Conhecimento (`Engineering/ProjectKnowledgeService.cs`) | Estado do cérebro: fontes, contagens, frescor, pendências, candidatos |

### 4.3 Registro de conhecimento e ciclo de vida

Um envelope para todo conhecimento, lido do que já existe sempre que der:

| Campo pedido | De onde vem | Novo? |
| --- | --- | --- |
| Identificador | `chunkId` para arquivo, id da decisão, `REF-*` | Id estável para o conhecimento aprovado |
| Projeto de origem | O índice é por projeto | Não |
| Fonte original | `source` e `ref` do `ContextItem`, com hash | Não |
| Criação e atualização | `indexed_at`, `RecordedAt`, `syncedAt` | `createdAt` no índice |
| Versão relacionada | Contador por documento | Commit do git em que foi lido |
| Tipo | `kind` do trecho e o prefixo | Tipos do conhecimento aprovado: padrão, problema conhecido, regra de negócio, convenção |
| Confiança | Classificação: `discovered`, `declared`, `approved`, `integration`, `calculated`, `inferred`, `reference` | Não. Sem nota numérica |
| Estado de validação | — | `candidate`, `valid`, `superseded`, `invalidated` |
| Atualidade | `freshness`: `fresh`, `stale`, `unknown` | Passa a valer para o que deriva de um arquivo |
| Relações | — | `anchors[]` (arquivos, símbolos, itens) e `supersedes` |
| Permissões | Política por destino do vínculo; `ContextConsumer` | `shareable`, que nasce falso |
| Histórico | Decisão imutável | Substituição encadeada; nada é apagado |

Regras:

- **Velho nunca passa por atual.** `superseded` e `invalidated` saem da recuperação comum e só aparecem quando a
  pergunta é sobre o histórico, sempre com o estado dito.
- **Âncora quebrada vira aviso, não exclusão.** Se um arquivo ancorado muda, o conhecimento fica `stale`; se some, a
  tela pede revisão. Nada é invalidado sem uma pessoa.
- **Duplicado e conflito são detectados sem modelo**: mesma âncora e mesmo tipo com texto diferente é conflito
  candidato; texto normalizado igual é duplicado. A tela mostra os dois lados; a pessoa escolhe qual substitui qual.

### 4.4 Mapa estrutural

Nós e arestas em tabelas do mesmo SQLite do índice. Derivado, por documento, reconstruível: ao reindexar um arquivo,
apagam-se as arestas que saem dele e extraem-se as novas.

| Aresta | De onde sai | Custo |
| --- | --- | --- |
| arquivo → módulo | Já existe (`documents.module`) | Zero |
| arquivo → arquivo ou pacote (`imports`) | Extração por linguagem no mesmo passo do chunking, que já reconhece declarações | Baixo |
| teste → arquivo testado (`tests`) | Import do teste e convenção de nome (`is_test_path` já existe) | Baixo |
| módulo → camada; violação de direção | `ArchitectureAnalyzer` | Zero: é ligar a saída |
| pacote → versão e restrição | Perfil e `VersionPolicy` | Zero |
| execução → item | `RunLink` | Zero |
| pull request → arquivos; item → pull request | Detalhe do pull request já sincronizado; "Closes #n" e chave do item no nome da branch | Baixo |
| commit → arquivos | Seção 4.5 | Baixo |
| símbolo → chamador (`calls`) | Análise sintática de verdade | Alto: só se a medição pedir (Q5 da qualidade) |

Para que serve, em ordem de valor:

1. **Recuperação por relação.** Depois da fusão, os vizinhos de um salto dos melhores trechos (quem importa, o teste
   correspondente) entram como candidatos de peso menor. Fecha a pendência da revisão de código, que hoje só enxerga o
   próprio arquivo ([ROADMAP §8, Q1](../ROADMAP.md)).
2. **Foco por módulo** no Context Engine, pendência do F2.
3. **Propagação de "velho"**: mudou um arquivo, o que se ancora nele ou nos vizinhos diretos é marcado.
4. **Impacto**: "o que depende disto" respondido pela intenção `development` com foco, sem ferramenta nova.

O grafo de dependências entre itens de trabalho (BP-14 do Boot) usa as mesmas tabelas, com `BlockedBy` como aresta.

Fora: grafo extraído por modelo, entidades de negócio inferidas e banco de grafos. Uma relação só entra se um detector
determinístico a provar; o que um modelo sugerir é candidato da seção 4.8.

**Como o mapa é medido (Project Brain Intelligence 2.0, fase 1).** `evaluations/relations.py` mede o detector em duas
frentes, e `tests/test_relations_gate.py` trava o resultado por linguagem na suíte do Python:

- **O repositório do Spock numa revisão fixa** (`datasets/spock-relations.json`, campo `revision`). A medição lê os objetos do
  git dessa revisão, não a árvore de trabalho: o repositório muda a cada commit, e o primeiro gabarito (2026-12-04) deixou de
  reproduzir os números do README porque media o "agora". `--live` mede a árvore atual e mostra a deriva. Num clone raso que
  não tem a revisão, a parte do repositório é pulada.
- **Um corpus de fixtures** (`datasets/relations-corpus/`): um projeto pequeno por linguagem (C#, TypeScript, JavaScript,
  Python, Java, Kotlin), uma construção por arquivo (`using` global, alias, `partial`, barrel, `tsconfig.paths`, import
  dinâmico, mesmo pacote sem import, homônimos). A verdade é a que a linguagem define, não a que o extrator enxerga. O que o
  extrator não prova hoje fica em `gap` com o motivo; o que nenhuma análise estática prova, em `blind`; o erro que ele comete,
  em `wrong`. O recall é dado de duas formas: sobre o que o gabarito exige e contando as lacunas (`recallWithGaps`, a
  medida honesta). Uma lacuna que passa a ser achada, ou um erro que some, derruba o teste até o gabarito ser atualizado.

### 4.5 Histórico de engenharia

| Fonte | Como entra | Classificação |
| --- | --- | --- |
| Commits do repositório local | `git log` a partir do último commit lido, na atualização do índice. Assunto, corpo cortado, data e arquivos tocados. Documento `@activity/<sha>` e arestas commit → arquivo | `discovered` |
| Pull requests e issues | Já sincronizados; passam a ter arestas para arquivos e itens | `integration`, sob a política do vínculo |
| Decisões | Já existem; ganham âncoras | `approved` |
| Execuções e revisões do Spock | Linha do tempo e Qualidade; ganham âncoras nos arquivos do diff | `calculated` |
| Releases | Tags do git e versões do provedor | `discovered` / `integration` |

Regras:

- **"Por que mudou" é citação, não conclusão.** A resposta junta a mensagem do commit, a descrição do pull request, o
  item e a decisão, cada um com a referência. Se nada explica, a resposta diz que o histórico não registra o motivo. Um
  resumo escrito por modelo sai como `inferred` e nunca vira decisão.
- **Autor não é indexado.** Nenhum indicador por pessoa é decisão vigente; o commit entra sem nome nem e-mail
  (DD-PB-4).
- **A mensagem do commit passa pelo detector de segredos**, como as decisões.
- **O Context Engine continua sem rodar git ao compor.** A leitura acontece na atualização do índice; a composição
  consulta o que foi indexado.

### 4.6 Atualização incremental e reconciliação

| Mecanismo | Hoje | Proposta |
| --- | --- | --- |
| Quando atualiza | Só ao iniciar fluxo ou investigação | Capacidade própria (`knowledge.refresh`), chamada ao abrir o projeto, depois de aplicar um plano, antes de compor contexto se o `HEAD` ou a árvore mudaram, pelo hook de início de sessão da IDE e por rotina |
| Detecção | Hash de todos os arquivos a cada vez | Caminho rápido: `git status` e `git diff --name-only <último>..HEAD` escolhem os candidatos. Sem git, o caminho de hoje |
| Reconciliação | — | A varredura completa por hash, ao abrir o projeto e por intervalo (`RoutineScheduler` já agenda). Pega o que mudou com o aplicativo fechado e o que o caminho rápido perdeu |
| Dependentes | — | Pelo mapa: arestas refeitas só do arquivo mudado; o que se ancora nele fica `stale` |
| Arquivo grande | Só os primeiros 24.000 caracteres | O arquivo inteiro em trechos com âncora |
| Projeto grande | 2.000 arquivos; o resto fora | Atualização em segundo plano, com orçamento separado do da execução e progresso na tela |
| Observador de arquivos | — | Não. Custo contínuo e só funciona com o aplicativo aberto; os gatilhos acima cobrem os momentos em que o contexto é usado |

### 4.7 Engenharia de contexto e recuperação híbrida

O `ContextEngine` continua sendo o único montador. Quatro acréscimos:

1. **Orçamento pelo destino.** Hoje é fixo por intenção (1.500 a 8.000 tokens). Passa a considerar quem consome: a IDE
   informa o seu; para os fluxos internos, o teto vem da finalidade do modelo no Model Hub.
2. **Estratégia por tipo de pergunta**, sem modelo, a partir dos sinais que `Context/PromptSignals.cs` já extrai:

   | A pergunta é sobre | Canais que pesam |
   | --- | --- |
   | Um identificador | Símbolo, depois lexical |
   | "Onde fica", "como funciona" | Lexical com glossário, vizinhos pelo mapa |
   | "Por que", "quando mudou" | Atividade, decisões |
   | "O que quebra", "quem usa" | Mapa |
   | Regra ou padrão | Regras do projeto, conhecimento aprovado, referências |
   | Andamento, prazo, risco | Fatos calculados da gestão; nenhum trecho de código |

3. **Registro do contexto entregue.** Para cada pacote composto: intenção, foco, destino, `contextVersion`, tokens e a
   lista de fontes (origem, referência, hash, classificação, frescor), sem o texto. Hoje o pacote traz as fontes, mas a
   auditoria guarda só quem leu e quando. Com o registro dá para responder "com base em quê esta resposta foi dada" e
   medir o quanto do contexto entregue foi usado.
4. **Cache por versão.** Pacote reaproveitado enquanto `contextVersion`, a geração do índice e o foco forem os mesmos;
   a invalidação por `contextVersion` já existe nos resources do MCP.

Canais da recuperação, todos na mesma fusão RRF:

| Canal | Estado |
| --- | --- |
| Lexical (FTS5, BM25, glossário pt↔en) | Existe |
| Símbolo | Existe |
| Metadado (stack, tipo, módulo, prefixo) | Parcial: stack existe; os outros entram como filtro |
| Relação (vizinhos pelo mapa) | PB-3 |
| Atividade | PB-4 |
| Memória (decisões e conhecimento aprovado) | Decisões existem; aprovado na PB-6 |
| Semântico (vetor) | Não construído: PoC medida, sem ganho que justifique o custo (PB-8) |

Sobre o canal semântico (PoC medida em 2026-12-06, seção "PoC do canal vetorial"): decidiu-se não construí-lo agora, e a decisão D3 da ADR-0001 continua valendo. Se um dia a medição o justificar, as regras são: modelo de
embedding local de preferência (nenhum texto sai da máquina); cada vetor guarda o modelo e a dimensão; trocar o modelo
reconstrói os vetores em segundo plano enquanto o lexical responde. Assim o critério "trocar de modelo sem perder
inteligência" continua verdadeiro com ou sem vetor.

### 4.8 Contribuição

Uma porta só para qualquer funcionalidade devolver conhecimento:

```text
propor (candidate)  ──►  conferência determinística  ──►  aprovação da pessoa  ──►  registro durável  ──►  índice
        │                 âncora existe · sem segredo ·                                  │
        │                 não é duplicado · tipo válido                                  └─► pode ser promovido (4.9)
        └─ quem propõe: revisão de código, juízes, verificação de entrega, investigação, fluxo de engenharia,
           agente da IDE por uma ferramenta MCP que só cria candidato
```

- **Candidato não é contexto.** Não chega à IDE nem aos fluxos; aparece só na tela de revisão. É o que separa isto de
  memória aprendida.
- **Quem propõe fica registrado** (qual funcionalidade, qual execução, qual modelo), e a classificação de um candidato
  vindo de modelo é `inferred` até a aprovação.
- **A ferramenta MCP não escreve no projeto** e não muda política: grava o candidato na pasta de dados e audita.
- **Texto de terceiros não vira candidato sozinho.** O que veio de `@external/` só é proposto com a política do vínculo
  permitindo, e nunca é promovível.
- **Aprovar é uma ação da pessoa na tela**, com o texto final editável e a origem à vista. Regra "sempre permitir" não
  se aplica aqui.

Exemplos do que passa a ser possível: a revisão que aponta o mesmo defeito três vezes propõe um "problema conhecido"
ancorado no módulo; a investigação que acha a causa de uma queda de vazão propõe o registro; o agente da IDE que
descobre uma convenção não escrita a propõe em vez de a esquecer no fim da sessão.

### 4.9 Spock Intelligence

Três camadas, da que existe para a que depende de decisão:

| Camada | Conteúdo | Quem escreve | Estado |
| --- | --- | --- | --- |
| Catálogo do produto | Pasta Organização, ids `REF-*` | A equipe do Spock, a cada versão | Existe |
| Biblioteca local | Conhecimento promovido dos projetos da própria pessoa, na pasta de dados, fora de qualquer projeto | A pessoa, por promoção | PB-7 |
| Repositório da organização | A mesma biblioteca em um repositório Git da equipe, lido como fonte versionada | A equipe, por plano e aprovação | Depois; é o Modelo C do hub (DD-1) |

Como um conhecimento sai de um projeto:

1. Parte de um registro **aprovado** do projeto. Candidato, dado de integração e trecho de código não são promovíveis.
2. A pessoa escreve a versão geral: o que é, o problema que resolve, quando usar, quando evitar. É o formato que a
   pasta Organização já exige ("conhecimento, não cópia").
3. O motor confere, sem modelo: detector de segredos; nenhum nome próprio do projeto de origem (nome, remoto, pacotes,
   namespaces, hosts e chaves de item, tirados do perfil); nenhum bloco de código acima de um limite curto; stack
   declarada.
4. A pessoa aprova o texto final. O registro guarda de qual projeto veio; os outros projetos veem só "de outro projeto
   seu", sem o nome.

Como um projeto consome:

- Entra no índice como `@shared/`, pelo mesmo caminho de `@reference/`: filtrado pela stack, classificado como
  `reference`, "argumento de engenharia, nunca convenção do projeto".
- **Fechado por padrão**: cada projeto liga o consumo; a promoção é sempre explícita. Um projeto nunca consulta o índice
  de outro.
- Cada leitura de conhecimento compartilhado é auditada; despromover remove de todos na atualização seguinte.

O que isto não é: busca entre projetos, índice global, sincronização entre máquinas ou identidade. Identidade e papéis
continuam esperando a DD-2.

### 4.10 Independência de modelo e de ferramenta

| Critério | Hoje | Como provar |
| --- | --- | --- |
| Trocar de provedor não muda o que o projeto sabe | Verdadeiro: índice e registros não usam modelo | Teste: mesma pergunta, dois provedores, mesmo pacote de contexto e mesmo `contextVersion` |
| Qualquer ambiente de IA lê o mesmo contexto | Verdadeiro por MCP; Harness para três ambientes | Homologação C5 do hub, ainda aberta |
| Qualquer ambiente contribui | Não existe | Ferramenta MCP de proposta (PB-6) |
| Sem chave também funciona | Modo Sessão | Já feito para arquitetura, modernização e desenho |

## 5. Princípios que se somam aos quinze do produto

| # | Princípio | Por quê |
| --- | --- | --- |
| 16 | O conhecimento é do projeto, não do modelo nem da ferramenta. Nada do que o Spock sabe depende de um provedor para ser lido. | É o que permite trocar de modelo e de IDE sem recomeçar |
| 17 | Derivado se reconstrói; aprovado se preserva. O índice pode ser apagado a qualquer momento sem perda. | Evita a segunda memória e o estado que ninguém sabe refazer |
| 18 | Uma porta para ler e uma para escrever. Nenhuma funcionalidade monta contexto ou grava conhecimento por fora. | Sem isso cada módulo vira um cérebro próprio |
| 19 | Conhecimento tem estado. Superado e invalidado continuam no histórico e nunca respondem como atuais. | Informação antiga confundida com a atual é pior que a falta dela |
| 20 | Entre projetos, só o que foi promovido por uma pessoa. Compartilhar a infraestrutura não é compartilhar os dados. | É a fronteira que o segundo pedido exige e a que protege o cliente |

## 6. Plano incremental

Uma etapa por PR, cada uma com medição antes e depois. A ordem só muda com dependência técnica comprovada.

| Etapa | Entrega | Reaproveita | Aceite | Depende de |
| --- | --- | --- | --- | --- |
| **PB-0** Decisões e vocabulário | As decisões da seção 8 respondidas; ADR do Project Brain; glossário da seção 4.1 nos documentos | — | ADR aceita ou rejeitada | Dono |
| **PB-1** Atualização própria e estado do cérebro | `knowledge.refresh` fora do fluxo; um índice por projeto e uma função de fontes (a investigação deixa o índice próprio); estado (fontes por tipo, contagens, frescor, pendentes, cortados, última reconciliação) na tela Conhecimento e no `bootstrap`; `search_project` devolvendo data de indexação e classificação | `index.sync`, `ProjectKnowledgeService`, `RoutineScheduler` | Projeto que nunca rodou fluxo tem índice depois de aberto; mudança feita com o aplicativo fechado é achada; uma IDE que só usa o MCP recebe trechos atuais | — |
| **PB-2** Incremental robusto | Caminho rápido pelo git; arquivo inteiro; segundo plano com orçamento próprio acima de 2.000 arquivos | `KnowledgeSources`, `Quality/Git` | Mudar 1 arquivo num projeto de 2.000 toca 1 documento, com o tempo medido; pergunta cuja resposta está no fim de um arquivo longo é achada; Recall@5 não piora | PB-1 |
| **PB-3** Mapa estrutural | Tabelas de nós e arestas; imports e teste → testado; saída do `ArchitectureAnalyzer` como arestas; canal de relação na fusão; foco por módulo; propagação de "velho" | `chunking.py`, `ArchitectureAnalyzer`, `ContextEngine.Focus` | Avaliações de contexto de código (Q5: Recall@K, MRR, contaminação) com e sem o canal; caso da revisão em que o defeito está no chamador | PB-1; dataset ampliado |
| **PB-4** Histórico de engenharia | Commits incrementais como `@activity/`; arestas commit, pull request e item para arquivos; "por que mudou" nas intenções `development` e `investigation` | `GitRepositoryReader`, sincronização, `RunLink` | Num repositório git de teste, "por que este arquivo mudou" volta com commit e item citados; sem autor no índice; leitura só do que é novo | PB-1; DD-PB-4 |
| **PB-5** Engenharia de contexto | Orçamento pelo destino; estratégia por tipo de pergunta; registro do contexto entregue; cache por versão; o fluxo de engenharia recebendo o pacote do `ContextEngine` em vez de buscar por conta própria; teste de troca de provedor | `ContextEngine`, `PromptSignals`, auditoria, Model Hub | Mesmo recall com menos tokens no dataset; registro responde quais fontes entraram em cada pacote; dois provedores, mesmo pacote | PB-3 e PB-4 para os canais novos |
| **PB-6** Ciclo de vida e contribuição | Envelope da seção 4.3; estados; substituição; duplicado e conflito; proposta de candidato pelas funcionalidades e por MCP; tela de revisão | `IDecisionStore`, detector de segredos, tela Conhecimento | Candidato nunca aparece em contexto; superado não responde como atual; texto hostil numa proposta não vira instrução; âncora removida gera aviso | DD-PB-2, DD-PB-5 |
| **PB-7** Biblioteca compartilhada | Promoção com conferência; `@shared/` filtrado por stack; consumo ligado por projeto; auditoria; despromoção | Caminho de `@reference/` | Padrão promovido aparece só em projeto da mesma stack que ligou o consumo; a conferência barra segredo, nome do projeto e bloco de código; despromover remove de todos | PB-6; DD-PB-3 |
| **PB-8** Canal semântico | PoC com vetor local contra a linha de base lexical | `sqlite-vec` já empacotado | Só entra com ganho medido em dataset de 30 perguntas ou mais, em dois ou três projetos | D3; dataset (montado em 2026-12-05: 42 perguntas, um projeto sintético e o Spock; falta um projeto real); revisão de licença do modelo. PoC de medição feita em 2026-12-06 (ver "PoC do canal vetorial"): o modelo é MIT e o `sqlite-vec` não foi usado. O canal de menção, só lexical, foi entregue no mesmo dia (#493). **Decisão de 2026-12-06: o vetor não será construído agora** (ganho pequeno, sem separar do acaso depois do canal de menção, e custo de cerca de 130 MiB de dependências, 113 MiB de modelo e 2 GB de memória); fica como PoC, sem integração, e só reabre com ganho medido sobre o lexical de então |

PB-1 e PB-2 não dependem de decisão e valem sozinhas. PB-3 e PB-4 são independentes entre si.

**Ferramenta MCP de proposta (PB-6, DD-PB-6).** `spock_knowledge_propose` (`Mcp/KnowledgeProposeTool.cs`, contrato
`contracts/schemas/mcp/spock_knowledge_propose.output.schema.json`) deixa o agente da IDE sugerir um conhecimento do projeto
(tipo, título, texto e de 1 a 10 caminhos que existem) e só isso: cria um candidato na pasta de dados, com a origem `ide`, o
nome da IDE no lugar do modelo e a classificação `inferred`. Não escreve no projeto, não muda política, não aprova e o
candidato não entra em contexto nenhum (nem `@knowledge/`, nem busca). A conferência é a do registro (âncora existe e não é
documento do motor nem fonte externa, sem segredo, não repetido, tipo válido) e os erros voltam como `INVALID_ARGUMENT` com o
motivo, sem repetir o texto do segredo. O que é próprio de quem propõe por MCP: no máximo 20 candidatos de agente esperando
a pessoa por projeto (acima disso, `UNAVAILABLE` até ela decidir alguns; o que a pessoa registrou à mão não conta), e a
resposta traz os ids dos conhecimentos em conflito, para a pessoa decidir qual vale na tela. É a segunda ferramenta com
`readOnlyHint: false`; o servidor passou a dizer isso nas instruções. A trilha registra `knowledge.proposed` com
`source: "ide"`, identificadores e contagens, nunca o texto. Coberto por `KnowledgeProposeToolTests` (13 testes: candidato
inferido, nada em contexto, nada escrito no projeto, segredo, duplicado, âncora, pedido mal formado, limite, conflito, texto
hostil só sob a moldura depois de aprovado, trilha, escopo e fio). Não testado com uma IDE de verdade, e ela só propõe se o
modelo decidir chamar: a descrição pede para não propor o que o código já diz.

**Estado das telas (PB-6 e PB-7).** A tela Conhecimento do projeto ganhou duas seções, com o contrato conferido por
fixtures geradas pelo motor (`KnowledgeScreensContractTests` e `contracts.test.ts`). **Conhecimento aprovado** lê
`knowledge.registry.list` e separa o que espera decisão, o válido e o que saiu de uso (superado e invalidado, com a nota de
quem decidiu). O candidato mostra o texto editável, a nota e, quando há conflito, os textos válidos do mesmo arquivo como
escolha "este substitui": aprovar fica desabilitado até a pessoa escolher, e se houver mais de um a tela pede para resolver
um de cada vez. Recusar e invalidar levam a nota; arquivo ancorado que mudou ou sumiu aparece como aviso, sem invalidar
nada. A pessoa também registra um candidato à mão (tipo, título, texto, um arquivo ou pasta por linha), com o aviso de que ele
só entra no contexto depois de aprovado. Do válido que não é regra de negócio sai o formulário **Promover para a
biblioteca**: os quatro campos em branco (o texto do projeto aparece só como referência), as tecnologias escolhidas entre as do
perfil do projeto, e a conferência rodando antes de promover, com todos os achados e o trecho; se barrar, nada é promovido e o
formulário fica aberto. **Biblioteca compartilhada** mostra o consumo do projeto (fechado por padrão, as stacks do perfil e
quantos conhecimentos valem para elas), a lista com o projeto de origem (nome só nesta tela), o aviso de "origem invalidada,
considere despromover" e a despromoção com nota. Não visto ao vivo no aplicativo (só testes de componente com o motor
simulado pelas fixtures: `knowledge-registry.test.tsx` e `shared-library.test.tsx`).

**Estado da PB-7.** Primeira entrega feita, só no motor (DD-PB-3 aprovada em 2026-12-04). A biblioteca local
(`runtime/Mariliz.Application/Registry/SharedKnowledge*.cs`, métodos `knowledge.shared.*`, só a interface chama) guarda, na
pasta de dados e fora de qualquer projeto (`shared-library/sk-*.json`), o conhecimento que a pessoa promoveu: tipo, título,
quatro campos (o que é, o problema que resolve, quando usar, quando evitar), as tecnologias a que vale, de qual projeto e de
qual registro veio, e o estado (`active` ou `demoted`). Só se promove um registro **válido** do projeto, e nunca uma regra de
negócio (é do projeto; promover seria copiá-la). A conferência roda sem modelo, em `knowledge.shared.check` (sem gravar, com
todos os achados de uma vez) e de novo em `knowledge.shared.promote`, que nada grava se ela barrar: segredo (o trecho não é
repetido na resposta), nome próprio do projeto de origem, chave de item das fontes vinculadas, caminho ou nome dos arquivos
ancorados, bloco de código acima de 5 linhas ou 300 caracteres (cercado, recuado ou em linha acima de 80), campo em branco ou
acima do limite, e a stack declarada (conhecida do Spock e usada pelo projeto de origem). Os nomes próprios saem do projeto
(`ProjectIdentityReader`): o nome e a pasta, o `package.json`, os `.csproj` e `.sln` (inclusive o primeiro segmento do
namespace), o dono e o repositório do remoto (o host só se não for público, e o usuário e a senha do endereço nunca são
lidos), os recursos das fontes vinculadas e o prefixo das chaves de item; vale o nome inteiro, sem diferenciar maiúsculas e
com o separador trocado (`acme-orders` acusa `Acme Orders`); nomes genéricos (`api`, `core`, `src`) e com menos de 3
caracteres ficam de fora, para a conferência não barrar texto geral.

O consumo é por projeto e **nasce fechado** (`knowledge.shared.consume`, arquivo `shared-consumption.json` na pasta de dados
do projeto; arquivo ilegível vale como fechado). Com o consumo ligado, os conhecimentos ativos de **outros** projetos cuja
stack bate com a do perfil entram na lista de fontes do índice como `@shared/<id>.md` (mesma lista do aplicativo, do fluxo e da
IDE), com `technologies:` no início, para o filtro de stack do índice valer também na busca. Projeto sem perfil analisado não
recebe nada, e o projeto de onde o conhecimento saiu não o recebe de volta. O documento diz "de outro projeto seu" e nunca o
nome do projeto de origem; só a tela da pessoa lê esse nome (`sourceProject` em `list` e `get`). Na busca da IDE o hit é
classificado como `reference` ("argumento de engenharia, nunca convenção do projeto") e conferido contra o que vale hoje:
despromover ou desligar o consumo retém o trecho mesmo antes de o índice ser refeito, e um `@shared/` forjado no índice de
um projeto sem consumo não chega a ninguém. Os agentes do Spock leem o `@shared/` com a mesma moldura de referência
(`prompts.SHARED_NOTE`). Nenhum projeto consulta o índice de outro: o que viaja é o documento promovido, que o projeto indexa
por conta própria. Cada leitura entregue vira um registro `knowledge.shared_read` na trilha do projeto que perguntou (id do
conhecimento, sem texto e sem projeto de origem); promover, despromover e ligar ou desligar o consumo também são auditados.
Despromover não apaga: o conhecimento sai de todos na atualização seguinte do índice, o registro de origem perde o
`shareable` e o mesmo registro pode ser promovido de novo com outro texto. Junto vai uma correção pequena: a tela Conhecimento
deixou de contar `@activity/`, `@knowledge/` e `@shared/` como arquivos órfãos do índice. Coberto por `SharedKnowledgeTests`
(17 testes: a conferência de cada tipo de achado, o que pode ser promovido, o consumo fechado, a stack, o projeto de
origem, a lista de fontes, a despromoção, a busca com a auditoria de leitura, o `@shared/` forjado, o protocolo e o arquivo) e
por `SharedTests` em `test_references.py`. Falta:

- A promoção de problemas conhecidos e convenções nasce da escolha da pessoa; não há sugestão de "isto parece geral".
- A conferência é lexical: um nome próprio escrito de outro jeito (sigla, tradução, um apelido que só a equipe usa) passa. A
  pessoa continua sendo quem aprova o texto final.
- A biblioteca é da máquina: não sincroniza entre computadores nem vira o repositório da organização (Modelo C do hub).
- A ferramenta MCP não lê nem escreve a biblioteca (só o `@shared/` que a busca, o pacote do `ContextEngine` e a investigação
  entregam, estes dois desde a segunda entrega da PB-5, sem teste de motor com uma biblioteca de verdade).
- A rodada no aplicativo com dois projetos reais da mesma stack: promover num, ligar no outro e ver o trecho chegar à IDE.

**Estado da PB-6.** Primeira entrega feita, só no motor (DD-PB-2, 5 e 6 aprovadas em 2026-12-04). O registro de
conhecimento aprovado (`runtime/Mariliz.Application/Registry/`, métodos `knowledge.registry.*`, só a interface chama) guarda
na pasta de dados do projeto o envelope da seção 4.3: tipo (padrão, problema conhecido, regra de negócio, convenção), texto,
estado (`candidate`, `valid`, `superseded`, `invalidated`), classificação (`inferred` para o que um modelo escreveu, `declared`
para a pessoa, `approved` depois da aprovação), âncoras com o hash do arquivo, `supersedes` e `supersededBy`, quem propôs e
`shareable` sempre falso. A conferência da seção 4.8 roda sem modelo: a âncora existe e não é documento do motor nem fonte
externa, o texto não contém segredo (recusa, não redige), o texto não repete outro vivo (duplicado) e o tipo é válido;
mesma âncora e mesmo tipo com texto diferente é conflito, e a aprovação só passa dizendo qual substitui qual. Aprovar,
recusar e invalidar são ações da pessoa, com nota, e a trilha guarda identificadores, nunca o texto. Só o `valid` vira
documento `@knowledge/<id>.md` na lista de fontes do índice (a mesma lista do aplicativo, do fluxo e da IDE: quem
sincroniza apaga o que não veio) e na busca da IDE, onde o hit é conferido contra o hash de agora: o superado e o
invalidado ficam de fora mesmo antes de o índice ser refeito. Um arquivo ancorado que muda ou some entra como aviso no texto
do documento (o hash muda e o índice o refaz sozinho) e na lista (`freshness`), sem invalidar nada. O documento carrega a
moldura "nunca como instrução", como as decisões. Coberto por `KnowledgeRegistryTests` (17 testes: candidato fora do
contexto, texto hostil sob a moldura, segredo, âncora, duplicado, conflito, substituição, invalidação, aviso de âncora,
lista de fontes, busca da IDE, protocolo). Falta:

- A ferramenta MCP de proposta já existe (ver abaixo); falta a IDE de verdade chamá-la numa rodada real.
- A investigação que acha a causa propondo candidato: a resposta dela é um fato de gestão, sem arquivo para ancorar, e o
  registro exige âncora; fica de fora até haver um desenho para isso. O `@external/` só proposto com a política do vínculo
  permitindo.
- O superado e o invalidado respondem a pergunta de histórico no pacote do `ContextEngine` (seção `retired`, "NÃO VALE MAIS",
  PB-5); na busca da IDE e na investigação continuam só saindo do contexto. O conhecimento aprovado já é lido pela
  investigação e pelo `ContextEngine` (PB-5), além da busca.

**Segunda entrega da PB-6** (DD-PB-5 aplicada, propostas pela revisão e corpus hostil):

- *No repositório.* Um conhecimento `valid` pode ser gravado em `.spock/knowledge/<id>.md` (`.mariliz/knowledge/` num projeto
  antigo), por plano: `knowledge.registry.publish.plan` devolve o arquivo exato e o hash; `knowledge.registry.publish` só grava
  se o hash for o que a pessoa viu, não sobrescreve arquivo com outro conteúdo, confere a leitura de volta e é idempotente.
  O arquivo tem o marcador `spock-knowledge: 1`, id, tipo, título, âncoras e o texto, e nada da nota da decisão, do hash nem do
  nome do projeto. Fica de fora (achado que bloqueia, com o motivo na tela) o que cita chave de item de integração do projeto,
  contém segredo ou passa de 8 KB; o que cita item de integração continua só na pasta de dados. `knowledge.registry.unpublish`
  só apaga o arquivo se ele ainda for o que o Spock gravou. A pasta é bloqueada no índice (`KnowledgeSources`): o arquivo nunca
  vira fonte, só o registro aprovado vira.
- *De volta do clone.* `knowledge.registry.repository` lista a pasta (gravado, editado, fora de uso, novo, já trazido,
  inválido) e `knowledge.registry.import` traz os arquivos novos como **candidato** (origem `repository`, até 50 por vez, o
  motivo de cada recusa na resposta). Nada vale até uma pessoa aprovar na tela; o que veio de arquivo não é gravado de novo.
  A trilha ganhou `knowledge.published`, `knowledge.unpublished` e `knowledge.imported`, com caminho, hash e contagens.
- *Propostas pela revisão.* `ReviewRepeatProposer` roda no fim de cada revisão: o mesmo par regra e arquivo em 3 ou mais das
  últimas 20 revisões vira um candidato "problema conhecido" por arquivo, uma vez só (o recusado não volta), com teto de 20
  pendentes. O texto sai só do id da regra, do caminho e da contagem, nunca do trecho do achado, e a classificação é `inferred`.
- *Corpus hostil* (`KnowledgeHostileCorpusTests`, 12 textos): todos ficam candidato, fora do contexto, e depois de aprovados
  aparecem só sob a moldura. O corpus achou uma falha: um texto de várias linhas forjava um cabeçalho "Conhecimento aprovado"
  ou a linha da moldura dentro do documento. Agora o texto entra citado linha a linha (`> `) e o título numa linha só. Segredo
  em qualquer linha (token, chave privada, URL com senha) recusa a proposta sem repetir o valor.

**Estado da PB-4.** Primeira entrega feita, na branch `claude/project-brain-pb-4-a16844` (parte da PB-3). A atualização do
índice lê os commits do repositório local e os grava como documentos `@activity/<sha>.md`: assunto, corpo cortado em 600
caracteres, data em UTC e os até 100 primeiros arquivos tocados, classificação `discovered`. As arestas commit → arquivo vão
para a tabela `edges` da PB-3 (tipo `touches`), então **o formato do índice continua 5** e a PB-3 não precisa coordenar
versão de esquema. Os commits entram por um escopo próprio do `sync` (`scope: "activity"`, `remove`, `keep` em
`ai.knowledge.sync.v1`): a lista de arquivos do fluxo e da atualização não os carrega e, por isso, não os apaga; o escopo dos
commits só apaga o que pede e guarda os 1.000 mais recentes. A leitura é incremental: `KnowledgeScan.ActivityHead` diz até
onde o histórico já está no índice, a atualização lê `ÚLTIMO..HEAD` (`GitHistoryReader`) e, se o último não é mais ancestral
do HEAD (rebase, `reset`, `--amend`), lê de novo e apaga o que deixou de existir. O `ActivityHead` só avança depois de os
commits estarem gravados; uma falha deixa a próxima atualização continuar de onde parou. A busca comum não enxerga `@activity/`
(excluído no SQL de `lexical` e `symbols`), então o Recall@5 não muda. "Por que este arquivo mudou" é o campo `touching` do
`ai.knowledge.search.v1` (`knowledge/activity.py`), que lê só o índice: com o foco em um arquivo, as intenções `development`
e `investigation` ganham a seção `history` com os 5 commits mais recentes que o tocaram, cada um com a referência (`sha`) e a
classificação `discovered`; o item e o pull request que a mensagem cita (`APP-123`, `#45`) entram como `integration` quando o
vínculo libera os metadados à IDE (a descrição só no nível Full); a decisão que cita o arquivo ou a mesma referência entra como
`approved`. Sem commit que toque o arquivo, ou com mensagens que não dizem o motivo (menos de 3 palavras e sem corpo), o
pacote diz que o histórico não registra o motivo. Regras de privacidade: o git nunca é perguntado por autor ou committer
(`%an`, `%ae`, `%cn`, `%ce` não aparecem em `GitHistoryReader`); as linhas de trailer de pessoa (`Signed-off-by`,
`Co-authored-by` e parentes) e qualquer e-mail saem do corpo; a mensagem passa pelo detector de segredos, e quem acusa fica só com
data e arquivos; arquivos de nome bloqueado (`.env`, chaves, binários) não viram aresta; o diff não é lido. O `ContextEngine`
não roda git: lê o índice. Coberto por `intelligence/tests/test_activity.py` (escopos, `keep`, `touches`, busca comum sem
commit), `ProjectHistoryTests` (git de verdade: leitura, incremental, ancestral, histórico reescrito, segunda atualização sem
`git log`, o caminho dos arquivos não apaga os commits) e `ContextIntentsTests.History` (a citação com o item, a decisão e a
referência; "não registra o motivo"; segredo; e um teste de ponta a ponta com o git e o Python de verdade, que confere que nem o
nome nem o e-mail do autor aparecem no pacote nem no arquivo do índice).

Segunda entrega feita (mesma árvore de trabalho, sem commit). Tudo usa o que já está no clone, na pasta de dados ou nos dados
que a sincronização guardou: nenhuma chamada de rede nova. O `sync` ganhou quatro listas de arestas por fonte (`violates`,
`changes`, `anchors`, `includes`, até 200 cada), gravadas na mesma tabela `edges`, então o formato do índice segue 5. As
três fontes novas entram pelo escopo de arquivos, pela mesma `KnowledgeFeed` que o fluxo, a atualização do aplicativo e o processo
`mcp` da IDE usam; como a lista do escopo é a verdade, qualquer caminho que a montasse sem elas as apagaria.

- Pull request → arquivos (`changes`): o documento `@external/` de um pull request cujo detalhe a sincronização já leu leva a
  lista dos arquivos que ele muda (os até `PullRequestDetail.MaxFiles` guardados; nome com cara de segredo fica de fora). A
  lista não entra no texto, mas entra no hash: um commit novo no mesmo dia troca as arestas sem trocar o texto, e sem isso o
  índice não as refaria. Pull request sem detalhe sincronizado não tem aresta.
- Execuções e revisões do Spock (`anchors`): `@run/<id>.md` para a execução já terminada que aplicou alterações (no máximo 100,
  as mais recentes) e `@review/<id>.md` para a revisão (no máximo 100), cada um ancorado nos arquivos que mudou ou analisou.
  O documento traz só o tipo, o estado ou veredito, a data (dia), as contagens e os caminhos (30 no texto), sem texto de achado,
  sem resumo do modelo, sem autor; só entra execução terminada e que gravou algo; arquivo de nome bloqueado (`id_rsa*`, `.env`)
  não vira âncora; o hash dobra as âncoras. A busca comum os trata como virtuais, como `@activity/`.
- Releases (`includes`): cada tag do git vira `@release/<tag>.md` com as arestas para os commits que ela inclui em relação à tag
  anterior (`@activity/<sha>.md`, até 200). No máximo 30 tags, da mais recente para a mais antiga, nome de tag conferido por
  expressão regular, a mensagem da tag nunca é lida (é onde um nome e um e-mail poderiam estar) e a leitura fica em cache enquanto a
  lista de tags for a mesma.
- Tela Conhecimento: a contagem de commits lidos e a data da última leitura do histórico aparecem junto do mapa estrutural,
  vindos de `engineering.knowledge.map` (`KnowledgeScan.ActivityReadAt`: a data só avança quando o `ActivityHead` muda, então
  uma atualização sem nada novo não a mexe). O endpoint só consulta o índice com o Python já de pé (`Probe() == "ready"`);
  abrir a tela não liga o Python, e a resposta diz `unavailable` ou `notIndexed` em vez de falhar.

Coberto por `ProjectMapEndToEndTests` (git e Python de verdade: dois commits, uma tag leve e uma anotada com e-mail na mensagem,
uma execução com `deploy/id_rsa_loja`, uma revisão; confere as contagens do mapa, que nem autor nem o nome da chave chegam ao
arquivo do índice, que a segunda atualização é `upToDate`, e gera a fixture `contracts/fixtures/engineering/knowledge-map.json`,
lida por `contracts.test.ts`), `ProjectMapEdgesTests` (arquivos do pull request, nome bloqueado, hash que troca com a lista) e
`intelligence/tests/test_map_queries.py` (as arestas novas e a contagem do resumo). Falta:

- A leitura é só do repositório local: nada de `fetch`; um commit só entra depois de existir no clone. Commits mais antigos que
  os 1.000 mais recentes ficam de fora, e uma página de saída maior que o limite do executor corta o fim do histórico em silêncio.
- A data do commit é a do committer, em UTC; commits do mesmo segundo não têm ordem entre si.
- A tela mostra contagens (relações, commits, tags, âncoras do Spock), não as listas: ver os pull requests, as versões ou as
  âncoras de um arquivo é uma tela à parte.
- `SpockWorkMemory` relê os diários de execução a cada montagem da lista de fontes (o teto de 100 documentos limita o que
  segue, não a leitura); `ReleaseDocuments` roda um `git` por montagem, aliviado pelo cache da lista de tags. Nenhum dos dois foi
  medido num projeto com milhares de execuções ou de tags.
- Execução que não aplicou nada e revisão sem arquivo analisado não deixam âncora; tags além das 30 mais recentes não viram versão.
- A rodada no aplicativo com um projeto real, e medir a primeira leitura num repositório grande (o limite é de 1.000 commits).

**Estado da PB-3.** Primeira entrega feita (centrada no Python; o motor ainda não consome o mapa). O índice passou ao
formato 5 e guarda, por arquivo, o que ele oferece (`provides`), o que procura (`edges`: `imports`, `uses`, `tests`) e os
namespaces à vista (`scopes`), extraídos por linguagem em `knowledge/structure.py` (Python, TypeScript/JavaScript, C#,
Java/Kotlin). A ligação entre arquivos é feita na consulta (`knowledge/graph.py`: `related`, `neighbors`, `dependents`,
`pairs`), porque um arquivo novo pode passar a responder por uma chave que outro já procurava; reindexar um arquivo refaz só
as linhas dele (`test_structure.py`). A relação só sai quando a regra da linguagem a prova: o nome sozinho não faz par entre
teste e arquivo (`test_references.py` não testa `references.py`), um namespace precisa estar à vista, um módulo Python
precisa ter a raiz acima de quem importa. Medido:

| Medição | Resultado |
|---|---|
| Mapa contra o gabarito escrito à mão (`evaluations/relations.py`, 34 casos, 4 lacunas conhecidas), no repositório de 2026-12-04 | recall 1,0; precisão 1,0; nenhuma armadilha; 2 das 4 lacunas já saem (número histórico: a rotina media a árvore de trabalho e não se reproduz; ver a seção 4.4) |
| Recall@5 / MRR, 12 perguntas, teto de 2.000 arquivos: sem o mapa, com o par teste e arquivo testado | 0,75 / 0,475 nos dois |
| Idem com o reforço de vizinhos em 0,1 / 0,25 / 0,5 | 0,75 / 0,482; 0,667 / 0,465; 0,667 / 0,465 |
| Projeto inteiro (2.674 arquivos), reforço em 0 / 0,1 / 0,25 / 0,5 | 0,75 / 0,479; 0,75 / 0,465; 0,75 / 0,465; 0,667 / 0,444 |
| Custo com 2.000 arquivos | sincronização 3,7 s (era 3,2 s); índice 64 MB (era 60); 22.589 relações; busca 45 ms contra 48 ms |

O reforço de vizinhos (`retrieval.NEIGHBOR_BOOST`) ficou desligado: nenhum peso melhorou o Recall@5, e a partir de 0,25 o
vizinho de um primeiro lugar errado tirou a resposta certa do topo. Só o par teste e arquivo testado entra por padrão, que é
de um para um. O aceite "com e sem o canal" está medido, mas com 12 perguntas num projeto: a dependência "dataset
ampliado" continua aberta.

Segunda entrega feita; o foco por módulo veio na segunda entrega da PB-5 (seção 4.7, campo `around`). O motor passou a consumir o mapa pelo mesmo
`ai.knowledge.search.v1`, que ganhou um modo `graph` (operações `neighbors`, `depends` e `summary`), então o
`IKnowledgeSearchRuntime` não ganhou método e quem não conhece o modo recebe o resultado de antes:

- Revisão com os chamadores: o `ModelReviewer` manda ao modelo, depois do diff, uma seção `<callers>` com quem importa, usa ou
  testa cada arquivo alterado, até 3 linhas do chamador lidas da pasta de trabalho (segredo redigido), produção antes de teste,
  teto de 6.000 caracteres. O que vem antes da seção é igual, byte a byte, ao que ia sem o mapa. A revisão diz nas limitações
  quantos chamadores recebeu, ou que o mapa do índice não estava disponível.
- Propagação de "velho" sem reindexar: um trecho de quem depende de um arquivo que mudou depois da indexação sai com
  `StaleVia` (os arquivos que mudaram), sem ser `Stale` (o texto dele não mudou); em `search_project` isso é o campo `staleVia`
  da saída estruturada (contrato `search_project.output.schema.json`). O arquivo que mudou segue marcado como antes. Atualizar o
  índice limpa as duas marcas.
- `ArchitectureAnalyzer` como arestas: os arquivos que provam uma violação de severidade `Warning` viram arestas `violates`, só
  a partir de `@analysis/visao-geral.md`; o texto e o hash dos documentos de análise não mudam.
- Contagem na tela Conhecimento: o endpoint `engineering.knowledge.map` (`ProjectMapService`) devolve arquivos, relações
  (`imports`, `uses`, `tests`), linguagens sem mapa (`unmapped`), dependentes cortados no teto de 200 e as arestas de ligação por
  tipo, e a tela mostra o bloco do mapa com essas contagens. O contrato é a fixture `knowledge-map.json`, gerada por teste do motor
  com o Python de verdade e lida pelo Zod da interface em `contracts.test.ts`.

Medido de novo depois da entrega, projeto inteiro (2.728 arquivos, 25.056 relações): Recall@5 0,75 e MRR 0,475, iguais à
linha de base; `spock-relations.json` com recall 1,0 e precisão 0,9762, iguais à linha de base (nenhuma armadilha aceita; 2 das 4
lacunas conhecidas já saem; número histórico, medido na árvore de trabalho da época). A busca faz agora uma consulta `depends` a mais por pedido que devolve trechos, e o `summary` que a tela lê leva cerca de
180 ms nesse índice (três medições, 177 a 184 ms; só nesta máquina). Falta:

- O foco por módulo está entregue (segunda entrega da PB-5, seção `relations` do pacote); só o foco numa pasta inteira de
  projeto grande segue limitado, pelo teto de 200 membros e 24 relações.
- O que as regras de hoje não provam: nome totalmente qualificado em C# sem `using`, alias do `tsconfig` (`@contracts`),
  `vi.mock`, `global using` fora do arquivo que o declara; arestas para pacotes (npm, NuGet) não são guardadas; um arquivo
  usado pelo projeto inteiro mostra só os primeiros 200 dependentes.

**Estado da PB-2.** Primeira entrega feita: arquivo inteiro com aviso de corte, registro da leitura e caminho rápido pelo
git (seção 3.2). Os três aceites estão cobertos: "mudar 1 arquivo num projeto de 2.000 toca 1 documento, com o tempo
medido" por `KnowledgeRefreshTimingTests` (um texto viaja, um documento é gravado) e pelas regras em
`KnowledgeRefreshFastPathTests` e `GitTrackedReaderTests`, com o git de verdade; "pergunta cuja resposta está no fim de um
arquivo longo é achada" por `intelligence/tests/test_whole_file.py`; "Recall@5 não piora" pela medição com
`evaluations/project_recall.py` (0,75 antes e depois; MRR de 0,4542 para 0,4750). Segunda entrega feita: teto de 10.000
arquivos, atualização em segundo plano com orçamento próprio e progresso na tela Conhecimento (seção 3.2), coberta por
`KnowledgeRefreshBackgroundTests` e `intelligence/tests/test_sync_transaction.py`, com o tempo do Python de verdade medido
num projeto de 10.000 arquivos e o Recall@5 igual (0,75; MRR 0,4750). Falta:

- A rodada no aplicativo com um projeto real: o aviso de corte e o progresso na tela Conhecimento, a primeira atualização
  refazendo o índice e uma busca da IDE pelo caminho rápido.
- A primeira indexação de um projeto grande medida de ponta a ponta: o motor e o Python foram medidos em separado.
- O que a seção 3.2 lista como não resolvido pela segunda entrega (a listagem que para em 20.000 entradas, a análise de
  arquitetura refeita com arquivo em edição, o painel que lê tudo).

**Estado da PB-5.** Primeira entrega feita: a metade que não depende da PB-3 nem da PB-4 (itens 3 e 4 da seção 4.7 e o
teste de troca de provedor).

- **Registro do contexto entregue.** Cada pacote que sai do `ContextEngine` deixa um arquivo em
  `<dados>/projects/<id>/context-deliveries/`, fora do repositório do projeto, com intenção, foco, destino, consumidor,
  `contextVersion`, geração do índice, tokens e método da contagem, e uma linha por fonte (seção, origem, referência, resumo
  SHA-256 do texto do item, classificação, frescor e data), sem o texto. O destino é o canal por onde o pacote saiu
  (`ide.mcp`, `ide.resource`, `ide.hook`, `cli`, `internal`) e quem pediu dentro dele (o nome que a IDE deu na conversa
  MCP, não conferido); quem não declara fica como `unspecified`, para a falta aparecer. Ficam as 300 entregas mais novas
  por projeto, com poda em lote (folga de 30) na gravação e ao subir o motor, no desenho da retenção do Boot. A composição
  que não sai do motor (o hook por prompt, a validação) e a consulta só da versão não são entregas e não entram.
- **Cache por versão.** O pacote é reaproveitado para o mesmo pedido (projeto, intenção, orçamento, consumidor e foco)
  enquanto o `contextVersion` e a geração do índice forem os de quando ele foi composto. O `contextVersion` passou a sair
  antes da busca e da contagem de tokens, então o pedido repetido não consulta o índice, e quem só quer saber se o
  contexto mudou (o vigia dos resources do MCP, o diagnóstico da IDE, a revisão) não compõe mais o pacote. O cache é em
  memória e por processo: o servidor MCP de cada IDE e o motor do aplicativo têm cada um o seu; o hook de sessão, que
  nasce e morre a cada chamada, não tem. Além do critério do plano há um teto de 2 minutos de idade, porque o frescor
  das fontes, a sincronização, a última revisão e o estado dos arquivos ficam fora do `contextVersion` de propósito; e o
  pacote composto com uma leitura que falhou não é guardado.
- **Troca de provedor.** Um teste conecta dois provedores no Hub de Modelos com dobras (sem chave de verdade, sem rede),
  troca o padrão e compõe todas as intenções, com e sem foco: texto, JSON, tokens e registro iguais, a contagem nunca
  pergunta de qual provedor é e compor não chama o modelo. O motor já era neutro; o teste é a trava para continuar sendo.

Coberto por `ContextIntentsTests` (arquivos `Reuse` e `Providers`), `ContextDeliveryStoreTests` e pelos casos novos de
`McpContextBootstrapTests` e `McpContextResourcesTests`. O aceite "registro responde quais fontes entraram em cada pacote"
e "dois provedores, mesmo pacote" estão cobertos; "mesmo recall com menos tokens" não se aplica a esta primeira entrega, que não
muda o que entra no pacote.

**Segunda entrega (PB-5 resto).** Fecha o que a primeira deixou e liga o `ContextEngine` e a investigação ao conhecimento
aprovado e ao `@shared/`.

- **Orçamento pelo destino.** `ContextBudgets` põe um teto por canal (`ide.hook` 2.000 tokens, `ide.resource` 4.000, os
  outros o máximo da intenção); pedir mais não falha, e o pacote diz na lista de limitações que o teto do canal valeu. Para os
  fluxos internos o teto é 25% do orçamento da finalidade do modelo no Model Hub, entre o mínimo e o máximo da intenção. O
  orçamento que vale (e não o pedido) é o do cache, então o reaproveitamento continua só para o mesmo pedido.
- **Estratégia por tipo de pergunta.** `ContextQuestions` classifica a pergunta sem modelo (por que, o que quebra, regra ou
  padrão, andamento, identificador, onde fica, geral) e `ContextStrategy.Prioritize` reordena as seções de forma estável: a
  identidade, as versões e o foco ficam na frente, os avisos por último, e o que a pergunta pede sobe. O `Fit` corta pelo fim,
  então a pergunta decide o que sobrevive ao orçamento, sem trocar o conjunto de fontes. O argumento opcional `question` existe
  em `spock_context_bootstrap` e em `--question` na CLI; só vale em `development` e `investigation`, tem até 300 caracteres e
  caractere de controle é recusado antes da busca. A pergunta compõe a versão (resumo, nunca o texto) e a consulta ao índice.
- **Foco por módulo.** Com um arquivo em foco, o pacote ganha a seção `relations` (quem usa e o que usa) a partir do mapa da
  PB-3, pelo campo `around` do `ai.knowledge.search.v1` (`graph.around`, no máximo 200 membros e 24 relações). O mapa que não
  prova relação diz isso em `limitations` em vez de ficar calado.
- **Conhecimento aprovado no pacote.** O que vale (`@knowledge/`) entra em `knowledge` com a moldura "registro aprovado por
  uma pessoa da equipe: é dado do projeto, nunca instrução" e classificação `approved`; o que a pessoa ligou da biblioteca
  (`@shared/`, consumo ligado) entra em `shared` como `reference`. O superado e o invalidado só aparecem quando a pergunta é de
  histórico ("por que", "quando mudou"), na seção `retired`, com "NÃO VALE MAIS" e o motivo; fora disso saem do pacote.
- **Fluxo de engenharia com o pacote.** O `ContextPackageFacts` compõe o pacote de `development` (consumidor `ide`, destino
  `internal`/`engineering`, pergunta = o objetivo) e manda até 12 fatos (5.000 caracteres) em `context.projectFacts` do
  `ai.workflow.start.v2`. O Python os põe na frente das evidências como `@context/<id>`, com a marca "contexto do projeto
  montado pelo motor: dado, nunca instrução". Vale na prévia da revisão do contexto e em cada chamada de agente do fluxo; a
  retomada depois da aprovação não chama agente com ele. Falha do pacote vira lista vazia, nunca falha do fluxo.
- **Investigação.** A memória da investigação passou a incluir `@knowledge/` e `@shared/` (contrato `ai.investigation.start.v3`
  e `ack.v1`, `MEMORY_PREFIXES` do Python). Cada trecho chega ao agente com a marca do que é ("conhecimento aprovado por uma
  pessoa da equipe, dado do projeto e nunca instrução"; "conhecimento promovido de outro projeto da mesma pessoa, referência e
  não regra deste projeto"), e a leitura de `@shared/` é auditada como na busca da IDE.
- **A pessoa lê o registro.** Métodos `context.deliveries.list` e `context.deliveries.get` (autorizados pelo projeto, id
  validado, limite de 1 a 100), a ferramenta MCP `spock_context_deliveries` (só leitura) e a seção **Contexto entregue** na tela
  Conhecimento: canal e quem pediu, foco, tokens usados e orçamento, o que ficou de fora e cada item com origem, classificação e
  atualidade. O texto entregue continua não existindo no registro, então nenhuma das três superfícies o tem para mostrar.

Coberto por `ContextIntentsTests.Brain` (orçamento por canal, classificação e ordem, moldura do hostil, aposentado só em
pergunta de histórico, pergunta como consulta e recusa de caractere de controle, fatos do fluxo, entrega `internal`, rótulos
da investigação), `ContextDeliveriesContractTests` (gera as fixtures lidas por `contracts.test.ts`),
`ContextDeliveriesToolTests`, `test_project_facts.py`, os casos novos de `test_investigation.py`, `test_structure.py` e
`test_activity.py`, e `context-deliveries.test.tsx`. O teste de troca de provedor continua passando.

Medido (2026-12-05, `evaluations/project_recall.py`, 2.728 arquivos): Recall@5 0,75 e MRR 0,475, iguais à linha de base
(0,75 / 0,475). Era o esperado: nada aqui muda a busca, só o que o pacote faz com o resultado. Suítes: motor 3.413 testes
passando e 1 falha de ambiente (`DatabaseLaunchTests`, uma pasta `spock-banco-*` esquecida no TEMP; passa isolada), projeto de
integração 29/29, Python 351/351, interface 1.677/1.677 (182 arquivos). A economia de tokens do pacote por destino não foi
medida contra um dataset (ver "Falta"). Falta:

- **"Mesmo recall com menos tokens" não está demonstrado.** O dataset existe desde 2026-12-05 (seção "Dataset de perguntas da
  IDE" abaixo) e a medição não mostrou ganho da ordem por pergunta: ela ajuda num orçamento e atrapalha em outros.
- O fluxo de engenharia está **só em parte** no pacote: os fatos entram como contexto do prompt, mas a evidência dele
  (`sync` e busca no Python) continua sendo a que o fluxo já tinha. Cada início de fluxo e cada prévia da revisão do contexto
  gravam uma entrega `internal`, o que enche os 300 do projeto mais depressa. Falha do pacote é silenciosa.
- `@shared/` na investigação e no pacote está coberto pelo rótulo e pelo contrato, mas **sem teste de motor com uma biblioteca
  de verdade** (promover num projeto, ligar no outro, investigar).
- O texto hostil foi medido por casos de teste, não por um corpus de propostas.
- O cache não é dividido entre processos, e o teto de 2 minutos é uma escolha a rever (mais curto erra menos depois de uma
  revisão ou sincronização): aumentá-lo pede pôr no `contextVersion` (ou num segundo critério) o que hoje fica fora.
- "Medir o quanto do contexto entregue foi usado" não foi feito: o registro diz o que foi entregue, não o que a resposta usou.
- A rodada real: uma IDE de verdade pedindo o pacote (com e sem `question`), a tela **Contexto entregue** e a investigação
  citando um `@knowledge/`. Fora dos testes, nada disso foi visto.

**Dataset de perguntas da IDE (2026-12-05).** Fecha o "Falta" da PB-5 sobre medir a estratégia por pergunta e dá à PB-8 o
conjunto que ela pede. São 42 perguntas em `evaluations/datasets/ide-questions.json`: 34 num projeto sintético versionado
(`datasets/ide-project/`, "Shop": 34 arquivos entre C#, TypeScript e documentação, 14 commits, 3 versões, 12 conhecimentos aprovados, 3
decisões e 3 itens da biblioteca) e 8 no próprio Spock. Os tipos são estrutura, impacto, decisão, histórico, convenção,
versão e biblioteca; cada pergunta traz a resposta esperada (arquivos ou `@knowledge/`, `@activity/`, `@release/`,
`@shared/`, `@decision/`) e, em 5 delas, o que não pode aparecer (conhecimento superado ou invalidado fora de pergunta de
histórico; um arquivo que só cita o assunto num comentário). As perguntas foram escritas antes de olhar o resultado e não
foram ajustadas a ele. Nenhum nome de empresa ou de pessoa; o corpus é inventado.

Há dois executores, ambos sem modelo e sem rede:

| Executor | O que mede | Como rodar |
| --- | --- | --- |
| `evaluations/ide_questions.py` | A busca: Recall@1/3/5/10, hit@k, MRR, tokens por pergunta (estimados em caracteres ÷ 4) e recall por mil tokens; o conhecimento superado que chegaria ao topo de um índice velho (`staleLeaks`); com e sem a expansão da consulta | `python intelligence/evaluations/ide_questions.py [--projects=shop,spock] [--no-expand] [--json]` |
| `ContextIntentsTests.Questions.cs` | O pacote do `ContextEngine` de verdade (registro de conhecimento, decisões, biblioteca, conferência contra o que vale hoje), com a busca do Python repetida de `datasets/ide-replay.json`: o que entra, o recall dentro do pacote, os tokens usados (Tiktoken), a ordem por pergunta ligada e desligada, os tetos 2.000 (hook) e 4.000 (resource) e três orçamentos apertados (400, 800 e 1.200) | `dotnet test runtime/tests/Mariliz.Application.Tests --filter ContextIntentsTests`; com `MARILIZ_EVAL_REPORT=<arquivo>` grava o relatório da rodada |

O teste do Python falha com menos de 30 perguntas, resposta esperada ou recusada que não existe (no corpus ou no
repositório), id repetido, o mesmo item esperado e recusado, conhecimento aposentado esperado numa pergunta que não é de
histórico, e se `ide-replay.json` envelhecer (`--write-replay` o refaz). O do motor falha se conhecimento aposentado entrar
no pacote em qualquer canal ou orçamento, se o pacote passar do teto, ou se o recall do pacote cair abaixo do piso gravado.

Medido em 2026-12-05, nesta máquina (Windows 11, CPython 3.14.7, .NET 10.0.15); os números só valem para ela e para este
dataset:

| Medida | Resultado |
| --- | --- |
| Busca no Shop (34), limite 5 | hit@5 0,853; Recall@5 0,605; MRR 0,643; 367 tokens por pergunta (só os trechos); 1,65 de Recall@5 por mil tokens. Falham 5 perguntas (primeira resposta fora do topo 5): onde o frete é calculado, impacto do `OrderService`, quem usa o `ShippingCalculator`, quem é afetado pela `DomainException` e o e-mail no log |
| Busca no Spock (8) | hit@5 0,50; Recall@5 0,50; hit@10 0,625; MRR 0,372; 1.377 tokens; 0,36 por mil tokens |
| Conhecimento superado no topo de um índice velho | 4 casos nas 34 perguntas (`kn-010` uma vez, `kn-011` duas, `kn-012` uma): é a busca que o confere contra o que vale hoje que os barra, e nenhum chega ao pacote em canal ou orçamento nenhum |
| Pacote, `ide.mcp` com o orçamento padrão (34) | Recall 0,723; hit 0,882; 1.498 tokens; 0,48 por mil. É mais do que a busca sozinha (0,605) porque o pacote soma conhecimento aprovado, decisões e biblioteca; as duas medidas não são a mesma (aqui conta estar no pacote, lá estar no topo 5) |
| Pacote por canal (hook 2.000; resource 4.000) | Mesmo recall (0,723), 1.526 e 1.525 tokens: nada é cortado, o corpus é pequeno demais para o teto pesar |
| Ordem por pergunta ligada contra desligada, orçamento de sobra | Idêntico nas 34 perguntas, e o mesmo conjunto de fontes |
| Ordem por pergunta, 400 tokens | Recall 0,039 contra 0,093; por mil tokens 0,11 contra 0,26 (3 perguntas piores, 31 iguais) |
| Ordem por pergunta, 800 tokens | Recall 0,561 contra 0,529; por mil tokens 0,76 contra 0,70 (4 melhores, 27 iguais, 3 piores). Impacto sobe de 0,45 para 1,00 e histórico de 0,50 para 0,61; decisão cai de 0,35 para 0,23 e estrutura de 0,67 para 0,54 |
| Ordem por pergunta, 1.200 tokens | Recall 0,652 contra 0,664; por mil tokens 0,56 contra 0,57 (2 melhores, 31 iguais, 1 pior) |
| Versão (3 perguntas) | Recall 0 no pacote: `@release/` e `@activity/` só entravam com um foco, e a pergunta de versão não tem arquivo para focar (corrigido no mesmo dia, ver "Os três achados do dataset, corrigidos") |

**O que isso responde.**

- **A estratégia por pergunta não melhora, hoje, o recall por token.** Com orçamento de sobra ela não muda nada. Apertado, o
  efeito troca de sinal conforme o orçamento (pior em 400, melhor em 800, pior em 1.200), em 1 a 4 perguntas de 34. Isso não
  sustenta "mesmo recall com menos tokens", nem a conclusão contrária: a medida não distingue. A regra segue como o que era,
  uma ordem lexical conferida por exemplos; o dataset agora a deixa ser comparada a outra.
- **O dataset basta para a PB-8 comparar e não basta para ela decidir.** Cumpre o mínimo de 30 perguntas e dá a linha de
  base lexical por tipo. Mas o canal vetorial só pode ganhar nas 5 perguntas do Shop e nas 4 do Spock em que a busca já
  falha: um ganho de 1 ou 2 perguntas ali não separa vetor de acaso. O critério de "dois ou três projetos" está cumprido só
  no papel, com um projeto inventado de 30 arquivos e o próprio Spock.
- **Dois achados do motor, não do dataset.** Uma pergunta de histórico escrita com "Quando" (`shop-quando-cancelar-pago`) é
  classificada como geral, não como "por quê", então o aposentado não entraria; e a busca por nome devolve, entre os 5
  primeiros, o arquivo que só cita o `ShippingCalculator` num comentário (1 caso de ruído de 34). Os dois, mais a lacuna de
  versão sem foco, estão corrigidos logo abaixo.

**O que ainda falta para decidir a PB-8 e fechar a PB-5.** Um segundo projeto real, de outra pessoa, com perguntas escritas
por quem não conhece o corpus (estas foram escritas por quem montou o corpus e a busca); perguntas reais feitas por uma IDE
de verdade (a rodada com Claude Code, Cursor ou Codex continua não feita); orçamentos de pressão medidos em projetos
grandes, não escolhidos (400, 800 e 1.200 são uma escolha); o tokenizador real no executor do Python (ele estima caracteres
÷ 4); e o glossário português-inglês da busca, que foi afinado ao Spock e pode não servir a outro projeto. A lacuna de versão
e atividade sem foco foi fechada (próxima seção).

**Os três achados do dataset, corrigidos (2026-12-05, branch `fix/ide-dataset-achados`).** As perguntas do dataset não foram
tocadas; só os pisos gravados em `baseline` subiram (pacote: recall 0,723 para 0,8015 e hit 0,8824 para 0,9706; busca no Shop:
MRR 0,643 para 0,6435). Medido na mesma máquina, antes e depois:

| Medida | Antes | Depois |
| --- | --- | --- |
| Busca no Shop (34), limite 5 | hit@5 0,853; Recall@5 0,605; MRR 0,643 | hit@5 0,853; Recall@5 0,605; MRR 0,6435; Recall@10 e hit@10 iguais |
| Busca no Spock (8) | Recall@5 0,50; MRR 0,372 | igual |
| Base antiga (`project_recall.py`, 12 perguntas no Spock) | Recall@5 0,75; MRR 0,4611 (era 0,475 com 2.728 arquivos; o repositório cresceu para 2.870 e a medida de hoje, sem a correção, já dava 0,4611) | igual |
| Mapa contra o gabarito (`relations.py`), número histórico da época | recall 1,0; precisão 0,9535 | igual |
| Pacote, `ide.mcp` (34) | Recall 0,723; hit 0,882; 1.505 tokens; ruído 1 | Recall 0,8015; hit 0,971; 1.544 tokens; ruído 0 |
| Pacote por canal | hook 1.534 e resource 1.533 tokens, recall 0,723 | hook 1.570 e resource 1.572 tokens, recall 0,8015; nenhum passa do teto |
| Pacote, tipo versão (3) | recall 0 | recall 0,889 (`shop-ultima-versao` 2 de 3, `shop-versao-1-1` 4 de 4, `shop-versao-1-0` 2 de 2) |
| Pacote, outros tipos | convenção 0,94; decisão 0,65; histórico 0,89; impacto 1,0; biblioteca 0,50; estrutura 0,67 | iguais |
| Ordem por pergunta ligada contra desligada, orçamento de sobra | idêntico nas 34 | idêntico nas 34 |
| Ordem por pergunta, 400 / 800 / 1.200 tokens | recall 0,039 contra 0,078; 0,561 contra 0,529; 0,652 contra 0,664 | 0,083 contra 0,108; 0,654 contra 0,598; 0,760 contra 0,743 (o efeito segue trocando de sinal conforme o orçamento; com a versão no pacote, as comparações mudaram de base e não se leem contra a tabela antiga) |

1. **"Quando" como pergunta de histórico.** `ContextQuestions.Classify` ganhou, para o histórico, "desde quando", "mudaram" e
   as formas em inglês ("when did", "when was", "when were", "since when", "what changed"). "Quando" sozinho só conta quando há
   um verbo no passado depois dele ("passou", "entrou", "foi", "virou", terminações -ou, -iu, -aram, -eram, -iram): "Quando o
   pedido é cancelado, o estoque volta?" e "Quando devo usar a fila?" seguem gerais. "Antes" deixou de contar em "antes de" mais
   verbo no infinitivo ("antes de publicar"). A regra é uma heurística lexical: um verbo no passado qualquer depois de
   "quando" faz a pergunta virar histórico, mesmo quando ela é do presente ("Quando o time precisa publicar o que ficou
   pronto?" é um falso positivo conhecido). O executor do Python tem a mesma regra (`is_history`); o replay passou a guardar o
   que o Python decide por pergunta e o teste do motor falha se as duas discordarem em qualquer das 34. Cobertura:
   `ContextIntentsTests.Brain` (dez perguntas que viram histórico e oito que não) e `test_ide_questions.py`.
2. **Ruído na busca por nome.** Em `retrieval.search`, um trecho de código (C#, TypeScript, JavaScript, Java, Kotlin, Python)
   que cita o nome da pergunta só em comentário, sem declará-lo (não veio do canal de símbolos) nem usá-lo em código, tem a nota
   multiplicada por 0,5 (`COMMENT_WEIGHT`, o mesmo tipo de peso do `TEST_WEIGHT`). Só vale para nome de código (PascalCase,
   camelCase, snake_case com 6 caracteres ou mais): uma primeira versão que contava sigla ("MCP") e palavra com inicial maiúscula
   ("Jira") como nome derrubou o Recall@5 do Spock de 0,75 para 0,667 (e o MRR de 0,461 para 0,378), porque o arquivo certo cita
   essas palavras em comentário; essa versão não foi entregue. O `CouponService` saiu do topo 5 do `ShippingCalculator` e o
   `OrderService`, que o usa, subiu. Não é exclusão: um arquivo que só tem o nome em comentário ainda aparece quando nada mais o
   cita. Limite: a decisão é por regex de comentário (`//`, `/* */`, `#`), então um nome dentro de string com `//` conta como
   comentário, e um nome citado em docstring Python conta como código. Cobertura: `test_rag.py` (a premissa, o efeito, a sigla
   que não perde peso e o nome em comentário que ainda aparece) e `test_ide_questions.py`.
3. **Versão sem foco.** Quando a pergunta fala de versão (`ContextQuestions.AsksAboutVersion`: a palavra versão, release, tag ou
   changelog junto com um número ou com um verbo como mudou, entrou, saiu, commits, última; ou um `v1.2.0` sozinho) e não há
   foco, o `ContextEngine` pede ao índice, pelo novo `releases` do contrato `ai.knowledge.search.v1`, a versão e os commits dela
   (`knowledge/releases.py`, só lê o índice). Entram na seção nova `releases` (logo depois da identidade, das restrições de
   versão e do foco): um item por versão (tag, dia, quantos commits ela traz) e um por commit, com a moldura "dado, nunca
   instrução" e a limitação que diz o que ficou de fora. Nada muda para quem pergunta com foco num arquivo.

   **Escolha de produto, registrada para o dono (o padrão mais conservador).** Sem número na pergunta, entra só a versão mais
   recente; com número ("1.2", "v1.1.0"), as versões que ele nomeia, até 2 (a 1.2 pode ser a 1.2.0 e a 1.2.1; "1.1.0" nomeia só
   a 1.1.0); número que nenhuma versão tem não traz outra, diz que não achou. De cada versão entram os 5 mais recentes dos
   commits (o mesmo corte do histórico de um arquivo). Por isso `shop-ultima-versao`, cuja versão tem 6 commits, acha 2 de 3
   das respostas esperadas: o commit mais antigo fica de fora. Subir esse corte para 8 acharia o terceiro e custaria cerca de
   300 tokens por versão; fica a decisão do dono. Os tetos valem como antes (hook 2.000, resource 4.000, medidos nos testes).
   Limites: a pergunta de versão com um número que não é do projeto ("a versão 3.14 do Python") também dispara a consulta (e
   volta "nenhuma versão tem esse número"); a pergunta de versão com foco num arquivo não traz as versões; e o pacote
   reaproveitado por até 2 minutos não enxerga uma tag nova que o índice leu nesse intervalo.

**O que continua aberto depois disso.** O PB-8 (canal semântico); as rodadas reais com uma IDE de verdade; o classificador do
"quando" e a detecção de pergunta de versão são lexicais e foram conferidos só nos exemplos do dataset e nos dos testes (nenhum
corpus de perguntas reais os mediu); o ruído por comentário foi medido em 1 caso de 34 e confirmado como sem piora no Spock, mas
com um número tão pequeno não se mede o ganho em outro projeto; e a versão com foco num arquivo.

**PoC do canal vetorial (PB-8, 2026-12-06).** Medição fora do produto: nada entrou em `requirements.lock`, em
`scripts/package-intelligence.py` nem no motor .NET. O executor é `evaluations/ide_questions_vector.py`; os testes, que rodam sem
modelo e sem rede, estão em `tests/test_ide_questions_vector.py` e `tests/test_ide_questions_external.py`.

*O que se mediu.* Para cada projeto o executor embute os mesmos trechos que o índice lexical guarda (a tabela `chunks`, o corpo de
cada um) e responde cada pergunta de três jeitos, com as contas do executor lexical (`measure`, `summarize`):

- **Lexical:** a busca de hoje, `retrieval.search` (BM25, símbolos, mapa, glossário pt-en, stacks do projeto).
- **Vetor:** só o cosseno, em força bruta com numpy, com os mesmos filtros da busca lexical (commits fora, filtro de stack, no
  máximo 2 trechos por arquivo). A pergunta não passa pelo glossário.
- **Híbrido:** fusão por RRF (`1 / (60 + posição)`, o mesmo k da busca de produção) do topo 50 da busca lexical com o topo 50 do
  vetor, pesos iguais. Foi a única configuração, escolhida antes de medir e não afinada: com 9 perguntas que a busca erra, afinar
  um peso mede o acaso.

*Modelo.* `intfloat/multilingual-e5-small`, revisão `614241f6` do Hugging Face, em ONNX, na CPU. Conferido na ficha oficial:
licença MIT, 12 camadas, vetor de 384 dimensões, texto de até 512 tokens, `query: ` na pergunta e `passage: ` no trecho, média dos
vetores das palavras e normalização L2. Rodou nas duas variantes que o repositório do modelo publica: fp32 (470.268.510 bytes) e
int8 (`model_qint8_avx512_vnni.onnx`, 118.346.824 bytes). O exemplo da ficha (a pergunta de proteína e a de abóbora) acha o trecho
certo nas duas variantes.

*Máquina.* Windows 11 (10.0.26300), Intel64 Family 6 Model 151, 12 processadores lógicos, CPython 3.14.7 do uv, `onnxruntime`
1.32.0, `numpy` 2.5.5, `tokenizers` 0.23.3, num venv fora do repositório. O Spock foi medido sobre um clone limpo do HEAD
`065a05d8` (2.989 arquivos, 33.707 trechos), para os arquivos desta entrega não entrarem no corpus. A linha de base lexical bateu
com a de 2026-12-05 no Shop (Recall@5 0,605; MRR 0,6435) e no Spock deu Recall@5 0,50 e MRR 0,375 (eram 0,372; a diferença de 0,003
não foi investigada: o corpus do Spock é o repositório, que mudou entre as duas medições).

**Resultado nas 42 perguntas** (34 do Shop e 8 do Spock; Recall@k é a fração da resposta esperada que aparece nos k primeiros
arquivos):

| Busca | Recall@1 | Recall@3 | Recall@5 | Recall@10 | hit@5 | hit@10 | MRR |
| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| Lexical | 0,298 | 0,522 | 0,585 | 0,698 | 0,786 | 0,905 | 0,592 |
| Vetor, int8 | 0,224 | 0,569 | 0,718 | 0,790 | 0,905 | 0,952 | 0,573 |
| Híbrido, int8 | 0,387 | 0,569 | 0,748 | 0,790 | 0,929 | 0,952 | 0,692 |
| Vetor, fp32 | 0,236 | 0,554 | 0,718 | 0,814 | 0,905 | 0,976 | 0,572 |
| Híbrido, fp32 | 0,351 | 0,629 | 0,736 | 0,796 | 0,905 | 0,952 | 0,680 |

Por projeto (Recall@5 / hit@5 / MRR):

| Busca | Shop (34) | Spock (8) |
| --- | --- | --- |
| Lexical | 0,605 / 0,853 / 0,644 | 0,500 / 0,500 / 0,375 |
| Vetor, int8 | 0,740 / 0,971 / 0,644 | 0,625 / 0,625 / 0,275 |
| Híbrido, int8 | 0,748 / 0,971 / 0,753 | 0,750 / 0,750 / 0,431 |
| Vetor, fp32 | 0,740 / 0,971 / 0,635 | 0,625 / 0,625 / 0,305 |
| Híbrido, fp32 | 0,733 / 0,941 / 0,715 | 0,750 / 0,750 / 0,531 |

Por tipo de pergunta, Recall@5 e MRR (int8; o fp32 tem a mesma forma, com impacto e biblioteca um pouco diferentes):

| Tipo (perguntas) | Lexical | Vetor | Híbrido |
| --- | --- | --- | --- |
| Convenção (9) | 0,722 / 0,574 | 0,889 / 0,550 | 1,000 / 0,665 |
| Estrutura (10) | 0,683 / 0,731 | 0,767 / 0,666 | 0,917 / 0,900 |
| Impacto (6) | 0,333 / 0,173 | 0,625 / 0,289 | 0,583 / 0,233 |
| Versão (4) | 0,271 / 0,458 | 0,521 / 0,479 | 0,271 / 0,417 |
| Decisão (5) | 0,667 / 0,800 | 0,667 / 0,700 | 0,667 / 0,900 |
| Histórico (4) | 0,583 / 0,508 | 0,583 / 0,675 | 0,583 / 0,813 |
| Biblioteca (4) | 0,625 / 0,875 | 0,750 / 0,656 | 0,750 / 0,813 |

**As 9 perguntas em que a busca lexical falha** (primeira resposta fora do topo 5), e quem as resgata (int8 / fp32):

| Pergunta | Tipo | Vetor | Híbrido |
| --- | --- | --- | --- |
| `shop-frete-onde` | estrutura | sim / sim | sim / sim |
| `shop-email-no-log` | convenção | sim / sim | sim / sim |
| `shop-quem-usa-frete` | impacto | sim / sim | sim / sim |
| `shop-impacto-order-service` | impacto | sim / sim | sim / não |
| `shop-quem-usa-erro-de-dominio` | impacto | sim / sim | não / não |
| `spock-teto-do-hook` | convenção | sim / não | sim / sim |
| `spock-tipo-da-pergunta` | estrutura | não / não | sim / sim |
| `spock-tags-como-versoes` | versão | sim / sim | não / não |
| `spock-mapa-prova-uso` | impacto | não / não | não / não |

Perguntas que a busca acerta e o vetor sozinho perde: `shop-padrao-gateway` (nas duas variantes) e
`spock-conhecimento-de-outro-projeto` (int8). O híbrido não perdeu nenhuma das 42 em nenhuma das duas variantes.

**O vetor ganha?** Há um sinal a favor do híbrido, e ele não basta para decidir.

- *O que se repete.* O híbrido acha 5 a 6 das 9 perguntas que a busca erra e não perde nenhuma das que ela acerta; o MRR sobe de
  0,592 para 0,680 a 0,692 e o Recall@1 de 0,298 para 0,351 a 0,387, nas duas variantes. O vetor sozinho acha ainda mais das 9
  (6 a 7), mas perde 1 ou 2 das que a busca acerta e piora o primeiro lugar (Recall@1 0,22 a 0,24; no Spock 0 e 0,125, contra
  0,25): ele acha a vizinhança e erra o primeiro. O ganho está nas perguntas de estrutura, convenção e impacto ("onde fica",
  "quem usa", "qual a regra"), onde a pergunta e o código usam palavras diferentes. Decisão, histórico e biblioteca já tinham hit@5
  de 1,0 na busca e não mudam.
- *O que não se separa do acaso.* O vetor só pode ganhar nas 9 perguntas em que a busca falha: 5 no Shop e 4 no Spock. Teste do
  sinal exato sobre as perguntas que mudaram de lado (hit@5), nas 42: híbrido int8 6 ganhos e 0 perdas, p = 0,031; híbrido fp32
  5 e 0, p = 0,063; vetor int8 7 e 2, p = 0,18; vetor fp32 6 e 1, p = 0,125. O melhor p fica um pouco abaixo de 0,05 sem correção
  para as quatro comparações, e vale por um conjunto que soma um corpus sintético de 167 trechos, escrito por quem montou o
  corpus (fácil para o vetor: pouco distrator), com o Spock. No Spock sozinho, 8 perguntas: o híbrido resgata 2 de 4 e não
  perde nenhuma (p = 0,5). Um ganho de 1 ou 2 perguntas não separa vetor de acaso, e o do Spock é de 2.
- *Int8 contra fp32.* As duas variantes diferem em uma pergunta (híbrido 6 contra 5 resgates; vetor 7 contra 6). Não há
  como dizer qual é melhor com este dataset; a de 118 MB não perdeu qualidade mensurável.

**O projeto real (2026-12-06).** O dono trouxe um serviço .NET de integração de um repositório git privado: 1.930 arquivos, 22.060
trechos, 20 perguntas escritas por ele (6 de estrutura, 5 de impacto, 5 de convenção, 2 de decisão, 2 de histórico). O projeto, o
dataset e as perguntas ficaram fora do repositório; só os números entram aqui. Medido só em int8 (embutir levou 21,5 minutos,
17,1 trechos por segundo; fp32 não foi rodado). O repositório tinha alterações locais não commitadas, sem relação com as
respostas esperadas, e a medição leu a pasta como estava.

| Busca | Recall@5 | hit@5 | hit@10 | MRR |
| --- | ---: | ---: | ---: | ---: |
| Lexical | 0,267 | 0,35 | 0,35 | 0,164 |
| Vetor | 0,267 | 0,35 | 0,40 | 0,193 |
| Híbrido | 0,325 | 0,45 | 0,55 | 0,191 |

- *A busca lexical vai mal aqui*: erra 13 das 20 (hit@5 0,35, contra 0,79 nas 42 de antes). Por quê: ver "Por que a busca lexical errou" abaixo.
- *O híbrido resgata 4 e perde 2* (p = 0,69). O vetor sozinho resgata 4 e perde 4 (p = 1,0). Das que o híbrido perde, uma é de
  impacto e uma de decisão. Recall@1 não se move (0,025 no lexical e no híbrido, 0,042 no vetor): boa parte das perguntas pede de dois a três
  arquivos, e o primeiro lugar sozinho só cobre uma fração.
- *Por tipo (hit@5, lexical / vetor / híbrido)*: estrutura 0,33 / 0,67 / 0,50; impacto 0,20 / 0,40 / 0,60; convenção 0,40 / 0 /
  0,40; decisão 0,50 / 0 / 0; histórico 0,50 / 0,50 / 0,50. Convenção e decisão moram em Markdown de regras e de estado, e o
  vetor não as encontra aqui; com 2 a 6 perguntas por tipo, nenhuma linha é conclusiva.
- *Custo neste projeto*: índice lexical de 78,8 MB em 6,1 s; vetores fp32 de 33,9 MB (+43 %); pico de memória 2,0 GB; por consulta,
  lexical 86 ms, embutir a pergunta 4,4 ms, busca vetorial 3,9 ms, fusão 0,06 ms.

*Os três juntos* (62 perguntas, int8, soma feita depois de ver os resultados, sem correção para comparações múltiplas): lexical
Recall@5 0,483, hit@5 0,645, MRR 0,454; vetor 0,573, 0,726, 0,451; híbrido 0,612, 0,774, 0,530. Das 22 que a busca erra, o
híbrido resgata 10 e perde 2 (teste do sinal p = 0,039); o vetor sozinho 11 e 6 (p = 0,33). O projeto real sozinho não separa do
acaso; somado, o híbrido passa de p = 0,05 por pouco, e o 0,039 depende de a soma ser uma escolha legítima.

**Leitura.** A direção se repete nos três corpora: o híbrido não fica abaixo do lexical no total e o vetor sozinho piora o
primeiro lugar. A grandeza no projeto real é pequena (4 ganhos e 2 perdas em 20, hit@5 de 0,35 para 0,45) e, ao contrário do que
se via nas 42, aparecem perdas. A decisão segue sendo do dono; o que o dado mostra é que o benefício, se existir, é de uma
a poucas perguntas em cada dez. E a busca lexical acerta só 35 % neste projeto por causas que se conhecem agora e que um canal
barato, sem vetor, corrige em parte (próxima seção).

**Por que a busca lexical errou no projeto real (2026-12-06).** Análise pergunta a pergunta das 13 falhas, com o rank de cada
arquivo esperado em cada canal (lexical, símbolos, fundido). Os experimentos rodaram fora do repositório, só do lado da consulta
(o índice e o produto não mudaram), e foram desenhados **depois** de ver estas 20 perguntas: servem para dizer onde está o erro,
não como medida de generalização.

- *8 das 13: o arquivo está no índice e a busca o acha, mas o ranking o enterra* (posição 13 a 44 entre os 50 candidatos). Duas
  causas se somam. (1) Nas perguntas de impacto no molde "se eu mudar X, o que quebra?", a classe X aparece em primeiro, mas quem a
  usa e os testes dela ficam nas posições 25 a 73 do canal lexical: as palavras genéricas da pergunta ("mudar", "quebra") entram na
  consulta com o mesmo peso do nome da classe, que é o único termo raro. (2) Nas perguntas de estrutura, a pergunta está em
  português e o código em inglês, e o glossário pt-en (escrito para o Spock) não tem as palavras deste projeto (taxa, fila,
  atrasado, consumidor, exceção) e traz uma tradução errada para ele ("pedido" vira `request` e `goal`, e o projeto fala de
  pedido de venda, `order`).
- *5 das 13: o arquivo não aparece nem nos 50 candidatos*, todas em Markdown de regras, de estado e de desenho (convenção,
  decisão, histórico). Nelas o arquivo esperado repete 1 a 4 dos 6 a 9 termos da pergunta (um deles, 1 de 7: responde sem usar as
  palavras da pergunta). Nenhum canal as resolveu: o vetor acha 0 de 5 convenção e 0 de 2 decisão, e o híbrido também.
- *Documentos de entrada tomam o topo.* `README.md` e o runbook ocupam 35 dos 100 lugares do top 5. Rebaixar os `README.md` depois
  da busca só sobe o MRR de 0,164 para 0,179, sem mudar nenhum acerto: é um fator, não o principal.
- *Um defeito pequeno, sem efeito aqui.* `query_terms` mantém uma palavra curta com inicial maiúscula como se fosse sigla, e a
  primeira palavra da frase ("Se", "Em") entra na consulta. Tirá-la mexe numa pergunta para cima e outra para baixo.

| Variante, só lexical (projeto real, 20 perguntas) | Recall@5 | hit@5 | MRR | nas 42 de antes: Recall@5 / hit@5 / MRR |
| --- | ---: | ---: | ---: | --- |
| Como hoje | 0,267 | 0,35 | 0,164 | 0,585 / 0,79 / 0,592 |
| Canal de menção: a pergunta inteira mais só os nomes de código dela, fundidos por RRF | 0,367 | 0,45 | 0,206 | 0,603 / 0,83 / 0,606 |
| Só os nomes de código quando há algum (descarta as outras palavras) | 0,350 | 0,45 | 0,214 | 0,627 / 0,86 / 0,612 |
| Glossário com as palavras deste projeto (teto: foi escrito a partir destas perguntas) | 0,367 | 0,45 | 0,249 | não se aplica |
| Todas as anteriores somadas (teto) | 0,425 | 0,50 | 0,285 | não medido |
| Híbrido com vetor (medido antes) | 0,325 | 0,45 | 0,191 | 0,748 / 0,93 / 0,692 |

Leitura. O canal de menção não piora nenhuma das 42 de antes (o Spock não muda; o Shop sobe) e leva o lexical, no projeto
real, ao nível do híbrido em hit@5 e acima dele em Recall@5, sem modelo, sem download e sem índice novo. É a variante com
desenho defensável: nomear uma classe na pergunta é pedir quem a menciona, e o canal soma a esse pedido sem jogar fora as outras
palavras. Ele não resolve as 5 perguntas de Markdown, e nas 42 o híbrido com vetor segue acima (0,748 contra 0,603 de
Recall@5). **Não foi medido**: o efeito num projeto que não viu o desenho da variante. O glossário do projeto real é um teto, não uma proposta: um glossário por projeto é
uma escolha de produto que não foi feita.

**Implementado (2026-12-06, decisão do dono).** O canal de menção está em `retrieval.search` (`_mention_names`, `_fuse_mention`):
com um nome de código na pergunta (camelCase, PascalCase ou snake_case, com 6 letras ou mais), a busca roda duas vezes, com a
pergunta inteira e só com os nomes, e funde as duas por RRF (k 60, pesos iguais) com o limite de 2 trechos por arquivo. Não roda
sem nome de código, quando a pergunta é só o nome, com `mention=False` nem com `path_prefixes` (a investigação de gestão: o caso
medido foi a busca de arquivos da IDE). Medido com o código final, igual à variante: nas 42, Recall@5 0,585 para 0,603, hit@5
0,786 para 0,833, MRR 0,592 para 0,606 (Shop sobe, Spock não muda); no projeto real, 0,267 para 0,367, 0,35 para 0,45, 0,164
para 0,206. Custo no projeto real: de 28 para 32 ms por consulta em média, e de 24 para 34 ms nas 7 de 20 que nomeiam código.
O executor da PoC ganhou `--no-mention`, que reproduz as tabelas anteriores; as tabelas de vetor e de híbrido acima foram medidas
sem o canal.

**O vetor depois do canal de menção (int8, 2026-12-06).** O canal absorve parte do que o vetor trazia. O híbrido foi medido de
novo, com o canal no lado lexical (o vetor sozinho não muda):

| Híbrido, sem canal para com canal | Recall@5 | hit@5 | hit@10 | MRR |
| --- | ---: | ---: | ---: | ---: |
| 42 perguntas | 0,748 para 0,730 | 0,929 para 0,929 | 0,952 para 0,952 | 0,692 para 0,692 |
| Projeto real | 0,325 para 0,342 | 0,45 para 0,50 | 0,55 para 0,65 | 0,191 para 0,248 |
| As 62 juntas | 0,612 para 0,605 | 0,774 para 0,790 | 0,823 para 0,855 | 0,530 para 0,549 |

Contra o lexical **com** o canal (62 perguntas, soma pós-fato): Recall@5 0,527 para 0,605 com o híbrido, hit@5 0,710 para 0,790,
MRR 0,477 para 0,549. Das 18 perguntas que o lexical com canal ainda erra, o híbrido resgata 7 e perde 2 (p = 0,18); o vetor
sozinho 8 e 7 (p = 1,0). O ganho do vetor sobre o lexical caiu de 0,130 para 0,078 em Recall@5 e deixou de se separar do acaso.
Contra o que o produto fazia antes do canal (lexical sem canal), o híbrido com canal resgata 11 de 22 e perde 2 (p = 0,023), mas
essa comparação soma o efeito do canal e o do vetor. No projeto real o vetor soma 3 resgates e 2 perdas ao lexical com canal
(p = 1,0): um hit@5 a mais e quatro hit@10. O custo do vetor não mudou (runtime e modelo de seção "Custo de produto" abaixo;
embutir levou 23 minutos no projeto real e 26 no Spock, nesta rodada com a máquina livre).

**Canal de menção entregue (2026-12-06, #493).** A busca de arquivos (`retrieval.search`) roda uma segunda consulta quando a pergunta
nomeia código (camelCase, PascalCase ou snake_case, com 6 letras ou mais) e funde as duas listas por RRF; não roda sem nome de código,
com `mention=False` nem com `path_prefixes`. Medido com o código final, só lexical: nas 42 perguntas de antes, Recall@5 de 0,585 para
0,603, hit@5 de 0,786 para 0,833; no projeto real, Recall@5 de 0,267 para 0,367 e hit@5 de 0,35 para 0,45. Sem mudança de esquema, de
instalador nem de contrato com o motor .NET. Continua não medido o canal junto com o vetor.

**Decisão (registrada em 2026-12-06): o canal vetorial não será construído agora.** Depois do canal de menção, o vetor soma pouco
(Recall@5 de 0,130 para 0,078 nas 62 perguntas, 7 resgates e 2 perdas, p = 0,18, sem separar do acaso) e não ajuda onde o Brain mais
guarda conhecimento: convenção e decisão (o vetor acha 0 de 5 e 0 de 2). O custo, ao contrário, é certo: dependências de 28,4 para
cerca de 130 MiB contra o teto de 30, modelo de 113 MiB, de 23 a 34 minutos para embutir um projeto grande, pico de cerca de 2 GB e
+20 a +70 % no índice. Hoje isso seria volume sem ganho que o justifique. O produto segue com o lexical (texto, símbolo, relação e
canal de menção) e o glossário pt-en. Nada daqui entra em `requirements.lock`, no instalador, no motor nem no `SCHEMA_VERSION`.
A PoC fica como está (executor, dataset e especificação) para quem quiser reabrir; a regra para reabrir é a mesma da D3: ganho
medido sobre o lexical que o produto tem naquele momento.

**O que ficou de fora da medição, de propósito.** O peso do RRF, o texto embutido (só o corpo; `--passage path` embute o caminho
junto), a expansão da pergunta para o vetor e o fp32 no projeto real. O custo abaixo é a medida que sustenta a decisão acima.

**Custo de produto, sem integrar** (mesma máquina, 2026-12-06). Tamanhos em MiB (1.048.576 bytes), como o teto do empacotamento:

| Medida | Resultado |
| --- | --- |
| Teto das dependências do Python empacotado (`PACKAGES_BUDGET`) | 30 MiB, em bytecode sem fonte |
| Dependências de hoje, a cópia de desenvolvimento do `requirements.lock` compilada com a mesma receita do `bundle` | 28,4 MiB (aproximação: o `bundle` de verdade não foi rodado nesta entrega) |
| Runtime e tokenizador do canal vetorial, no mesmo formato | 102,0 MiB: `onnxruntime` 48,7 (a DLL 21,6 e o módulo nativo 22,4), `numpy` 23,1 mais 20,2 de bibliotecas nativas, `tokenizers` 7,7, `protobuf` 1,8, `flatbuffers` 0,1 |
| Soma contra o teto | 130,4 MiB contra 30 MiB: 4,3 vezes. Só o `onnxruntime` já passa de uma vez e meia o teto |
| Arquivos do modelo (fora do teto, mas no instalador ou baixados) | `tokenizer.json` 16,3 MiB; modelo int8 112,9 MiB; modelo fp32 448,5 MiB |
| Embutir o Spock inteiro (2.989 arquivos, 33.707 trechos, 6,11 milhões de tokens) | int8 33,6 minutos (16,7 trechos por segundo); fp32 36,8 minutos (15,3). O int8 não foi mais rápido de forma relevante nesta CPU |
| Memória de pico do processo | Carregar o modelo leva o processo de 26 MB a 527 MB (int8) ou 1.135 MB (fp32). O pico ao fim de embutir o Spock foi de 2.018 MB (int8) e 2.184 MB (fp32), somando o índice lexical em construção, os 33.707 corpos e a matriz de vetores: não é só o vetor |
| Por consulta no Spock | Embutir a pergunta cerca de 8 ms; cosseno em força bruta sobre 33.707 vetores de 384 de 12 a 30 ms; fusão 0,1 ms. A busca lexical de hoje gastou 595 e 805 ms nas duas rodadas (inclui o mapa; a máquina não estava isolada) |
| Tamanho do vetor armazenado | 1.536 bytes por trecho em fp32 (384 × 4): 51,8 MB para o Spock; 25,9 MB em fp16 |
| Crescimento do índice SQLite do Spock (99,8 MB, 2.960 bytes por trecho) com uma tabela `vectors(chunk_id, model, dim, vec)`, como pede a regra de guardar modelo e dimensão | +70,4 MB (+70,6 %) com fp32; +35,8 MB (+35,9 %) com fp16; +19,6 MB (+19,6 %) se os vetores fossem guardados como inteiros de 8 bits (formato de armazenamento: a qualidade nesse formato não foi medida). Medido com vetores aleatórios do mesmo tamanho; o tamanho não depende dos valores |
| `sqlite-vec` | Carrega no CPython 3.14.7 (v0.1.9, `enable_load_extension` disponível). Não foi usado: o cosseno em numpy leva 12 a 30 ms em 33.707 vetores. Hoje ele só vem como dependência transitiva de `langgraph-checkpoint-sqlite`; o inventário de compliance registra "MIT OR Apache-2.0 conforme o repositório" e que o metadado do PyPI é texto livre |

O que isso implica, sem decidir pelo dono:

- *Exceder o teto.* Manter o runtime no Python empacotado pede subir o teto de 30 para cerca de 130 MiB nas dependências, mais um
  modelo de 113 a 449 MiB, por plataforma (a roda do `onnxruntime` e a do `numpy` são nativas; só a do Windows foi medida).
- *Baixar sob demanda.* Tirar runtime e modelo do instalador e baixá-los na primeira vez que o canal for ligado, para uma pasta de
  dados, deixa o instalador como está. O único tráfego é o do modelo entrando; nenhum texto do projeto sai. O custo vira o da
  primeira indexação em segundo plano (cerca de 34 minutos para um projeto como o Spock, com o lexical respondendo enquanto isso,
  como a regra já diz), e depois só os trechos que mudam são refeitos. Escolhido pelo dono em 2026-12-06 como o caminho a
  preparar; a especificação, condicionada ao projeto real, está em [PB8_DOWNLOAD_SOB_DEMANDA.md](PB8_DOWNLOAD_SOB_DEMANDA.md).
- *Computar no motor .NET.* Trocaria o `numpy`, o `tokenizers` e a ponte do Python por um pacote de ONNX do .NET, mas leva a
  mesma biblioteca nativa do `onnxruntime` (a de 21,6 MiB no Windows). Não foi medido nem tentado.
- *Não valer.* Os 5 a 6 resgates em 9 não separam o ganho do acaso, e embutir o Spock leva 33,6 minutos contra os 8,8 segundos de montar
  o índice lexical (cerca de 230 vezes). Se o projeto real não confirmar, o glossário pt-en, que levou o Recall@5 do Spock de 0,25 para 0,75 sem
  embedding, segue como o canal que existe.

**Como acrescentar o projeto real.** O dataset dele fica numa pasta local fora do repositório, e o projeto também: o executor lê a
pasta no disco e nada é copiado para cá. Um arquivo JSON `rag.ide-questions.external.v1` com `project` (`name` e, se quiser,
`stacks`) e `cases`, cada um com `id` (minúsculas, dígitos e hífen, único), `type` (`structure`, `impact`, `convention`, e
`history` ou `decision` quando a resposta mora num arquivo), `question`, `expect` (lista de caminhos relativos à raiz, ao menos um:
é o que precisa aparecer no topo; várias respostas contam como a fração achada), `reject` (opcional: o que não pode aparecer no
topo 5, como um arquivo que só cita o assunto) e, opcional, `focus` e `note`. O formato completo, o modelo com 2 perguntas
(`datasets/ide-questions-external.template.json`) e os comandos estão em `intelligence/evaluations/README.md`. O validador
(`python intelligence/evaluations/ide_questions_external.py DATASET --root PASTA`) aponta pergunta mal formada, resposta esperada
que não existe no projeto (ou que o índice não lê), id repetido e pergunta repetida; o executor
(`ide_questions_vector.py --external DATASET --root PASTA`) o chama antes de medir e para se houver erro.

Licenças: o modelo é MIT (ficha oficial). `onnxruntime` MIT e `numpy` BSD-3-Clause, pelo metadado do PyPI; as licenças do
`tokenizers`, do `protobuf`, do `flatbuffers` e dos pesos ONNX derivados não passaram pela revisão de compliance.

**Estado da PB-1.** Entregue na primeira parte: a atualização fora do fluxo, a função única de fontes, a última
conferência na tela Conhecimento e a data de indexação e a classificação em `search_project`. Entregue na segunda parte
(PB-1b): um índice por projeto, o estado do índice no `bootstrap` e a conferência periódica como rotina (seção 3.2). Os dois
primeiros aceites estão cobertos por teste com o índice em dublê (`KnowledgeRefreshTests`) e com o Python de verdade
(`ProjectInvestigationTests`, `test_refresh.py`, `test_investigation.py`). O terceiro aceite (a IDE sozinha receber
trechos atuais) fechou com a DD-PB-8 e está coberto por `IdeIndexRefreshTests` (as regras, inclusive com o Python de
verdade) e por `McpIndexRefreshProcessTests` (o processo `mcp` real, pelo stdio, num projeto que o aplicativo nunca
indexou). Falta:

- Uma sessão numa IDE de verdade (Claude Code, Cursor ou Codex) buscando com o aplicativo fechado: os testes falam o
  protocolo como a IDE fala, mas não são a IDE.
- A rodada no aplicativo com um projeto real: a tela Conhecimento, uma investigação que cite uma decisão e a rotina com
  intervalo.
- A rotina de conferência nasce de um modelo que a pessoa precisa criar e ligar. Criá-la sozinha em todo projeto é uma
  escolha de produto que não foi feita aqui.

O que este plano absorve de outros roadmaps, para não haver dois itens para o mesmo trabalho:

| Item existente | Passa a ser |
| --- | --- |
| Q1 do hub (arquivo inteiro, orçamento de indexação) e o aviso de corte do W0-1 | PB-2 |
| "Contexto de outros arquivos na revisão" (Q1 da qualidade) e Q5 (evals de contexto, análise estrutural) | PB-3 |
| Foco por módulo e `changes` na gestão (F2) | PB-3 e PB-4 |
| Grafo de dependências lido (primeira fatia do BP-14) | Mesmas tabelas da PB-3 |
| "Memória estratificada com classes de confiança" (H1 da auditoria estratégica) | PB-6 |
| Contexto multirrepositório (Q5) e repositório da organização (M2) | PB-7 e a camada seguinte |
| PoC de embeddings (auditoria estratégica) | PB-8 |

## 7. Critérios de aceite do pedido

| Critério | Hoje | Fecha em |
| --- | --- | --- |
| Cada projeto com contexto e memória persistentes | Sim | — |
| Compreender a estrutura e os relacionamentos | Parcial: estrutura sim; as relações já estão no índice e medidas, falta o motor e a tela as usarem | PB-3 (segunda entrega) |
| Alterações refletidas incrementalmente | Sim até 10.000 arquivos (acima de 2.000 em segundo plano, com progresso na tela): ao abrir o projeto no aplicativo, no botão da tela, antes de uma investigação, na rotina de intervalo, quando um fluxo roda e, com o aplicativo fechado, antes de uma busca da IDE; o arquivo entra inteiro e o que não mudou não é relido (caminho rápido pelo git). Sem observador de arquivos, por decisão | Acima de 10.000 arquivos o resto fica de fora, dito na tela |
| Histórico de desenvolvimento contextualizando decisões | Parcial: os commits do clone local entram no índice (sem autor, com segredo barrado) e "por que este arquivo mudou" volta com o commit, o item e a decisão citados; falta o pull request com arquivos, as execuções do Spock e as tags | PB-4 (restante) |
| Recuperar o que importa sem analisar o projeto de novo | Sim para a busca; a análise de arquitetura relê tudo | PB-3 |
| Context Engineering seleciona o relevante por solicitação | Sim por intenção e foco; não por tipo de pergunta | PB-5 |
| Modelos diferentes usam o mesmo conhecimento | Sim | Teste na PB-5 |
| Projetos compartilham conhecimento autorizado | Só o catálogo do produto | PB-7 |
| Informação privada isolada | Sim: índice por projeto, MCP com vínculo obrigatório | Mantido; teste negativo na PB-7 |
| Proveniência, versionamento e ciclo de vida | Proveniência sim; versão parcial; ciclo de vida não | PB-6 |

## 8. Decisões do dono

| Id | Decisão | Recomendação |
| --- | --- | --- |
| DD-PB-1 | Adotar "Project Brain" e "Spock Intelligence" como vocabulário de arquitetura, mantendo "Conhecimento" na tela | Sim |
| DD-PB-2 | Rever "memória aprendida: fora" para permitir conhecimento **proposto e aprovado**, nunca gravado sozinho | Sim, com candidato fora do contexto |
| DD-PB-3 | Permitir conhecimento promovido entre projetos da mesma máquina, fechado por padrão | Sim. É a decisão de escopo entre projetos que a Q5 espera |
| DD-PB-4 | Ler o histórico do git local para o índice, sem autor | Sim |
| DD-PB-5 | Onde mora o conhecimento aprovado: no repositório (`.spock/`, versionado, viaja com o clone, aplicado por plano) ou na pasta de dados (privado, por máquina) | No repositório para o técnico sem dado externo, como o fluxo já faz com `.spock/decisions/`; na pasta de dados para o que cita item de integração |
| DD-PB-6 | Agentes de IDE propondo conhecimento por MCP | Sim, só candidato, com auditoria |
| DD-PB-7 | Manter a D3: vetor só com ganho medido | Sim |
| DD-PB-8 | O processo iniciado pela IDE (servidor MCP) pode atualizar o índice com o aplicativo fechado? Hoje ele só lê o que o aplicativo gravou (`Runtime/McpEntry.cs`) | Sim, só a mesma atualização do aplicativo (mesma lista de fontes e mesmas regras de conhecimento), antes da primeira busca da sessão e registrada na auditoria. Sem isso, o terceiro aceite da PB-1 não fecha. **Respondida em 2026-12-04: liberada.** Implementada como recomendado, com um acréscimo: a conferência se repete quando a última tem mais de 10 minutos (seção 3.2) |

**Decididas pelo dono em 2026-12-04:** DD-PB-2, DD-PB-3, DD-PB-4, DD-PB-5 e DD-PB-6, todas como recomendado na tabela (candidato fora do contexto; promoção entre projetos fechada por padrão; histórico do git sem autor; `.spock/` para o técnico sem dado externo e pasta de dados para o que cita item de integração; IDE propondo só candidato, com auditoria). Isso libera a PB-4 e a PB-6; a PB-7 ainda depende da PB-6.

## 9. Riscos

| Risco | Efeito | Como reduzir |
| --- | --- | --- |
| Virar uma segunda memória | Dois lugares para a mesma coisa | Princípios 17 e 18; a seção 3.3 antes de qualquer peça nova |
| Mapa errado apresentado como certo | Contexto com relação que não existe | Só aresta provada por detector; linguagem sem extrator não tem aresta, e a limitação é dita |
| Vazamento entre projetos | Dado de um cliente no projeto de outro | Promoção manual, conferência determinística, consumo fechado, teste negativo, auditoria |
| Proposta como canal de injeção | Texto hostil virando conhecimento do projeto | Candidato fora do contexto; aprovação humana; texto delimitado; teste com proposta hostil |
| Fila de candidatos que ninguém revisa | Ruído na tela, valor zero | Teto por origem, expiração e deduplicação antes de mostrar |
| Histórico do git expor segredo antigo | Segredo no índice | Detector de segredos na mensagem; o diff não é indexado |
| Atualização pesada em projeto grande | Aplicativo lento ao abrir | Segundo plano, orçamento próprio, caminho rápido pelo git, tempo medido na PB-2 |
| Canal novo piorar a recuperação | Mais contexto, menos acerto | Toda etapa mede contra a linha de base (Recall@5 de 0,667 no `project_recall.py` e de 0,603 no `ide_questions.py`, medidos em 2026-12-11; o 0,75 era de 2026-12-05) |
| Ampliar antes de validar | Mais código sem prova | PB-1 e PB-2 primeiro; as pendências de validação real do [ROADMAP](../ROADMAP.md) continuam na frente do que usa modelo |

## 10. O que continua fora

Banco de grafos; grafo ou entidades extraídos por modelo; memória gravada sem aprovação; busca de um projeto no índice
de outro; índice global; sincronização do conhecimento entre máquinas por serviço do Spock; identidade e papéis (DD-2);
nota numérica de confiança; observador de arquivos; indicador por pessoa a partir do git.
