# Project Brain 3D: diagnóstico e proposta de experiência

> **Data:** 2026-12-05. **Base:** `master` `ed5d8de1`. **Estado:** DD-B3D-1 a 4 aprovadas pelo dono em 2026-12-05 como recomendado.
> B3D-1 (contrato do grafo) feita; as demais etapas ainda não (seção 8).
>
> Parte do [Project Brain](README.md) já implementado (PB-1 a PB-7) e conferiu no código o que cada afirmação abaixo sustenta; os
> arquivos estão citados. Nenhum teste, build nem a tela no aplicativo foi executado nesta etapa.

## 1. Veredito

O Brain tem o que mostrar, e é real: um mapa de arquivos, imports, testes, commits, versões, execuções, revisões e violações de
arquitetura, mais decisões, conhecimento aprovado e biblioteca compartilhada. **O que falta é o caminho até a tela.** Hoje a
interface só recebe contagens (`engineering.knowledge.map`); o grafo em si só é consultado por caminho, de dentro do motor
(revisão de código, busca da IDE, Context Engine). Não existe uma leitura "me dê o mapa".

Por isso a entrega tem duas metades, e a primeira não é visual:

1. **Um contrato de leitura do grafo** (motor), só leitura, derivado do índice que já existe. Sem segunda implementação do Brain.
2. **A experiência** (interface): modelo, adaptador, layout, renderização 3D, painel, busca e filtros, com uma alternativa
   acessível sem 3D que já nasce funcionando.

## 2. Diagnóstico (Fase 1)

### 2.1 Onde o Brain mora

| Camada | Arquivos | Papel |
| --- | --- | --- |
| Índice por projeto (SQLite, fora do repositório) | `intelligence/knowledge/index.py` | `documents`, `chunks`, `chunks_fts`, `symbols`, `provides`, `edges`, `scopes`. Reconstruível; sem modelo |
| Extração do mapa | `intelligence/knowledge/structure.py` | Por arquivo: o que oferece (`provides`) e o que procura (`edges`). Só C#, TypeScript/JavaScript, Python, Java e Kotlin |
| Consulta do mapa | `intelligence/knowledge/graph.py` | Liga `edges` a `provides` na hora da consulta: `neighbors`, `depends`, `around`, `summary` |
| Ponto de entrada Python | `intelligence/knowledge/lookup.py` | Despacha `graph_op` (`summary`, `depends`, `neighbors`), `around`, `touching`, `releases` |
| Ponte no motor | `runtime/Mariliz.Application/Context/ProjectStructureMap.cs` | `NeighborsAsync`, `DependsAsync`, `SummaryAsync`. Opcional: sem índice ou sem runtime, devolve nulo |
| Estado para a tela | `Engineering/ProjectMapService.cs`, `ProjectKnowledgeService.cs` | `engineering.knowledge.map` (contagens) e `engineering.knowledge` (arquivos, estado do índice, decisões, fontes) |
| Conhecimento aprovado | `Registry/KnowledgeRegistryService.cs`, `KnowledgeEntry.cs` | `knowledge.registry.*`: estado, classificação, âncoras, substituição, atualidade |
| Biblioteca compartilhada | `Registry/SharedKnowledge*.cs` | `knowledge.shared.*`: promovido entre projetos, por stack |
| Leitura única do contexto | `Context/ContextEngine*.cs` | Sete intenções, foco por arquivo ou módulo, proveniência, atualidade |
| Arquitetura | `Analysis/DotnetArchitecture.cs`, `FrontendArchitecture.cs`; `project.architecture` | Projetos .NET com camada e referências; features do front e dependências; achados |
| Tela | `desktop/ui/src/features/project/` (`knowledge-workspace.tsx`, `knowledge-index-panels.tsx`) | Áreas: arquivos e índice, **mapa do projeto (só números)**, fontes externas, decisões, aprovado, biblioteca, contexto entregue |

### 2.2 O que o grafo guarda de verdade

| Entidade | Origem | Como se liga | Prova |
| --- | --- | --- | --- |
| Arquivo | `documents` (caminho, linguagem, módulo, `indexed_at`, hash) | — | Lido do disco |
| Módulo | `documents.module`: primeira pasta, ou `src/x`, `apps/x`… (`index.py:_module`) | Arquivo → módulo | **Heurística de pasta**, não declaração |
| `imports`, `uses` | `edges` + `provides`, ligados na consulta | Arquivo → arquivo | Detector por linguagem; na dúvida, não sai |
| `tests` | Import do teste somado à convenção de nome | Teste → arquivo testado | Detector |
| Commit | `@activity/<sha>.md` | `touches` → arquivos | Lido do git local, sem autor |
| Versão (tag) | `@release/` | `includes` → commits | Lido do git |
| Execução, revisão | `@run/`, `@review/` | `anchors` → arquivos | Registrado pelo Spock |
| Pull request | integração sincronizada | `changes` → arquivos | Fonte externa |
| Violação de arquitetura | `@analysis/` | `violates` → arquivos | Análise determinística |
| Decisão | `@decision/` | Hoje sem aresta no índice | Registrada por pessoa |
| Conhecimento aprovado | `@knowledge/<id>.md`; âncoras no registro | Entrada → arquivos (no registro, não no índice) | Estado: candidato, válido, superado, invalidado |
| Conhecimento compartilhado | `@shared/<id>.md`, com tecnologias | Por stack | Promovido por pessoa |
| Projeto .NET, camada, feature do front | `project.architecture` | Referências e dependências entre features | Análise determinística |

Classificação que já existe no Context Engine: `discovered`, `declared`, `approved`, `integration`, `calculated`, `inferred`,
`reference`. **Não existe aresta inferida por modelo**: toda aresta do mapa vem de detector. O que é inferido hoje é texto
proposto por uma IA (candidato do registro, classificação `inferred`).

### 2.3 O que funciona, o que está incompleto

