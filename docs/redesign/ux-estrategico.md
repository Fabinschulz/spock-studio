# Spock Studio: redesign estratégico de UX/UI

Análise crítica das 11 telas pedidas, com proposta tela por tela, arquitetura da experiência, componentes e prioridades. Os wireframes das seis telas principais estão no protótipo visual publicado junto com este documento.

## 0. Como ler este documento

**Base da análise.** Não recebi capturas de tela. Tudo aqui vem do código (`desktop/ui/src`), dos SCSS e das fixtures de contrato, lidos em 2026-12-18. Onde afirmo comportamento de layout, é leitura de CSS e está marcado como "a confirmar no app". Nada foi renderizado.

**Regras que valem para toda a proposta.**

- Nenhuma regra de negócio muda. Os contratos com o motor ficam como estão. Quando uma melhoria precisa de dado que o motor ainda não entrega, ela vem marcada com **[motor]** e fica em P1 ou P2, nunca em P0.
- Nenhuma métrica é inventada. Todo indicador proposto aponta o campo real de onde sai. Onde não há dado, a proposta é um estado vazio que explica, não um gráfico.
- Não proponho nota única de saúde do projeto nem Quality Score. O produto decidiu não ter (ver `docs/quality`), e o contrato não tem insumo para isso. A "saúde" vira uma lista de pontos de atenção, cada um com um fato verificável.
- Os tokens atuais (`shared/styles/_tokens.scss`) ficam. O teal já é "só a assinatura da marca"; a proposta usa isso a favor: **teal é o que o Spock coordenou**.

**O que as telas são de fato.** O pedido trata 11 telas; no código são menos rotas:

| Tela pedida | Onde está no código |
| --- | --- |
| 1 Preparação e implementação com agente | `/execucao/:runId`, cartões "Antes de começar", "Preparação do projeto" e "Implementar com o agente" |
| 2 Resumo da execução e impacto técnico | `/execucao/:runId`, "Onde estamos", resumo de relance, "Impacto técnico", "Etapas", "O que aconteceu" |
| 3 Evidências e limitações | `/execucao/:runId`, "Evidências", "Avaliação por modelo", "Limitações" |
| 4, 5 e 6 Pedido, planejamento com IA, opções | `/pedido`, um formulário só: "Objetivo", "IA no planejamento", "Opções do pedido" |
| 7 Resumo do projeto | `/projeto` |
| 8 Execuções e aprovações automáticas | par de painéis no fim de `/projeto`; a lista rica está em `/execucoes` |
| 9 Atalhos e navegação | seção "Outras telas do projeto" e `app/layouts/app-shell/navigation.tsx` |
| 10 Conhecimento: decisões | `/projeto/conhecimento`, área "Decisões registradas" |
| 11 Conhecimento: contexto entregue | `/projeto/conhecimento`, área "Contexto entregue" |

As telas 1, 2 e 3 são **uma página só** (`execution-page.tsx`, 25 blocos empilhados). Isso é o achado central, e a proposta trata a Execução como uma tela, não como três.

---

## 1. Diagnóstico geral

### 1.1 Problemas por impacto

**Crítico** (a pessoa não consegue cumprir o objetivo sem ajuda técnica)

| # | Problema | Evidência no código |
| --- | --- | --- |
| C1 | A página de Execução tem 25 blocos em uma coluna, de 5 a 8 alturas de tela, e a **ordem inverte a prioridade**: os cartões de entrega ao agente vêm antes do resultado da análise | `execution-page.tsx`: entrega em :354-409, resultado a partir de :427 |
| C2 | O Spock não aparece como coordenador. Não há marca de quem fez cada coisa, e o rótulo "agente" é usado para os agentes **internos** do Spock (Planejamento, Arquitetura) no `AgentLedger`, e para o agente **externo** (Claude Code etc.) nos cartões de entrega | `agent-ledger.tsx`; `agent-handoff-card.tsx` |
| C3 | O texto que a pessoa copia para o agente é uma parede de 10 seções em CAIXA ALTA (TAREFA, ANÁLISE DO SPOCK, LEITURA OBRIGATÓRIA, AUTONOMIA…). O recorte de contexto (evidências, dependentes, testes, versão) existe **só dentro desse texto**, nunca como bloco de interface | `agent-handoff.ts:280` (`buildAgentPrompt`) |
| C4 | Contexto entregue: cada entrega é um `li` com `display:flex` sem `flex-wrap`, cujos filhos (título, chips, meta, resumo, lista de itens) viram colunas estreitas lado a lado. A confirmar no app, mas bate com a queixa de "informação distribuída horizontalmente" | `project-page.module.scss:196` |
| C5 | A linha do tempo da execução não tem hora nem duração, embora cada evento traga `at` em milissegundos. "Trecho recuperado de …" é uma linha **por trecho** | `run-timeline.ts`; fixture `workflow-snapshot.json` |

**Alto** (a pessoa chega lá, mas com esforço ou dúvida)

| # | Problema | Evidência |
| --- | --- | --- |
| A1 | A pontuação das evidências aparece como "pontuação 0.02", sem explicação. O valor real da fixture é 0.016493: com duas casas, quase todas viram 0.02 ou 0.01 e a pontuação deixa de distinguir qualquer coisa | `evidence-list.tsx`; fixture |
| A2 | As evidências são uma lista plana, sem agrupar (código do projeto × referência documental `@reference/…`), com o trecho inteiro sempre aberto e sem teto de altura | `evidence-list.tsx` |
| A3 | "Avaliação por modelo" mostra um único juiz. O produto fala em "juízes do Spock"; o veredito (`evaluation.verdict`), os tokens da avaliação e as evidências do juiz existem no contrato e não aparecem | `evaluation-section.tsx` |
| A4 | Alertas de preparação espalhados em seis mecanismos (avisos do ambiente, decisão de base local à frente, "harness não está na base", pasta original suja, "Empilhado sobre", "Precisam de atenção"), sem um lugar único | `repository-preparation-card.tsx` |
| A5 | `PreparedWorkspace.index` (frescor do índice: em dia, atrás, à frente, divergente, sem relação) **não é lido por nenhum componente**. É o único sinal de "divergência" do índice com o commit-base | relatório de leitura; grep sem consumidores |
| A6 | `/pedido` empilha três assuntos (pedido, conexões de IA, opções) numa coluna, com as opções de comportamento atrás de um disclosure recolhido, embora mudem o que acontece (`impact` ligado, `requiresApproval` desligado por padrão) | `engineering-request-form.tsx` |
| A7 | Resumo do projeto: "Capacidades" soma seis tipos heterogêneos num número só; a lista de execuções não tem limite nem nome do pedido; os quatro atalhos finais não dizem nada do estado; dados úteis do `Discovery` ficam ocultos (`specification`, `warnings`, `aiEnvironments`) | `overview-metrics.tsx`; `schema/harness.ts:67` |
| A8 | Conhecimento: "Decisões registradas" mostra **só contagens** (`memory`), nunca as decisões; o item de lista lateral "Auditoria" colide com a aba "Auditoria" de Histórico do projeto | `knowledge-areas.ts` |

**Médio** (consistência e crescimento)

| # | Problema |
| --- | --- |
| M1 | As quatro telas do projeto vivem em três áreas do menu (Inteligência, Projetos, Conexões) e o cabeçalho diz outra coisa: Conhecimento está em Projetos e o `meta` diz "Inteligência"; Banco de dados está em Conexões e o `meta` diz "Engenharia" |
| M2 | Banco de dados tem estrutura própria (árvore de conexões, abas Consulta/Estrutura/Diagrama/IDEs, vazio em tela hero); Regras, Conhecimento e Arquitetura usam lista lateral. Os estados vazios têm três tons diferentes |
| M3 | As abas do item de menu (por exemplo "Estado e revisões / Configurar / Biblioteca") só aparecem em telas de layout página; em `workspace` quem navega é a lista lateral, então a mesma tela tem duas formas de navegar |
| M4 | "Execuções" existe em dois lugares com riqueza diferente: um painel pobre no Resumo (`RunSummary`: só tipo, estado, data, efeito) e a Central de execuções (`RunItem`: tokens, duração, pendências, filtros, quadro) |
| M5 | Termos sem tradução em contexto: Brain, índice, âncora, hash, hook, `intent` cru ("development"), `section` crua ("relations"), "focus", "Léxico", "Estrutural" |
| M6 | Aprovações automáticas só têm uma regra possível hoje (`file.write:decision-record`) e não mostram quantas vezes foi usada, embora o evento `approval.auto_granted` exista |

### 1.2 O que já está bom e deve ser preservado

- **O Pedido já explica a diferença entre as duas conexões**: "A ferramenta consulta o Spock" e "O Spock consulta o provedor", com linha de fluxo, onde configurar e estado. Só está no meio da página e sem hierarquia.
- **O guia "Onde estamos" da Execução** tem frase única de estado, trilha de etapas e botão primário. É o melhor bloco da tela e deve virar o topo.
- **Honestidade do produto**: "O Spock não vê dentro do agente: ele mostra o que o git, o GitHub e os avisos do próprio agente registraram"; "Não é progresso percentual"; "A avaliação por modelo não decide o resultado". Essa postura é o ativo de confiança e a proposta a leva para a interface.
- **Pré-visualização de contexto** (`Revisar contexto`): orçamento de tokens, trechos incluídos e o que ficou de fora. Dado real e bem escolhido.
- O kit já tem `PageHeader` com trilha, `MetricGrid`/`MetricItem`/`MetricInsight`, `StageTimeline`, `StepList`, `EvidenceDisclosure`, `DetailsDrawer`, `EmptyPanel`, `FilterToolbar`, `SurfaceCard`, `Term` com glossário, `PrimaryActionFooter`. A maior parte da proposta é **recomposição**, não componente novo.

### 1.3 Pontos de maior fricção, em ordem

1. Terminar o planejamento e não saber qual é a próxima ação (a ação está no meio de 25 blocos).
2. Copiar um texto técnico longo sem saber o que ele contém.
3. Ver "agente" e não saber se é o Spock ou a ferramenta externa.
4. Ver pontuação, tokens e "Léxico" sem saber o que significam.
5. Procurar uma entrega de contexto e ter de ler várias telas de linhas horizontais.

### 1.4 Oportunidades

- Dados já existentes e não usados: `events[].at`, `PreparedWorkspace.index`, `evaluation.verdict`, `RunItem` (duração, tokens), `approval.auto_granted`, `ContextDelivery.runId/taskKey/hash`, `Discovery.specification/warnings/aiEnvironments`.
- Ligar as pontas: hoje Pedido, Execução e Conhecimento não se apontam. `ContextDelivery.runId` permite "esta execução recebeu estes contextos" e o inverso.

---

## 2. Linguagem visual: quem fez o quê

Esta é a peça que faz o Spock parecer coordenador sem atribuir a ele o que não fez. Quatro **atores**, cada um com marca própria. A marca nunca depende só de cor: tem glifo e rótulo.

| Ator | Significa | Glifo | Cor (token existente) | Exemplo de rótulo |
| --- | --- | --- | --- | --- |
| **Spock** | Orquestração: leu, planejou, preparou contexto, acompanhou, consolidou | ◆ cheio | `--color-primary` (teal) | "Planejado pelo Spock" |
| **Agente externo** | Escreveu código numa ferramenta de fora (Claude Code, Cursor, Codex) | ◇ contorno | `--color-text-muted` (cinza) | "Implementado por Claude Code" |
| **Verificação** | Avaliação por modelo, gates, checagens do PR | ▣ escudo | `--tone-info-fg` | "Avaliado por modelo" |
| **Comprovado** | Resultado com evidência registrada | ✓ selo | `--tone-success-fg` | "Comprovado: 12 de 12 checagens" |

Regras de uso:

1. **Só o Spock leva teal.** O agente externo é sempre cinza contorno. Isso responde visualmente "quem fez" sem texto.
2. **"Comprovado" exige evidência**, nunca opinião de modelo. O próprio produto já diz que a avaliação por modelo não decide o resultado. Critério proposto: veredito `approved` ou `approved_with_warnings` em `review.verdict` **mais** checagens do PR concluídas. Sem isso, o estado é "Concluído", sem selo.
3. Quando o Spock mostra algo que viu de fora, a frase fixa é a que já existe: "O Spock não vê dentro do agente". Ela vira o rodapé do bloco do agente, sempre visível.
4. O rótulo "agente" no `AgentLedger` muda para o nome real do papel interno ("Planejamento", "Arquitetura") com a marca ◆. "Agente" fica reservado para a ferramenta externa.

### Estados de execução (cor + forma + texto)

Mapeados ao enum `run.state` que já existe. Os quatro estados pedidos são distintos, mais os dois que o produto exige.

