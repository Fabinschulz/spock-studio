# Tela única do ciclo de engenharia (EP-13)

Uma linha do tempo por tarefa, com as sete etapas do ciclo (Demanda, Planejamento, Engenharia, Qualidade, Pull request, QA,
Entrega) e uma visão geral com uma linha por tarefa. A tela **só lê**: nenhuma decisão passa por ela, exceto as que o painel de
Entrega já oferecia (aprovar a avaliação do Spock, pedir alterações, rejeitar), montado por composição.

Rotas: `/ciclo` (visão geral) e `/ciclo/:chave` (uma tarefa). Menu: Trabalho → Ciclo de engenharia. Na Execução, um link
"Ver o ciclo completo desta tarefa" aparece quando a tarefa do ciclo existe.

## 1. As 10 perguntas

O roadmap diz que a tela "responde às 10 perguntas da visão geral", mas **a lista original não está em nenhum documento do
repositório**. As dez abaixo foram **reconstruídas** a partir das dez lacunas do §7 de
[engineering-pipeline-audit.md](engineering-pipeline-audit.md), cada lacuna virando a pergunta que a tela precisa responder.
Se a lista original existir fora do repositório, ela deve substituir esta e a tabela do §5 deve ser refeita.

| # | Pergunta | Lacuna de origem (§7 da auditoria) |
| --- | --- | --- |
| 1 | Em que etapa a tarefa está e o que o Spock sabe do estado dela? | 1. Sem entidade de tarefa nem máquina de estados |
| 2 | O ticket foi lido por inteiro (descrição, comentários, anexos, subtarefas)? | 2. Ticket incompleto |
| 3 | Que contexto o agente recebeu, e o que ficou de fora? | 3. Contexto recuperado, mas não entregue |
| 4 | Onde a tarefa está no plano (classe, dependências, paralelismo) e quais outras tarefas dependem dela? | 4. Multi-tarefa inexistente |
| 5 | Onde está o PR e o que significa aprovar cada coisa? | 5. PR fora do Spock |
| 6 | Os gates passaram? Há avaliação final e o que ela mediu? | 6. Qualidade sem gate duro nem avaliação final |
| 7 | O QA foi preparado e há relatório ligado à tarefa? | 7. QA desligado do ciclo |
| 8 | As integrações e permissões estão prontas para esta tarefa? | 8. Sem pré-checagem |
| 9 | A entrega já foi rejeitada ou iterada, e o que se aprendeu? | 9. Sem aprendizado governado nem ciclo de rejeição |
| 10 | O que é real, o que foi só declarado e o que ninguém produz? | 10. Nada provado com agente real |

## 2. Inventário: o que existia

Os cartões do ciclo estavam espalhados na página de Execução, cada um ligado ao EP que o criou.

| Cartão / dado | Onde estava | Como entra na tela única |
| --- | --- | --- |
| Resumo dos passos (`PipelineTaskSummary`) | Execução | Continua lá; a tela única deriva as etapas do mesmo `pipeline.task.sync` |
| Conferência prévia (`PreflightCard`) | Execução | Dentro da etapa Demanda, montado só quando a etapa é aberta |
| Painel do PR (`PullRequestPanel`) | Execução | Dentro de Pull request |
| Passagem para o QA (`QaHandoffCard`) | Execução | Dentro de QA (props opcionais `fallback` e `onRead`) |
| Painel de decisão (`DeliveryDecisionPanel`) | Execução | Dentro de Entrega (prop opcional `onChanged`) |
| Detalhe do plano (`planning.get`) | Sem tela por tarefa | Dentro de Planejamento |
| Indicadores e gates do EP-6 (`quality.delivery.evaluate`) | **Sem tela nenhuma** | Dentro de Qualidade |
| Execution Trace por sessão | Histórico do projeto | Em "Detalhes técnicos", filtrado pelo `traceId` |

Premissas conferidas antes de desenhar:

- **"Execution Trace sem tela" era meia verdade.** `SessionTraces` já mostra as sessões da IDE por projeto. O que faltava era
  filtrar por tarefa (`traceId` = `taskId`). Foi reaproveitado, não reescrito.