| Capacidade | Estado | Observação |
| --- | --- | --- |
| Índice incremental por git, até 10.000 arquivos | Funciona | Medido (PB-2); a tela mostra progresso |
| Mapa de relações | Funciona, parcial | Cinco linguagens. As demais aparecem em `unmapped` e a tela já diz |
| Dependentes de arquivo muito usado | Cortado em 200 | `dependentsCut` conta quantos; dito na tela |
| Histórico do git | Funciona | Sem autor, segredo barrado |
| Ciclo de vida do conhecimento | Funciona | Candidato nunca entra em contexto |
| Leitura do grafo pela interface | **Não existe** | Só contagens |
| Decisão como nó do grafo | **Não existe** | Só contagem; sem âncora em arquivo |
| Módulo declarado | **Não existe** | Só a heurística de pasta |
| Banco de dados e integrações como conhecimento | Parcial | Conexão local sem esquema; fonte externa só com contagem |
| Agentes, skills, workflows, regras | Fora do índice | Vivem no Harness (`engineering.harness*`), que não é conhecimento do índice. Não auditei o catálogo a fundo; ver 3.2 |
| Bounded contexts, componentes, entidades de domínio | **Não existe** | Nenhum detector. Não serão desenhados |
| Evolução ao longo do tempo | Parcial | Commits têm data; o índice não guarda série do conhecimento |

### 2.4 Limitações técnicas que moldam a solução

1. **Escala.** Até 10.000 arquivos e 400 arestas por arquivo. Desenhar todos como nós é inviável e inútil: o desenho precisa
   agregar por módulo e abrir sob demanda.
2. **A interface não tem WebGL nem biblioteca de grafo.** `desktop/ui/package.json` não traz `three` nem nada parecido. O
   host é Tauri: WebView2 no Windows (WebGL2 garantido), WebKitGTK no Linux (WebGL pode faltar). **O fallback sem 3D é
   obrigatório**, não opcional.
3. **CSP do Tauri:** `script-src 'self'` e `default-src 'self'`. `three` não precisa de `eval`; **workers por `blob:` ficam
   bloqueados**, então o layout roda na thread principal, com orçamento.
4. **Teste.** O Vitest roda em jsdom, sem WebGL. O modelo, o adaptador, o layout, a busca e os filtros precisam ser puros e
   testáveis; só o desenho no canvas se confere no aplicativo de verdade (`reference-teste-app-desktop`).
5. **Estado do índice.** Pode estar ausente, desligado ou parcial (`unavailable`, `notIndexed`, `partial`). A experiência tem
   de dizer isso, não esconder.
6. **Há outro trabalho aberto no mesmo checkout** (`feat/desktop-workspace-regras-assistentes`, Harness, sem commit). A
   implementação sai de `master` numa branch própria, sem tocar nele.

## 3. Conceito (Fase 2)

**Uma exploração de conhecimento, não um objeto 3D.** O usuário abre o Brain e vê o projeto no centro, os grandes domínios
em volta, e entra neles. Tudo o que está na tela é um registro real; o que o Spock não sabe aparece como lacuna dita, nunca
como vazio decorado.

Direção estética, dentro dos tokens existentes (`shared/styles/_tokens.scss`; a cena lê as variáveis CSS em tempo de
execução, não copia cor):

- Fundo `--color-surface-sunken` (o mesmo do canvas do produto), profundidade por neblina suave na mesma cor.
- Nós em tons neutros (`--color-text-muted`), com **um** acento (`--color-primary`) para o selecionado e o caminho dele.
- Cor semântica só onde há semântica: `--tone-warning-fg` para desatualizado, `--tone-danger-fg` para violação de
  arquitetura, `--tone-info-fg` para fonte externa. Nada de neon, brilho aditivo ou partículas.
- Tamanho do nó por **grau real** (quantos vizinhos), não por "importância" inventada. Rótulos em `--font-sans`,
  só no hover, na seleção e nos nós grandes (HTML sobre a cena, não texto 3D).
- Movimento: entrada em 600 ms (cada grupo aparece do centro), transição de câmera em 400 ms ao selecionar, realce de
  conexões em 150 ms. **Sem simulação contínua**: o layout converge, congela, e o desenho só renderiza quando algo muda.

### 3.1 Categorias: só as que o domínio sustenta

| Categoria | Nó | Fonte | Entra |
| --- | --- | --- | --- |
| Projeto | O projeto | `engineering.knowledge` | Sim: centro |
| Módulo | Pasta de primeiro nível (e projeto .NET / feature do front quando a análise existe) | `documents.module`, `project.architecture` | Sim |
| Arquivo | Arquivo indexado | `documents` | Sim, ao expandir o módulo |
| Camada de arquitetura | Camada de um projeto .NET | `project.architecture` | Sim, quando analisada |
| Tecnologia | Item do perfil | `engineering.profile` | Sim, ligada aos módulos que a usam só se houver prova; senão, fica no grupo |
| Decisão | Decisão registrada | `@decision/` | Sim; **sem aresta enquanto não houver âncora** (ver 3.2) |
| Conhecimento aprovado | Entrada do registro | `knowledge.registry.list` | Sim: com âncoras e estado |
| Conhecimento compartilhado | Entrada da biblioteca | `knowledge.shared.list` | Sim, por stack |
| Commit, versão, execução, revisão, PR | Documento do motor | `@activity`, `@release`, `@run`, `@review` | Como evidência do arquivo, **não como nó solto** |
| Fonte externa | Integração vinculada | `external` de `engineering.knowledge` | Sim, como nó de grupo, sem itens |
| Agentes, skills, workflows, regras | — | Harness | Fora da primeira entrega (3.2) |
| Banco, infraestrutura, bounded context, entidade | — | Sem fonte no índice | **Não**. Sem categoria artificial |

### 3.2 O que a primeira entrega deixa de fora, e por quê

- **Harness (agentes, regras, skills).** Não é conhecimento do índice: é configuração do projeto, com catálogo próprio. Pode
  virar um domínio depois, lendo o catálogo, mas misturá-lo agora faria o Brain mostrar duas coisas diferentes como uma só.
- **Aresta de decisão.** Decisões não têm âncora em arquivo no índice. Mostrá-las ligadas ao projeto, sem aresta para
  código, é honesto; ligá-las por palavra-chave seria inferência apresentada como fato.
- **Pergunta ao Spock sobre a região.** Reaproveita o foco do Context Engine, mas a tela "Perguntar" não foi auditada para
  receber foco de fora. Entra na fase 6, depois de conferir.

### 3.3 Relações e confiança, sem misturar