| Estado do contrato | Rótulo | Forma | Tom |
| --- | --- | --- | --- |
| `running`, `validating` | Em andamento | anel girando (`ThinkingIndicator`, parado se `prefers-reduced-motion`) | teal |
| `completed` | Concluída | ✓ cheio | success |
| `completed_with_limitations` | Concluída com limitações (N) | ✓ com ponto de atenção e contagem | warning |
| `failed` | Falhou | ✕ | danger |
| `awaiting_approval`, `requires_intervention` | Precisa de você | mão levantada / ponto | info |
| `cancelled` | Cancelada | traço | neutral |

"Concluída com limitações" **não é verde**. Hoje os códigos informativos (`EMBEDDINGS_NOT_READY`, `JUDGE_NOT_RUN`) já são tratados à parte no guia; a contagem no rótulo deve usar a mesma regra, para não pintar de âmbar toda execução.

### Camadas de informação (regra para todas as telas)

| Camada | Pergunta | Onde fica |
| --- | --- | --- |
| 1 Executiva | O que houve, em que estado, qual o resultado, há problema? | Topo, sempre visível, sem rolagem a 1440×900 |
| 2 Operacional | Quais etapas, quem fez, o que vem agora? | Corpo da tela, expandido só no que está ativo |
| 3 Técnica | Logs, arquivos, trechos, tokens, hashes | Gaveta ou aba "Detalhes técnicos", sob demanda, **sempre alcançável por um clique** |

### Linguagem para quem é de Produto

O glossário (`shared/components/ui/atoms/term/glossary.ts`) já existe e liga `token` no Pedido. A proposta é ligar `Term` a todo termo técnico da tabela abaixo, com a mesma voz de uma frase curta.

| Termo | Explicação curta (tooltip) |
| --- | --- |
| Harness | O ciclo automatizado de engenharia e validação: regras, assistentes e verificações que o Spock aplica ao projeto |
| MCP | A conexão que deixa uma ferramenta de IA consultar o Spock |
| Modelo de IA do motor | O provedor (OpenAI, Anthropic, Gemini…) que o Spock chama para planejar e analisar |
| Branch | Uma linha de trabalho isolada no código, para não mexer no que já funciona |
| Ambiente isolado | Uma cópia da pasta do projeto só para esta tarefa; a original fica intacta |
| Evidência | Um trecho de arquivo ou documento que sustenta o que o Spock concluiu |
| Token | A unidade com que os modelos de IA medem consumo |
| Índice | A leitura do projeto que o Spock mantém para achar trechos rápido |
| Brain / mapa do projeto | O mapa de como os arquivos se relacionam, montado a partir do código |
| Orçamento | O limite de tokens que uma entrega de contexto pode usar |
| Hook | Uma checagem automática que roda quando a IA tenta fazer algo |

Para **conceitos**, o texto vai em tooltip ou na gaveta "Entender esta execução" (que já existe). Para **rótulos crus do motor** (`development`, `relations`, `knowledge`), a solução é traduzir na origem, não explicar: ver tela 11.

---

## 3. Redesign tela por tela

Convenção: **[motor]** = depende de campo que o contrato ainda não entrega. **[front]** = só interface.

### Tela 1: Preparação e implementação com agente

**1. Objetivo.** Deixar a pessoa saber, sem ler, o que o Spock preparou, o que precisa de atenção, qual o próximo passo e quem faz cada parte.

**2. Problemas.** C1, C2, C3, A4, A5. Em número: 4 a 6 cartões (≈1.800 a 2.800 px) só nesta parte; o fato central (o ambiente está pronto?) está dentro de um `<dl>` de seis linhas; o agente precisa de 4 passos e cada um é um bloco com texto.

**3. Permanece.** O fluxo em quatro passos (isolar → copiar → abrir → conferir); a decisão de base como pergunta com botões vindos do motor; a confirmação antes de criar o ambiente; o "Ver o que o Spock fez"; a regra "O merge continua sendo seu"; o texto do pedido (conteúdo intocado).

**4. Reorganiza.**

- "Antes de começar", "Preparação do projeto" e "Inteligência do projeto" viram **um painel só: "Ambiente"**, com um selo de estado único ("Pronto", "Pronto para preparar", "Precisa de atenção").
- Todos os alertas vão para **uma lista única "Atenção (N)"**, cada item com gravidade, causa em uma linha e o botão que resolve. Ela absorve: `workspace.warnings`, base local à frente, harness fora da base, pasta original com alterações e "Precisam de atenção".
- O recorte de contexto (evidências, dependentes, testes, versão) sai de dentro do prompt e ganha bloco próprio **"O que o Spock separou para o agente"**, com os mesmos dados.

**5. Remove ou simplifica.**

- Os cinco `<details>` de "Inteligência do projeto" viram uma gaveta "Detalhes da inteligência"; ficam só os três contadores que mudam decisão (Precisam de atenção, Validações pendentes, Criados na tarefa).
- O parágrafo longo `createsText` vira lista de três linhas ("Cria uma pasta separada", "Não altera a sua pasta", "Pode ser apagada depois").
- O `<pre>` cru do prompt vira visualização por seções (ver abaixo); o texto completo continua a um clique.

**6. Nova estrutura (bloco por bloco).** Duas colunas a ≥1280 px; uma coluna abaixo disso.

- **Faixa de topo (compacta, sem rolagem):** título do passo atual ("Passo 2 de 4: copie o pedido"), `StageTimeline` horizontal dos quatro passos com ator em cada um (Spock prepara ◆, você copia, agente escreve ◇, Spock confere ◆), selo de estado do ambiente.
- **Coluna esquerda (passos):** o passo ativo expandido, os outros em uma linha.
  - Passo 1, Ambiente isolado: chip "Pronto", caminho da pasta com botão copiar, e a frase "Abra o agente nessa pasta, não na principal".
  - Passo 2, Pedido: botão primário **Copiar pedido ao agente**; ao lado, a branch `spock/<tipo>/<CHAVE>-<slug>` com copiar; abaixo, "O que está no texto" em 5 linhas de resumo (Tarefa, Análise do Spock, Arquivos para ler, Regras de autonomia, Como avisar o andamento) com contagem; link "Ver o texto completo" abre `DetailsDrawer`.
  - Passo 3, Abrir o agente: um botão por agente detectado ("Abrir Claude Code no ambiente"), confirmação inline.
  - Passo 4, Conferir: botão "Conferir a entrega" e a frase "O Spock revisa as alterações. O merge continua sendo seu."
- **Coluna direita (fixa ao rolar), "Quem faz o quê":** três linhas com a marca de ator. ◆ Spock: leu o projeto, preparou o ambiente, acompanha e revisa. ◇ Agente: escreve o código e testa. Você: decide o merge. Abaixo, o card "Ambiente" (Projeto, Repositório, Base, Branch de trabalho com copiar, Índice: em dia ou N commits atrás) e a lista "Atenção (N)".

**7. Componentes.** `StageTimeline` (já existe), `ActorMark` (novo), `AttentionList` (novo, pequeno), `SurfaceCard`, `DetailsDrawer`, `EmptyPanel`.

**8. Comportamento.**

- O passo ativo vem do estado real (`handoffOpen`, `preflightClear`, `AgentActivity.status`); a pessoa pode reabrir passos anteriores.
- Falha de cópia abre o texto, como hoje.
- Cada item de "Atenção" tem um único botão; resolvido, ele sai da lista e o selo muda. Sem itens, a lista mostra "Nada pede atenção".
- "Índice: N commits atrás" lê `PreparedWorkspace.index.state` e `commitsBehind` **[front]**, sem tocar o motor.

**9. Benefícios.** O "o que fazer agora" cabe na primeira tela; a fronteira Spock/agente/pessoa fica explícita; o texto do agente deixa de ser opaco; o dado de divergência do índice passa a ser usado.

---

### Tela 2: Resumo da execução e impacto técnico

**1. Objetivo.** Entender o que aconteceu sem ler a execução inteira.

**2. Problemas.** C1, C5, A3 (parcial), M5. O "resumo de relance" só tem contagens ("3 etapas", "11 eventos", "5 evidências"), sem proporção; o `AgentLedger` rotula papéis internos como "agente"; o impacto técnico é uma lista de áreas e códigos de risco crus.

**3. Permanece.** "Onde estamos" (frase + trilha + botão primário); o chip "Com modelo / Sem modelo"; o `AgentLedger` com barra segmentada; a gaveta "Entender esta execução"; a separação entre "Impacto técnico" e "Ações".

**4. Reorganiza.** Reordenar a página para a ordem de importância: estado e próxima ação → resumo executivo → impacto → etapas → detalhes. A entrega ao agente deixa de ser o corpo e passa a **painel da fase ativa** (ver Etapa 3).

**5. Remove ou simplifica.**

- O `<p>` com `result.summary` cru vira parte do resumo executivo.
- A linha de texto "3 etapas no acompanhamento; 11 eventos…" some (duplica as métricas).
- Riscos mostram texto em português; código cru só em "Detalhes técnicos".

**6. Nova estrutura.**

- **Cabeçalho:** título = primeira linha do pedido (se guardado neste computador; senão "Pedido de engenharia"), `StatusChip` com os estados da seção 2, "iniciado às 14:32".
- **Fluxo do Spock (WorkflowStepper):** as oito etapas atuais agrupadas em seis fases com marca de ator: Entender ◆, Planejar ◆, Aprovar (você), Implementar ◇, Verificar ◆▣, Entregar (PR). A fase atual com anel; as concluídas com ✓.
- **Resumo executivo (card, largura total):**
  - Uma frase de resultado (a do `RunGuide`).
  - Quatro `MetricItem`: **Etapas** k de n; **Evidências** n, com "x do projeto, y referências"; **Limitações** n, com "ver"; **Modelo** chamadas e tokens (`result.usage`) ou "Sem modelo".
  - Botão primário da próxima ação.
- **Impacto técnico em duas colunas:**
  - *Impacto funcional*: o que muda para quem usa (áreas, em português), com `impact.areas`.
  - *Impacto técnico*: riscos (traduzidos) e evidências citadas (`impact.evidence`), com contagem.
  - Dependências e arquivos afetados: **só se `impact.evidence` trouxer caminhos**; aparecem como lista agrupada por pasta. **Sem diagrama de dependência** nesta rodada: o contrato de execução não traz grafo [motor]. O mapa do projeto (`KnowledgeMap.relations`: imports, uses, tests) é o insumo natural e fica em P2.
- **Linha do tempo real:** `EventTimeline` com hora (`at`), fase e ator por evento, **agrupando** os eventos repetidos ("5 trechos recuperados" expansível) e mostrando a duração entre fases onde há `at`. Fica em "Detalhes técnicos".

**7. Componentes.** `MetricGrid`/`MetricItem` (existem), `StageTimeline` (existe), `ProgressOverview` (generalizar a barra do `AgentLedger`), `EventTimeline` (novo), `ActorMark`.

**8. Comportamento.**

- Execução ao vivo: `aria-live="polite"` no resumo; a fase ativa se atualiza; `ThinkingIndicator` respeita `reducedMotion`.
- Sem `at` no evento (alguns têm `at` opcional), a linha mostra só a ordem; sem estimativa de duração. O produto diz "ainda não tem histórico de duração para estimar", e a interface repete isso em vez de inventar uma barra de progresso.
- Clicar em uma etapa abre o evento correspondente em "Detalhes técnicos".

**9. Benefícios.** A pergunta "o que aconteceu?" se responde em um quadro; o usuário só desce se quiser.

---

### Tela 3: Evidências e limitações

**1. Objetivo.** Dar confiança sobre o que sustenta a conclusão, sem pontuação sem sentido.

**2. Problemas.** A1, A2, A3. A pontuação é a mesma para quase tudo; trechos longos sempre abertos; limitações em lista crua; um só juiz.

**3. Permanece.** O caminho do arquivo em mono; a versão (hash curto); "citado no impacto técnico"; o `EvidenceDisclosure`; a frase "O texto de cada trecho aparece quando a execução termina"; "Uma opinião registrada por um avaliador independente. Ela não decide o resultado".

**4. Reorganiza.** Agrupar por origem real; mover o texto do trecho para um painel de detalhe; juntar "Avaliação" e "Limitações" sob o mesmo título "Como isto foi verificado".

**5. Remove ou simplifica.** Pontuação com duas casas; trecho inteiro na lista; códigos de limitação crus.

**6. Nova estrutura.** Aba "Evidências e avaliação" da página de Execução (a aba "Resumo" mostra só o resumo desta seção).