- **Os indicadores e gates do EP-6 não tinham tela.** O comentário de `quality-delivery.ts` ainda diz isso.
- **O campo "quem alimenta cada passo" existia só no motor** (`AgentTaskPolicy.FeedOf`) e não chegava à tela. Ver §3.6.
- Os 16 passos reais são `intake, context, feasibility, knowledge, impact, risk, tech_plan, plan_validation, workspace,
  implementation, tests, code_review, judges, evals, evidence_consolidation, pr_prepare`.

## 3. Desenho

### 3.1 Rota própria, não aba da Execução

Decisão: rota própria. Motivos: (a) o ciclo é **por tarefa** e sobrevive a uma execução; (b) a aprovação do plano abre tarefas
**sem execução**; (c) a visão geral de várias tarefas não pertence a uma execução; (d) a Execução muda em uma linha só (o link),
sem risco para a frente paralela de QA.

### 3.2 As etapas e os passos do contrato

| Etapa | Passos do contrato | Observação |
| --- | --- | --- |
| Demanda | `intake` | |
| Planejamento | `feasibility, knowledge, impact, risk, tech_plan, plan_validation` | |
| Engenharia | `context, workspace, implementation, tests` | `context` fica aqui porque é o contexto **entregue** ao agente |
| Qualidade | `code_review, judges, evals, evidence_consolidation` | |
| Pull request | `pr_prepare` | |
| QA | não é passo: vem dos artefatos `qa_handoff` e `qa_report` | |
| Entrega | não é passo: vem das decisões da pessoa (`pipeline.decision.get`) | |

O motor exige a ordem estrita dos 16 passos. Logo, **uma etapa pode esperar um passo de outra** (por exemplo, `context`, em
Engenharia, vem antes de `feasibility`, em Planejamento). A tela diz isso pelo nome da etapa em vez de esconder.

### 3.3 Regras de estado

Cada etapa tem um dos sete estados: Pendente, Em andamento, Concluída, Bloqueada, Dispensada (com o motivo), Falhou e **Sem
dado**. Regras, em ordem:

1. Todos os passos dispensados: Dispensada, com o motivo do motor.
2. Só passos opcionais: Dispensada se nenhum começou; senão Em andamento ou Concluída, sem exigir nada.
3. Algum passo falhou: Falhou. Algum bloqueado: Bloqueada. A próxima ação aponta para esse passo, não para o primeiro pendente.
4. Todos os obrigatórios feitos: Concluída.
5. O que falta é **só** o que ninguém produz (`no_producer`): **Sem dado**, nomeando os passos.
6. Algum feito ou rodando: Em andamento. Senão, Pendente.

Sem tarefa no ciclo, as sete etapas ficam Sem dado. **Nunca verde por omissão.** O estado é sempre dito em texto, não só em cor.

QA: relatório ligado = Concluída (o veredito fica no relatório); passagem lida e sem interface = Dispensada; passagem lida = Em
andamento; implementação não feita = Pendente; implementação feita e passagem nunca lida = **Sem dado**.
Entrega: decisões ilegíveis = Sem dado; sem decisão = Pendente; limite de iterações = Bloqueada; última decisão "aprovar a
avaliação" = Concluída; demais = Em andamento.

### 3.4 As três aprovações são distintas

"Aprovar a avaliação do Spock" é a única que acontece aqui (etapa Entrega). "Aprovar o pull request" e "fazer o merge" são
**no provedor, fora do Spock**, e a etapa Pull request mostra o aviso com as três lado a lado. Concluir Entrega não conclui
Pull request (há teste).

### 3.5 Carregamento preguiçoso

O conteúdo de cada etapa só é montado quando a pessoa a abre. Isso importa por correção: ler a passagem para o QA
(`quality.handoff.prepare`) **registra um artefato** na tarefa, e a conferência prévia e a leitura do PR chamam o provedor. Abrir a
tela não pode gravar nem chamar nada além de `pipeline.task.sync` e `pipeline.decision.get`. Os testes afirmam isso.