| Linha na cena | Significa | Origem |
| --- | --- | --- |
| Contínua, tom neutro | Relação **provada por detector** (`imports`, `uses`, `tests`, `touches`) | Determinística |
| Contínua, `--color-primary` | Ligada à seleção atual | Realce de interação |
| Contínua, `--tone-danger-fg` | `violates`: viola a regra de camada | Análise determinística |
| Tracejada | Declarada por pessoa (âncora de conhecimento aprovado) | Registro |
| Pontilhada, apagada | Âncora **quebrada** (arquivo mudou ou sumiu) | `freshness` do registro |
| Sem linha, ícone "?" no módulo | **Desconhecido**: linguagem sem extrator, ou corte de dependentes | `unmapped`, `dependentsCut` |

Nenhuma linha representa inferência de modelo, porque nenhuma existe. Quando existir (hoje só o candidato proposto por IA,
que por regra nem entra em contexto), terá estilo próprio e rótulo "inferido".

## 4. Organização espacial

```text
                        Conhecimento aprovado ·· Biblioteca
                                  ╲        ╱
        Decisões ───────────  [ PROJETO ]  ───────────  Fontes externas
                                  ╱  │  ╲
                     Tecnologias   Histórico   Arquitetura (camadas)
                                     │
                    ┌────────────────┴──────────────────┐
                    │  CÓDIGO: módulos → arquivos       │   profundidade = saltos de relação
                    └───────────────────────────────────┘   a partir do módulo escolhido
```

- **Centro:** o projeto. **Anel 1:** os domínios (Código, Arquitetura, Decisões, Conhecimento, Histórico, Fontes).
  **Anel 2:** módulos. **Anel 3:** arquivos de um módulo expandido.
- **Profundidade (eixo Z)** = distância em saltos de relação do nó selecionado, não "importância". Sem seleção, o Z é zero e a
  cena é um disco levemente inclinado: legível mesmo parada.
- **Expandir e recolher:** módulo fechado é um nó com a contagem de arquivos; aberto mostra até 300 arquivos (os de maior grau
  primeiro) e diz "e mais N". As arestas entre módulos são agregadas, com espessura por quantidade real.
- **Restaurar a visão** volta à câmera inicial e recolhe tudo.

## 5. Interação

- **Navegação:** girar (arrastar), aproximar (roda), deslocar (arrastar com botão direito ou Shift), centralizar (duplo clique
  no fundo), restaurar. Teclado: setas movem o foco entre vizinhos, Enter seleciona, `+`/`-` expandem e recolhem, `Esc` limpa,
  `/` vai à busca. O alvo de foco visível usa `--color-focus`.
- **Painel contextual** (à direita, do tamanho do `DetailsDrawer`): só o que existe para aquele nó.

| Campo | Fonte | Quando some |
| --- | --- | --- |
| Nome e categoria | Nó | Nunca |
| Descrição | Título e texto de decisão ou conhecimento; para arquivo, caminho, linguagem e módulo | Sem texto, não mostra |
| Origem | Fonte e classificação (`discovered`, `declared`, `approved`…) | Nunca |
| Relações / dependências / dependentes | Arestas do mapa, agrupadas por tipo | Nó sem aresta diz "nenhuma relação mapeada" e **por quê**, se a linguagem não tem extrator |
| Evidências | Commits que tocaram, execuções e revisões ancoradas, conhecimento ancorado | Sem evidência, não mostra |
| Última atualização | `indexed_at` e data do último commit | Sem dado, não mostra |
| Impacto | Dependentes diretos e de segundo grau, pelo mapa, com a ressalva "só o que o mapa enxerga" | Sem aresta de entrada |
| Ações | Copiar caminho; abrir a área do conhecimento (aprovado, decisão); focar na cena | — |

- **Busca:** por nome, caminho, categoria e conteúdo. Nome, caminho e categoria são locais e instantâneos. **Conteúdo reusa a
  busca do índice** (`retrieval.search`), sem criar uma segunda. Achado destaca o nó e mostra o contexto no painel.
- **Filtros:** categoria, domínio, tipo de relação, profundidade máxima, "só desatualizados", "só com lacuna". Filtrar esconde
  e esmaece; **nunca altera os dados**, e o contador diz quantos nós estão visíveis de quantos.

## 6. O Brain como interface de inteligência: indicadores

Cada indicador tem definição, fonte e cálculo. Nenhum percentual de "inteligência", "confiança" ou "maturidade".

| Indicador | Definição | Fonte | Cálculo |
| --- | --- | --- | --- |
| Cobertura do índice | Dos arquivos que a IA pode ler, quantos estão no índice | `engineering.knowledge` | `indexed / allowed` (mostra os dois números, não só a razão) |
| Desatualizados e pendentes | Mudaram ou ainda não entraram | idem | `outdated`, `pending` |
| Domínios identificados | Quantas categorias da seção 3.1 têm ao menos um nó | Adaptador | Contagem |
| Relações mapeadas | Arestas provadas entre arquivos | `engineering.knowledge.map` | `imports + uses + tests` |
| Lacunas declaradas | Linguagens sem extrator, arquivos cortados, dependentes cortados, fontes não autorizadas, candidatos esperando, âncoras quebradas | `unmapped`, `cut`, `dependentsCut`, `external`, registro | Lista, cada uma com sua contagem e o motivo |
| Última análise | Quando o índice, a arquitetura e o histórico foram lidos | `lastRefresh`, `analyzedAt`, `history.readAt` | Datas |

"Evolução do conhecimento" **não entra na primeira entrega**: o índice não guarda série. Commits têm data, mas isso é a evolução
do código, não do conhecimento do Spock. Dizer que é a mesma coisa seria inventar.

## 7. Arquitetura técnica

### 7.1 Camadas, e quem depende de quem

```text
 motor (.NET) + índice (Python)         interface
 ───────────────────────────────        ──────────────────────────────────────────────
 engineering.knowledge.graph   ──►  service/ (zod)  ──►  adapter  ──►  BrainGraph (modelo de domínio da tela)
   (snapshot do índice)                                       │                │
                                                              │        search · filters · impact · indicators  (puros)
                                                              ▼                │
                                                      layout (d3-force-3d, puro) ──► posições
                                                                               │
                                                  BrainView ◄── porta BrainRenderer ◄── canvas 2D + câmera própria (render/canvas-renderer.ts)
                                                  BrainOutline (DOM, sem 3D) ◄── o mesmo BrainGraph
                                                  BrainPanel · BrainSearch · BrainFilters (MUI/ui-kit)
```