- **Faixa de resumo:** "5 evidências: 3 do projeto, 2 referências. 1 citada no impacto. 2 limitações."
- **Lista (esquerda), agrupada:**
  - *Confirmadas no projeto* (arquivo do repositório **com versão registrada**): caminho, ícone de tipo (código, doc), "versão a1b2c3…", marca "citada no impacto".
  - *Referências* (`@reference/…`, documentos da organização): caminho, origem.
  - *Não verificadas*: trecho **sem hash** ou marcado como desatualizado. **[motor]**: confirmar se a evidência da execução carrega frescor; hoje só as entregas de contexto trazem `freshness`. Até lá, o grupo só aparece se houver evidência sem hash, e sem ele a tela mostra os dois primeiros.
  - **Relevância:** mostrar **a posição** ("1ª de 5") e uma barra proporcional ao maior valor da própria execução, com tooltip "Ordem de relevância na busca. Não é porcentagem de acerto." A pontuação numérica fica em "Detalhes técnicos". **[motor]** confirmar com quem mantém a busca que o valor é de fusão de rankings; se for, a explicação acima é exata.
  - **Confiabilidade:** não é um número. É o conjunto de fatos verificáveis: versão registrada (sim/não), origem (projeto/referência), atualidade (quando houver). Nada além disso, para não fabricar um índice.
- **Detalhe (direita, ao selecionar):** trecho, arquivo, seção, versão, por que foi recuperado (as palavras da busca, se vierem) e "Abrir no projeto". Em largura < 1100 px vira `DetailsDrawer`.
- **Como isto foi verificado (card):** lista de verificações com a marca ▣: Avaliação por modelo (um item hoje; se `judgment` não houve, estado "Não executada" com o motivo, como o `JUDGE_NOT_RUN`), notas por critério em barras 0–5 com marca do mínimo (3), `rationale` recolhido, modelo e versão dos critérios. Layout pronto para **vários juízes**: cada um é uma linha. Mostrar `evaluation.verdict` e `evaluation.tokens`.
- **Limitações (card):** cada limitação em português, com um selo "Informativa" ou "Afeta o resultado". As informativas (`EMBEDDINGS_NOT_READY`, `JUDGE_NOT_RUN`) ficam agrupadas e recolhidas; as que afetam vêm primeiro. O código vai no detalhe técnico.

**7. Componentes.** `EvidenceList` (promover a lista atual a componente compartilhado, com agrupamento), `EvidenceDetail` (= `DetailsDrawer` com conteúdo), `StatusChip`, `MetricInsight` para as notas.

**8. Comportamento.** Teclado: ↑↓ percorre, Enter abre detalhe, Esc fecha. Filtro por grupo e por "citada no impacto". Lista com teto e "Ver mais N".

**9. Benefícios.** A pessoa vê o que é prova, o que é referência e o que não foi conferido, e entende por que a "pontuação" não é uma porcentagem.

---

### Tela 4: Pedido de engenharia

**1. Objetivo.** Criar o pedido escrevendo o objetivo, sem conhecer engenharia.

**2. Problemas.** A6, M5. O campo é o centro, mas a página rola ~1,3–1,5 telas com tudo recolhido e passa de 3 com a prévia aberta; o contexto do projeto é uma faixa de uma linha; as opções que mudam o comportamento estão escondidas.

**3. Permanece.** "Objetivo" como único obrigatório, com a etiqueta; os três exemplos que só aparecem com o campo vazio; as duas conexões com linha de fluxo; o rodapé fixo com **Revisar contexto** e **Iniciar pedido**; "Nada é gravado no repositório sem a sua aprovação"; os três passos de "O que acontece ao iniciar".

**4. Reorganiza.** Duas colunas. O objetivo e as escolhas à esquerda; **o resumo do que vai acontecer** à direita, fixo.

**5. Remove ou simplifica.** O disclosure "Como funciona" (a coluna direita o substitui); o texto de dica do bloco "IA no planejamento" (cada card já se explica).

**6. Nova estrutura.**

- **Cabeçalho:** "Novo pedido" e, ao lado, o projeto (nome, caminho curto, "Trocar").
- **Coluna principal (≈ 60%):**
  1. **Objetivo**, protagonista: área de texto grande (mínimo 6 linhas), contador discreto, etiqueta "Obrigatório". Sob ela, **sugestões contextuais**: os três exemplos atuais como chips; quando o projeto tem stack conhecida, acrescentar chips derivados dela, **só a partir de `Discovery.stacks`** (por exemplo "Atualizar {framework} para a próxima versão"). Sem stack, só os três fixos.
  2. **Como o Spock vai trabalhar** (as duas opções como dois cartões de alternância, **visíveis, não recolhidos**):
     - *Analisar o impacto técnico* (ligado): "Lista o que a mudança afeta no código, nos contratos e nos testes."
     - *Pausar antes de concluir* (desligado): "Você decide no fim, na tela de acompanhamento."
     Uma linha de resumo gerada: "O Spock vai analisar até o fim e entregar o resultado; nada é gravado sem você." (usa o `optionsSummary` que já existe).
  3. **IA no planejamento** (opcional): os dois `IntegrationCard`, lado a lado, com **identidade visual diferente**: o da ferramenta (MCP) com seta ← "ferramenta → Spock"; o do modelo do motor com seta → "Spock → provedor". Estado como ponto + texto ("Configurado", "Falta configurar · opcional"). O checkbox "Usar o modelo de IA no planejamento e na análise" fica **dentro do card do modelo**, que é onde faz sentido.
- **Coluna direita (fixa), "Antes de iniciar":**
  - **Projeto:** nome, stack (chips de `stacks`, máx. 3), Git (limpo/com mudanças), regras do Spock (gerenciadas ou não). Só dados do `Discovery` que o Resumo já lê.
  - **O que acontece ao iniciar:** os três passos atuais com marca de ator (◆ planeja e analisa fora do repositório; você acompanha; ◆ nada é gravado sem sua aprovação, com cadeado).
  - **O que sai do computador:** mudança dinâmica. Modelo desmarcado: "Nada sai do seu computador". Marcado: "O pedido e os trechos recuperados vão ao provedor, sem segredos. Teto: N tokens por execução".
  - Botões: **Iniciar pedido** (primário) e **Ver o que será enviado** (secundário, abre a prévia numa gaveta, não inline).
- **Rodapé fixo** só em janelas estreitas; em largas os botões ficam na coluna direita.

**7. Componentes.** `ComposerField` (já existe, hoje só usado em `features/ask`; promover para o Pedido, com a altura e o rodapé de sugestões), `IntegrationCard` (generalizar `AiConnections`), `ProjectContext` (promover o `ProjectContextBanner`), `ContextualHelp` (`Term` + tooltip), `MetricInsight`.

**8. Comportamento.** O botão Iniciar só habilita com objetivo preenchido (como hoje), com a dica; "Configurar MCP" abre uma **gaveta de status** em vez de navegar e perder o contexto (hoje navega a `/agentes-ide` carregando o texto no state); a prévia usa o mesmo `contextReviewSchema`.

**9. Benefícios.** Cabe em uma tela a 1440×900; o texto é o protagonista; as duas conexões deixam de ser confundidas; as opções que mudam o comportamento ficam à vista com a consequência escrita.

---

### Tela 5: Planejamento com IA

**1. Objetivo.** Deixar claro o que é cada conexão, o que cada uma envia e o que é opcional.

**2. Problemas.** Não existe uma tela chamada assim: é o bloco "IA no planejamento" de `/pedido`. Os cartões já são bons; faltam hierarquia, identidade distinta e um **resumo do que será enviado** antes de iniciar (hoje isso só aparece depois de clicar em "Revisar contexto" ou no disclosure recolhido).

**3. Permanece.** Os dois cartões, as linhas de fluxo, o "onde configurar", os estados "Conferindo…", "Falta configurar · opcional", o texto de privacidade e a tradução do teto de tokens.

**4. Reorganiza.** Mover o checkbox do modelo para dentro do cartão do modelo; promover o disclosure de privacidade a **bloco "O que será enviado"** visível quando o modelo está marcado.

**5. Remove ou simplifica.** A dica que explica a diferença entre as conexões (cada cartão passa a mostrar isso pelo desenho).

**6. Nova estrutura.**

- **Cartão "Sua ferramenta de IA" (conexão MCP):** ícone da ferramenta, seta apontando **para o Spock**; título "Sua ferramenta consulta o Spock"; descrição curta; lista de ferramentas configuradas com "última consulta em <data>"; botão "Configurar". Rodapé: "Não muda o planejamento deste pedido".
- **Cartão "Modelo de IA do motor":** ícone do provedor (`ProviderLogo`), seta **saindo do Spock**; título "O Spock consulta um provedor de IA"; provedor e modelo (`model.provider`, hoje não exibido); estado; checkbox de uso; botão "Gerenciar modelos".
- **Bloco "O que será enviado" (só com o modelo marcado):** três linhas lidas do `contextReviewSchema` da prévia (mesma chamada, sem enviar nada): **Orçamento** `plannedTokens / budget` com `<meter>`; **Trechos incluídos** N e "N ficaram de fora"; **Privacidade**: "Segredos removidos antes do envio" (texto atual). Link "Ver cada etapa" abre a gaveta.
- **Consumo de tokens:** o orçamento acima. Não se mostra custo em dinheiro: o contrato não o tem.
- **Opções avançadas:** não existe seção. O mais próximo é o teto de tokens, que se configura em Conexões › Modelos; o cartão mostra o valor e o link para ajustá-lo.

**7. Componentes.** `IntegrationCard`, `ContextualHelp`, `MetricInsight` (orçamento), `StatusIndicator`.

**8. Comportamento.** O cartão do modelo, sem modelo, desabilita o checkbox e diz o que acontece ("O pedido começa assim mesmo, sem planejamento automático nem análise com modelo, e nada é enviado ao provedor"). A prévia se atualiza ao editar o objetivo, com debounce.

**9. Benefícios.** As duas conexões se distinguem pela forma antes de se ler; a pessoa vê o que vai sair do computador antes de decidir.

---

### Tela 6: Opções de execução do pedido

**1. Objetivo.** Controlar o comportamento sem esconder o que importa, privilegiando a autonomia do Spock.

**2. Problemas.** A6. As duas opções existentes (análise de impacto, pausar para aprovação) estão dentro de um disclosure recolhido com o título dinâmico "Opções do pedido · com análise de impacto · sem pausa para aprovação". **Não existem** no código "comportamento da execução", "gravação no repositório" nem "compartilhamento de contexto" como opções: a proposta não deve fingir que existem.

**3. Permanece.** Os dois controles, os padrões (impacto ligado, pausa desligada), o texto de cada um, o resumo dinâmico.

**4. Reorganiza.** Os controles sobem para a coluna principal, visíveis; o resumo dinâmico vira uma frase de consequência.

**5. Remove ou simplifica.** O disclosure como forma de acesso.

**6. Nova estrutura.**

- **Dois cartões de alternância** com a consequência escrita abaixo de cada estado:
  - *Análise de impacto técnico* ligado: "O resultado inclui o que a mudança afeta no código, nos contratos e nos testes." Desligado: "Só o plano e as evidências; sem lista de impacto."
  - *Pausar antes de concluir* ligado: "A execução para no fim e espera a sua decisão." Desligado (padrão): "O Spock conclui a análise e apresenta o resultado; ações que gravam algo continuam pedindo a sua aprovação."
- **Indicador de segurança fixo, não alternável:** cadeado + "Nada é gravado no repositório sem a sua aprovação". Está no texto atual (`OUTCOME`) e vale para os dois estados; mostrá-lo como constante evita que pareça uma escolha.
- **Resumo do comportamento** (uma frase gerada): "O Spock vai analisar o impacto, concluir sozinho e pedir sua aprovação para qualquer gravação."
- Atenção: **não adicionar toggles novos** (por exemplo "gravar no repositório") sem que o motor os suporte.

**7. Componentes.** `OptionCard` (existe em `molecules/option-card`), `SegmentedControl` se preferir, `StatusIndicator`.

**8. Comportamento.** Estado persiste no `FormProvider` como hoje; o resumo atualiza ao alternar; em `TaskRequestCard` (a variante na conversa) as mesmas duas opções ficam em linha.

**9. Benefícios.** A autonomia do Spock fica visível como padrão, e os controles continuam à mão.

---

### Tela 7: Resumo do projeto

**1. Objetivo.** Dizer em um olhar o que o Spock sabe do projeto, o que está pronto e o que falta.

**2. Problemas.** A7. A tela tem ~2 a 3 telas; o "Próximo passo" só aparece em dois casos; as quatro métricas misturam grandezas; **"saúde"** não existe como conceito.

