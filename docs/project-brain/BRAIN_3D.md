# Project Brain 3D: diagnóstico e proposta de experiência

> **Data:** 2026-12-05. **Base:** `master` `ed5d8de1`. **Estado:** DD-B3D-1 a 4 aprovadas pelo dono em 2026-12-05 como recomendado.
> B3D-1 a B3D-6 feitas. A B3D-6 (pergunta sobre a região, Harness no mapa, evolução no tempo) foi **auditada e desenhada em 2026-12-06**
> (seção 8.7) e **entrou em fatias no mesmo dia**: 6a (#482), 6b (#486 e #489), 6c-1, só motor (#492), a vista Evolução (6c-2, #497) e o
> período no mapa (6c-3, #501) estão na `master`. Estado de cada decisão DD-B3D-5 a DD-B3D-11 na tabela da seção 9: seis foram
> implementadas como recomendado e a DD-B3D-11 foi seguida por não se gravar nada.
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
| Tela | `desktop/ui/src/features/project/` (`components/knowledge/knowledge-workspace.tsx`, `components/knowledge/knowledge-index-panels.tsx`) | Áreas: arquivos e índice, **mapa do projeto (só números)**, fontes externas, decisões, aprovado, biblioteca, contexto entregue |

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
| Tecnologia | Item do perfil | `engineering.profile` | Sim, ligada aos módulos que a usam só se houver prova; senão, fica no grupo. **Não implementada em 2026-12-19:** `BrainCategory` não tem esta categoria (ver as limitações da seção 8) |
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

- **Navegação:** girar (arrastar), aproximar (roda), centralizar (duplo clique no item), restaurar. O desenho é **apresentação**:
  não recebe foco do teclado e não é lido item a item (ver 8.9). Pelo teclado e pelo leitor de tela, a escolha de itens, abrir e
  recolher módulo, isolar a vizinhança, perguntar ao Spock e ver o impacto são da lista (`BrainOutline`), da tabela e do painel; a
  câmera tem botões de aproximar, afastar, restaurar, **girar e deslocar** em passos de clique único. `/` vai à busca e `Esc`
  limpa a escolha, de qualquer lugar da tela. O foco visível dos botões usa `--color-primary`.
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
do código, não do conhecimento do Spock. Dizer que é a mesma coisa seria inventar. (O desenho da B3D-6, em 8.7.4, mantém essa separação:
mostra a evolução do **projeto** e os marcos que o Spock registrou, nunca o "conhecimento em cada data".)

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
| **B3D-6** (**feita**, ver 8.7) Pergunta sobre a região (6a, **feita**, #482), Harness como domínio (6b, **feita**, #486 e #489), evolução no tempo (6c: 6c-1, só motor, **feita**, #492; 6c-2, a vista, **feita**, #497; 6c-3, o período no mapa, **feita**, #501) | Decisões DD-B3D-5 a 11 (estado na seção 9) | Critérios por fatia em 8.7.2, 8.7.3 e 8.7.4 |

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
(motor para `BrainGraph`), `brain-graph` (índice e vizinhança), `brain-search`, `brain-filters`, `brain-reach` (texto do impacto do motor) e `brain-indicators`. A leitura sob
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

O mapa desenhado vive em `desktop/ui/src/features/project/components/brain/render/` e em `components/brain/brain-canvas.tsx`. O layout é `domain/brain/brain-layout.ts`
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
- Em aberto: o Brain fica abaixo da dobra porque os cartões de `StructureMap` repetem os indicadores (já era assim); não mexido. **Resolvido na 8.8.**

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
  do mapa à vista logo após escolher um item. Candidato a revisão: abrir o painel já recolhido nesse tamanho, ou mais estreito. **Resolvido na 8.8.**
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

- Até 10 trechos por busca (teto do `retrieval.search`); não há "ver mais". A tela diz isso e a decisão está na 8.8.
- Precisa da inteligência local já ligada; sem ela a tela avisa e a busca por nome segue valendo.
- Enquanto o módulo do arquivo está fechado, o contador do mapa diz "0 itens passam": ele conta o que está desenhado, e a lista de trechos logo abaixo é quem mostra o resto. A frase do contador foi corrigida na 8.8.
- O teste de interface não cobre o caso do módulo fechado (o fixture do explorer devolve sempre o mesmo módulo); ele é coberto por teste de domínio e pela rodada no aplicativo.

### 8.7 B3D-6: auditoria e desenho

> **Data:** 2026-12-06. **Base:** `master` `f6b853ab`. **Estado do desenho na data:** só desenho. Nenhum teste, build nem a tela no
> aplicativo foi executado nesta etapa; o que está dito como "existe" foi conferido lendo o código (arquivos citados), e o que está
> dito como "não existe" é a falta de fonte nesses mesmos arquivos. Nenhum código de produto foi escrito na auditoria. As fatias
> implementadas depois têm o seu estado nas subseções 8.7.2 a 8.7.4.

A B3D-6 reúne três itens que a seção 3.2 deixou de fora. São **independentes**: cada um tem fonte, custo e risco próprios, e cada um
pode ser aprovado, adiado ou recusado sem arrastar os outros. Por isso viram três entregas, 6a, 6b e 6c, em fatias pequenas.

| Item | Resumo | Toca o motor? | Toca o Python? | Fatias |
| --- | --- | --- | --- | --- |
| **6a** Perguntar sobre a região | O painel do item ganha "Perguntar ao Spock", que leva o foco e o que o mapa mostra a uma tela de pedido já existente | Não | Não | 1 |
| **6b** Harness como domínio | Os componentes do Harness aplicado viram nós, ligados aos arquivos que gerenciam, com o estado do lock | Não | Não | 3 |
| **6c** Evolução no tempo | Commits por mês e por módulo, mais os marcos que o Spock registrou, numa quarta vista | Sim (um método novo) | Sim, só se já ligado | 3 |

#### 8.7.1 O que a auditoria achou

| Pergunta | Achado | Onde |
| --- | --- | --- |
| A tela de perguntas aceita foco de fora? | **Aceita texto, não foco.** A entrada da Home (`RequestComposer`) escolhe entre quatro destinos (pedido de engenharia, pergunta sobre o código, pergunta sobre o andamento, ideia) e leva o texto pelo **estado da navegação** (`handoffState`/`readHandoff`: não entra na URL, não fica guardado). Quatro telas leem esse texto e pré-preenchem o campo: `agents-page`, `engineering-request-form`, `idea-page`, `assistant-page`. Nada é enviado sem a pessoa clicar na tela de destino | `features/ask`, `shared/routing/handoff.ts` |
| O foco do Context Engine chega à interface? | **Não.** `ContextEngine.ComposeAsync(focus, question)` só é alcançável pela ferramenta MCP `spock_context_bootstrap` e pela CLI (`--focus`). O protocolo do desktop tem `context.promptBrief` (só o texto do pedido, sem foco), `context.review` e `context.deliveries.*` | `Context/ContextEngine.Focus.cs`, `Protocol/ContextRequestHandler.cs`, `Mcp/ProjectContextTools.cs` |
| O que o foco entrega? | Item `focus`, até 5 trechos de evidência do índice (8 na investigação) com **até 220 caracteres do arquivo cada**, histórico e relações. Isso é texto de arquivo | `ContextEngine.Focus.cs` (`MaxEvidenceText`) |
| O que `agent.run` aceita? | `projectId`, ferramenta e `prompt` de 1 a 8.000 caracteres. A CLI de IA instalada roda só para leitura, na pasta do projeto, com a conta da própria pessoa | `AiTools/AgentRunService.cs` |
| O Harness tem leitura pronta? | **Sim, três.** `engineering.harness` (componentes do lock com tipo, versão e estado por arquivo: `intact`, `kept`, `modified`, `missing`, `outOfScope`; mais os excluídos), `engineering.catalog` (ficha por componente: o que faz, quando age, o que lê, o que pode mudar, ferramentas do agente) e `engineering.revisions` (revisões numeradas, com `at` e, por componente, os caminhos criados, alterados e removidos). Os três já têm fixture e schema Zod (`harness.json`, `catalog.json`, `revisions.json`) | `Engineering/HarnessStatus*.cs`, `HarnessCatalog.cs`, `HarnessRevision*.cs`, `shared/schema/engineering.ts` |
| O que é "Harness" no catálogo? | 34 componentes fixos (agentes, skills, regras, hooks, ferramentas, configurações, estrutura de especificação) mais regras do próprio projeto (`mariliz.rule.custom.*`). **Workflows não são Harness**: são fluxos do motor (`workflow.*`), sem arquivo gerenciado | `Harness/Catalog.cs` |
| Onde moram os arquivos do Harness? | Dentro do projeto: `.claude/`, `.agents/`, `.cursor/`, `.codex/`, `CLAUDE.md`, `AGENTS.md`, `.mcp.json`. Entram no índice **se** as regras de conhecimento os aceitarem (gitignore, nome bloqueado, tamanho). Não conferi, num projeto real, quais deles estão no índice | `Core/Policy/ManagedScope.cs`, `Workflows/KnowledgeSources.cs` |
| Há série de tempo? | **Parcial.** Commits indexados (`@activity/<sha>`) têm a linha `Data:` (dia UTC) e arestas `touches` para os arquivos. O índice guarda os **1.000 commits mais recentes sem merge** (`GitHistoryReader.MaxCommits`, `keep`), até 100 arquivos por commit, e a aresta só existe para arquivo que **ainda está no índice** (arquivo apagado ou renomeado some da série). O registro aprovado tem `createdAt`, `updatedAt` e **um só** `decidedAt` (o da última decisão, sem histórico de estados); decisões têm `recordedAt`; a biblioteca tem `promotedAt` e `demotedAt`; as revisões do Harness têm `at`. O índice **não guarda série** de cobertura nem de desatualizados: a varredura guarda só o último estado | `Quality/Git/GitHistoryReader.cs`, `Workflows/ActivityDocuments.cs`, `intelligence/knowledge/activity.py`, `shared/schema/knowledge-registry.ts`, `Engineering/KnowledgeScan.cs` |
| O mapa já tem onde encaixar? | **Sim.** `readBrainContext` junta leituras com `Promise.allSettled` (uma falha não derruba as outras), e o adaptador já resolve "caminho para arquivo, senão módulo pelo maior prefixo, senão lacuna dita" para âncoras (`moduleOfPath`). Legenda, filtros, lista, tabela e painel já são dirigidos por categoria e relação | `service/brain-api.ts`, `domain/brain/brain-adapter.ts` |

Conferido só em leitura no git do projeto pessoal de teste: 741 commits sem merge em oito meses (de 2026-05 a 2026-12), todos dentro do
teto de 1.000, e a pasta `.claude/` existe e não é ignorada pelo git. Isso diz que o teto de 1.000 cobre um projeto desse tamanho, mas
um projeto mais velho terá a série cortada, e a tela precisa dizer.

#### 8.7.2 B3D-6a: perguntar ao Spock sobre a região

**O que a pessoa vê.** No painel de um módulo, arquivo, conhecimento ou item do Harness, ao lado de "Copiar caminho", o botão
**Perguntar ao Spock**, com dois destinos: *Pergunta sobre o código* (agente local, só leitura) e *Pedido de engenharia* (analisa e
mostra o impacto antes de mexer em arquivo). Ao escolher, a tela de destino abre com o campo **já preenchido e editável**; a pessoa
lê, ajusta e só então envia. Nada é enviado pelo mapa.

**A região** é o item escolhido mais o que o mapa liga a ele a um salto (o mesmo conjunto de `linksOf`). Para conhecimento aprovado, a
região são os arquivos ancorados; para item do Harness (6b), os arquivos que ele gerencia. Não há seleção múltipla nem laço no desenho:
não existem hoje, e criar uma é outra decisão.

**O texto sugerido** sai de uma função pura, sem modelo, com este formato:

```text
Sobre o módulo src/shared (42 arquivos).
O mapa do Spock liga este foco a: src/app (usa), src/features/project (é usado por), ... (até 8 caminhos).
O mapa só enxerga importações, usos e testes de C#, TypeScript, Python, Java e Kotlin.

Minha pergunta:
```

Só **caminhos, contagens e a ressalva**. Não entram conteúdo de arquivo, texto de decisão nem texto de conhecimento aprovado (podem
conter o que a pessoa não quer mandar a uma ferramenta externa). Até 1.200 caracteres. Nó sem relação mapeada diz isso e o motivo
(linguagem sem extrator), como o painel já diz.

**De onde vem cada dado.** Tudo do `BrainGraph` que a tela já tem. **Nenhum contrato novo no motor.**

**Custo e risco.** Custo zero no motor e no Python. O risco real é de privacidade: ao enviar, caminhos de arquivo vão à ferramenta de IA
da pessoa. É o que a tela "Pedir" já faz com qualquer texto; aqui o texto é visível e editável antes, e traz só caminhos. A regra "o texto
de arquivo não sai do motor" fica intacta, porque o desenho não usa o foco do Context Engine (ver DD-B3D-5).

**Fatia única (6a-1).** Função `askText`, botão e menu no painel, repasse por `handoffState`.

Aceite, verificável:

1. `askText` testada em domínio sobre os goldens do mapa: módulo, arquivo, conhecimento ancorado, nó sem relação e nó com mais de 8
   vizinhos (corta em 8, diz "e mais N"); nunca passa de 1.200 caracteres; o texto não contém conteúdo
   de arquivo (o teste monta um arquivo com um segredo falso no corpo e confere que ele não aparece).
2. Teste de componente: escolher cada destino navega com o texto no estado da navegação, e `agent.run`, `boot.start` e
   `workflow.start` **não** são chamados.
3. Os dois destinos pré-preenchem o campo da tela de destino (`readHandoff` lido pelas telas que já existem; nenhuma tela de destino muda).
4. Alcançável por teclado, `axe` sem violação, nenhum travessão (`TypographyTests`).
5. No aplicativo real (projeto pessoal, só leitura): módulo e arquivo mostram o texto esperado no campo; **não enviar** (enviar gasta a conta
   de IA da pessoa e não prova nada do mapa).

**Fica de fora, de propósito.**

- Resposta dentro do painel ou do mapa (chat no mapa): exigiria o modelo do Spock e citação de fonte por afirmação.
- O foco do Context Engine no painel ("o que o Spock entregaria à IA sobre isto"): ver a alternativa da DD-B3D-5.
- Destino "andamento" e "ideia": a pergunta sobre uma região de código não é de gestão nem de produto novo.
- Escolha automática do destino por palavra-chave: aqui o destino é escolha da pessoa.
- Qualquer resposta que escreva no projeto: mudança só pelo Harness, com plano e aprovação.

**Mudança da 6.10 (2026-12-23).** O texto passou a sair do motor, pelo método `context.focus`, com o impacto do grafo em vez dos vizinhos de um salto e teto de
3.200 caracteres; `askText` e o limite de 1.200 saíram da tela. Valem a descrição da entrega no [roteiro](intelligence-2/09_IMPLEMENTATION_ROADMAP.md) e, do que está
abaixo, o que trata do botão, dos destinos e do que o texto nunca leva. Item do Harness segue sem a pergunta.

**Estado da 6a (feita em 2026-12-06 e conferida em parte no aplicativo real).** Implementada como recomendado nas DD-B3D-5 e 6 (o dono
escolheu a 6a como primeira fatia). O domínio é `domain/brain/brain-ask.ts` (`askText`, puro) e o botão é `components/brain/brain-ask-menu.tsx`,
montado pelo painel do item. O que saiu diferente do desenho:

- **Disclosure em vez de menu.** O ui-kit e `shared/components` não têm componente de menu; o botão "Perguntar ao Spock" abre um grupo com os dois
  destinos (`aria-expanded`, `aria-controls`), o que dispensa um menu novo e já é alcançável por teclado.
- **Caminhos entre crases e ordem simples.** Os vizinhos saem na ordem "o que este foco usa" antes de "quem o usa", por tipo de relação e depois por
  nome (a prova é a mesma, `detected`, em toda relação de código, então ordenar por ela não distingue nada). Caminho entre crases evita ler o módulo
  `tests` como o verbo.
- **Conhecimento aprovado:** o texto não cita o título nem o corpo, só onde está ancorado; sem âncora que o mapa conheça, o botão não aparece.
- **Teto:** os vizinhos entram enquanto couberem nos 1.200 caracteres; o que não cabe vira "e mais N".
- O texto que chega à tela de destino vem sem o espaço final de "Minha pergunta:" (`handoffState` apara).

Coberto por `brain-ask.test.ts` (7 testes: módulo, arquivo, conhecimento sem título nem texto, nó sem relação e sem extrator, o que não tem região,
corte em 8, teto com caminhos enormes) e por três testes em `brain-explorer.test.tsx` (navegação com o texto para `/pedido` e `/agentes`, nenhuma
chamada a `agent.run`, `boot.start` nem `workflow.start`, botão ausente em decisão, `axe` com o grupo aberto).

**Conferência no aplicativo real (aceite 5, 2026-12-06).** Feita num projeto pessoal, só leitura, com pasta de dados isolada, sem enviar nada. O
botão apareceu no painel do módulo, o grupo abriu com os dois destinos, "Pergunta sobre o código" levou a `#/agentes` e "Pedido de engenharia" a
`#/pedido`, ambos com o campo preenchido e sem envio (o texto do módulo sem relação mapeada saiu com a ressalva do que o mapa não enxerga). **Não
conferido ao vivo:** o texto de um arquivo com relações e o da raiz do projeto, que só têm os testes de domínio; no mesmo projeto a lista só
mostrou o módulo, sem descer a arquivos.

#### 8.7.3 B3D-6b: Harness como domínio

A seção 3.2 recusou o Harness na primeira entrega por ele não ser conhecimento do índice, e o motivo continua valendo: o desenho abaixo
o mostra como **categoria própria**, com legenda, origem e prova próprias, e **sem** o misturar com o conhecimento nem com o código.

**O que a pessoa vê.** Uma categoria nova, **Harness**, na legenda, nos filtros, na lista e na tabela. Cada **componente aplicado** do lock
é um nó (agente, skill, regra, hook, ferramenta, configuração, estrutura de especificação), com o tipo e a versão como detalhe. O nó
liga, por traço tracejado, aos arquivos que gerencia. O painel mostra o que o catálogo escreveu à mão (o que faz, quando age, o que lê, o
que pode mudar, as ferramentas do agente em palavras simples), o estado de cada arquivo, as diferenças em relação ao catálogo deste
motor (`referenceChanges`), as revisões do Harness que mexeram nele (quantas e a data da última) e a ação **Abrir no Harness**
(`/projeto/harness`).

**De onde vem cada dado.**

| Elemento do mapa | Fonte | Observação |
| --- | --- | --- |
| Nó do componente | `engineering.harness`: `components[]` | Só os aplicados. Excluídos em `mariliz.yaml` não viram nó: entram como lacuna ("N componentes excluídos") |
| Rótulo, tipo, versão | `components[].label`, `kind`, `version` | — |
| Descrição, quando age, lê, pode mudar, ferramentas | `engineering.catalog`: `sheet` | Texto escrito pelo produto, não conteúdo de arquivo do projeto. Regra do próprio projeto tem ficha genérica |
| Aresta nó para arquivo (`manages`) | `components[].files[].path` | Arquivo aberto: liga ao arquivo. Fechado: liga ao módulo pelo maior prefixo (como a âncora do conhecimento). Sem módulo que o contenha: lacuna dita no nó |
| Prova da aresta | Estado do arquivo no lock | `intact` e `kept`: **declarada**. `modified` e `missing`: **quebrada** (pontilhada). `outOfScope`: sem aresta, lacuna dita |
| "Desatualizado" do nó | Pior estado entre os arquivos | `modified` ou `missing` marcam o nó, no mesmo tom de aviso que o resto do mapa usa |
| Revisões | `engineering.revisions`: `components[].created/updated/removed` | Contagem e data da última por componente |
| Origem do nó | "Lock do Harness · declarado" | A pessoa aprovou a aplicação; é declarada, não detectada |

**O que não existe, dito para não ser inventado:** relação entre componentes (agente que usa skill, regra que vale para stack): o catálogo
não a registra. Ferramenta do agente é texto da ficha, não nó. Agentes, skills ou regras que a própria pessoa escreveu em `.claude/` e que
**não** estão no lock não têm fonte: ficam como arquivos do módulo `.claude`, como hoje. Detectá-los seria um detector novo, e
seria outra decisão.

**Contrato novo no motor:** nenhum. As três leituras existem, têm fixture e schema. `readBrainContext` ganha três leituras, cada uma
isolada por `Promise.allSettled`.

**Custo e risco.** A leitura do estado do Harness confere arquivos no disco (hash dos gerenciados); é local, sem Python, sem modelo. O
tempo não foi medido: a fatia 6b-3 mede. A cena ganha no máximo algumas dezenas de nós (34 componentes fixos mais as regras do projeto);
o teto de 1.500 nós não é afetado de forma relevante. Riscos: (1) o Brain parecer dizer que o Harness é conhecimento: mitigado pela
categoria, pela origem e por **nenhuma** aresta Harness para conhecimento; (2) os arquivos do Harness podem não estar no índice (gitignore):
o desenho trata os dois casos (módulo ou lacuna dita); (3) projeto sem Harness aplicado ou com lock ilegível: nenhum nó, uma lacuna
("O Harness não foi aplicado" ou "O lock não pôde ser lido") e o atalho para a tela do Harness.

**Fatias.**

| Fatia | Entrega | Aceite |
| --- | --- | --- |
| **6b-1** Domínio | `BrainContext` com `harness`, `catalog` e `revisions`; categoria `harness` e relação `manages` no modelo; adaptador (nós, arestas, lacunas, estado); sem tela nova | Teste sobre os goldens `harness.json`, `catalog.json` e `revisions.json`: um nó por componente aplicado e nenhum por excluído; aresta ao arquivo quando o módulo está aberto, ao módulo quando não, lacuna quando nenhum contém; `modified` e `missing` dão prova quebrada e nó marcado; `applied` falso e `lockReadable` falso dão zero nó e a lacuna certa; **falha de uma das três leituras não derruba as outras nem o mapa**; `degree` do nó do Harness é zero e o impacto de arquivo não o conta |
| **6b-2** Tela | Legenda, filtros, lista, tabela, painel, ação "Abrir no Harness"; forma própria do nó na cena (`legendCounts` e `lineStyle` uma só vez, como hoje); modo "Visão geral" e "Rede completa" incluem a categoria (ver DD-B3D-7) | Cada ação do canvas tem o equivalente na lista (regra da B3D-4); `axe` sem violação; a legenda conta o que o desenho mostra; o indicador "Domínios identificados" sobe quando há Harness; as lacunas do Harness entram em "Lacunas declaradas" (seção 6) com contagem e motivo |
| **6b-3** Conferência real | Projeto pessoal de teste em pasta de dados isolada | Quais arquivos de `.claude/` estão no índice (número), nó e arestas na tela, tempo da leitura dos três métodos, captura fora do repositório; o que sair diferente do desenho é escrito aqui |

**Fica de fora, de propósito.** Aresta entre componentes; ferramenta do agente como nó; texto das regras no mapa (só a ficha do catálogo);
aplicar, excluir ou reverter componente pelo mapa (continua só pela jornada Configurar, com plano e aprovação); mais de um ambiente de IA ao
mesmo tempo (o status tem um só `aiEnvironment`); agentes e skills fora do lock; nota de "saúde do Harness".

**Estado da 6b-1 (feita em 2026-12-06, sem tela).** `BrainContext` ganhou `harness`, `catalog` e `revisions`, cada um isolado por
`Promise.allSettled` (`service/brain-api.ts`); o adaptador (`addHarness`, em `brain-adapter.ts`) recebe `BrainSources.harness` e monta os nós,
as arestas `manages` e as lacunas. Coberta por `brain-harness.test.ts` (sobre os goldens `harness.json`, `catalog.json` e `revisions.json`) e
por `brain-api.test.ts`. O que saiu diferente do desenho ou ficou para a 6b-2:

- **A forma do nó já existe.** `NODE_SHAPE` é um `Record` por categoria, então a categoria nova pedia uma forma no mesmo PR: triângulo, no
  desenho (`canvas-renderer.ts`) e no glifo da legenda.
- **As lacunas do Harness como um todo ficam no nó do projeto** (Harness não aplicado, lock ilegível, "N componentes excluídos"); as de um
  componente ficam no nó dele (arquivo fora do que o Spock gerencia, arquivo fora dos módulos que o índice conhece).
- **Revisões:** conta as que mexeram no componente (alguma lista de caminhos não vazia) e ignora as marcadas como desfeitas (`rolledBack`).
- **Não ligado à tela.** `BrainSources.harness` é opcional e o `brain-workspace.tsx` não o passava: a 6b-2 liga (abaixo).

**Estado da 6b-2 (feita em 2026-12-06).** O `brain-workspace.tsx` passa o Harness ao adaptador e diz, nas notas do mapa, o que não pôde ler (o
lock, o catálogo ou as revisões; sem catálogo o componente aparece sem a ficha, sem revisões aparece sem o histórico). Coberta por
`brain-harness.test.ts` (18 testes), `brain-api.test.ts` e sete testes novos em `brain-explorer.test.tsx` (grupo na lista, painel, "Abrir no
Harness", lacunas declaradas, falha do lock, falta do catálogo, `axe` com o painel do componente). O que saiu diferente do desenho:

- **Painel do componente** (`brain-harness-details.tsx`): quando age, o que lê, o que pode mudar, as ferramentas do agente em palavras
  simples, cada arquivo com o estado do lock (`HARNESS_STATE`, o mesmo texto da tela do Harness), as diferenças do catálogo
  (`referenceChanges`), quantas revisões mexeram nele e a data da última, e a origem da ficha. "Abrir no Harness" vai para `/projeto/harness`.
  O aviso de "desatualizado" diz que um arquivo do componente foi alterado à mão ou está ausente.
- **Texto da prova por tipo de ligação** (`proofLabel`, `brokenLabel`): para `manages`, "Declarada pelo lock do Harness" e "Arquivo alterado";
  para `anchors` continua "Âncora quebrada". A legenda de "Ligação" passou a dizer "Quebrada: o arquivo mudou ou sumiu" para valer para as
  duas.
- **Visão geral e Rede completa incluem o Harness**, como na DD-B3D-7; Módulos, Dependências e Arquivos não. Filtrar por módulo traz também
  o Harness que gerencia o módulo ou os arquivos dele.
- **Lacunas declaradas:** o grafo guarda as lacunas do Harness como um todo (`BrainGraph.harnessGaps`, com código e contagem) e os
  indicadores as somam às suas: Harness não aplicado, lock ilegível, "N componentes excluídos", arquivos fora do que o Spock gerencia e
  arquivos fora dos módulos que o índice conhece.
- **Defeito que já estava na `master`, corrigido aqui:** a legenda montava as classes por texto (`styles['shape_circle']`), e o Vite só
  exporta nomes em camelCase (`localsConvention: 'camelCaseOnly'`). No aplicativo real, as formas das categorias, as cores de estado e os
  traços de ligação da legenda saíam sem estilo; os testes não pegavam porque rodam com classes sem escopo. Agora cada classe é lida pelo nome,
  em mapas tipados (`SHAPE_CLASS`, `TONE_CLASS`, `LINE_CLASS`).

**Conferência no aplicativo real (6b-3, 2026-12-06).** Projeto pessoal com Harness aplicado, só leitura, pasta de dados isolada, sem enviar nem
alterar nada. O lock tem 16 componentes (2 íntegros, 14 modificados à mão, 1 excluído), igual ao que a tela do Harness diz. No mapa: 38 itens
e 63 ligações, "Domínios identificados" subiu para "Projeto, Módulos, Harness", a legenda conta 16 componentes de Harness, 14 desatualizados e
14 ligações quebradas, e a lacuna "1 componente excluído do Harness" aparece nas lacunas declaradas. O painel de um componente mostra a ficha,
o estado do arquivo ("Modificado à mão") e o aviso, "Este gerencia: `.claude`" com "Arquivo alterado", e "Abrir no Harness" leva a
`#/projeto/harness`. O módulo `.claude` tem 20 arquivos no índice. **Tempo:** `engineering.harness`, `engineering.catalog` e
`engineering.revisions` responderam em até 30 ms cada (rodadas seguidas) e 32 ms juntos. **Não conferido ao vivo:** a aresta de um
componente a um arquivo específico (o módulo `.claude` abriu, mas a lista não desceu aos arquivos; só o teste de domínio cobre), os estados
`kept` e `outOfScope` (o projeto não os tem) e a leitura da lista por leitor de tela real. Capturas ficaram fora do repositório.

#### 8.7.4 B3D-6c: evolução no tempo

O nome na tela é **Evolução do projeto**, nunca "evolução do conhecimento": a seção 6 já recusou esse nome, e a auditoria confirma que o
Spock não guarda o estado do conhecimento em cada data. O que existe são duas famílias de dado, e elas são mostradas **separadas**.

**O que a pessoa vê.** Uma **quarta vista** ao lado de Mapa, Lista e Tabela, chamada **Evolução**, com o mesmo conjunto de filtros:

1. **Commits por mês** do projeto, em barras, do primeiro ao último mês que o índice tem. Mês sem commit aparece com zero, não some do eixo.
2. **Marcos registrados**, no mesmo eixo, em linhas separadas: conhecimento aprovado, decisões, promoções à biblioteca e revisões do Harness.
   Cada marco usa a data que o registro guarda (`decidedAt`, `recordedAt`, `promotedAt`, `at`). **Aviso na própria tela:** o registro
   guarda só a data da última decisão; um conhecimento aprovado em agosto e invalidado em outubro aparece em outubro, com o estado atual.
3. **Os módulos mais ativos no período** (até 12): total e uma linha pequena por mês. Escolher um módulo o seleciona no mapa.
4. **Período** (de mês, até mês; padrão: tudo) e, com ele, **Ver no mapa**: o mapa esmaece os módulos sem commit no período. O tamanho do nó
   continua sendo o grau (regra da seção 3), então a atividade não vira "importância".
5. A **tabela equivalente** (mês, commits, marcos) é sempre alcançável: o gráfico não é o único caminho.
6. O aviso de cobertura: "A série vai de AAAA-MM a AAAA-MM". Com exatamente 1.000 commits no índice, acrescenta "o índice guarda os 1.000
   mais recentes; pode haver commits mais antigos". Quando o índice não existe ou a inteligência local está desligada, a vista diz isso e
   mostra só os marcos (que não dependem do índice).

**De onde vem cada dado.**

| Dado | Fonte | Existe hoje? | Limite |
| --- | --- | --- | --- |
| Commits por mês e por módulo | Índice: `@activity/<sha>` (linha `Data:`) e arestas `touches` com `documents.module` | **Dado sim, leitura não.** Nenhum método devolve isso; é o contrato novo | Últimos 1.000 commits sem merge; até 100 arquivos por commit (commit maior subconta os módulos); arquivo apagado ou renomeado some do módulo; commit que toca dois módulos conta nos dois, e o total do projeto conta cada commit uma vez |
| Marcos de conhecimento, decisão, biblioteca | `knowledge.registry.list`, `decision.list`, `knowledge.shared.list` | Sim, já lidos pelo mapa | Um instante por registro, sem histórico de estados |
| Marcos do Harness | `engineering.revisions` (`at`) | Sim | Só aplicar e reverter; não o uso do Harness |
| Cobertura do índice e desatualizados ao longo do tempo | — | **Não.** A varredura guarda só o último estado | Ver DD-B3D-11 |

**Contrato novo no motor:** `engineering.knowledge.series`, somente leitura, no molde de `graph` e `search`: `unavailable` sem subir o
Python, `notIndexed` sem índice, `read` com o dado.

```text
{ projectId, state,
  granularity: "month",
  from: "2026-05", to: "2026-12",
  commits: 741,                    // commits distintos com data, na janela do índice
  undated: 0,                      // commits do índice sem linha Data:, fora da série
  atCeiling: false,                // o índice tem exatamente 1.000: pode haver mais antigos
  project: [{ month, commits }],
  modules: [{ id, total, months: [{ month, commits }] }],   // até 40 por total
  modulesCut: 0 }
```

Só contagens por mês e id de módulo. **Sem** sha, mensagem, autor nem caminho de arquivo. Python: um modo `series` no `ai.knowledge.search.v1`
(ao lado de `snapshot`), lendo a primeira parte de cada `@activity/` e as arestas `touches`; nenhuma regra de ligação nova.

**Custo e risco.** Uma consulta agregada sobre até 1.000 documentos de commit e até 100 mil arestas. Não medida; a fatia 6c-1 mede num
índice de 10.000 arquivos, como a B3D-5, e o número entra aqui. Riscos: (1) "evolução" lida como produtividade ou saúde: por isso não há
nota, ranking de pessoas, previsão nem comparação de equipes, e o módulo mais ativo é só contagem; (2) série cortada lida como
completa: o aviso de cobertura é parte do aceite; (3) o aviso do registro com uma data só, acima; (4) privacidade: nenhuma mensagem de
commit sai do motor neste método.

**Fatias.**

| Fatia | Entrega | Aceite |
| --- | --- | --- |
| **6c-1** Motor | Modo `series` (Python), `ProjectStructureMap.SeriesAsync`, `ProjectMapService`, método no `ProtocolMethods`, schema em `contracts/schemas/`, fixture gerada pelo motor, `KnowledgeScreensContractTests` e `contracts.test.ts` | Repositório de teste com commits conhecidos em três meses e dois módulos: a soma dos meses do projeto é igual ao número de commits do git (sem merge); o número de um módulo é igual ao de `git log --name-only` filtrado por ele; arquivo apagado depois **não** conta no módulo e o commit conta no projeto; commit sem `Data:` entra em `undated`; com `keep` baixo o teto aparece em `atCeiling`; sem índice, `notIndexed`; Python desligado, `unavailable` **sem subir o processo**; teste de ponta a ponta com git e Python de verdade (padrão `ProjectMapEndToEndTests`); tempo medido num índice de 10.000 arquivos |
| **6c-2** Vista | Domínio puro `brain-series` (meses contínuos, janela, ranking, junção dos marcos) e a vista **Evolução**, tabela primeiro e gráfico em SVG próprio, sem biblioteca nova | Testes de domínio: mês sem commit é zero; empate no ranking desempata pelo nome; marcos sem índice aparecem sozinhos; aviso de teto e de período; `axe` sem violação; a tabela dá os mesmos números do gráfico; vista alcançável por teclado |
| **6c-3** Período no mapa | Filtro "com commit no período" e esmaecimento dos módulos sem commit; "Ver no mapa" | O contador diz quantos módulos passam de quantos; o filtro nunca altera o dado; módulo sem commit no período some do realce e continua selecionável; conferido no aplicativo real com o projeto pessoal (números escritos aqui) |

**Fica de fora, de propósito.** Autor ou mensagem de commit; linhas alteradas e outras medidas de volume; qualquer nota de velocidade,
produtividade, saúde ou previsão; série por arquivo; série de cobertura e do conhecimento "como estava em cada data" (DD-B3D-11);
granularidade de semana ou dia (o dado tem o dia, mas ninguém pediu); releases e pull requests como marcos (as datas deles não foram
auditadas); commits além do teto de 1.000.

**Estado da 6c-1 (feita em 2026-12-06, só motor, sem tela).** Implementada como recomendado nas DD-B3D-10 e 11: método novo, só leitura, e
nenhuma série de cobertura. O que saiu diferente do desenho:

- **O modo `series` não tem corpo próprio no pedido.** É mais uma `graph.op` do `ai.knowledge.search.v1` (ao lado de `snapshot`), sem `paths`;
  um pedido com caminhos é recusado. O Python (`graph.series`) lê a linha `Data:` de cada `@activity/` e as arestas `touches` com o módulo do
  arquivo no índice, e devolve só contagem.
- **Quem decide o teto é o motor .NET, não o Python.** O Python devolve `documents` (quantos commits o índice tem, com ou sem data); o
  `ProjectMapService.SeriesAsync` compara com `GitHistoryReader.MaxCommits` (1.000) e preenche `atCeiling`. O teto é um parâmetro, e é assim que
  o teste exercita o caso sem criar mil commits. `documents` não sai do motor: a tela recebe `commits`, `undated` e `atCeiling`.
- **Os meses vêm esparsos.** O contrato traz só os meses com commit; completar o eixo com zero é da vista (6c-2), que também precisa dele
  para os marcos.
- **Os módulos são os 40 de mais commits** (empate pelo nome), e `modulesCut` conta o resto. A vista fica com os 12 mais ativos do período
  (o recorte por período é dela), então 40 é só a folga para o filtro de período não esvaziar a lista.
- **O limite por commit é 100 arquivos** (`ActivityDocuments.MaxFiles`), não os 300 que o leitor do git lê: o documento só lista 100.
- **Contrato:** `engineering.knowledge.series` com o schema `knowledgeSeriesSchema` (`shared/schema/engineering.ts`), a fixture
  `contracts/fixtures/engineering/knowledge-series.json`, gerada pelo motor, o leitor `readKnowledgeSeries` e o método nas listas do host Rust e
  do cliente.

Testes: no Python, `SeriesTests` (contagem por mês, commit em dois módulos, arquivo fora do índice, commit sem data, raiz como `.`, corte em
40, nada de sha, mensagem ou caminho na resposta, pedido com caminhos recusado); no .NET, `ProjectMapEndToEndTests` com git e Python de verdade:
seis commits em dois meses (um deles num arquivo apagado depois, um merge), a série conferida contra `git log --no-merges --name-only` e
`git rev-list --count`, o teto, `notIndexed` e `unavailable` sem subir o Python; no interface, `contracts.test.ts` sobre a fixture.

**Custo medido (Python 3.14, índice de 10.000 arquivos e 1.000 commits).** Com 10 arquivos por commit (10 mil arestas), `graph.series` leva
cerca de 32 ms (mediana de 7); no pior caso do desenho, 100 arquivos por commit (100 mil arestas), cerca de 236 ms, contra 193 ms do
`snapshot` do mesmo índice. A resposta tem cerca de 18 mil caracteres com 40 módulos e 11 meses. Nada disso liga o Python: sem a
inteligência local o método responde `unavailable`.

**Estado da 6c-2 (feita em 2026-12-06, vista Evolução sem o filtro no mapa).** Domínio puro `brain-series.ts`, componente `BrainEvolution` e
a quarta vista ao lado de Mapa, Lista e Tabela. O que saiu diferente do desenho:

- **Só vale o conhecimento aprovado.** Entram como marco os registros com estado `valid` (data `decidedAt`), as decisões (`recordedAt`), as
  promoções à biblioteca que não foram retiradas (`promotedAt`) e as revisões do Harness (`at`). Data ausente ou que não é data deixa o
  marco de fora. O mês é o do instante em **UTC**, o mesmo critério dos commits.
- **O eixo é um só e contínuo**, do menor ao maior mês entre a série e os marcos. Marco depois da série estende o eixo com meses sem commit;
  sem série (índice desligado ou ausente) os marcos aparecem sozinhos no mês deles, com o aviso do motivo. Um eixo com mais de 120 meses
  fica com os mais recentes e a vista diz quantos marcos ficaram mais antigos que ele.
- **Os filtros do mapa valem aqui.** O filtro de categorias vale para os marcos (conhecimento, decisão, biblioteca, Harness) e o de módulos
  para o ranking. O período é da vista (de mês, até mês): um período fora do eixo é ajustado a ele, e escolher um início depois do fim puxa o
  outro lado junto. "Ver no mapa" e o esmaecimento dos módulos sem commit continuam na 6c-3.
- **A tabela é nativa e vem aberta** (`<details open>` com `<table>`, cabeçalhos de linha e coluna e totais); cada gráfico tem `role="img"` e
  um texto que manda para ela. Escolher um módulo da lista o seleciona e abre o painel; módulo que o mapa não tem não vira botão.
- **O total de um módulo na lista é do período, e o do painel é da janela inteira.** Com o período todo os dois coincidem; com um recorte
  não, e é por isso que a lista diz "N commits em M meses". Um commit que toca dois módulos conta nos dois, então a soma dos módulos passa
  do total do projeto, como o desenho já previa.
- **Os avisos de cobertura vêm antes dos números** (`role="status"`): de que mês a que mês vai a série, o teto de 1.000, os commits sem
  data, os módulos que não couberam nos 40 do motor e o que a vista faz quando não há leitura.

Testes: `brain-series.test.ts` (meses contínuos e virada de ano, mês sem commit é zero, soma dos meses igual ao total, empate pelo nome que a
pessoa lê, 12 módulos e quantos ficaram além, período, marcos sem série, teto e lacunas), `brain-api.test.ts` (a série entra no contexto) e
`brain-explorer.test.tsx` (oito casos da vista, com `axe` e teclado).

**Conferência no aplicativo real (projeto pessoal, índice já lido, pasta de dados isolada, só leitura no projeto).** A série devolveu 741
commits em oito meses (mai/2026 a dez/2026: 11, 8, 116, 134, 171, 93, 90 e 118), 21 módulos (12 na lista e "9 outros módulos"), sem aviso de
teto e sem commit sem data. Os números batem com `git log --no-merges` com a data do commit em UTC (741 commits e a mesma divisão por mês;
em horário local a divisão muda em quatro meses, porque a série é em UTC). Período out/2026 a dez/2026: 301 commits (93, 90 e 118). Módulo
`electron` no painel: 309 commits, o mesmo número da lista com o período todo. Os quatro marcos ficaram em zero porque a pasta isolada não
tem conhecimento, decisão nem Harness registrados: os marcos só foram exercitados nos testes. Um defeito achado ali foi corrigido: o
gráfico usava só 40% da largura, deixando as barras desalinhadas dos meses da escala; agora cada mês ocupa uma fatia da largura inteira, e
os marcos usam posição em porcentagem para continuarem círculos.

**Estado da 6c-3 (feita em 2026-12-06, período no mapa).** Domínio `brain-activity.ts` (`activityScope`, `periodText`), o controle
"Só módulos com commit no período" nos filtros e "Ver no mapa" na Evolução. O que saiu diferente do desenho:

- **Não é um filtro de `applyFilters`.** Um nó fora de `visible` fica esmaecido e **não se escolhe** no desenho (o `pick` do canvas só
  considera `visible`), e o aceite pede módulo sem commit ainda selecionável. Por isso o período é outro conjunto, `faded`, que o desenho
  recebe ao lado de `visible`: esmaece (30% de opacidade, contra 14% de quem os filtros escondem), tira o rótulo e as ligações do módulo
  (a ligação que toca o item escolhido continua), mas o nó segue no mapa e se escolhe por clique, lista ou tabela. O grafo e o resultado de
  `applyFilters` não mudam; um teste confere isso.
- **O esmaecimento vale para módulos e para os arquivos deles.** Conhecimento, decisões, Harness e fontes externas não têm commit e ficam
  como estão. Na lista, o módulo esmaecido diz "sem commit no período" (e o leitor de tela lê o mesmo, também nos arquivos).
- **O contador diz** "N de M módulos tiveram commit <período>". M é o número de módulos do mapa, não o de itens; a frase vai na mesma
  linha de status do contador dos filtros, que continua contando itens e não muda com o período.
- **"Só contam os commits que tocaram arquivos do índice."** A série do motor guarda o módulo do arquivo no índice, então um módulo cujos
  arquivos não estão indexados (ou que o motor só conhece pelo README) aparece sem commit mesmo que o git tenha commits na pasta. A frase
  está no contador, e é a razão de um caso real abaixo.
- **Série cortada.** O motor traz os 40 módulos de mais commits (`modulesCut`). Com corte, o módulo que a série não lista pode ter commit,
  então **não** é esmaecido e entra numa nota ("N módulos ficaram fora da série ... e não foram esmaecidos"). Sem série lida (sem índice,
  inteligência desligada, sem commits com data) o controle some, em vez de esmaecer tudo.
- **O período do mapa é o seu próprio**, escolhido nos filtros (de mês, até mês, com os meses da série) e removível por chip
  ("Com commit desde nov/2026") ou por "Limpar busca e filtros". "Ver no mapa" na Evolução copia o período que ela mostra, liga o esmaecimento
  e troca para o mapa; só aparece com o desenho disponível e com commits para destacar.

Testes: `brain-activity.test.ts` (esmaece o módulo sem commit e os arquivos dele, mês sem commit esmaece todos, período aberto de um lado,
sem série não esmaece, série cortada, o grafo e `applyFilters` intactos, período por extenso), `brain-canvas.test.tsx` (`faded` vai à cena
sem sair de `visible`), `brain-evolution.test.tsx` ("Ver no mapa") e três casos em `brain-explorer.test.tsx` (chip, contador "2 de 4
módulos", módulo esmaecido segue escolhível, "Limpar" desfaz, sem série o controle não existe).

**Conferência no aplicativo real (projeto pessoal, pasta de dados isolada, só leitura no projeto).** Evolução com início em nov/2026 e "Ver
no mapa": "17 de 21 módulos tiveram commit desde nov/2026"; no desenho, quatro módulos esmaecidos (`native`, `src/store`, `server` e
`src/styles`), o chip no lugar e a lista dizendo "sem commit no período" nos mesmos quatro. Conferido com `git log --no-merges --since`
em UTC: `native`, `src/store` e `server` não têm commit desde 1º de novembro (últimos em 27/10, 17/08 e 21/05). `src/styles` tem 10
commits no git, em arquivos CSS que o índice não tem; o único arquivo do módulo no índice (o README) não muda desde agosto, então o mapa
está certo no que diz ("só contam os commits que tocaram arquivos do índice") e o aviso passou a estar no contador. Clique no desenho em
um módulo esmaecido (`server`) o seleciona e abre o painel; o painel de `src/styles` diz "2 commits tocaram aqui" (janela inteira do
índice), enquanto o período diz zero. Os módulos ativos (`.mariliz`, `.agents`, `.codex`, `.cursor`, `.claude`) têm commits no git desde
novembro, como o mapa mostra.

Achado de ambiente, não de produto: o aplicativo em desenvolvimento reiniciou o motor quando a `master` foi mesclada (arquivos do host
mudaram), e a inteligência local só volta a ser ligada por uma atualização que precise do índice; até lá o mapa responde
"inteligência local não está ligada". Foi preciso apagar o `refresh.json` da pasta isolada para a atualização ligá-la de novo.

#### 8.7.5 Ordem sugerida

6a, 6b e 6c nessa ordem: 6a e 6b só tocam a interface e usam contratos que já existem; 6c é a única que mexe no motor e no Python, e por
isso a que mais pede a medição. As três são independentes: aprovar uma não obriga as outras. Cada fatia é um PR a partir da `master`,
com testes, conferência no aplicativo real e este documento atualizado com o que saiu diferente do desenho.

### 8.8 Ajustes pequenos do mapa

Os quatro candidatos a revisão das seções 8.4 a 8.6, um por um. Nenhum mexeu em contrato do motor.

**1. Painel do item em janela estreita.** O painel tem agora três modos (`brain-inspector.ts`): `auto`, `open` e `closed`. Em `auto` ele abre acoplado, como
antes, e, quando ele flutuaria sobre o mapa (palco abaixo de 58 rem, a mesma medida da container query do SCSS, lida por `useNarrowContainer` com
`ResizeObserver`), fica **recolhido**: o item escolhido continua à vista e a aba "Mostrar o painel de X" aparece no canto do palco, sobre o desenho (antes ela
ficaria abaixo do palco, fora da vista). Abrir pela aba é escolha explícita: o painel flutua como antes e escolher outro item, ou seguir uma relação dentro dele, não o
recolhe. Recolher com o botão e escolher outro item volta a `auto`; Esc solta o item e também. Na lista e na tabela o painel já descia para baixo do conteúdo e
continua abrindo. Teclado: a aba é um botão comum, alcançado com Tab depois dos controles do mapa; ao abrir por ela o foco vai para o painel (a aba some ao abrir e
o foco cairia no início da página). Regra coberta por teste de domínio (`brain-inspector.test.ts`) e o foco por teste de interface.
Conferido no aplicativo (projeto pessoal, 553 itens): com a janela em 1200 px (a janela nativa voltou sozinha a ficar maximizada, então o tamanho foi emulado pelo
CDP com `Emulation.setDeviceMetricsOverride` 1200 x 860; a medida que o layout lê é a mesma) o palco ficou com 566 px, clicar no módulo `src` o realçou e deixou o
mapa inteiro à vista com a aba no canto; abrir pela aba levou ao painel de 22 rem sobre o palco; com 2560 px o clique no mesmo módulo abriu o painel acoplado, como antes.

**2. Cartões de `StructureMap`.** Conferido o que se repetia, cartão por cartão e frase por frase:

| O que `StructureMap` mostrava | Onde o Brain já diz | Destino |
| --- | --- | --- |
| Cartão "Relações entre arquivos" (total e importam, usam, testes) | Indicador "Relações mapeadas", com o mesmo total, a mesma quebra e a ressalva do detector | Removido |
| "Última leitura do histórico" | Indicador "Última leitura" e a dica "Histórico do git lido em..." | Removido |
| "O mapa não liga arquivos de X (n)" | Lacuna declarada "n arquivos em X: nenhum extrator liga arquivos dessa linguagem" | Removido |
| "n arquivos são usados por mais de N outros" | Lacuna declarada "dependentes demais" | Removido |
| Commits lidos e o commit de cabeça | Nada (só a data da leitura) | Mantido |
| Versões (tags) | Nada | Mantido |
| Âncoras do Spock (execuções e revisões) | Nada | Mantido |
| Arquivos tocados, ligados a pull request e com violação de arquitetura | Nada | Mantido |

O que ficou (`MapHistory`, "Histórico e âncoras") foi para **depois** do explorador, então o Brain abre logo abaixo do cabeçalho da área. O aviso de mapa ainda não lido
(motor desligado ou sem índice) continua no lugar. Nenhuma informação que só os cartões davam se perdeu. Conferido no aplicativo: a área abre direto nos indicadores.

**3. Contador "0 itens passam".** O contador continua contando o que está desenhado, e agora diz o que a busca por conteúdo achou fora disso: quando há trechos em
arquivo de módulo fechado ou fora do recorte (`contentOutsideMap`), a frase acrescenta "Além disso, a busca no conteúdo achou N trechos em arquivos que ainda não são
itens do mapa (módulo fechado ou fora do recorte), na lista logo abaixo". Sem esses trechos, ou com a busca no conteúdo desligada, a frase é a de antes. Conferido no
aplicativo com "autonomy" no modo Módulos: "0 itens passam de 553. Além disso, a busca no conteúdo achou 4 trechos em arquivos que ainda não são itens do mapa". Os outros
6 trechos eram de arquivos que já são itens, escondidos pelo modo Módulos: esses o filtro explica, e o contador não os soma ao "fora do mapa". Coberto por teste de
interface (módulo fechado, e trecho já no mapa sem a frase extra) e de domínio.

**4. "Ver mais" na busca por conteúdo: avaliado, não feito.** Paginar exigiria um `offset` no `retrieval.search`, que hoje só aceita `limit` de 1 a `SEARCH_MAX_LIMIT = 10`
(`intelligence/contracts/messages.py`) e é a mesma busca da IDE. Mudaria o contrato do Python, `ProjectContentSearchService` (que reconfere cada trecho contra as regras e conta o
`withheld`, o que torna instável a página seguinte), o schema do desktop e o fixture `knowledge-search.json`: três camadas e a busca da IDE, não uma mudança pequena. Uma segunda
busca fora do índice está fora de questão (a regra da B3D-4). Decisão: **sem paginação**. A tela agora diz, quando vêm 10 trechos, "Mostrando os 10 melhores trechos de arquivo
com esse texto; pode haver mais. Um texto mais específico mostra outros." (`CONTENT_HIT_LIMIT` no hook, o mesmo número do motor). Se a necessidade aparecer de verdade, o caminho é
um contrato `offset` testado nos dois lados, com a ordem estável do índice, e é uma decisão do dono.

Fica de fora, de propósito: a largura do painel quando aberto à força no mapa estreito continua 22 rem (quem abre sabe que cobre o mapa, e o botão de recolher está no
topo).

### 8.9 Acessibilidade do mapa (2026-12-19, DD-PBI-10)

Fecha as lacunas de acessibilidade que a auditoria de 2026-12-19 achou no mapa (`intelligence-2/01_CURRENT_STATE_AUDIT.md`, seção 8, e
`07_UX_UI_2_0.md`, seção 8). Só interface: o contrato do motor e o layout não mudaram.

**Decisão: o canvas é apresentação, a lista e a tabela são a interface acessível.** O canvas era focável (`tabIndex=0`) e ao mesmo
tempo `aria-hidden` e sem anel de foco (WCAG 4.1.2, 1.3.1, 2.4.7, 2.4.11). Em vez de dar papel, nome e foco desenhado a um canvas que
teria de expor até 1.500 nós, ele deixou de receber foco: o contêiner leva `role="img"` com o resumo em texto (agora com as contagens
de itens com violação e desatualizados, que o desenho só mostra por marca), e o canvas fica escondido. Cada ação do desenho tem o
equivalente completo na lista e no painel, coberto por teste de teclado (`brain-explorer.test.tsx`). Isso também desfaz a promessa
antiga de "setas entre vizinhos" no canvas, que nunca existiu: as setas só moviam a câmera.

| Requisito | O que mudou |
| --- | --- |
| 4.1.2, 1.3.1 | Canvas sem `tabIndex`; nada focável dentro do desenho; todos os controles do palco com nome |
| 2.1.1 | Botões da câmera (aproximar, afastar, restaurar, girar, deslocar) acionáveis com Enter e Espaço; a dica de atalhos é uma lista nomeada, legível por leitor de tela, e não promete mais o que o desenho não faz |
| 2.5.7 | Girar e deslocar em quatro direções, cada uma com um clique (passo de cerca de 11 graus no giro; no deslocamento, 12% da distância da câmera) |
| 1.4.1 | Violação (disco com exclamação) e desatualizado (relógio) têm marca própria no nó, também no item escolhido, e a legenda mostra a mesma marca com rótulo em texto; fonte externa já é hexágono |
| 1.4.3, 1.4.11 | Contraste medido por cálculo, nos dois temas, em `render/brain-contrast.ts`; piso de opacidade do que está ativo (`VIEW.graphicFloor`, 0,7); anel do cursor e do item escolhido mais fortes; item escolhido sempre opaco; cor de reserva da paleta alinhada aos tokens |
| `prefers-contrast` | CSS: bordas firmes e sem vidro translúcido; desenho: nada translúcido (`graphicFloorStrong`) |
| `forced-colors` | Paleta do desenho só com cores de sistema (`Canvas`, `CanvasText`, `Highlight`), formas e marcas carregam o estado; legenda e foco por contorno, já que a sombra de foco some |
| `prefers-reduced-motion` | O hook `useMediaQuery` agora ouve o `change` da consulta (antes só `resize`); o desenho troca movimento sem ser refeito e sem perder a câmera; quem passa a pedir menos movimento sai do mapa para a lista; a escolha de pausar ou retomar o giro vale só até a preferência mudar |
| Tema | O desenho relê as cores quando o `data-theme` muda com o mapa aberto |

**O que o contraste mede.** O teste `brain-contrast.test.ts` lê os tokens de `_tokens.scss` nos dois temas, compõe cada cor translúcida sobre o ponto mais
claro do clarão do palco e exige 3:1 para o gráfico e 4,5:1 para o texto. Antes, a maior parte do desenho ficava abaixo de 3:1: ligação de pasta 1,60:1
no escuro e 1,49:1 no claro, detectada 2,88:1 e 2,53:1 (e 1,74:1 e 1,60:1 quando recuada), nó neutro mais ao fundo 1,92:1 e 1,74:1, anel do cursor 2,74:1 no claro.

**Fica de fora, de propósito ou por falta de conferência:**
- O que o filtro esconde (`VIEW.dimmed`, 0,14) e o que o período esmaece (`VIEW.faded`, 0,3) continua abaixo de 3:1: são estados inativos, ditos em texto na lista ("Sem commit no período escolhido") e no contador de filtros.
- Alvos de clique menores que 24 px no desenho (WCAG 2.5.8): valem a exceção da alternativa equivalente, a lista.
- A vista Evolução (gráfico em SVG), o mapa de calor e as lentes de qualidade e comparação da seção 8 de `07_UX_UI_2_0.md` não foram tocados.
- Nada disso foi conferido com leitor de tela nem com temas de alto contraste do sistema, e o desenho não foi visto no aplicativo real: o piso de 0,7 deixa a rede mais densa do que antes, e só o olho diz se o equilíbrio serve.

## 9. Decisões do dono

**Decididas pelo dono em 2026-12-05:** as quatro, como recomendado na tabela abaixo.

| Id | Decisão | Recomendação |
| --- | --- | --- |
| DD-B3D-1 | Aceitar `three` e `d3-force-3d` (e `@types/three`) como dependências da interface | Aprovada, e depois **revista pelo dono em 2026-12-05**: o desenho passou a canvas 2D com câmera própria, e só `d3-force-3d` ficou. R3F e `react-force-graph-3d` ficam de fora |
| DD-B3D-2 | Aceitar o método novo de leitura `engineering.knowledge.graph`, só leitura, derivado do índice | Sim. Sem ele não há Brain, só contagens |
| DD-B3D-3 | Nome e lugar na tela | A área "Mapa do projeto" ganha a exploração, mantendo "Conhecimento" como nome da tela (DD-PB-1). Alternativa: uma área nova "Cérebro do projeto" |
| DD-B3D-4 | A primeira entrega deixa Harness, pergunta ao Spock e evolução no tempo para a B3D-6 | Sim, pelos motivos da seção 3.2 e da seção 6 |

**Da B3D-6 (desenho em 8.7): estado conferido na `master` em 2026-12-06.** A coluna "Estado" diz só o que o código e as subseções 8.7.2 a 8.7.4
mostram. "Implementada como recomendado" não é registro de aprovação do dono: o dono escolheu a 6a como primeira fatia e foi informado
das demais, sem apontar divergência; o que continua aberto fica como aberto.

| Id | Decisão | Recomendação | Alternativa | Estado |
| --- | --- | --- | --- | --- |
| DD-B3D-5 | Como a pergunta sobre a região chega ao Spock (6a) | Pré-preencher o campo de uma tela de pedido que já existe, pelo estado da navegação: nenhum contrato novo, nada enviado sem clique, texto de arquivo continua no motor | Método novo `context.focus`, que devolve o pacote do Context Engine para o painel mostrar "o que o Spock entregaria à IA". Reaproveita o foco de verdade e a proveniência, mas custa contrato, schema e fixture, e o pacote traz até 220 caracteres de arquivo por trecho, o que quebra a regra "texto de arquivo não sai do motor" a menos que se corte | **Implementada como recomendado** em 2026-12-06 (6a, #482): `askText` pré-preenche o campo pelo estado da navegação, sem contrato novo e sem enviar nada (8.7.2). **Revista em 2026-12-23 (6.10):** adotado o método `context.focus`, sem trecho de arquivo na resposta |
| DD-B3D-6 | Destinos oferecidos e o que vai no texto sugerido (6a) | Dois destinos (pergunta sobre o código e pedido de engenharia); o texto leva só caminhos, contagens e a ressalva do mapa, nunca conteúdo de arquivo nem texto de decisão ou de conhecimento | Os quatro destinos da Home; ou só o caminho do foco, sem os vizinhos | **Implementada como recomendado** em 2026-12-06 (6a, #482): dois destinos, texto só com caminhos, contagens e a ressalva (8.7.2) |
| DD-B3D-7 | Harness entra no mapa como categoria própria (6b) | Sim: um nó por componente aplicado, lido de `engineering.harness`, `engineering.catalog` e `engineering.revisions`, aparecendo em "Visão geral" e "Rede completa" | Não entrar: o Brain fica só com conhecimento, e o módulo `.claude` ganha um atalho "Ver Harness". Ou entrar, mas fora da "Visão geral" (só pela legenda) | **Implementada como recomendado** em 2026-12-06 (6b-1, #486, e 6b-2, #489): categoria Harness em "Visão geral" e "Rede completa" (8.7.3) |
| DD-B3D-8 | O estado do lock vira alerta no mapa (6b) | Sim: `modified` e `missing` marcam o nó com o tom de aviso e a aresta vira "quebrada"; `kept` é neutro (decisão da pessoa) | Só presença, sem estado: o mapa não diria que um arquivo do Harness foi alterado à mão | **Implementada como recomendado** em 2026-12-06 (6b-1, #486, e 6b-2, #489): `modified` e `missing` marcam o nó e quebram a aresta; `kept` fica neutro (8.7.3) |
| DD-B3D-9 | O que a vista Evolução mostra (6c) | Commits por mês e por módulo mais os marcos que o Spock registrou (aprovado, decisão, biblioteca, revisão do Harness), com o nome "Evolução do projeto" e o aviso de que o registro guarda uma data só | Só commits | **Implementada como recomendado** em 2026-12-06 (6c-1, #492, os dados, e 6c-2, #497, a vista): commits por mês e por módulo mais os marcos do conhecimento aprovado, das decisões, da biblioteca e das revisões do Harness, com o nome "Evolução do projeto" e o aviso de que o registro guarda uma data só (8.7.4) |
| DD-B3D-10 | Onde mora a leitura da série (6c) | Método novo `engineering.knowledge.series`, somente leitura, sem subir o Python | Estender `engineering.knowledge.graph` com um campo `series`: um método a menos, mas a série passaria a pesar toda vez que o mapa abre | **Implementada como recomendado** em 2026-12-06 (6c-1, #492): `engineering.knowledge.series`, só leitura, sem subir o Python (8.7.4) |
| DD-B3D-11 | Gravar instantâneos dos indicadores a cada atualização para ter série de cobertura e de desatualizados (6c) | Não agora: a série só nasceria do dia da entrega para a frente, e a vista já tem o que mostrar | Gravar na pasta de dados do projeto, só números (arquivos permitidos, indexados, desatualizados, pendentes, relações), com retenção e apagar junto com o projeto | **Recomendação seguida, não implementada** (6c-1, #492): nenhum instantâneo é gravado; a alternativa continua disponível se o dono a quiser (8.7.4) |

**Qual fatia implementar primeiro:** o dono escolheu a 6a (8.7.2); 6b e 6c seguiram a ordem recomendada em 8.7.5.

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