- **`BrainGraph` é o modelo da tela**, com tipos próprios (`BrainNode`, `BrainEdge`, `Evidence`), sem nenhum tipo de
  biblioteca. Todo o resto (busca, filtro, impacto, indicadores) opera nele.
- **A porta `BrainRenderer`** (`setScene`, `resetCamera`, `zoom`, `dispose`) tem uma implementação, em canvas 2D com câmera
  própria (órbita, zoom em direção ao cursor, voo até o nó). Trocar o desenho é trocar um arquivo.
- **O desenho carrega sob demanda** (`import()` dinâmico): quem não abre o Mapa não paga o peso dele.
- **A alternativa sem 3D (`BrainOutline`)** é HTML: árvore de domínio → módulo → arquivo e uma tabela de relações do item
  selecionado, com a mesma busca, os mesmos filtros e o mesmo painel. Ela é a visão para leitor de tela, para
  `prefers-reduced-motion`, para a máquina sem canvas e para o teste. Não é um grafo 2D de segunda classe: é a forma mais
  acessível de ler o mesmo modelo.

### 7.2 Escolha da biblioteca

| Opção | 3D | React 19 + TS | Escala | Controle de LOD e dispose | Acessibilidade | Licença | Veredito |
| --- | --- | --- | --- | --- | --- | --- | --- |
| **`three` direto + `d3-force-3d`** | Sim | Sim (tipos em `@types/three`) | Bom com `InstancedMesh` e `LineSegments` | Total | Nenhuma da biblioteca; o `BrainOutline` cobre | MIT / ISC | Usada na primeira versão da B3D-3; **trocada pelo canvas 2D** (ver 8.3) |
| **Canvas 2D + câmera própria + `d3-force-3d`** | Projeção em perspectiva calculada à mão | Sim, sem tipos extras | Bom até o teto de 1.500 nós | Total, sem contexto GPU para vazar | Nenhuma; o `BrainOutline` cobre | ISC (só o layout) | **Escolhida (2026-12-05)** |
| React Three Fiber + Drei | Sim | v9 para React 19 | Bom | Bom, mas passa por um reconciliador | Idem | MIT | Descartada: acrescenta reconciliador e `drei` para o que uma classe de 400 linhas faz, e prende a cena ao React |
| `react-force-graph-3d` | Sim | Sim | Bom | Baixo: LOD, agrupamento e realce por tipo viram contorno | Nenhuma | MIT | Descartada: acopla o modelo à biblioteca e esconde o que a seção 3.3 precisa controlar |
| Sigma.js + graphology | Não | Sim | Excelente (100 mil nós) | Alto | Nenhuma | MIT | Descartada: 2D; o fallback acessível é HTML |
| Cytoscape.js | Não | Sim | Médio | Alto (nós compostos) | Nenhuma | MIT | Descartada pelo mesmo motivo |
| D3 completo | Só o layout | Sim | — | — | — | ISC | Só `d3-force-3d`, para o layout |

Uma dependência de runtime nova, `d3-force-3d` (ISC), só para o layout. O desenho não usa biblioteca gráfica.

### 7.3 Contrato novo no motor

Um método de leitura, `engineering.knowledge.graph`, que devolve o snapshot do grafo para a tela, sem texto de arquivo:

- **Python:** `graph.snapshot(root, project)`, mais um `graph_op="snapshot"` em `lookup.py`. Devolve módulos (com contagem de
  arquivos e arestas agregadas por tipo), e, para um módulo pedido, os arquivos dele (até 300, por grau) com as arestas
  internas e as de saída agregadas. **Reusa `_outgoing`**: nenhuma regra de ligação nova.
- **C#:** `ProjectStructureMap.SnapshotAsync` e `ProjectMapService`, no mesmo molde de `SummaryAsync` (opcional, nulo sem índice);
  método no `ProtocolMethods`, schema em `contracts/schemas/`, fixture gerada pelo motor e conferida em
  `KnowledgeScreensContractTests` e `contracts.test.ts`, como as telas PB-6 e PB-7.
- **Só leitura, sem subir o Python** quando a inteligência local está desligada (responde `unavailable`), igual ao mapa de hoje.

O adaptador junta o snapshot com o que a tela já lê: `engineering.knowledge` (arquivos, estado, decisões, fontes),
`knowledge.registry.list`, `knowledge.shared.list`, `project.architecture`. Nenhum desses contratos muda.

### 7.4 Limites de desempenho

| Tamanho do projeto | Estratégia |
| --- | --- |
| Até 50 módulos | Todos visíveis, todos os rótulos candidatos |
| 50 a 200 módulos | Rótulo só nos maiores; arestas agregadas por par de módulos |
| Módulo expandido | Até 300 arquivos por módulo; mais que isso, os de maior grau e "e mais N" |
| Teto de cena | 1.500 nós e 6.000 arestas visíveis ao mesmo tempo; passou, a cena recolhe o módulo mais antigo aberto e avisa |
| Layout | Converge em ≤ 300 iterações na thread principal, em fatias de quadro, e congela. Nenhuma simulação contínua |
| Renderização | Sob demanda: só desenha quando a câmera, a seleção ou o filtro mudam |
| Memória | `dispose()` solta os ouvintes, o laço de quadros e o canvas ao sair da tela; teste confere uma única chamada |

Esses números são o ponto de partida; a validação (seção 8, etapa 5) mede e corrige. Ficam como constantes nomeadas, não
espalhados.

### 7.5 Acessibilidade e movimento