### 3.6 Mudança no motor: `feed` na prontidão

`readiness` de cada passo ganhou `feed` (`spock_observes`, `person_decides`, `agent_declares`, `no_producer`), vindo da
mesma tabela do motor (`AgentTaskPolicy.FeedOfStep`). É aditivo; no UI o campo é opcional, e sem ele o passo não ganha dono
inventado. Fixtures `pipeline-task-create|progress|sync` regeneradas pelo motor.

### 3.7 Detalhes técnicos e o que o rastro não sabe

Área recolhida que só lê quando aberta: histórico de transições da tarefa (30 mais recentes) e as sessões da IDE com
`traceId` igual ao `taskId`. Sessões sem identificador são **contadas**, não atribuídas. A lista "O que o Spock não vê nestas
sessões" (`handoff_not_recorded`, `tests_not_observed` etc.) aparece sem suavização.

### 3.8 Visão geral multi-tarefa

Uma linha por tarefa (limite de 25, com aviso de quantas ficaram de fora), uma coluna por etapa em texto, etapa atual, e
"Plano e bloqueios" (classe no plano, dependências, conflitos, bloqueios e etapas bloqueadas ou falhas). Só lê, sem
sincronizar. Tarefa ilegível mostra "estado desconhecido", não estados supostos. Nada executa em paralelo.

## 4. O que a tela deixa claro que **não tem produtor**