**3. Permanece.** O banner de próximo passo; as quatro métricas (Capacidades, Execuções, Git, Stack); o perfil tecnológico com gaveta; o inventário dos seis tipos com selo "não gerenciado"; os dois painéis finais.

**4. Reorganiza.** Cinco abas, **mas com a visão geral completa**: Visão geral | Capacidades | Integrações | Execuções | Governança. A visão geral mostra um resumo de cada uma, então ninguém precisa abrir aba para entender o estado.

**5. Remove ou simplifica.** A seção "Outras telas do projeto" (substituída pelas abas e pelo menu); o total único de "Capacidades".

**6. Nova estrutura.**

- **Visão geral:**
  - *Linha 1:* cabeçalho (nome, caminho, Git) + próximo passo (agora sempre presente: se tudo está feito, "Nada pendente").
  - *Linha 2, KPIs:* **Capacidades gerenciadas** "9 de 14" (soma de `managed` sobre o total dos seis tipos) com barra; **Execuções** n nos últimos 30 dias, com barra empilhada por estado (série de `RunSummary.state`, só com ≥ 1 execução); **Git**; **Stack**.
  - *Linha 3 esquerda, "Pontos de atenção":* lista de fatos, **cada um com origem verificável**, no máximo 5 em ordem de gravidade: itens não gerenciados (N), Git com mudanças (N alterações), especificação do Spock `drifted` ou `invalid` (`Discovery.specification.state`, hoje oculto), avisos do `Discovery.warnings`, versão em fim de suporte (`compatibility.modules[].status = end-of-life`), modelo de IA não configurado. Vazio: "Nada pede atenção".
  - *Linha 3 direita, "Execuções recentes":* 5 linhas (estado com glifo, tipo, quando, efeito) e "Ver todas".
  - *Linha 4:* "Tecnologias" como chips com o estado de compatibilidade (`current`, `supported`, `maintenance`, `end-of-life`) e a versão.
- **Capacidades:** o inventário com seis grupos; cada item mostra gerenciado ou não, caminho (`path`) e problema (`issue`), hoje ocultos.
- **Integrações:** MCP (por ferramenta, com última consulta, `ideDiagnostics`), ferramentas externas vinculadas, ambientes de IA detectados (`aiEnvironments`, oculto) e se são suportados.
- **Execuções:** a tabela da tela 8, filtrada no projeto.
- **Governança:** aprovações automáticas, política de hooks, estado da especificação.

"Saúde geral" **não é um número**. A lista de pontos de atenção cumpre a função, com cada item explicável.

**7. Componentes.** `PageTabs` (existe, para `Page`), `MetricGrid`, `ProgressOverview`, `DataTable`, `AttentionList`.

**8. Comportamento.** A aba vai na URL (plain hash ou rota filha) para ser compartilhável; clicar em um KPI abre a aba correspondente já filtrada.

**9. Benefícios.** A tela cabe em uma altura; cada indicador remete ao que fazer; dados ocultos viram informação.

---

### Tela 8: Execuções e aprovações automáticas

**1. Objetivo.** Ver o que já foi feito, achar uma execução, e governar o que o Spock pode fazer sozinho.

**2. Problemas.** M4, M6. O painel do Resumo mostra uma lista simples, sem nome do pedido, duração nem filtro; a lista não tem limite. "Concluído com limitações" é uma palavra em uma frase. O histórico de configurações se mistura com o de pedidos pelo `runKindLabel`.

**3. Permanece.** Os tipos e estados atuais; a revogação com confirmação; o texto "Cada uso fica na auditoria"; os estados vazios com orientação.

**4. Reorganiza.** Uma só lista, a Central de execuções (`/execucoes`, `RunItem`), usada também na aba do projeto. A governança sai para a aba própria.

**5. Remove ou simplifica.** O painel duplicado de execuções no Resumo (vira "recentes", 5 linhas).

**6. Nova estrutura.**

- **Filtros (`FilterToolbar`):** período (hoje, 7 dias, 30 dias, personalizado), tipo (os 12 de `runKindLabel`, agrupados em "Pedidos" e "Configurações"), estado (os seis da seção 2), efeito (alterações aplicadas, revertida, nada alterado) e busca. Chips ativos visíveis.
- **Tabela inteligente (`DataTable`)**, linha por execução: **Estado** (glifo + rótulo; "com limitações" com contagem), **O quê** (tipo e, se disponível, primeira linha do pedido), **Quando** (relativo e absoluto), **Duração** (`startedAt`→`finishedAt` do `RunItem`; em andamento mostra o tempo decorrido), **Efeito**, **Tokens** (`RunItem.tokens`). Agrupável por dia.
- **Alternativa em linha do tempo** (o `RunsPage` já tem Lista/Quadro): visão por dia com os estados em sequência.
- **Painel lateral ao clicar** (`RunDetailPanel`, que já existe): Motivo, resumo (Passos, Mudanças, Verificações, Modelo), onde falhou, pendências, botões **Abrir execução**, **Ver evidências** e **Ver contexto entregue** (`runId`).
- **Governança (aba):**
  - Tabela de **Aprovações automáticas**: regra, escopo, criada em, **usos** (contagem dos eventos `approval.auto_granted` por `ruleId` **[motor/auditoria]**, com o dado já existente na auditoria; se a consulta for cara, deixar "Ver usos" levando à auditoria filtrada), botão Revogar.
  - Estado vazio explicativo ilustrado em três passos: "Peça uma ação → marque 'Sempre permitir' ao aprovar → ela aparece aqui".
  - Bloco "O que sempre pede a sua aprovação": gravar no repositório, aplicar ações propostas. **Só se o motor expuser a lista de ações que exigem aprovação [motor]**; do contrário, texto fixo sem lista.

**7. Componentes.** `DataTable` (novo; já há tabelas na Busca que podem ser a base), `FilterToolbar`/`ActiveFilters` (existem), `DetailsDrawer`, `StatusIndicator`, `EmptyPanel`.

**8. Comportamento.** Ordenar por coluna; ↑↓/Enter no teclado; filtro preserva-se ao voltar da execução; "Em andamento" fixa no topo.

**9. Benefícios.** Achar "a execução de ontem que falhou" em dois cliques; ver o efeito de cada regra automática.

---

### Tela 9: Atalhos e arquitetura de navegação

**1. Objetivo.** Navegar entre Regras e assistentes, Conhecimento, Arquitetura e Banco de dados com a sensação de uma só família, e permitir crescer.

**2. Problemas.** M1, M2, M3, A8 (colisão de "Auditoria"). Quatro telas, três áreas de menu, três rótulos de `meta`, três estados vazios; os atalhos finais do Resumo são cartões sem informação.

**3. Permanece.** A barra de áreas com rótulo, o painel da área por grupos, a trilha, a paleta (Ctrl K) que indexa telas e abas, o `Workspace` com lista lateral redimensionável, os perfis de uso (quem não é de engenharia não vê estas quatro).

**4. Reorganiza (princípio: "global" × "deste projeto").**

| Área | Passa a conter | Por quê |
| --- | --- | --- |
| **Inteligência** (global) | Modelos de IA, Agentes de IA, Rotinas, Uso de modelos | Não dependem do projeto aberto |
| **Projeto** (do projeto aberto, `projectScoped`) | grupo *Entender*: Resumo, Conhecimento, Arquitetura, Banco de dados; grupo *Preparar a IA*: Regras e assistentes; grupo *Entregar*: Ciclo, Execuções | Tudo o que descreve ou prepara este projeto fica junto |
| **Conexões** (global) | Visão geral, Serviços, Nuvem | Contas e serviços |

Hoje "Regras e assistentes" está em Inteligência e "Banco de dados" em Conexões, mas ambos são do projeto; com `projectScoped` já existente, o painel da área mostra o nome do projeto e fica claro que aquilo vale para ele. A mudança é de dados em `navigation.tsx` (as áreas são orientadas a dados), sem tocar rotas.

**5. Remove ou simplifica.** Os quatro cartões "Outras telas do projeto" (virados abas e menu). O `meta` passa a ser sempre o **nome da área onde o item está**.

**6. Moldura comum (`ProjectWorkspace`):**

- **Cabeçalho:** `PageHeader` compacto com trilha "Projeto › Conhecimento", título, `meta` com o nome do projeto, e um **indicador de estado de uma linha** vindo do que a tela já sabe (Regras: "9 componentes íntegros, 2 pedem atenção"; Conhecimento: "N arquivos no índice"; Arquitetura: data da última avaliação; Banco: "N conexões").
- **Corpo:** lista lateral agrupada (`WorkspaceList`) ou, no Banco, a árvore, **mas com o mesmo cabeçalho e a mesma posição da ação principal**.
- **Vazios:** um padrão só, `EmptyPanel` com ícone, título, uma frase, até 3 passos e a ação. O vazio "hero" do Banco passa a esse padrão.
- **Abas do item de menu em workspace:** mostrar no cabeçalho do workspace (hoje só aparecem em telas de página).
- **Auditoria:** o grupo lateral do Conhecimento passa a se chamar **"Uso e rastreio"**, deixando "Auditoria" só para a aba de Histórico.

**7. Componentes.** `PageHeader`, `Workspace`/`WorkspaceList`/`WorkspacePanel` (existem), `EmptyPanel`, `StatusIndicator`.

**8. Comportamento.** Ao trocar de tela dentro do projeto, a lista lateral e o cabeçalho **não pulam de lugar**; a paleta continua achando por nome técnico (`technical`, `keywords`).

**9. Benefícios.** Crescer sem labirinto: uma tela nova entra em um grupo, ganha cabeçalho e vazio de graça.

---

### Tela 10: Conhecimento, decisões registradas

**1. Objetivo.** Saber o que o Spock sabe, o que é aprovado e o que ainda não foi validado.

**2. Problemas.** A8. Oito áreas na lateral, abrindo em "Arquivos e índice"; "Decisões registradas" mostra só quatro contagens (Decisões, Indexadas, Desatualizadas, Pendentes), **nunca o texto**; "Mapa" e "Busca" são as telas mais longas; a distinção "aprovado × não validado" só existe dentro de "Conhecimento aprovado".

**3. Permanece.** O `BrainExplorer` com Mapa/Lista/Tabela/Evolução; "Fontes externas" com autorização; "Conhecimento aprovado" com Aguardando/Válidos/Fora de uso; a biblioteca compartilhada; a explicação do que vai de cada decisão.

**4. Reorganiza.**

- **Nova primeira área, "Visão geral do conhecimento"**, no lugar de abrir em "Arquivos e índice".
- Lateral regrupada pela pergunta que a pessoa faz:
  - **O que o Spock sabe:** Visão geral, Arquivos e índice, Mapa do projeto.
  - **Fontes e decisões:** Fontes externas, Decisões registradas.
  - **Curadoria:** Conhecimento aprovado, Biblioteca compartilhada.
  - **Uso e rastreio:** Contexto entregue, Busca.

**5. Remove ou simplifica.** A gaveta "O que vai de cada decisão" aparece só quando há decisões; os quatro painéis do índice compartilham a ação "Atualizar" em um só lugar.

**6. Nova estrutura.**

- **Visão geral:**
  - *Fila "Aguardando você"* no topo (conhecimento proposto esperando aprovar ou recusar, com os botões), só se houver.
  - *Quatro blocos de estado:* **Aprovado** (válidos, aguardando, fora de uso); **Decisões** (total, indexadas, desatualizadas, pendentes); **Fontes** (autorizadas de N); **Índice** (arquivos indexados de N permitidos, avisos, última atualização).
  - Cada bloco leva à sua área.
- **Decisões registradas:**
  - Hoje: as quatro contagens como `MetricItem`, estado de indexação como barra empilhada, e o estado vazio explicativo.
  - **Com lista [motor]:** tabela ou cartões (título, data, origem, estado, projeto), filtros por origem e período e busca. **Isso exige que o motor exponha a lista de decisões**, hoje só contadas. Até lá, não desenhar cartões sem dado: a tela mostra as contagens e o link para a pasta de decisões do repositório.
- **Estado de validação como vocabulário único em toda a tela:** *Aprovado por você* (verde), *Aguardando* (info), *Não validado* (neutro: descoberto ou inferido pelo Spock), *Desatualizado* (âmbar). Usa a mesma legenda do `classification` das entregas de contexto (Declarado, Aprovado por você, Referência, Descoberto, Integração, Calculado, Inferido), traduzida para os quatro estados acima.
- **Relação decisão × projeto:** só há vínculo hoje na Biblioteca compartilhada ("Promovido de…"). Mostrar uma coluna "Projeto de origem" lá; nas decisões do projeto, o projeto é o aberto.
- **Busca inteligente:** o campo de busca global (Ctrl K) já indexa telas e pedidos. Um campo no topo do Conhecimento que busque **no conhecimento aprovado, nas decisões e no mapa** depende do motor de busca já existente; fica em P2 [motor]. A área "Busca" atual continua sendo o **histórico** das buscas e passa a se chamar "Histórico de buscas" para não prometer o que não faz.