`prefers-reduced-motion` desliga a entrada animada e a transição de câmera (a mudança é imediata) e abre o `BrainOutline` por
padrão. Um botão "Ver como lista" alterna sempre. O canvas leva `role="img"` com resumo textual ("Mapa do projeto: 14
módulos, 1.230 arquivos, 3.100 relações") e **não é o único caminho** para nenhuma ação: tudo o que o canvas faz, o
`BrainOutline` faz.

## 8. Plano incremental

Uma etapa por PR, a partir de `master`, cada uma com o que mede.

| Etapa | Entrega | Aceite |
| --- | --- | --- |
| **B3D-1** Contrato do grafo (**feita**, ver abaixo) | `graph.snapshot`, `SnapshotAsync`, `engineering.knowledge.graph`, schema, fixture, testes de motor e de contrato | Snapshot de um repositório de teste bate com `neighbors`; sem índice, `notIndexed`; Python desligado, `unavailable`, sem subir o processo |
| **B3D-2** Fundação e visão sem 3D (**feita**, ver 8.2) | `BrainGraph`, adaptador, busca, filtros, impacto, indicadores (puros e testados); `BrainOutline`, painel, busca e filtros na área "Mapa do projeto" | Funciona inteira sem WebGL; axe sem violação; cada indicador testado contra a definição da seção 6 |
| **B3D-3** Cena (**feita**, ver 8.3) | Porta `BrainRenderer` e a implementação em canvas 2D com câmera própria, layout, carregamento sob demanda, `dispose`, `prefers-reduced-motion`, legenda e controles | Abre no aplicativo real; nada vazado ao trocar de tela |
| **B3D-4** Interação (**feita**, ver 8.6) | Seleção, realce de relações, expandir e recolher, teclado, busca destacando na cena | Cada ação do canvas tem o equivalente no `BrainOutline` |
| **B3D-5** Validação (**feita**, ver 8.5) | Projeto pequeno, médio e no teto de 10.000 arquivos; quadros por segundo e memória medidos; capturas da tela; WebGL desligado | Números no documento; limitações que restarem escritas |
| **B3D-6** (depois) Pergunta sobre a região, Harness como domínio, série de evolução | Cada um só depois de decisão e auditoria própria | — |

### 8.1 Estado da B3D-1

`engineering.knowledge.graph` existe, só leitura, sobre o índice (`graph.snapshot` em `intelligence/knowledge/graph.py`, op `snapshot` de
`ai.knowledge.search.v1`, `ProjectStructureMap.OverviewAsync` e `ModuleAsync`, `ProjectMapService.GraphAsync`). Sem `module` no pedido devolve
os módulos (arquivos, linguagens sem extrator, relações internas, evidência de commits, violações, execuções ou revisões e pull requests) e o
que liga um módulo ao outro. Com `module` (`.` é a raiz) devolve os arquivos dele por grau, até 300, as relações entre eles e o que sai ou chega
de outros módulos. A ligação reusa `_outgoing` e `_incoming`: nenhuma regra nova. Sem inteligência local ligada responde `unavailable` sem subir
o Python; sem índice, `notIndexed`; módulo com `..`, barra invertida ou acima de 500 caracteres é recusado com `INVALID_ARGUMENT`.

Coberto por `SnapshotTests` (Python, 10 testes), `ProjectMapEndToEndTests` (git e Python de verdade, 4 testes, com as fixtures
`knowledge-graph-overview.json` e `knowledge-graph-module.json`) e `contracts.test.ts`. O que ficou como estava de propósito:

- O grau de um arquivo conta as relações dentro do módulo e as que saem; as que chegam de fora entram só nos arquivos já escolhidos
  (os 300 primeiros), então um arquivo muito usado só de fora pode não estar entre eles. O total de arquivos vem sempre em `members`.
- Um módulo com mais de 2.000 arquivos entra na conta de grau só pelos 2.000 primeiros por caminho.
- Nenhum tempo foi medido: a medição num projeto de 10.000 arquivos é da B3D-5.
- Não há ainda decisão, conhecimento aprovado, biblioteca nem arquitetura no mapa: o adaptador da B3D-2 junta o que as outras leituras
  da tela já trazem.

### 8.2 Estado da B3D-2

O domínio puro vive em `desktop/ui/src/features/project/domain/brain/`: `brain-model` (tipos próprios, sem biblioteca de desenho), `brain-adapter`
(motor para `BrainGraph`), `brain-graph` (índice e vizinhança), `brain-search`, `brain-filters`, `brain-impact` e `brain-indicators`. A leitura sob
demanda é `hooks/use-brain-sources.ts` (visão geral e registro, biblioteca e decisões lidos de novo quando o índice muda; módulo lido uma vez ao
abrir) e a tela é `components/brain/`, dentro da área "Mapa do projeto", abaixo das contagens que já existiam. A lista usa o `TreeView` do produto
e o painel mostra, por categoria, só o que existe (seção 5).

Decisões de modelo que a seção 3 deixava abertas:

- **Só conhecimento `valid` vira nó.** Candidato espera aprovação (entra nas lacunas); superado e invalidado já não valem.
- **Âncora:** liga ao arquivo se ele está aberto, senão ao módulo pelo maior prefixo; sem módulo que a contenha, vira lacuna dita no nó, nunca um
  módulo escolhido no palpite. O `freshness` do registro é por entrada, não por âncora: uma entrada `stale` marca todas as âncoras dela como
  quebradas e o painel diz "pelo menos um arquivo".
- **Impacto de segundo grau só entre nós da mesma categoria.** Um arquivo usado por um módulo tem o módulo como dependente direto, mas o mapa não diz
  qual arquivo do módulo o usa; seguir dali seria palpite.
- **O "desatualizado" de um módulo vem dos arquivos listados** em `engineering.knowledge`; se a lista foi cortada, o módulo pode ter mais
  (`BrainGraph.filesListedAll`).

Limitações que ficam, de propósito, para a B3D-4 ou depois:

- A busca por nome é local e só olha o que está aberto. A busca por conteúdo entrou na B3D-4 (8.6) e olha o índice inteiro.
- Camadas de arquitetura e tecnologias (3.1) ainda não são nós: dependem de `project.architecture` e do perfil, que a tela do mapa não lê hoje.
- Uma relação entre arquivos de módulos diferentes aparece como arquivo para módulo (é o que o snapshot dá), nunca arquivo para arquivo.
- O teto de cena (1.500 nós) só passa a valer com o desenho; a lista DOM não o aplica, e o limite de 300 arquivos por módulo continua.

Coberto por 42 testes de domínio sobre os goldens do motor, e por `brain-explorer.test.tsx` (11 testes: abrir módulo lê uma vez, painel, relação,
impacto, busca, filtro, falha de uma leitura extra, falha do mapa e axe sem violação).

### 8.3 Estado da B3D-3

O mapa desenhado vive em `desktop/ui/src/features/project/render/` e em `components/brain/brain-canvas.tsx`. O layout é `domain/brain/brain-layout.ts`
(`d3-force-3d` em **três dimensões**, semeado por direções em esferas, até 300 iterações em fatias de **10 ms por quadro** (com 950 itens uma iteração custa
cerca de 9 ms; uma fatia fixa de 30 iterações travava a janela por 260 ms), congela; mantém as posições anteriores, então abrir um módulo não embaralha o
resto; uma atração fraca ao centro segura o que quase não tem relação). A cena precisa de volume porque ela gira: um disco plano visto de lado vira uma
linha. A profundidade usada para recuar o que está longe do item escolhido é `domain/brain/brain-scene.ts` (`sceneDepths`): saltos de relação até o
selecionado, no máximo 6, e o que a seleção não alcança vai ao último nível.

**Mudança de rumo no meio da etapa.** A primeira versão desenhava com `three` (WebGL). O dono pediu o visual mais sóbrio de um painel de outro produto,
e o código de referência mostrou que ele **não usa biblioteca**: é um canvas 2D com câmera própria. O Spock adotou a mesma abordagem, em código próprio:
`render/brain-camera.ts` (câmera pura: órbita, zoom que segura o ponto sob o cursor, voo, andar, limites; 10 testes) e `render/canvas-renderer.ts`
(desenho sob demanda, escolha por clique, pílulas de rótulo, teclado). Saíram `three`, `@types/three`, a regra de lint do `three` e a detecção de WebGL
(`render/canvas-support.ts` no lugar). Ganhos: nenhum contexto GPU para vazar, o pacote perde o peso do `three`, e o WebView2 e o WebKitGTK desenham igual.

O que se vê na tela: palco com a **largura toda do layout** e vidro fosco por cima (tokens do produto, nenhuma cor própria): legenda com **contagens do que o
desenho mostra** (estado do nó e traço da ligação), no canto de baixo o botão de pausar a rotação e os controles de câmera (aproximar, afastar,
restaurar), uma linha de dicas, e o painel do item escolhido como **painel ao lado do palco** (com botão de fechar; ver §8.4), para o mapa não perder
largura. Na lista, o painel segue ao lado, como antes.
A cor de um nó é o estado que o Spock conhece (selecionado, com violação, desatualizado, fonte externa, sem alerta); a categoria não tem cor e o
tamanho vem do grau, em escala log com teto (um módulo com centenas de relações não cobre os vizinhos). O traço da ligação diz a prova: pasta (fino),
detectada (cheio), declarada (tracejado), âncora quebrada (pontilhado). Essas regras estão em `brain-scene.ts` (`nodeTone`, `lineStyle`,
`legendCounts`), uma só vez, para a legenda e o desenho nunca discordarem.

Visual (revisto a pedido do dono, que achou a primeira versão parecida com um sistema legado): nós com volume (luz no alto à esquerda) e aro fino; ligações
em curva suave, sempre para o mesmo lado de um par; fundo com um clarão suave do tom do produto; textos da legenda, dicas e rótulos na fonte do produto, sem
caixa alta nem monoespaçado; hierarquia pelo tom (projeto mais claro, módulo intermediário, arquivo discreto) e pelo tamanho. O item escolhido ganha um
halo suave e um aro; o que está a até um salto fica pleno, a dois saltos recua a 60% e o resto a 30%, e as ligações do escolhido ficam na cor de destaque
(as demais recuam). A escala do nó sobe ao passar o cursor e ao escolher, em transição curta, sem salto e sem animação contínua.

Interação: arrastar gira, a roda aproxima em direção ao cursor, duplo clique voa até o item, setas ou WASD andam, `Esc` restaura, `+` e `-` aproximam
e afastam. Rótulo aparece no item sob o cursor e no selecionado; os módulos e o projeto sempre, os arquivos só de perto; uma pílula que cobriria outra
é omitida. **O mapa gira sozinho**, devagar (0,11 rad/s, por tempo, não por quadro), como uma rede em atividade, e para enquanto a pessoa mexe: ao
passar o cursor, arrastar, voar ou andar. O botão "Pausar rotação" / "Retomar rotação" (`aria-pressed`) dá o controle a quem usa. Sem partículas e sem
malha decorativa: a referência tinha uma malha de pontos de enfeite, que o Spock **não copiou** porque não é dado do projeto. Com
`prefers-reduced-motion` o giro começa **parado** (a pessoa pode ligar), o mapa abre na lista, sem entrada animada e com voo instantâneo; sem canvas o
mapa abre na lista.

Cada ação do desenho continua tendo o equivalente na lista: escolher, abrir e recolher módulo (botões do painel), busca e filtros são os mesmos.
Acima do teto (1.500 nós ou 6.000 arestas) a tela recolhe o módulo aberto há mais tempo e avisa.

Coberto por `brain-camera.test.ts` (10), `brain-render-support.test.ts` (cor, canvas, profundidade, teto, tom, traço e legenda), `brain-layout.test.ts` (7) e
`brain-canvas.test.tsx` (carregamento sob demanda, cena após o layout, profundidade na seleção, uma única liberação, falha avisa a tela, restaurar,
aproximar e afastar, legenda, pausar e retomar o giro, giro parado com movimento reduzido, gaveta, movimento reduzido).

Limitações que ficam:

- **Medido no navegador de teste (refeito no aplicativo real na B3D-5, ver 8.5).** Servidor de desenvolvimento, janela de 1500 x 1000: 40 módulos com 3 abertos (349 itens, 1.026
  ligações) custam cerca de 7 ms por quadro (o monitor limitava em 146 quadros por segundo), sem nenhuma tarefa longa e com 82 MB de heap. O teto de
  1.500 nós e 6.000 ligações, o projeto de 10.000 arquivos e o aplicativo Tauri real são da B3D-5.
- **Cena grande, medida com dados sintéticos** (40 módulos, 300 arquivos cada, 3 abertos: 949 itens e 2.826 ligações): o desenho custa em torno de 3,6 ms por
  quadro (p95 5,2 ms) com o giro ligado, e o layout leva cerca de 4,4 s para convergir sem nenhuma tarefa longa. O giro mantém o laço de quadros contínuo,
  então o custo por quadro importa; se um projeto real passar de uns 1.500 itens, a saída é reduzir a taxa do giro, e fica para a B3D-5.
- **O painel do navegador de teste limita os quadros** quando está escondido (1 a 2 por segundo): só vale medir com ele à vista.
- Um módulo aberto com 300 arquivos vira uma nuvem densa ao lado dos outros e o enquadramento encolhe o resto. Funciona, mas é o primeiro ponto a revisar
  com um projeto real (agrupar por subpasta, ou desenhar o módulo aberto como círculo de arquivos).
- O rótulo de arquivo só aparece de perto.
- A cena não relê a paleta quando o tema muda com o mapa aberto: relê no próximo `setScene`.

### 8.4 Redesenho da exploração e conferência no aplicativo

A exploração do mapa foi refeita sem mexer em dado nem regra de negócio. O que mudou:

- **Modos de visão** (`brain-filters.ts`: `VIEW_MODES`, `applyViewMode`, `currentViewMode`): Visão geral, Módulos, Dependências, Arquivos e Rede completa. São
  atalhos sobre os filtros que já existiam, então o chip do modo e os filtros nunca discordam.
- **Barra** (`brain-toolbar.tsx`): busca, modos, e um painel de filtros que recolhe; o que vale agora aparece como chips que se removem um a um.
- **Legenda** (`brain-canvas.tsx`): começa recolhida, mostra forma e contagem por categoria e liga ou desliga a categoria no mapa (`toggleCategory`: conjunto
  vazio é "tudo", e a última não se esconde). Há botão de rótulos e `focus` na câmera (`render/brain-renderer.ts`).
- **Três vistas** do mesmo conjunto filtrado: Mapa, Lista e **Tabela** (`brain-table.tsx`, linhas em `domain/brain/brain-table.ts`): ordenação por coluna e
  25 linhas por página; o que a coluna mostra vem do `BrainGraph`.
- **Duplo clique** num módulo fechado abre os arquivos dele (`moduleToOpen` em `brain-scene.ts`, o mesmo que o botão do painel); a câmera voa até o item
  como antes. Num módulo já aberto só voa: fechar fica no botão do painel, para um duplo clique sem querer não desmontar o que se lia. A porta
  `BrainRenderer` ganhou `onActivate`. Coberto por teste de domínio e de repasse no canvas; conferido no aplicativo (22 para 31 itens ao abrir `.github`; evento `dblclick` disparado por script, porque o CDP não o gera).
- **Painel do item** acoplado ao lado (em vez de gaveta), com `container queries`: abaixo de 58 rem de largura ele vira sobreposição só no mapa, para o
  desenho não ficar espremido. Recolhe, fecha, e `/` leva ao campo de busca.

Conferido no aplicativo (Tauri, projeto pessoal em pasta de dados isolada, 249 itens e 411 ligações no mapa): legenda recolhida, painel sobreposto com o
mapa estreito, modo Dependências, tabela com 227 arquivos (paginação 26–50 de 227 e busca por "autonomy" com 3 resultados) e mapa com o módulo aberto.
Achados e correções:

- A legenda aberta cobria metade do mapa → começa recolhida.
- O painel acoplado deixava o desenho com 168 px → sobreposição abaixo de 58 rem.
- Os seletores do painel de filtros ficavam minúsculos e cortados → largura mínima de 12 rem.
- Na tabela, um módulo repetia o próprio nome na coluna Módulo → fica vazio.
- A coluna Índice mostrava "Sem leitura" para todo arquivo: a listagem de estados é paginada e o que fica fora dela não tem estado carregado. O texto agora diz
  "Não verificado", que não afirma que o arquivo está fora do índice.
- Em aberto: o Brain fica abaixo da dobra porque os cartões de `StructureMap` repetem os indicadores (já era assim); não mexido.

### 8.5 Estado da B3D-5: validação com números

Medido no **aplicativo Tauri real** (WebView2, janela de 1200 x 800, monitor de 144 Hz, janela à vista), com a pasta de dados isolada e um projeto pessoal. Os dados
sintéticos entram no mesmo código do produto: um roteiro de console importa `brain-layout.ts`, `brain-graph.ts`, `brain-filters.ts`, `brain-search.ts`,
`brain-table.ts` e `render/canvas-renderer.ts` do servidor de desenvolvimento, monta o grafo, desenha num canvas de 1100 x 650 com o giro ligado e mede o
custo de cada quadro, os intervalos entre quadros, as tarefas longas e o heap. O roteiro não está no repositório; o método está aqui para refazer.

| Cena (sintética) | Itens · ligações | Layout (300 iterações) | Pior iteração | Desenho por quadro (média · p95 · máx) | Intervalo entre quadros | Tarefas longas |
| --- | --- | --- | --- | --- | --- | --- |
| Pequena: 22 módulos, 1 aberto | 53 · 160 | 78 ms | 1 ms | 0,8 · 1,3 · 2,3 ms | 6,9 ms | 0 |
| Média: 40 módulos, 3 abertos | 341 · 1.273 | 624 ms | 3,5 ms | 1,8 · 2,2 · 4,4 ms | 7,0 ms | 0 |
| No teto: 40 módulos, todos abertos | 1.481 · 5.750 | 3,7 s | 16 ms | 4,8 · 6,4 · 12,2 ms | 7,2 ms | 0 |

Com um item escolhido (profundidade por salto) o desenho custa o mesmo (no teto, 4,8 · 6,5 · 13,8 ms), e `sceneDepths` leva 1,5 ms. O intervalo de 7 ms é o monitor de 144
Hz, não o desenho: no teto o desenho usa 4,8 ms dos 7 ms de um quadro e o pior quadro (13,8 ms) ainda cabe nos 16,7 ms de um monitor de 60 Hz.

**Projeto de 10.000 arquivos, sem desenhar** (200 módulos abertos de 50 arquivos: 10.201 itens e 39.982 ligações): `indexGraph` 5,7 ms, filtros 0,5 a 0,7 ms, busca 3,8 ms,
`sceneDepths` 6,4 ms e as 10.200 linhas da tabela 9,4 ms. `overCeiling` dá verdadeiro: a tela nunca desenha isso.

**O teto na tela de verdade** (projeto pessoal com 2.710 arquivos): quatro módulos abertos deram 1.190 itens; com sete abertos o total passou do teto e a tela recolheu sozinha
o mais antigo, dizendo "A cena passou do limite de itens, então recolhi scripts". O mapa com **1.218 itens e 1.812 ligações**, em rotação, deu 7,1 ms entre quadros
(p95 7 ms, pior 27,8 ms), nenhuma tarefa longa e 76 MB de heap.

**Sem vazamento:** 30 ciclos de criar o desenho, girar e soltar, com coleta de lixo forçada, deixaram o heap em 42,5 MB contra 42,4 MB antes, e nenhum `canvas` na página.

Sobre os critérios da tabela da seção 8:

- **WebGL desligado** deixou de ser um caso: o mapa é canvas 2D desde a B3D-3. O caminho sem canvas (abre na lista) é coberto por teste, não por rodada no aplicativo.
- **Capturas da tela**: feitas na rodada (mapa com 1.218 itens, painel e tabela), mas ficam fora do repositório, porque mostram o projeto pessoal usado no teste.
- O layout do teto leva 3,7 s de CPU; no produto ele roda em fatias de 10 ms por quadro. **Não medi a resposta da janela durante essa convergência**, só o custo total e a pior
  iteração (16 ms, acima da fatia). Se um projeto real mostrar engasgo ao abrir muitos módulos, o ponto a ver é a fatia.
- A cena sintética tem relações sorteadas; um projeto real tem outra distribuição (uns poucos arquivos com muitas relações). A rodada de 1.218 itens é a prova com dado real.

Achados desta rodada:

- Com a janela em 1200 px, o painel do item (sobreposição de 22 rem) cobre cerca de dois terços do palco de 564 px. É o desenho certo para não espremer o mapa, mas deixa pouco
  do mapa à vista logo após escolher um item. Candidato a revisão: abrir o painel já recolhido nesse tamanho, ou mais estreito.
- A cena no teto é legível como nuvens por módulo, com rótulos só nos módulos; arquivos aparecem de perto.

### 8.6 Estado da B3D-4: busca por conteúdo

A busca por nome, caminho e categoria continua local. O que entrou é a busca **no texto dos arquivos**, sobre o índice que já existe (`retrieval.search`), sem segunda busca.

- **Motor:** método somente leitura `engineering.knowledge.search` (`ProjectContentSearchService`). Recebe `projectId` e `query` (1 a 200 caracteres) e devolve `state` (`read`, `unavailable` ou
  `notIndexed`), `found`, `withheld` e até 10 trechos de arquivo com **só** caminho, linha inicial, título e `stale`. O texto do arquivo não sai do motor. Cada trecho é conferido de novo
  contra as regras de conhecimento atuais (`ProjectIndexSearch`): o que saiu das regras ou não existe mais fica de fora e entra em `withheld`. Como o método do grafo, **não liga a
  inteligência local**: se ela não está rodando, responde `unavailable`. Contrato em `contracts/fixtures/engineering/knowledge-search.json`, gerado pelo teste do motor.
- **Tela:** o chip "No conteúdo" liga a busca (precisa de 3 letras ou mais e espera 400 ms; a resposta de outro texto ou de um índice anterior nunca aparece). Cada trecho diz onde o
  arquivo está: **no mapa** (seleciona e leva a câmera até ele), **abre o módulo para ver** (abre o módulo e seleciona o arquivo quando ele vira nó) ou **fora do recorte do módulo**
  (o módulo está aberto, mas a lista dele foi cortada nos 300 arquivos de maior grau; não há onde clicar). O que o conteúdo achou acende no mapa junto com o que o nome achou.
- **Conferido no aplicativo** (Tauri, projeto pessoal com 2.710 arquivos todos no índice, pasta de dados isolada): "autonomy" devolveu 10 trechos, todos "abre o módulo para ver";
  escolher `src/shared/autonomy-types.ts` abriu `src/shared`, selecionou o arquivo, abriu o painel e passou o mapa a 7 itens. Achado: a lista de 10 trechos em coluna única
  tomava a tela inteira e empurrava o mapa para fora da vista → altura limitada a 14 rem, com rolagem.

Limites que ficam, escritos de propósito:

- Até 10 trechos por busca (teto do `retrieval.search`); não há "ver mais".
- Precisa da inteligência local já ligada; sem ela a tela avisa e a busca por nome segue valendo.
- Enquanto o módulo do arquivo está fechado, o contador do mapa diz "0 itens passam": ele conta o que está desenhado, e a lista de trechos logo abaixo é quem mostra o resto.
- O teste de interface não cobre o caso do módulo fechado (o fixture do explorer devolve sempre o mesmo módulo); ele é coberto por teste de domínio e pela rodada no aplicativo.

## 9. Decisões do dono

**Decididas pelo dono em 2026-12-05:** as quatro, como recomendado na tabela abaixo.

| Id | Decisão | Recomendação |
| --- | --- | --- |
| DD-B3D-1 | Aceitar `three` e `d3-force-3d` (e `@types/three`) como dependências da interface | Aprovada, e depois **revista pelo dono em 2026-12-05**: o desenho passou a canvas 2D com câmera própria, e só `d3-force-3d` ficou. R3F e `react-force-graph-3d` ficam de fora |
| DD-B3D-2 | Aceitar o método novo de leitura `engineering.knowledge.graph`, só leitura, derivado do índice | Sim. Sem ele não há Brain, só contagens |
| DD-B3D-3 | Nome e lugar na tela | A área "Mapa do projeto" ganha a exploração, mantendo "Conhecimento" como nome da tela (DD-PB-1). Alternativa: uma área nova "Cérebro do projeto" |
| DD-B3D-4 | A primeira entrega deixa Harness, pergunta ao Spock e evolução no tempo para a B3D-6 | Sim, pelos motivos da seção 3.2 e da seção 6 |

## 10. Riscos

| Risco | Efeito | Como reduzir |
| --- | --- | --- |
| Mapa parcial lido como mapa completo | O usuário acha que "ninguém depende disto" | Lacunas dentro do painel e na cena (seção 3.3); impacto sempre com a ressalva |
| Módulo por pasta enganar em monorepo | Agrupamento sem sentido | Preferir projeto .NET e feature do front quando a análise existe; dizer a origem do agrupamento |
| Projeto grande travar a interface | Layout na thread principal | Fatias de quadro, teto de cena, medição na B3D-5 |
| Canvas ausente | Tela vazia | Detecção e `BrainOutline` automático |
| Efeito sobre conteúdo | Cena bonita, informação pobre | Aceite por ação do painel e do `BrainOutline`, não por captura de tela |
| Desenho vazar para o domínio | Troca cara | O domínio só fala a porta `BrainRenderer`; o canvas mora em `render/` |

## 11. O que continua fora

Banco de grafos; aresta ou entidade extraída por modelo; nota numérica de inteligência, confiança ou maturidade; categoria sem
fonte no índice; simulação contínua; partículas; edição do conhecimento dentro da cena.