*(Atualizado em 2026-12-13, ticket "passos do ciclo sem produtor".)* Quando esta tela foi entregue, juízes (`judges`), evals (`evals`) e risco
(`risk`) não tinham produtor. Agora o Spock lê os três de registros que já grava (juízes determinísticos da revisão, evals do Harness rodados depois da mudança,
risco derivado do pedido) e o motor não devolve mais `no_producer` para nenhum passo; o aviso "Sem produtor no Spock" da etapa Qualidade só aparece se um passo voltar a
ficar sem fonte. Os dois passos que continuam sem fonte no Spock, **viabilidade** e **plano técnico**, seguem declarados pelo agente e a tela os marca com
"Sem produtor no Spock: motivo" (etapa Planejamento e cartão da Execução). Quando o Spock leu e não achou o registro, a linha do passo mostra o motivo que o motor
devolveu em `pipeline.task.sync` (por exemplo "eval não executado: …"). Mapa completo em
[harness-orchestration-architecture.md](harness-orchestration-architecture.md#quem-escreve-cada-passo-mapa-final-depois-do-ticket-de-lacunas-2026-12-13).

## 5. Avaliação heurística

Feita por mim, lendo a tela montada nos testes, contra as dez perguntas. Custo em cliques a partir de abrir a tela de uma
tarefa (para chegar a ela: 1 clique no menu e 1 na linha, ou 1 clique no link da Execução).

| # | Onde a tela responde | Cliques | Observação |
| --- | --- | --- | --- |
| 1 | Resumo (região de status) e faixa de etapas | 0 | Frase "Etapa atual: X (estado). Próxima ação" |
| 2 | Demanda: evidência "N comentários, N anexos, N subtarefas" | 0 | O texto do ticket nunca é guardado nem mostrado |
| 3 | Engenharia: evidência "Contexto entregue: N fontes, N itens de fora" | 0 | Papel e lista omitida: 1 clique |
| 4 | Planejamento (1 clique) e coluna "Plano e bloqueios" da visão geral (0) | 0 a 1 | Só existe com plano aprovado; sem plano, diz "Sem plano de várias tarefas" |
| 5 | Pull request: aviso das três aprovações | 1 | Estado do PR em evidência: 0 |
| 6 | Qualidade: gates, indicadores, opiniões e limitações | 1 | Sem revisão registrada, diz que não há o que medir |
| 7 | QA: estado em 0; cartão da passagem em 1 | 0 a 1 | |
| 8 | Demanda: conferência prévia | 1 | |
| 9 | Entrega: decisões em evidência (0); histórico e lições (1) | 0 a 1 | |
| 10 | "Visto pelo Spock" × "Declarado pelo agente", "Sem dado", aviso de passos sem produtor, lista do que o rastro não vê | 0 a 1 | **Parcial:** a tela não diz se o agente é real, isso é fato da rodada, não do dado |

Problemas achados e corrigidos nesta passada:

- O motivo de um passo bloqueado ou que falhou se perdia (só o de dispensados era guardado): corrigido, com teste.
- A "próxima ação" apontava para o primeiro passo pendente mesmo havendo um bloqueado ou com falha: corrigido, com teste.
- Âncora `#` em "Ir para Entrega" brigaria com o roteador: virou botão que move o foco para a etapa.
- Ler a passagem do QA ao abrir a tela gravaria um artefato: conteúdo preguiçoso (§3.5).
- Texto "Declarado por o agente": corrigido para "Declarado pelo agente".
- Uma etapa pode esperar passo de outra por causa da ordem estrita: a lacuna cita a etapa.

Problemas conhecidos, não corrigidos:

- Os painéis reaproveitados trazem os próprios títulos de nível 2 dentro de uma etapa; o axe não reclama, mas a hierarquia de
  títulos não é a ideal. Mudar exigiria tocar nos painéis de outras frentes.
- A visão geral tem nove colunas e rola na horizontal em janelas estreitas (a região rolável tem nome e foco).

## 6. Acessibilidade e responsividade

Cada etapa é um item de lista com título de nível 2 numerado; o botão de abrir tem `aria-expanded`, `aria-controls` e nome com
a etapa; o resumo é uma região de status (anuncia a etapa atual quando muda); o estado é sempre texto; "Ir para Entrega" move o
foco. A tabela tem legenda e cabeçalhos de linha e coluna. O axe passa no detalhe (recolhido e com etapas abertas) e na visão
geral. Layout em colunas flexíveis que quebram linha (WCAG 1.4.10).

## 7. O que foi visto e o que não foi

**Visto no navegador (preview temporário, já removido):** o detalhe de uma tarefa e a visão geral montados com a fixture do motor e um
dublê no lugar do motor (a rota real exige o host Tauri e mostra "Disponível apenas no aplicativo desktop" no navegador). Vi o
cabeçalho, a faixa de etapas, as etapas Demanda, Planejamento, Engenharia e Qualidade (esta aberta) e a visão geral em 375 px,
onde a tabela rola na horizontal. Isso **não** é o aplicativo real: sem host, sem motor, sem projeto real, só desktop escuro e uma
largura estreita; as etapas PR, QA e Entrega abertas não foram vistas no navegador, só em Vitest. O preview mostrou uma
inconsistência da própria fixture (prontidão estática com a tarefa alterada à mão), não da tela.

## 8. O que **não** foi validado

- **Nada com Jira, GitHub ou agente reais.** Tudo roda sobre fixtures geradas pelo motor e dublês.
- **Contraste de cor:** o jsdom não calcula estilo; o axe roda sem a regra de contraste.
- **Leitor de tela real** (NVDA, VoiceOver) e uso só por teclado em máquina real: só a estrutura foi verificada.
- **Estudo de UX com pessoas:** esta avaliação é minha. Só um teste com pessoas diz se acham o item no menu, entendem
  "Sem dado" e "Declarado pelo agente", se preferem tudo aberto lado a lado, e quanto tempo levam para responder cada pergunta.
- **Lista original das 10 perguntas:** reconstruída (§1).
- **Escala:** a visão geral lê um arquivo por tarefa; acima de 25 mostra só as primeiras.
- **`actor` não autenticado:** o motor não prova quem decidiu; a tela mostra o que está gravado.
- **Produtores de juízes, evals e risco:** não existem (§4).

## 9. Como conferir

Testes: `desktop/ui/src/features/engineering-cycle/` (domínio, detalhe, visão geral, página). Fixtures:
`contracts/fixtures/golden/pipeline-task-*.json`, `quality-delivery-evaluation.json`, `planning-approve.json` e
`contracts/fixtures/timeline/traces.json`.