**7. Componentes.** `MetricGrid`, `FilterToolbar`, `DataTable`, `StatusChip`, `EmptyPanel`, `EvidenceDisclosure`.

**8. Comportamento.** Aprovar/recusar direto da fila, sem entrar na área; contadores no menu lateral continuam (agora com todos os itens).

**9. Benefícios.** Quem entra vê primeiro o que depende dele; a diferença entre o que foi aprovado e o que o Spock apenas descobriu fica explícita.

---

### Tela 11: Conhecimento, contexto entregue

**Atenção especial pedida.** As quatro perguntas: o que o Spock entregou, para qual ferramenta, por que entregou, quais informações foram usadas e qual o impacto.

**1. Objetivo.** Responder essas perguntas sem ler uma linha horizontal.

**2. Problemas.** C4, M5. Cada entrega é um `li` em flex sem quebra, com dez campos de texto; o `intent` aparece cru ("development"); as peças (Identidade, Harness, Conectores, Léxico, Brain, Estrutural, Decisões, Gestão, Infraestrutura, Entrega) são dez chips por entrega; os itens são uma linha por fonte, sem limite; "usados de orçamento" é texto, sem barra; `runId`, `taskKey`, `role`, `contextVersion`, `hash` e `packageHash` existem e não aparecem; só há o botão "Ler de novo", sem filtro nem ordenação (limite 20).

**3. Permanece.** Os dados: canal e cliente, intenção, "Reaproveitado", tokens usados × orçamento, foco, o que ficou de fora e por quê, as dez peças com estado (usou, pulou, vazio, não se aplica), os itens com classificação e atualidade. O texto entregue continua **não guardado**, por decisão do produto.

**4. Reorganiza.** De "lista de linhas" para **linha do tempo com detalhe**: lista compacta à esquerda, painel de detalhe à direita.

**5. Remove ou simplifica.** As dez peças em chips por linha (viram um mini-indicador na linha e o detalhe só no painel); o `intent` e o `section` crus (traduzidos).

**6. Nova estrutura.**

- **Resumo executivo (topo, 4 `MetricItem`), calculado das entregas lidas (até 20):** **Entregas** n; **Para quem** contagem por ferramenta (chips com número: "Cursor 8 · Claude Code 6 · Fluxo interno 4"); **Orçamento** mediana de `usedTokens/budgetTokens` (barra); **Ficou de fora** total de itens por motivo mais frequente. Rótulo claro: "Últimas 20 entregas".
- **Filtros (`FilterToolbar`):** ferramenta (`client`), canal, intenção, "reaproveitadas", período. Contadores nos chips.
- **Lista agrupada por dia (esquerda):** cada linha é compacta e **sempre em uma linha**: hora, ícone e nome da ferramenta ("Cursor · MCP"), intenção em português ("Desenvolvimento"), barra fina de orçamento (`usedTokens/budgetTokens`) e dois indicadores: "8 de 10 peças usadas", "2 itens fora". "Reaproveitado" como selo discreto. Selecionada = fundo `--color-card-selected`.
- **Painel de detalhe (direita, fixo), na ordem das quatro perguntas:**
  1. **Para quem e quando:** ferramenta, canal, papel (`role`), hora, e link **"Execução relacionada"** (`runId`) e tarefa (`taskKey`) quando existirem.
  2. **Por que foi entregue:** a intenção em português e o foco (`focus.kind`), em uma frase: "A ferramenta pediu contexto para desenvolver, com foco em X".
  3. **O que foi entregue**, um diagrama de fluxo de três colunas: **Origem** (fontes agrupadas por `section`, com contagem) → **Spock seleciona** (as dez peças como grade: ✓ usou, ◌ pulou com motivo, – vazio) → **Destino** (a ferramenta). Esta é a visualização do "fluxo interno", montada só com `selection[]` e `sources[]`.
  4. **Quais informações:** itens agrupados por **classificação** (Declarado, Aprovado por você, Referência de outro projeto, Descoberto, Integração, Calculado, Inferido), cada um com atualidade (em dia, desatualizado, sem data) e o caminho em mono; a lista tem teto e "ver todas".
  5. **O que ficou de fora**, por motivo em português ("Passou do orçamento (2)", "Fonte fechada à IDE (1)", "Fora do papel (1)").
  6. **Impacto:** a verdade que os dados permitem: tokens usados × orçamento, itens fora, e **o resultado da execução relacionada** (estado, link) **como contexto, sem afirmar causa**. Texto fixo: "O Spock ainda não mede quanto esta entrega melhorou o resultado." Se algum dia houver medida, é campo novo **[motor]**.
  7. **Detalhes técnicos** (recolhido): hash do pacote (`packageHash`), versão do contexto, geração do índice, método de contagem de tokens (`tokenMethod`), `consumer`, hash por fonte, `observedAt`.
- **Tradução na origem:** uma tabela de rótulos (`intent` → português, `section` → português, `piece` com descrição curta em tooltip) em `omission-codes.ts` ao lado dos códigos que já existem. "Léxico" = "o vocabulário do projeto"; "Estrutural" = "como os arquivos se relacionam" (`relations`); "Brain" = "o mapa do projeto".
- **Estado vazio:** o texto atual, mais três linhas que mostram o que aparecerá (ferramenta, tokens, peças) como silhueta.

**7. Componentes.** `ExecutionTimeline`/lista agrupada (novo, o mesmo da tela 2), `MetricItem`, `FilterToolbar`, `DeliveryFlow` (novo, a grade de três colunas; **é a única visualização nova realmente necessária**), `DetailsDrawer` em janelas estreitas, `Term`.

**8. Comportamento.**

- ↑↓ muda a entrega; Enter foca o detalhe; Esc volta à lista.
- Abaixo de 1100 px o detalhe vira gaveta.
- "Ler de novo" continua; ao chegar entrega nova, um aviso "1 entrega nova" sem rolar a lista.
- Sem `runId`, o link some (não mostra desabilitado).
- Itens/fontes: teto de 10 com "Ver todas N".

**9. Benefícios.** Cada pergunta tem um lugar fixo; a informação horizontal vira vertical; o resumo diz "o que o Spock disponibilizou" sem abrir nada.

---

## 4. Arquitetura da experiência

### 4.1 Fluxo ponta a ponta

```
 PEDIDO ──► (planejar, na mesma tela) ──► PREPARAÇÃO ──► EXECUÇÃO ──► VALIDAÇÃO ──► RESULTADO ──► CONHECIMENTO
 /pedido        modelo e MCP em cartões      ambiente      agente        Spock + CI    decisão       o que foi
                                              isolado       externo       juízes        da pessoa     entregue e aprendido
  ◆ Spock         ◆ Spock                      ◆ Spock       ◇ agente      ▣ verificação  você         ◆ Spock
```

A página de **Execução** passa a ser a espinha: o mesmo cabeçalho com o `WorkflowStepper` do início ao fim, e um **painel da fase ativa** que muda:

| Fase ativa | Painel em destaque |
| --- | --- |
| Entender, Planejar | "Onde estamos" e o que o Spock está lendo (ao vivo) |
| Aprovar | O resultado da análise e o botão de aprovar |
| Implementar | A tela 1 (Preparação e entrega ao agente) |
| Verificar | Checagens, avaliação e limitações |
| Entregar | Decisão sobre a entrega e o PR |
| Concluída | Resultado, evidências e "O que o Spock registrou" |

### 4.2 Navegações e etapas a eliminar

| Hoje | Proposta |
| --- | --- |
| Pedido → "Configurar MCP" navega a `/agentes-ide` e leva o texto no state | Gaveta de status no Pedido; navegar só para configurar de fato |
| "Revisar contexto" abre a prévia inline e estica a página | Gaveta "Ver o que será enviado" |
| "Antes de começar" + "Preparação" + "Inteligência" + "Implementar" como quatro cartões | Um painel de fase com quatro passos |
| "Ver o ciclo completo desta tarefa" (link solto) | Aba "Ciclo" da Execução, ou chip na trilha |
| Resumo do projeto → "Outras telas do projeto" | Abas do projeto e menu |
| Execuções em dois lugares | `DataTable` única |
| Resultado e Conhecimento desconectados | Link da execução para as entregas de contexto (`runId`) e para as decisões registradas |

### 4.3 Estrutura da página de Execução (cabeçalho fixo + 3 abas)

Três abas, não mais, para não esconder:

1. **Resumo** (padrão): fluxo, resumo executivo, painel da fase ativa, próxima ação.
2. **Evidências e avaliação:** tela 3.
3. **Detalhes técnicos:** linha do tempo com horas, etapas, ações propostas, tokens, códigos.

Tudo o que a pessoa precisa para decidir está em **Resumo**.

---

## 5. Componentes

Auditoria contra o kit atual (`shared/components/ui`). O objetivo é **criar o mínimo**.

| Componente pedido | Situação | Decisão |
| --- | --- | --- |
| PageHeader | Existe (trilha, meta, descrição, ações, `compact`) | Manter |
| Breadcrumb | Dentro de `PageHeader` (`Crumb[]`) | Manter, sem componente solto |
| ProjectContext | Existe como `ProjectContextBanner` (só no Pedido) | Promover a `shared`, com variante lateral |
| StatusIndicator | Existem `StatusChip`, `StatusBadge`, `StatusLabel` | Unificar tons, acrescentar "limitações" e "precisa de você" |
| MetricCard | Existe `MetricItem` + `MetricInsight` | Manter; sem componente novo |
| ProgressOverview | Barra segmentada interna ao `AgentLedger` | Generalizar (extrair) |
| ExecutionTimeline | `StageTimeline` (etapas) existe; linha de eventos com hora não | **Novo `EventTimeline`**, reutilizado nas telas 2 e 11 |
| WorkflowStepper | `StageTimeline`, `StepList` e `WizardSteps` | **Não criar**: estender `StageTimeline` com ator e fases |
| EvidenceList | Existe, interna à Execução | Promover, com agrupamento |
| EvidenceDetail | `DetailsDrawer` | **Não criar** |
| IntegrationCard | `AiConnections` tem dois cartões próprios | Generalizar a partir deles |
| AgentActivity | `AgentLedger` e o dado `AgentActivity` | Manter e renomear rótulos |
| TechnicalImpact | Seção "Impacto técnico" | Manter, com dois blocos |
| EmptyState | `EmptyPanel` + `EmptyState` | Manter, padronizar tom |
| ContextualHelp | `Term` + glossário + `HelpSheet` | Manter, completar o glossário |
| DataTable | Há tabelas na Busca, sem componente compartilhado | **Novo `DataTable`** |
| FilterBar | `FilterToolbar` + `ActiveFilters` | Manter |
| ExpandablePanel | `Disclosure` e `EvidenceDisclosure` | **Não criar** |

**Novos de fato (cinco, todos pequenos):** `ActorMark`, `EventTimeline`, `DataTable`, `AttentionList`, `DeliveryFlow`.

**Consistência.** Cor: só os tokens semânticos (`--tone-*`, `--color-primary`). Tipografia: a escala atual (display 28, heading 16, base 14, small 12); nada novo. Espaço: `--space-1…6`, ritmo `--space-stack*`. Borda: `--color-border` de 8% de opacidade; **menos bordas** significa preferir fundo (`--color-surface`) a contorno, e usar `SurfaceCard tone="quiet"` (já é o padrão). Ícones: Lucide (`AppIcon`), traço 1,75. Responsivo: três faixas (≥1280, 864–1279, <864); o painel de detalhe vira gaveta na faixa do meio; a lista lateral vira sobreposição abaixo de 864 px, como o `WorkspaceList` já faz. Acessibilidade: nunca só cor (glifo + rótulo); `aria-live` no que atualiza ao vivo; `prefers-reduced-motion` respeitado; os contrastes dos tokens já têm teste (`tokens.contrast.test.ts`).

---

## 6. Priorização

### P0: usabilidade crítica (quase tudo só interface)

| # | Mudança | Resolve | Dado |
| --- | --- | --- | --- |
| P0-1 | Reordenar a Execução: guia e resumo no topo, entrega do agente como painel da fase ativa, o resto recolhido | C1 | front |
| P0-2 | `ActorMark` e renomear "agente" no `AgentLedger` | C2 | front |
| P0-3 | Painel "Ambiente" único com lista "Atenção (N)" e uso de `PreparedWorkspace.index` | A4, A5 | front |
| P0-4 | Visualização do prompt por seções (conteúdo intacto) | C3 | front |
| P0-5 | Contexto entregue: linha compacta em uma linha + tradução de `intent`/`section`/peças (corrige C4, a confirmar no app) | C4, M5 | front |
| P0-6 | Evidências: agrupar, mostrar posição em vez de "0.02", recolher o trecho | A1, A2 | front |
| P0-7 | "Concluída com limitações" distinta de "Concluída", com contagem | A3 | front |

**Impacto esperado:** a Execução cabe em uma tela a 1440×900 no que importa; a pessoa sabe quem fez cada coisa; a tela 11 passa a ser legível. Nenhum contrato muda.

**Estado da implementação (2026-12-18, branch `feat/ux-estrategico-p0`, nada commitado):** P0-1 a P0-7 feitos só no front, com testes. Visto apenas em teste de componente, **não no app real**.

- **P0-3 parcial:** o cartão "Ambiente da tarefa" traz a lista "Atenção (N)" e o estado do índice (`PreparedWorkspace.index`), mas o cartão "Antes de começar" (`PreflightCard`) continua separado.
- **P0-5:** a explicação das peças do contexto aparece como texto visível, não em dica, porque `Term` exige um verbete no glossário de `shared/`.
- **Selo "Comprovado":** o `ActorMark` já o define, mas nenhuma tela o usa, porque `review.verdict` por execução ainda não foi conferido em `run.ts`.
- **Não feito:** remover a frase "N etapas no acompanhamento" do resumo da Execução.

**P1-2 e P1-9 (2026-12-18, branch `feat/ux-estrategico-p1-abas`, empilhada no P0):**

- **P1-2:** a Execução tem três abas (`TabStrip`): Resumo, Evidências e avaliação, Detalhes técnicos. O painel "Onde estamos" fica acima das abas e leva de volta ao Resumo quando a ação é dele. Os painéis ficam montados e os inativos escondidos, para o ambiente da tarefa e o cartão do agente não perderem estado. Enquanto a execução anda, as etapas ficam no Resumo; depois de pronta, vão para Detalhes técnicos. A aba some quando não há o que mostrar nela.
- **P1-9:** "Como isto foi verificado" (aba Evidências e avaliação) tem uma linha por juiz, hoje só o de modelo, com estado "Passou", "Abaixo do mínimo" ou "Não executada" (com o motivo do motor), notas em barra de 0 a 5 com a marca do mínimo, justificativa recolhida e os tokens da avaliação. As limitações vão junto, na mesma aba.
- **`evaluation.verdict` não é aprovação:** no contrato do workflow ele vale só `'deterministic'` (quem decide é uma regra que se confere, não o modelo). A tela diz isso em uma frase e não inventa veredito. O veredito de aprovação (`approved`, `approved_with_warnings`, `rejected`) existe na Revisão de código e na decisão de entrega, não no retrato da execução. Por isso o selo "Comprovado" segue sem uso: ligá-lo pede ler essas duas fontes, o que é outra entrega.
- Só existe um juiz no contrato; o teste de "vários juízes" prova o layout com `deriveVerifications` simulado, não um contrato real.

**Onda 4 (2026-12-19, branch `feat/ux-estrategico-p0-sobras-e-divida`):** P1-6 e as sobras do P0. Menu: Banco de dados e Regras e assistentes passam para a área Projetos (grupos "Entender o código" e "Preparar a IA"), Inteligência e Conexões ficam só com o que vale para todos os projetos, e o `meta` de cada página é o nome da área onde o item está. Moldura comum nos quatro workspaces do projeto (Regras, Conhecimento, Arquitetura, Banco): cabeçalho com `WorkspaceStatusLine` (uma linha de estado vinda do que a tela já carrega, "Conferindo..." enquanto lê e nunca afirma sem dado), ação principal à direita, estado vazio em `EmptyPanel` e a mesma largura de lista. Execução: "Antes de começar" foi fundido ao cartão "Ambiente da tarefa" (o `PreflightCard` ganhou a prop `embedded`) e a frase "N etapas no acompanhamento" saiu. Dívida: `assessment.module.scss` (690 linhas) dividido por seção, `run-guide.test.ts` dividido por módulo, e `runs` exporta `runsPathForProject()` para o link da aba Execuções do projeto.

**Onda 5 (2026-12-19, branch `feat/ux-estrategico-onda-5-motor`):** o que dependia do motor e o motor já sustentava, sem método RPC novo. **Selo "Comprovado":** `management.taskdelivery` passa a trazer `headSha` e `review` por PR (revisão de código em modo branch cujo `HeadCommit` começa com o `headSha`, a mais recente; nunca casada por nome de branch). A tela só mostra o selo se a entrega veio pela branch, a revisão é da ponta do PR e aprovada (`approved` ou `approved_with_warnings`) e não foi recusada pela pessoa, e as checagens do PR foram lidas, todas concluídas e aprovadas; mostra "conforme a última sincronização". Qualquer outro caso fica como antes. **P1-10:** `permission.rule.list` traz `uses` por regra (aprovações, ações, último uso e puladas), contado da auditoria `permission_rule.used`, com `usesSince` e `usesComplete`; a tela diz "contados desde", nunca total. **P2-4:** cada evidência do retrato da execução traz `freshness` (`current`, `changed`, `missing`, `unknown`), calculado na leitura comparando o hash da indexação com o arquivo de hoje; a aba de evidências mostra o rótulo e o aviso "Pedem conferência" só quando há arquivo que mudou ou sumiu. **P2-5:** `run.list` traz `durations` por projeto e tipo (mediana e faixa p25 a p75 das últimas 30 execuções concluídas sem espera de aprovação, mínimo de 5; abaixo disso "insufficient" sem números); a Central mostra "Execuções parecidas costumam levar de X a Y" só na linha em andamento. Visto no app real com o motor novo: o frescor, nos dois estados (igual e mudou). Não visto no app real: o selo (exige PR do GitHub real), a contagem por regra (nenhuma regra no projeto de teste) e a estimativa (o projeto de teste tem 1 execução).

**Onda 3 (2026-12-19, branch `feat/ux-estrategico-p1-4-e-estrutura-execucao`):** P1-4 e a estrutura que faltava. O Resumo do projeto ganha cinco abas na URL (`/projeto?aba=capacidades|integracoes|execucoes|governanca`; sem parâmetro é a visão geral), com próximo passo sempre presente, KPIs com barra, "Pontos de atenção" (no máximo 5, cada um com a origem do dado), execuções recentes e tecnologias com o estado de compatibilidade. Os dados que estavam ocultos aparecem: caminho e problema de cada capacidade, `aiEnvironments`, `ide.diagnostics`, estado da especificação. A aba Execuções lista as 20 mais recentes do projeto e leva à Central com `?projeto=1`; a tabela com filtros continua só na Central. Estrutura: `execution`, `engineering-request` e `runs` agrupam `components/` por assunto, `run-guide.ts` (714 linhas) e `execution-page.tsx` (667) foram fatiados, e o JSX saiu de `domain/`. Com isso o `features-structure.test.ts` perdeu as duas listas de dívida e as regras valem para todas as features. Pendência: exportar de `features/runs` o nome do parâmetro `projeto` para o link não repetir a constante.

**Onda 2 do P1 (2026-12-19, branch `feat/ux-estrategico-p1-onda2`):** P1-1, P1-3, P1-5, P1-7 e P1-8, só interface; nada visto no app real.

- **P1-1:** `/pedido` em duas colunas (a direita fixa a partir de 80 rem; em janela estreita, uma coluna com as ações no rodapé fixo). As duas opções são cartões de alternância sempre visíveis, com a consequência escrita em cada estado, e a garantia "Nada é gravado no repositório sem a sua aprovação" é fixa, sem interruptor. "O que sai do computador" muda com o modelo marcado. A prévia abre numa gaveta. Saíram "Como funciona" e a dica da IA no planejamento. Não feito: chips por stack e bloco Projeto com stack/Git/regras (a tela não lê o `Discovery`), o número do teto de tokens (só existe depois da prévia) e a prévia atualizando ao editar o objetivo.
- **P1-3:** a linha do tempo mostra a hora (`<time>`) e a duração até o evento anterior, e agrupa trechos recuperados em sequência ("N trechos recuperados", recolhido, sem perder texto). Hora e duração só aparecem quando todos os eventos têm `at`; sem `at` a tela mantém a ordem e diz "Este histórico não registrou a hora dos eventos.". Visto no app real com o motor de 17/12: ele já envia `at` e a tela mostra hora, duração e o grupo "5 trechos recuperados"; a nota só aparece em histórico antigo.
- **P1-5:** `/execucoes` é uma tabela (Estado, O quê, Quando, Duração, Efeito, Tokens) com filtros de período, grupo, tipo, estado, efeito e busca, chips removíveis e estado na URL. Dado ausente mostra "Sem dado". Tipo e estado ainda filtram no motor; período, efeito e busca, só no que já foi carregado (a tela avisa). Não feito: primeira linha do pedido em "O quê" (o `RunItem` não tem o campo), agrupar por dia, aba Governança e contagem de usos por regra (P1-10, motor).
- **P1-8:** a lateral do Conhecimento tem quatro grupos ("O que o Spock sabe", "Fontes e decisões", "Curadoria", "Uso e rastreio"); "Auditoria" deixou de ser grupo e "Busca" virou "Histórico de buscas". A tela abre na Visão geral (Aprovado, Decisões, Fontes, Índice), com estados honestos para registro vazio, com erro e índice não lido. "Decisões registradas" mostrava só contagens; a lista veio no P2-1 (onda 6).
- **P1-7:** "Contexto entregue" tem resumo, filtros (ferramenta, intenção, período) com chips, lista por dia e painel de detalhe (gaveta quando falta largura), com `DeliveryFlow` de três passos e só os dados que o registro tem. Não feito: aprovar da fila da Visão geral, contador no menu, resultado da execução relacionada no Impacto e vocabulário único de estado de validação.
- **Estrutura (sem mudar comportamento):** `components/` de `database`, `infrastructure`, `integrations`, `management`, `settings`, `boot`, `quality`, `quality-assessment` e `engineering-cycle` agrupado por assunto; `.tsx` saiu de `domain/` em seis features; `navigation.tsx`, `plan-panel.tsx`, `delivery-result-artifacts.ts`, `canvas-renderer.ts` e `search-charts.tsx` foram quebrados por responsabilidade. `features-structure.test.ts` passou a cobrar "sem JSX em `domain/`" e "no máximo doze arquivos diretos em `components/`". Dívida registrada no próprio teste: `execution` (24 arquivos e `execution-details.tsx`), `engineering-request` e `runs`.
- **Regra de texto:** nada de travessão nem meia-risca em tela, código ou teste; dado ausente é "Sem dado".

**Onda 6, itens do P2 que dependem do motor (2026-12-19, branch `claude/feat-ux-p2-motor-2194b5`):** P2-1, P2-2, P2-3, P2-6 e P2-7. Cada um mudou o mínimo no motor (ou nada) e tem teste de motor, fixture, Zod e tela. Nada visto no app real.

- **P2-1, lista de decisões:** "Decisões registradas" tem tabela com filtros por origem e período, linha expansível (decisão, por quê, execuções relacionadas, fatos). O motor já tinha `decision.list`; só ganhou `origin` por decisão (`manual` ou `modernization`, gravada pelo próprio motor, nunca vinda do pedido). Decisões antigas não têm origem e aparecem como "Sem dado". A tabela mostra 30 linhas por vez.
- **P2-2, busca por área:** nova área "Buscar no conhecimento" (antes de Decisões). `engineering.knowledge.search` ganhou o parâmetro opcional `areas` e cada trecho devolve `kind` (arquivo, decisão, conhecimento aprovado, biblioteca, referência, análise, histórico do git, trabalho do Spock). Sem `areas` o comportamento é o de antes (só arquivos, escolhidos entre os 10 melhores do índice inteiro); área desconhecida é recusada. Na primeira versão o filtro por área escolhia entre os 10 melhores do índice inteiro (o filtro era aplicado depois do corte), então uma área dominada por outra voltava vazia. **Depois (busca por área dentro do índice):** com `areas`, o filtro é aplicado no índice antes do corte (o Python recebe `scope` em `ai.knowledge.search.v1`, aditivo e opcional), então cada área pedida recebe os 10 melhores dela, e a resposta traz `counts`: por área, quantos trechos a busca de texto do índice casa naquela área, contados até 50, com `atLeast` quando chegou ao teto (a tela mostra "50+"). Abaixo de 50 o número é exato; nunca é um total que o índice não calculou. Pedir todas as áreas é a visão sem filtro, igual ao topo de antes e sem o histórico do git, que só aparece quando a área dele é escolhida. A tela mostra os números do índice nos chips, escolher uma área refaz a busca só nela, e o aviso de que "pode haver mais" foi trocado por "Mostrando os 10 melhores trechos de todas as áreas juntas. Escolha uma área para ver os 10 melhores só dela.".
  - **Nota dos trechos retidos (2026-12-19):** a frase antiga ("a fonte saiu das regras de conhecimento ou não existe mais") estava incompleta. O motor retém um trecho que casou, entre os melhores devolvidos pelo índice, por quatro motivos reais: o arquivo saiu das regras do projeto (nome ou extensão bloqueados, `.gitignore`, `exclude`, fora de `include`), não existe mais ou ficou vazio ou binário, passou a ter um possível segredo no texto, ou vem de uma fonte externa (`@external/`, sempre retida). Nas áreas que o motor monta (decisão, conhecimento aprovado, biblioteca, referência, análise), o item some quando o documento não existe mais na memória de agora. **O motor devolve só o total (`withheld`), sem o motivo de cada um**, então a tela lista os motivos possíveis ("por um destes motivos") e não afirma um. Também diz que os números das áreas podem incluir esses trechos, porque vêm do índice antes da conferência. A frase nova: "N trechos entre os melhores resultados não aparecem na lista por um destes motivos: o item saiu das regras do projeto, não existe mais, passou a ter um possível segredo ou vem de uma fonte externa que a busca não mostra. Os números das áreas podem incluí-los." Sem retido, nenhuma nota. Lacuna que continua: para a tela dizer o motivo de cada trecho, `withheld` precisaria virar uma contagem por motivo no contrato (por exemplo `saiuDasRegras`, `naoExiste`, `possivelSegredo`, `fonteExterna`); não feito de propósito, esta entrega não muda motor nem contrato. O retido ocupa vaga entre os 10 e não é substituído por outro, então a lista pode ter menos de 10 mesmo com mais casamentos no índice. Visto no app real em 2026-12-19 (motor e host recompilados da master, projeto de teste com dados sintéticos): a frase nova aparece, e com 2 retidos a lista do chip Arquivos (6 trechos) fecha com o número do chip (8). Na visão de todas as áreas a frase "N trechos com esse texto" convivia com chips que somam mais; como o retido ocupa vaga, essa visão agora diz "Mostrando N dos 10 melhores trechos de todas as áreas juntas".
- **P2-3, dependências e arquivos afetados:** na Execução, depois do Impacto técnico, a tela mostra, por arquivo citado, quem depende dele e do que ele depende. "Arquivos afetados" são os que o Impacto cita como evidência. O que o mapa não sabe fica dito (arquivo sem extrator, arquivo que não é código, arquivo que saiu do índice, leitura que não deu tempo, índice incompleto), nunca como "sem dependências": "nenhuma relação registrada" só quer dizer que o mapa não provou relação.
  - **Gravado na execução (2026-12-19, segunda entrega):** o runtime de IA ganhou o nó `impact_graph`, depois da checagem do impacto e antes do juiz e da pausa de aprovação (não conta etapa). Ele lê as relações dos arquivos citados no índice do próprio processo e grava `output.dependencyGraph` (`engineering.impact.graph.v1`, no ack v3, sem v4): por arquivo, o estado (`read`, `unmapped`, `noExtractor`, `notIndexed`, `notRead`), quando foi indexado, e os dois lados com `total` verdadeiro, `cut` quando o índice cortou os dependentes e no máximo 20 itens (testes primeiro). No máximo 5 arquivos sem modelo e 8 com modelo. Tempo estourado ou falha do índice viram `notRead` e a limitação `IMPACT_GRAPH_NOT_READ`; nunca derrubam a execução. `indexComplete` é falso quando o índice da execução teve `INDEX_PENDING`, `INDEX_INVALID` ou `INDEX_FILES_TRUNCATED`. O campo só sai com impacto válido, e cada arquivo precisa ser o `filePath` de uma evidência do mesmo resultado.
  - **No motor:** `WorkflowResult.TryDependencyGraph` reconstrói o grafo campo a campo (vocabulário fechado, caminho relativo seguro, tetos, arquivo fora da evidência descartado, item de tipo desconhecido descartado). O diário (`RunJournal.DependencyGraph`) o guarda antes da pausa, e o retrato lido do disco depois de reiniciar o app o devolve, conferido de novo contra as evidências dos eventos. Diário e ack antigos, sem o campo, seguem funcionando. Fixtures: `ai.ack.v3--com-grafo` (válida), três inválidas (tipo fora do vocabulário, caminho absoluto, chave `path`) e o golden `workflow-snapshot-impact.json`; o `workflow-snapshot.json` não mudou.
  - **Na tela:** com o campo, o bloco principal diz "o que valia quando a execução rodou", com a data da leitura, o estado de cada arquivo, "pelo menos N" quando o índice cortou, o aviso de índice incompleto e a nota de que lista vazia não prova ausência. O botão "Ver também o mapa de agora" fica à parte, com o texto de que a lista vem do índice de agora. Sem o campo (execução de antes da gravação), a tela diz "Esta execução foi feita antes de o motor gravar as dependências" e o botão "Ver as dependências dos arquivos citados" lê o mapa de agora, como na primeira entrega. O retrato recuperado do disco, que não guarda o impacto, também mostra o grafo gravado.
- **P2-6, efeito da entrega de contexto:** novo método `context.deliveries.effect`. Cruza o registro de entregas com o diário de execuções e devolve, para as execuções que receberam contexto e para as do mesmo tipo que não receberam (iniciadas desde a primeira entrega registrada), quantas concluíram, concluíram com ressalvas, falharam ou ainda estão em aberto. A tela mostra a proporção sem falha só com 5 execuções terminadas em cada grupo; abaixo disso, as contagens e quantas faltam. O texto diz que é relação observada, não causa. O detalhe de cada entrega ganhou "Resultado da execução" (fechou o que o P1-7 deixou). O registro guarda 300 entregas por projeto.
  - **Qualidade do contexto e tamanho do impacto (2026-12-20, item 5):** o mesmo método `context.deliveries.effect` ganhou o campo aditivo e opcional `breakdown` (motor anterior não o traz e a tela tolera; o que já existia não mudou). Só leitura do registro de entregas e do diário, sem I/O novo. Por tipo de execução que recebeu contexto, devolve `verdictSource` (`judge` em workflow, `code_review` em apply, nulo nos tipos sem veredito) e três tabelas de células, cada célula com as contagens de sempre (concluídas, com ressalvas, com falha, em aberto) mais `verdicts`, uma contagem por status do `RunVerdict` das execuções terminadas (a que falhou vira `none`, "sem veredito"):
    - **Por qualidade (`byQuality`)**, só execuções que receberam contexto. Dois grupos objetivos mais "Sem dado". "Entrega completa e atual": nenhuma entrega da execução teve item de fora por falta de espaço (`Omitted`, que no motor conta só o orçamento; limite do foco, duplicado, fonte fechada à IDE, papel e retido ficam em `Skipped` e não contam) e nenhuma teve fonte com `freshness = stale` na hora da entrega. "Fonte velha" é a marca do motor: trecho cujo arquivo mudou ou sumiu desde a indexação, conhecimento com arquivo ancorado alterado, dado de integração com mais de 24 horas ou sincronização incompleta. "Entrega com omissão ou fonte velha": o contrário, bastando uma entrega da execução. "Sem dado": a entrega não trouxe nenhuma fonte. Fonte de atualidade `unknown` não conta como velha. O sinal "número de trechos entregues" só serve para detectar entrega vazia: não há corte inventado.
    - **Por tamanho do impacto (`bySize`)**, com e sem contexto lado a lado, na mesma faixa. Não existe campo de dificuldade; o proxy é o número de arquivos distintos do `DependencyGraph` que o diário do workflow gravou (os arquivos que o impacto cita, ver P2-3). "Poucos arquivos" de 1 a 3 e "muitos" a partir de 4 (`impactManyFilesFrom`, dito na tela). O corte é baixo de propósito: o mapa lê no máximo 5 arquivos sem modelo e 8 com modelo, então um corte em 5 ou mais não valeria igual nos dois casos. Execução sem grafo (de antes de o motor gravá-lo, que falhou antes do impacto, ou de tipo que não é workflow) vai para "Sem dado", nunca para uma faixa. O tipo de execução já separa as tabelas (cada tipo tem a sua).
    - **Cruzamento (`byQualityAndSize`)**: as quatro células qualidade x faixa, só com os dois dados; quem ficou sem dado em um dos eixos está nas tabelas de um eixo só.
    - **Resultado e amostra:** o veredito por execução é a leitura principal, com a fonte dita; o estado final é a segunda. Todo workflow concluído termina "com ressalvas" por desenho do motor, então a tela avisa que o estado final do workflow não distingue nada entre concluídos. Mínimo de 5 execuções terminadas por célula (o do P2-6, `minimumClosedRuns`); abaixo disso a linha diz "N terminadas: faltam M". A tela só mostra contagens, em qualquer amostra: nenhuma taxa, nota, média, ordem nem "melhor/pior". Texto fixo "relação observada, não causa", "não é uma nota de dificuldade" e o limite do registro (`retentionLimit`, 300 entregas por projeto, e `deliveriesRead`, quantas entraram).
    - **Fixture:** `context-deliveries-effect-breakdown.json` (seis workflows de qualidade e tamanho diferentes, três sem contexto, um apply com revisão) e `context-deliveries-effect.json`, que só ganhou a chave. Zod em `shared/schema/context-deliveries.ts` (`breakdown` opcional, valores de qualidade, faixa e status como texto para aceitar um novo do motor). Na tela, "Separar por qualidade do contexto e por tamanho do impacto" (recolhido) logo abaixo da comparação simples da seção "Contexto entregue". Visto só em teste de motor e de tela (jsdom), não no app real.
- **P2-7, evolução do resultado:** `/execucoes` ganhou "Evolução do resultado". Só vira gráfico com 10 execuções terminadas; abaixo disso diz quantas faltam e mostra a tabela. Com estado escolhido nos filtros o gráfico se recusa a comparar e diz como ver. A Avaliação de qualidade já tinha a mesma regra para a taxa de aprovação. Na onda 6 era um ponto por execução, só entre as já carregadas da lista; depois dela o motor passou a agregar (próximo parágrafo).
- **P2-7, agregação por período no motor (2026-12-19, branch `claude/ux-agregacao-por-periodo-548d59`):** novo método de leitura `run.outcomes` (papel aberto, sem modelo, sem escrita), no mesmo recorte da lista e do uso: `projectId`, `kinds`, `from` e `to` (pelo início da execução) mais `utcOffsetMinutes`, o fuso de quem lê em minutos a leste de UTC (o mesmo parâmetro da busca; sem ele vale UTC). Devolve `granularity` (`day`, ou `week` quando o recorte passa de 60 dias, com a semana de segunda a domingo), `buckets` com quantas terminaram como concluída, concluída com ressalvas e com falha (densos, o dia sem execução vem em zeros), `totals` do recorte inteiro e `outsideBuckets`, as terminadas de semanas mais antigas que o teto de 60 baldes (contam nos totais, não nos baldes). Só entram as que terminaram: em andamento, aguardando aprovação, precisando de intervenção, cancelada e interrompida por queda ficam fora. Só contagem; nenhuma taxa, média ou nota. A tela troca a leitura por execução pela do motor (barras empilhadas por dia ou semana, tabela, "faltam N" abaixo de 10, aviso de um dia só), conta todas as execuções do recorte (projeto, tipo e período dos filtros) e lê de novo com Atualizar. Efeito e busca valem só para o histórico, e a tela diz isso. O deslocamento do fuso é um só para o recorte inteiro: numa troca de horário de verão no meio dele, uma execução perto da meia-noite pode cair no dia vizinho. Visto no app real em 2026-12-19 (motor e host recompilados da master, projeto de teste com dados sintéticos): o gráfico por dia e a frase "contado pelo motor, para todo o recorte" batem com as 27 execuções semeadas.
  - **Veredito por execução (2026-12-19, lacuna do P2-7, parte 1):** cada item de `run.list` (e o `run.detail`) ganhou `verdict`, aditivo e opcional, lido do diário que o `RunCatalog` já carrega (sem I/O novo, sem resolver `reviewId`). Forma: `{ source, status, reviewId?, blocking? }`. Em `apply` a fonte é `code_review` e o status é o veredito da revisão gravada no diário (`approved`, `approved_with_warnings`, `rejected`, `inconclusive`, `not_run`). Em `workflow` a fonte é `judge`: `passed`, `below_minimum` (o motor grava `failed`), ou `not_run` quando só consta `JUDGE_NOT_RUN`. Como `Evals` do workflow só é preenchido ao concluir, o juiz é lido primeiro de `Judgment`. `status: "none"` é "aplica, mas esta execução não tem": diário antigo, revisor desligado, ou execução que falhou, foi cancelada, esperou aprovação ou foi interrompida (nunca se deriva veredito de estado `completed`, de PR, de checks nem de decisão de entrega). **"Não se aplica" é `verdict: null`** (qualquer outro tipo: revert, assistant, investigation, routine, assessment, security, idea, infrastructure, agent, validate); campo ausente é motor anterior a este campo, sem dado. Escolhi o nulo, e não um segundo campo `verdictApplies`, porque um só campo não deixa o par "aplica" e "veredito" ficar incoerente. A tela escreve três coisas diferentes: "Revisão de código: Sem veredito", "Não se aplica" (texto quieto, sem chip, para a coluna não parecer dado faltando) e, com motor antigo, nada. Fontes nunca se somam nem se comparam. Golden `run-list-verdict.json` (uma execução de cada fonte, juiz que não rodou, sem revisão e um tipo sem veredito); `run-list.json`, `run-list-estimate.json` e `run-detail.json` só ganharam a chave.
  - **Na tela:** coluna "Veredito" na tabela de `/execucoes`, com a fonte dita ("Revisão de código", "Avaliação por modelo"; nunca um chip só "Aprovada") e a ajuda: o veredito do apply é "da revisão ao fim da execução" porque a revisão lê a pasta de trabalho inteira, não só o que a execução escreveu; a avaliação por modelo julga o plano e a resposta, não o código, e não decide o resultado. `reviewId` podado (100 por projeto) não quebra a linha: o chip vale, só não há link. Legenda: o veredito cobre só aplicar mudanças e workflow; trabalho de agente pela IDE ou pelo MCP não aparece.
  - **Série de veredito (parte 2, depois do `run.outcomes`):** nova seção "Veredito por execução" abaixo da evolução do resultado, com seletor de fonte, uma por vez, e nunca somadas. Régua da revisão de código: reprovada, inconclusiva, aprovada com ressalvas, aprovada; do juiz: abaixo do mínimo e atingiu o mínimo. "Não rodou" fica fora da linha (a fonte não olhou, não é veredito) e é contado à parte, como "sem veredito", "não se aplica" e "com veredito só da outra fonte"; status novo do motor conta como sem veredito. A altura só ordena, a tela diz que a distância não mede nada. O mínimo de 10 conta só execuções COM veredito daquela fonte; abaixo disso diz quantas faltam e mostra a tabela (Quando, Tipo, Veredito). **Lê os itens já carregados da lista, não o período todo**, porque `run.outcomes` não traz veredito, e a tela diz isso. Na seção da evolução do resultado, uma nota explica que todo workflow concluído aparece como "Concluída com ressalvas" por desenho do motor, qualquer que seja o juiz; o estado final do workflow não mudou.
  - **Correção de texto (2026-12-19):** o indicador "Modelo" do painel de uma execução sem uso de modelo escrevia "Sem dados"; passou a "Sem dado" (era a única ocorrência de valor ausente em `features/runs`; "Sem dados para exibir" do gráfico é frase de área vazia e ficou).

Lacunas que o motor ainda tem para estes itens:

- **Grafo no resultado do workflow:** feito para execuções novas (ver P2-3). Visto no app real com o Python da master: o grafo é gravado no diário e volta depois de reiniciar o host; como o impacto não vai para o disco, o bloco volta sem a lista de áreas, e a tela agora o mantém sob o título "Impacto técnico". Continuam faltando: comparar o gravado com o mapa de agora (adicionado e removido, que a tela não faz de propósito), reconstruir o passado de execuções antigas (elas ficam sem dado, e a tela diz isso) e ver o fluxo com um projeto de verdade. O mapa só registra relação que consegue provar e corta em 400 arestas por arquivo sem sinal, então o gravado nunca prova ausência de dependência.
- **Busca:** o filtro por área já vale dentro do índice e a contagem por área vem do motor, mas a contagem para em 50 por área (não é o total da área), vale para a pergunta inteira com os sinônimos do glossário (não inclui o que a segunda rodada de nomes de código e ponte de idioma, nem o canal de símbolos, acharia) e conta antes de conferir cada trecho contra as regras de agora, então pode passar do que a lista entrega (o caso mais claro são os trechos de fontes externas, que o índice trata como arquivo e o motor nunca entrega: ocupam vaga e entram na contagem de arquivos). Total real exigiria o índice contar sem o corte, o que o ranking por relevância não faz. Escolher uma área é uma segunda busca no motor (a da área), sem cache entre elas. Sem `areas` no pedido o motor segue com o corte de antes (usado pelo mapa). Visto no app real em 2026-12-19 (motor e host recompilados da master, projeto de teste com dados sintéticos): os chips mostram a contagem por área e escolher uma área troca a lista (Decisões 3 listou 3, Referências 1 listou 1).
- **Origem da decisão:** decisões anteriores à onda 6 ficam sem origem; só novas decisões e as do plano de modernização a trazem.
- **Efeito do contexto:** o motor não guarda o que cada entrega continha em texto, então a qualidade do contexto só se lê por sinais do registro (item de fora por falta de espaço e fonte velha na hora da entrega), nunca por relevância ou suficiência. Não existe dificuldade da tarefa: o `breakdown` usa o tamanho do impacto (arquivos citados), que só o workflow grava e só desde que o motor passou a gravar o grafo (as outras execuções ficam em "Sem dado"), cortado em 5 sem modelo e em 8 com modelo, e que não mede dificuldade. As faixas e o corte (4) são convenção, sem calibração com dados reais. O veredito é de uma fonte por tipo (juiz em workflow, revisão de código em apply) e a revisão lê a pasta inteira, não só o que a execução escreveu. Só vê as entregas do registro (300 por projeto), e cada célula cruzada precisa de 5 terminadas, o que num projeto pequeno quase nunca acontece: a tela mostra quantas faltam. Com isso a comparação continua observacional.
- **Evolução do resultado:** a agregação por período passou a ser do motor (`run.outcomes`), então o gráfico já não depende das páginas carregadas. Continua faltando: o resultado é o estado da execução, não o veredito da revisão (outra frente); a conta por dia ou semana não separa por efeito nem por busca (esses filtros são só da lista); o fuso é um deslocamento fixo por leitura (sem horário de verão dentro do recorte); mais de 60 semanas perdem as mais antigas dos baldes, só nos totais; e o gráfico foi visto no app real (2026-12-19) com o motor novo.
- **Veredito por execução:** cobre só `apply` e `workflow`. A Revisão da Qualidade (`quality.review.*`), a decisão de entrega e o resultado do PR não têm `runId`, e o `headCommit` não é gravado nas revisões, então não dá para ligar nenhum deles a uma execução; gravar `runId` e `headCommit` nas revisões é o que estenderia o veredito além desses dois tipos. A agregação de veredito por período no motor (como `run.outcomes` faz para o estado) não existe: a série por fonte lê só os itens já carregados da lista (25 por página), então o gráfico de veredito não cobre o período todo e muda ao carregar mais. Próxima etapa, se o dono quiser: `run.outcomes` aceitar a fonte e contar veredito no motor. Todo workflow concluído tem estado "Concluída com ressalvas" por desenho do motor, qualquer que seja o resultado do juiz; isso só é explicado na tela, o estado final não mudou. A coluna, a tabela e a série foram vistas no app real (2026-12-19): o chip diz a fonte, uma aplicação "Concluída" com revisão reprovada aparece reprovada, uma execução que falhou com revisão sobrando aparece "Sem veredito", e abaixo de 10 com veredito da fonte a tela diz quantas faltam e mostra só a tabela. A legenda de contagem passou a dizer "N em tipos de execução em que o veredito não se aplica", que lê bem também quando N é zero.

### P1: melhorias estruturais

| # | Mudança | Dado |
| --- | --- | --- |
| P1-1 | `/pedido` em duas colunas, opções visíveis, bloco "O que será enviado" | front |
| P1-2 | Abas da Execução (Resumo, Evidências e avaliação, Detalhes técnicos) | front |
| P1-3 | `EventTimeline` com hora e duração entre fases (`events[].at`), agrupando trechos | front (se `at` vier; senão só ordem) |
| P1-4 | Resumo do projeto em abas, "Pontos de atenção" e KPIs com barra | front (feito na onda 3) |
| P1-5 | `DataTable` única de execuções com filtros, duração e tokens (`RunItem`) | front |
| P1-6 | Navegação: "global × projeto", `meta` coerente, moldura e vazios comuns | front (feito na onda 4) |
| P1-7 | Contexto entregue: painel de detalhe, `DeliveryFlow`, filtros e resumo | front |
| P1-8 | Conhecimento: visão geral e regrupamento da lateral | front |
| P1-9 | Avaliação com layout pronto para vários juízes; mostrar `verdict` e `tokens` | front |
| P1-10 | Contagem de usos por regra automática | motor/auditoria (feito na onda 5) |

### P2: evoluções

| # | Mudança | Depende de |
| --- | --- | --- |
| P2-1 | Lista de decisões (tabela, filtros por origem e período, projeto) | motor expor a lista (feito na onda 6) |
| P2-2 | Busca inteligente no Conhecimento | motor de busca por área (feito na onda 6; filtro dentro do índice e contagem por área, até 50, feitos depois, sem total real da área; nota dos trechos retidos lista os motivos possíveis, o motor só devolve o total) |
| P2-3 | Diagrama de dependências e arquivos afetados | grafo no resultado do workflow; `KnowledgeMap.relations` como base (feito na onda 6; o grafo gravado na execução também, falta a comparação com o mapa de agora e o dado de execuções antigas) |
| P2-4 | Frescor por evidência ("não verificada") | `freshness` na evidência da execução (feito na onda 5) |
| P2-5 | Estimativa de duração e progresso | histórico de duração (feito na onda 5, como faixa típica; sem barra de progresso) |
| P2-6 | Efeito da entrega de contexto no resultado | métrica nova no motor (feito na onda 6; aberto por qualidade do contexto e por tamanho do impacto em 2026-12-20, ver P2-6) |
| P2-7 | Gráfico de evolução do resultado por dia ou semana | pelo menos 10 execuções (decisão já registrada para QA; feito na onda 6; agregado pelo motor desde `run.outcomes`; veredito por linha e série de veredito por fonte feitos depois, sobre as execuções já carregadas) |

**Não recomendado:** nota única de saúde do projeto; barra de progresso percentual; custo em dinheiro (o contrato não tem).

---

## 7. Teste dos 10 critérios finais

| # | Critério | Onde a proposta responde |
| --- | --- | --- |
| 1 | Criar pedido sem conhecer engenharia | Tela 4: objetivo grande, sugestões, opções com consequência escrita |
| 2 | Entender o que o Spock analisou antes de iniciar | Tela 4/5: coluna "Antes de iniciar" com projeto e "O que será enviado" |
| 3 | Ver o planejamento e as dependências | Tela 2: fluxo, impacto funcional/técnico; dependências em P2-3 |
| 4 | Acompanhar sem interpretar logs | Tela 2: resumo executivo e fases; logs só em "Detalhes técnicos" |
| 5 | Saber o que o Spock fez e o que as ferramentas externas fizeram | Seção 2: `ActorMark` em toda etapa |
| 6 | Entender como foi avaliado | Tela 3: "Como isto foi verificado" |
| 7 | Consultar evidências e limitações | Tela 3 |
| 8 | Identificar problemas e riscos | "Pontos de atenção", "Atenção (N)", estados com limitações |
| 9 | Compreender o resultado final | Resumo executivo e estado "Comprovado" com critério explícito |
| 10 | Consultar o conhecimento produzido e reutilizado | Telas 10 e 11, com link da execução para as entregas |

## 8. O que não foi verificado

- Nenhuma tela foi renderizada. O defeito de layout da tela 11 (C4) é leitura de CSS e precisa de confirmação visual antes de ser tratado como bug.
- Não li `run.ts` inteiro: os campos `steps[]`, `evals` e `review.verdict` por execução precisam de conferência antes de implementar P0-7 e o selo "Comprovado".
- A explicação da pontuação como "fusão de rankings" é inferência do valor da fixture; deve ser confirmada com quem mantém a busca (P0-6 mostra posição, que vale de qualquer forma).
- Os perfis de uso filtram o menu; a regrupagem (tela 9) precisa respeitar `profiles` em `navigation.tsx`.
- Esta proposta não foi validada com pessoas de Produto. Os critérios da seção 7 são o roteiro de teste de usabilidade sugerido.
