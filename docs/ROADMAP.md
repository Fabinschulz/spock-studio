# O que ficou pendente

> Levantamento de 2026-11-25, feito ao encerrar o redesign do workspace e a jornada Configurar. Junta num lugar só o que
> os roadmaps de cada área deixaram em aberto. O detalhe, o critério de aceite e o histórico continuam no documento de
> origem, citado em cada item. Quando um item for entregue ou decidido, atualize a origem e tire a linha daqui.

## 1. Em andamento

| Item | Situação | Onde |
| --- | --- | --- |
| `@mariliz/ui-kit` por padrão em projeto React novo (2026-12-18) | **Em PR (aberto contra o master, sem merge):** uma rodada real gerou um painel React+Vite sem biblioteca de componentes: a pergunta de design system ficou aberta, o requisito de acessibilidade (NFR-02) nunca virou decisão nem critério verificável, o esqueleto não trazia kit, tema, fonte nem rotas, e nenhum juiz olhava a interface. Agora: (A) a decisão de design system é bloqueante no desenho de projeto web (`InterfaceChecks`, `.spock/arquitetura/interface.json`, opção recomendada `@mariliz/ui-kit`, alternativa "outra identidade, qual"), ligada aos requisitos de qualidade; (B/F) a regra de React do Harness e o prompt do agente (restrições do brief) seguem a decisão; (C) catálogo na 0.11.1 com critérios objetivos no lugar de "quando compatível", e a ferramenta de padrões oferece o kit em projeto novo, não só avisa quando já é usado; (D) esqueleto com kit e peers em versão exata, Provider, tema, fonte Lato, roteador, formulário com zod, tela de partida e teste de acessibilidade com axe, com as conferências `kit-deps`, `kit-provider` e `kit-a11y`; (E) juiz de interface determinístico `QR-UI-001` a `QR-UI-004` (sem o kit, HTML cru, sem Provider, sem teste de acessibilidade), só com decisão, nunca bloqueia sozinho. **Provado:** grupos focados do motor (desenho, Harness, brief, revisão, entrega, esqueleto) e o esqueleto de verdade (`npm install`, build, lint e 3 testes com axe num projeto temporário); **não provado:** suíte inteira do motor (fica para o CI), rodada real com agente e modelo, Linux e macOS, app real. **Para depois:** mover as versões do kit para o catálogo de lançamentos (hoje constantes em `ScaffoldKit`); juiz sobre o DOM renderizado (hoje só padrões no diff); contraste (o jsdom não mede); esqueleto para Next | [ARCHITECTURE_REFERENCE_CATALOG.md §4 e §10.2](organizacao/ARCHITECTURE_REFERENCE_CATALOG.md) |
| Reestruturação da plataforma de inteligência (auditoria de 2026-12-17) | **No master (#820, #823 a #828, #832, #834, #836 a #839):** a conversa da Home busca no índice do projeto (`engineering.knowledge_search`, arquivo e linha, texto limitado e sem segredo) e grava as leituras de cada turno com a resposta; o Boot deixa de listar como consultado o passo que só abre tela; menu em seis áreas (Home, Inteligência, Projetos, Qualidade, Conexões, Configurações); dead code de interface removido (23 arquivos no #820, 37 tipos sem uso no #839) e contagem de fichas corrigida para 55. A paleta de comandos manda a frase para a Home, onde o Boot decide (#824). O `bootId` segue do cartão do Boot (e do cartão de pedido de tarefa) até o diário da execução e o rastro da tarefa do ciclo (#825, #828); o Execution Trace mostra o Boot de origem e a cadeia de retomada (#827, #832); o Boot guarda de volta os `runIds` que nasceram dele (#834). A retomada do Boot não refaz o passo que altera algo e foi interrompido no meio (#826). MCP só de leitura, sem IDE real ainda: `spock_harness_rules`, `spock_architecture_state`, `spock_harness_evals`, `spock_review_history`, `spock_assessment_history` e `spock_security_scan` (#823); limite de 60 chamadas por 60 s por ferramenta (`RATE_LIMITED`), prazo de 180 s por chamada (`TIMEOUT`) e busca sem resultado na trilha (#836, padrões conservadores, não medidos). A citação de fato `@context/` deixa de descartar a saída já paga (#837, defeito do runtime Python). O juiz de dependências lê o mapa do índice e diz o motivo verdadeiro quando não roda (#838). **Provado:** xUnit e Vitest de cada fatia e, no Python, a suíte inteira (551) e a busca de ponta a ponta com o índice real e modelo simulado; **não visto no app real, sem IDE real, sem modelo real, suíte inteira do motor não rodada numa só passada.** **No master (#842):** o motor grava o turno do Boot na conversa quando o Boot termina (`BootTurnRecorder`; `boot.start` e `boot.resume` aceitam `sessionId`, `boot.start` também `continuesTurn`), e a interface deixa de gravar; o mesmo `bootId` nunca entra duas vezes e Boot de IDE ou rotina não grava turno de propósito (o pedido de um agente não é fala da pessoa). Suíte do motor completa passou (6494); não visto no app real; um Boot que a queda do motor deixa em andamento só entra na conversa quando for retomado. **Abertas:** registro da IDE em escopo de usuário e clone com o mesmo `project.id` (item 6, decisão do dono); leitura de lições pelo MCP (decisão do dono); `pipeline.task.open` não grava o `taskId` no Boot; 19 métodos de protocolo sem chamador na interface, mantidos por terem handler, papel e outro consumidor | [auditoria-2026-12-17-plataforma.md](universal-intelligence/auditoria-2026-12-17-plataforma.md) |
| Contexto do trabalho e bloqueantes na Home (2026-12-17) | **Mergeado (#859):** a pergunta "o que está bloqueando/impedindo/pendente" deixa de cair em "Não encontrei uma capacidade…". Causa: o reconhecedor do Boot casa palavra inteira (faltavam "bloqueantes", "pendências", "impedindo"), nenhuma capacidade lia branch, PR, tarefa e documentos juntos, e `ChatTools.MaxTools` (32) cortava ferramentas sem avisar. Agora: `engineering.work_context` e `engineering.blockers` (só leitura, papel `open`), contexto tipado com origem, data e confiança (`WorkContextService`), investigação por documentos, PR sincronizada, tarefa e evals do Harness (`BlockerInvestigator`), matriz na Home com evidência e fontes consultadas; funciona sem Jira e sem modelo; teto de ferramentas 48 ([ADR-0021](architecture/adr/0021-contexto-do-trabalho-e-bloqueantes.md)). **Provado:** 19 casos do motor, 7 testes da matriz contra o golden do motor, Vitest completo (4016), suíte do motor sem as 4 falhas causadas pela mudança (corrigidas); **não visto no app real, sem modelo, GitHub nem Jira reais, `cargo` não rodado.** **Abertas:** comentários de revisão pendentes (a mensagem de `NoMatch` do Boot já não nega a capacidade: ela diz que as palavras não bateram e nomeia as fichas mais próximas, testada no motor, não vista no app); testes de cada falha de integração; expor ao MCP (decisão do dono); agentes, Judges e LangGraph seguem só por handoff; limpeza de código morto não feita | [auditoria-2026-12-17-recuperacao-da-inteligencia.md](universal-intelligence/auditoria-2026-12-17-recuperacao-da-inteligencia.md) |
| Fatias da matriz de bloqueantes (2026-12-17) | **Mergeado (#866):** testes dos cenários E e F do aceite (motivos de falha da integração diferenciados, Jira não chamado em pergunta de repositório/PR) e o relatório passa a dizer que os comentários de revisão da PR não são lidos (a sincronização guarda só a contagem; estender pede GraphQL e guardar texto de terceiros, decisão separada). Defeito achado e corrigido: duas fontes com falha geravam dois itens com o mesmo id. **Não visto no app real, sem GitHub/Jira reais; escolher a ferramenta continua sendo do modelo e não foi medido.** |
| Conversa da Home entrega o trabalho do Boot (2026-12-17) | **Mergeado (#861, #862):** um comando como "revisar as alterações antes do commit" deixa de gastar uma chamada ao modelo só para ouvir "faça na tela": `conversation.turn` devolve `boot_work` e a Home segue com o Boot, que roda com progresso, parada e permissão (emenda 9 da [ADR-0020](architecture/adr/0020-turno-de-conversa-com-ferramentas.md)). Só comando sem "?", com frase de peso no léxico (≥ 8) e ficha que a conversa não executa; pergunta sobre o assunto fica com o modelo. **Provado:** testes do motor (4 casos novos), da Home (1) e de processo com o motor real e git real (`ConversationProcessTests`, 6: hello, `model_unavailable`, `boot_work`, bloqueantes de uma branch, pergunta natural pelo Boot, canal do agente); `planning.*` também tem teste de processo (`PlanningProcessTests`, 6: hello com prazo, fluxo com git real, ciclo aberto na aprovação, agente recusado, códigos de erro); **não visto no app real, sem modelo real (turno com modelo só com provedor roteirizado); o limiar 8 é palpite conservador, não medido.** **Abertas:** agentes, Judges e LangGraph continuam só por handoff do Boot (a conversa não os chama diretamente, de propósito: prazo de um turno é 420 s e a revisão leva até 30 min); preparação automática do Harness a partir da conversa; fim de entrega único na Home | [auditoria-2026-12-17-plataforma.md](universal-intelligence/auditoria-2026-12-17-plataforma.md) |
| Fim de entrega único na Home (2026-12-17) | **Mergeado (#867):** quando a avaliação da entrega termina (passo de consolidação das evidências feito), o cartão "Resultado da tarefa" da Home vira o "Fim da entrega": o mesmo cartão traz o estado da Entrega como o motor o registrou (espera a decisão, avaliação aprovada por você, alterações pedidas, limite de iterações), o resultado já existente (resumo, arquivos, qualidade, riscos, pull request, cada leitura com origem e limite) e duas ações da pessoa: **Nova análise** (`pipeline.decision.analyze`, regra escrita sem modelo, só lê, não grava) e **Pedir alterações** (formulário com a análise à vista, registra só no envio e reabre só os passos afetados). Não aprova o PR nem faz o merge. Depois, na limpeza do dia, o cartão passou a trazer também **Aprovar avaliação** e **Rejeitar**, e a etapa de Entrega dentro de "Detalhes de cada etapa" deixou de repetir os botões (ver a linha abaixo). Só interface (`DeliveryEndActions`, `deriveDeliveryEnd`), nenhum método novo do motor. **Provado:** Vitest (9 do cartão, 6 do domínio, axe) e as 408 das áreas afetadas; **não visto no app real, sem motor real.** **Abertas:** acompanhamento ao vivo da execução na Home (hoje só em `/execucao/:id`); testes (`test_report`) seguem só pelo que o ciclo registrou | [auditoria-2026-12-17-plataforma.md](universal-intelligence/auditoria-2026-12-17-plataforma.md) |
| Limpeza de código morto e lacunas do dia (2026-12-17) | **Feito, não commitado:** (1) `ReviewScoring` não era código morto, só tinha uso em testes (`ReviewScoringTests`, `ReviewMeasurementTests`, `HarnessConformanceGateTests`): foi movido para o projeto de testes, com o mesmo namespace, e saiu do assembly de produção; `brain-test-data.ts` (11 testes) foi para `features/project/test-support`; os dois `microsoft-agent-framework-assessment.md` não são cópia (um é o resumo de 34 linhas que aponta para a avaliação de 107), nada a remover. (2) Decisão num lugar só na Home: o cartão "Fim da entrega" traz **Aprovar avaliação**, **Pedir alterações**, **Rejeitar** e **Nova análise**; a etapa de Entrega em "Detalhes de cada etapa" deixa de repetir os botões enquanto a decisão está em aberto e só mantém histórico e lições (na tela de execução e quando o cartão não tem ações, o painel antigo segue como era). (3) `planning.*` com índice real: teste de processo monta o índice pelo próprio motor (`engineering.knowledge.refresh`, Python real) e confere que o plano traz os arquivos prováveis só depois dele e que o projeto não é tocado. **Provado:** 205 testes do motor (pontuação, medição, gate, arquitetura), 574 da interface do projeto e 12 do cartão (com mutação que derruba o teste de duplicação), 7 de `PlanningProcessTests` duas vezes e 58 do projeto de integração; **não visto no app real; tracker real e Home contra o motor real seguem fora; o acompanhamento ao vivo da execução na Home não foi feito.** | [auditoria-2026-12-17-plataforma.md](universal-intelligence/auditoria-2026-12-17-plataforma.md) |
| Ticket completo do Jira (EP-1) | Em PR: comentários, subtarefas, componentes, vínculos de todos os tipos, links externos, metadados e download de anexos (10 MB, imagem/PDF/texto, pasta de dados fora do repositório), campo de critérios configurável, método `integration.workitem.prepare` e `spock_work_item_context` com o ticket inteiro por `IdeLevel`. Provado com disco real e Jira simulado; **nada visto num Jira real** (o teste `[LiveFact]` roda com `MARILIZ_LIVE_JIRA_*`). Login com a conta Atlassian (MCP) não lê links externos nem baixa anexos, e diz isso no retorno. Faltam: rodada com Jira real, campo na tela de conexão, limpeza de anexos antigos, quem chama a preparação (EP-2/EP-4), leitura de imagem e PDF (EP-10) | [task-context-extraction.md](engineering-pipeline/task-context-extraction.md) |
| Interpretação de anexos do ticket (EP-10) | Em PR: o motor lê texto e PDF com texto (leitor próprio, com limites) e, só com a confirmação da pessoa e para o provedor que ela viu, a imagem por um modelo com visão (DD-EP-2 e DD-EP-3 decididas em 2026-12-13); a leitura fica presa ao ticket, ao anexo e ao modelo, rotulada como interpretação, e entra no contexto da tarefa, no `spock_work_item_context` e no ciclo; métodos `integration.attachment.list\|get\|interpret` e painel "Anexos do ticket" na prévia da tarefa. **Provado com PDFs e arquivos gerados nos testes e modelo de visão falso; nenhum modelo, Jira ou anexo reais.** Faltam OCR, DOCX/XLSX, a capacidade na pré-checagem e o brief do Boot | [task-context-extraction.md §10](engineering-pipeline/task-context-extraction.md#10-interpretar-o-conteúdo-dos-anexos-ep-10) |
| Rejeição, iteração e aprendizado governado (EP-11) | Em PR: decisões da pessoa (aprovar a avaliação do Spock, pedir alterações, rejeitar) sem confundir com aprovar o PR ou o merge, que ficam no provedor (EP-12); análise crítica por regra (causa: contexto, planejamento, execução, validação ou indeterminada), reabertura só dos passos afetados pelo EP-7, limite de iterações (3, teto 10) e histórico preservado; lições em seis camadas com ciclo proposta → avaliada → versionada → promovida, que só promove com eval sem regressão, versão registrada e aprovação escrita da pessoa, e nenhum método disso chega ao agente pelo MCP. Provado com disco e git reais e os evals de validação do Harness reais; **sem agente real, tela só vista em Vitest**. Faltam: eval para `engineering_lesson`, calibrar as regras com tarefas reais, autenticar quem decide, aplicar a promoção de agente/configuração/Harness (hoje só registra) | [controlled-agent-learning.md](engineering-pipeline/controlled-agent-learning.md) |
| Fluxos internos de Gestão (Portfólio, Andamento, Assistente, Relatório) | Entregues em G-1 a G-7. Portfólio, Andamento (todas as abas), Relatório e Assistente foram vistos com números em 2026-11-29, sobre dados sintéticos semeados na pasta de dados (não há conector falso: GitHub e Jira têm endereço fixo). Sobra a validação com dados reais, que depende de o dono vincular e sincronizar uma ferramenta (DG5): campos reais, limite de chamadas e repositório grande | [workspace-unificado.md §10](redesign/workspace-unificado.md) |
| Fluxos internos de Configurações (Modelos de IA, Diagnóstico, Sobre) | Entregues em CF1 a CF5 (#215 a #221). Sobram: ver os estados que exigem uma chave real aceita ou recusada por um provedor (provedor conectado, com erro, finalidades, remover, trocar a chave), a inteligência local indisponível e o botão "Reiniciar o motor" na tela dos modelos sem o app ter sido visto com ele; e a cor da ajuda do `TextField`, que na biblioteca é a cor de destaque e parece link ou sucesso | [configuracoes.md](redesign/configuracoes.md) |
| Escopo antes de Da ideia ao projeto e camada HTTP do esqueleto | Entregues: a tela pergunta o que criar (só frontend, só backend ou os dois), o sistema que já existe (pasta, repositório ou Swagger) e onde o código vive; o escopo entra em todos os prompts, reprova a arquitetura que cria o que não foi pedido, é gravado em `.spock/arquitetura/escopo.json` e o esqueleto o segue (só frontend: sem backend, com `/api` do nginx apontando para `API_UPSTREAM`). Todo frontend React nasce com a camada HTTP (`http` sobre axios, erro de domínio, TanStack Query e alias `@/`), com versões exatas pela política do catálogo. Correções da primeira rodada real (2026-12-17): o esqueleto traz o passo de testes (Vitest, jsdom e Testing Library em versão exata, script `test`, dois testes mínimos e `npm run test` na verificação), e a conferência reprova esqueleto sem teste; a autenticação segue o contrato declarado em `existingApi.auth` (chave em cabeçalho sem renovação, sessão por cookie com renovação, ou nenhuma) e, sem declaração, o esqueleto não cria renovação de sessão e a conferência diz isso; só o frontend num repositório só deste projeto (`repository.layout` dedicated, ou existing-remote/new-remote sem outro projeto na raiz) nasce na raiz, e monorepo continua em `frontend/`. Sobra rodar a jornada com um modelo real e com o agente de uma IDE real, conferir as telas no app, e perguntar autenticação e organização do repositório no formulário de escopo (hoje só o agente grava esses dois campos; o padrão cobre o formulário) | [workspace-unificado.md](redesign/workspace-unificado.md) |
| Mapa do Brain na tela (B3D-6) | Mergeada inteira: a 6a (pergunta sobre a região, #482), a 6b (Harness como categoria, #486 e #489) e a 6c (série de commits por mês no motor, #492; vista Evolução, #497; período no mapa, #501). Sem decisão pendente; sobra só a paginação da busca por conteúdo, que pede um `offset` no `retrieval.search` e é do dono | [BRAIN_3D.md §8.7 e §9](project-brain/BRAIN_3D.md) |
| Aba IDEs em Conexões e resíduos da etapa 2 do ciclo 2 | Um commit na branch `feat/ciclo2-etapas-1-2` do GitHub que nunca entrou no master (o PR #137 foi mergeado antes dele). Precisa de rebase; parte já foi feita por outros PRs (a reversão com `ConfirmAction` entrou no C2 do Configurar) | [SPOCK_IMPLEMENTATION_ROADMAP.md](plataforma/SPOCK_IMPLEMENTATION_ROADMAP.md) |
| Lições da rodada de tarefas reais (via 1: chave de modelo; via 2: MCP + IDE com login em Conexões) | Levantadas em 2026-12-11 em três tarefas de um projeto Angular real: 17 desafios, 3 já corrigidos (#641, #642, #643), 1 com texto obrigatório (#644) e 13 melhorias propostas (M-1 a M-13) com critério de aceite. Primeiras: MCP do projeto certo no ambiente (M-2), tarefa e anexos dentro do pedido (M-4), login da ferramenta do agente em Conexões (M-1). Aguarda a ordem do dono. | `docs/repository-workspace/licoes-da-rodada-de-tarefas-reais.md` |

## 2. Bloqueado pela chave de modelo do dono

Em 2026-11-26 a 28 rodou uma campanha com modelos reais (OpenAI e Anthropic) por um gateway de revenda, com chave temporária
(cancelada pelo dono em 2026-12-01):
evals de gestão, Fase A (passou inteira com `gpt-5.6-sol` e `claude-opus-4-8`), fluxo de engenharia, desenho de IaC,
assistente, revisão de qualidade e o estágio de modelo do Boot. O resultado está em [validacao-real.md](validacao-real.md). Como o gateway não verifica os modelos e oscilou (timeouts e
502), os números servem para achar defeito, não como linha de base definitiva. O que segue espera uma chave oficial com
limite de gasto, ou uma pessoa na frente da tela:

- **Remedir com chave oficial:** as linhas de base dos evals de gestão (`datasets/management-baseline-*.json`, medidas pelo
  gateway) e o teto de ~210 s do gateway, que derrubou a Arquitetura da Fase A com os modelos de topo (com modelos mais
  rápidos ela passou).
- **Fragilidade da Fase A (atenuada, confirmada por uma rodada):** a justificativa da stack da Arquitetura era recusada em
  parte das rodadas nos dois provedores (faltavam os fatores da pergunta 10.1 do frontend). Em 2026-11-29 a recusa passou a
  dizer o motivo por escolha (#252), o prompt pede fatores próprios para o frontend e cada etapa tem três tentativas em vez
  de duas (#270). Na rodada seguinte a Fase A passou inteira nos dois provedores (Anthropic na segunda tentativa da
  Arquitetura, OpenAI na primeira); é uma rodada só, então ainda não mede a taxa. "Gerar de novo" na tela refazia o
  mesmo pedido e repetia o erro; agora o motor guarda, só na memória do processo, as verificações que a última geração
  daquelas mesmas entradas não passou e as leva já na primeira tentativa da seguinte (sem mudar o contrato nem a tela).
  Falta confirmar com modelo real que a segunda geração converge mais.
- **Confirmar com modelo real:** a resolução de citações de trecho (#248) e a chave repetida no JSON (#247) foram
  mergeadas sem rodada que as exercitasse; nenhuma das duas voltou a aparecer nas rodadas seguintes.
- **Teto do fluxo de engenharia (decidido em 2026-11-29):** o padrão subiu de 8.000 para 20.000 tokens por execução
  (`ModelBudgets`, ajustável de 2.000 a 64.000 em Configurações). Com 8.000 o juiz por modelo não rodava
  (`MODEL_BUDGET_EXCEEDED` e `JUDGE_NOT_RUN`) em quase toda execução com modelo de topo. Falta uma rodada com modelo real
  para confirmar que o juiz passa a rodar e medir o gasto médio por execução. Em 2026-11-29, pelo aplicativo e com o teto de
  20.000, o juiz **continuou sem rodar** (o planejamento e a arquitetura, 2 chamadas, contaram 23.633 tokens de entrada),
  porque o gateway soma uns 10 mil tokens de cache a cada chamada. Numa rodada de testes vivos no mesmo dia, com o prefixo
  do gateway menor na Anthropic (cerca de 4 mil tokens), o juiz **rodou nas 3 execuções** da `claude-opus-4-8` (notas de 4 a
  5), sem `MODEL_BUDGET_EXCEEDED`; com a OpenAI (prefixo de uns 10 mil) rodou em 1 de 3. O teto novo ajuda, mas o resultado
  depende do que o provedor ou o gateway acrescenta por chamada. Só com chave oficial dá para medir o gasto real.
- **Rodados com a Anthropic em 2026-11-29** (`claude-opus-4-8`, pelo aplicativo): Modelos de IA com os dois provedores,
  Da ideia ao projeto, Revisão de código, Pedido de engenharia, Assistente (resposta direta e em etapas) e o Assistente de
  vários projetos; ver [validacao-real.md](validacao-real.md). Sobram aqui: a conferência da chave marcou "Com erro" por um
  timeout passageiro do gateway (a segunda conferência passou), e a justificativa da stack da Arquitetura reprovou duas vezes
  com o mesmo texto de ideia (a segunda geração veio idêntica, mesmos tokens, e só passou com a ideia mais detalhada): "Gerar
  de novo" reenvia o mesmo pedido, então não ajuda quando a resposta é repetida.
- **Nunca rodados com modelo real:** Gemini (sem chave), o Boot de segunda etapa com projeto real e a escolha do segundo
  estágio (o modelo não mudou nenhum resultado das 14 frases), a cópia do Relatório para a área de transferência (o clique
  automatizado dispara o aviso de permissão do WebView, e só um clique de pessoa vale) e a conferência com leitor de tela, no §5.

- **H0-7 / W2-4**: `scripts/live-validation.py` com orçamento pequeno; relatório com fluxos, tokens, latência e falhas.
  Fontes: [hub](engineering-intelligence-hub/ROADMAP.md), [evolução](ai-engineering-platform/SPOCK_EVOLUTION_ROADMAP.md),
  [implementação](plataforma/SPOCK_IMPLEMENTATION_ROADMAP.md) (etapa 1 do ciclo 2: linha de base das evals).
- **W4-1, W4-2 e W4-3 pelo motor** (modo Chave): juiz com modelo e estabilidade do `project.design` em várias rodadas. O
  modo Sessão já está feito. Mesmo item que o **MM-5** do [desenho dos modos](modos-de-modelo/DESENHO.md).
- **C5 do hub**: homologação multi-IDE.
- **Grupos da [validação real](validacao-real.md)** ainda não rodados: GitHub, Jira, cofre no Linux e no macOS. Modelo e
  assistente, evals de gestão, fluxo de engenharia, IaC com IA e a investigação da fase G já rodaram (ver acima); a Fase A
  rodou só na Especificação.
- **Prazo do caso nos evals de gestão ao vivo (#335):** o caso pedia 360 s de orçamento e tinha 420 s de prazo; o runtime
  corta a investigação com modelo em 300 s e uma chamada que começa no fim do orçamento ainda leva o prazo de chat, então
  o caso podia ser cancelado em vez de devolver o ack com `LIMIT_TIME`. Agora o orçamento pedido é o teto do runtime e o
  prazo é orçamento + prazo do cliente de chat + 15 s (440 s no padrão). A conta tem dois testes sem rede; **falta rodar**
  `ManagementEvalLiveTests` com chave e ver, num caso que estoure o tempo, o ack com `LIMIT_TIME` no relatório.

## 3. Decisões do dono

> O estado verificado de cada decisão, com prova, a recomendação, o que cada resposta destrava e as respostas de um clique
> estão em [decisoes-pendentes.md](decisoes-pendentes.md) (2026-12-06).

| Área | Decisões abertas | Onde |
| --- | --- | --- |
| Hub de inteligência | DD-1, DD-2, DD-3, DD-4, DD-7, DD-8, DD-9, DD-10 (a DD-5 foi decidida em 2026-11-17 pela [ADR-0009](architecture/adr/0009-sdk-oficial-do-mcp.md) e a tabela do README do hub já a mostra decidida) | [README do hub](engineering-intelligence-hub/README.md) |
| ADRs | 0002 a 0008 ainda como "proposta, aguarda o dono"; na ADR-0001, D3 (embeddings), D5 (Harness Engineer dentro ou fora do produto), D7 (`workspaceId`) e D8 (`seq` ao vivo) | [adr/](architecture/adr/) |
| Plataforma de engenharia com IA | Cliente MCP (C-3, mesmo item que o I2 do hub); prefixo `spock_` com alias por uma versão | [evolução §4](ai-engineering-platform/SPOCK_EVOLUTION_ROADMAP.md) |
| Modos de modelo | DD-MM-2, DD-MM-3, DD-MM-4; DD-MM-5 sem registro, embora a Onda 4 já tenha nascido no modo Sessão | [DESENHO.md](modos-de-modelo/DESENHO.md) |
| Search Intelligence | Nenhuma aberta. A DD-SI-3 foi decidida em 2026-12-08 (o gabarito é o arquivo `.spock/search-evals.json` do repositório do projeto, que o Spock só lê; Recall@K, Hit Rate@K e MRR em destaque, Precision@K e NDCG@K como piso). A DD-SI-2 foi decidida em 2026-12-08 (MUI X Charts, [ADR-0014](architecture/adr/0014-graficos-da-search-intelligence.md)). A DD-SI-1 foi decidida em 2026-12-07 (guardar o texto da consulta, com corte, remoção de segredos, retenção, apagar e opção de desligar) | [METRICAS.md §8](search-intelligence/METRICAS.md) |
| Multiversão | DD-MV-1 (libera MV-2 e MV-8 c/d), DD-MV-2, DD-MV-3 (libera MV-10, .NET 11), DD-MV-4; exclusão do antivírus para as pastas `bin` | [ROADMAP](compatibilidade-multiversao/ROADMAP.md) |
| Ciclo 2 | Jira de teste (1), chave (2), o verificador rodar comandos do projeto (3), congelar entregas de IaC (5), migração de nomes depois da D-12 (6), confirmar o segundo provedor de IA (7); sincronização na lista de execuções; marcador de bloqueio configurável | [implementação](plataforma/SPOCK_IMPLEMENTATION_ROADMAP.md) |
| Licenças e marca | D-02 Terraform (parecer), D-08 (confirmação de dois fornecedores), D-09 EULA (redação), D-10 política (aprovação; o `--enforce` só entra depois), D-11 validador JSON Schema, D-12 marca (parecer) | [LICENSE_DECISIONS.md](compliance/LICENSE_DECISIONS.md) |
| Distribuição | Certificado de assinatura no Windows; macOS fora da primeira versão (exige assinatura, notarização e conta Apple) | [distribuicao.md](distribuicao.md) |
| Workspace unificado | D1 tema claro, D2 jornadas com Playwright no repositório e no CI, D3 área Projetos e organização, D4 painel de atividade aberto por padrão | [workspace-unificado.md §10](redesign/workspace-unificado.md) |
| Reabertura do último projeto | Enquanto o host reabre o último projeto, o painel já não mostra o aviso "Abra um projeto" (#335, `restoring` em `use-project-selection.ts`). O seletor do topo ("Nenhum projeto aberto"), o grupo "Depois de abrir um projeto" e o estado sem projeto das telas ainda aparecem e somem nesse intervalo. Decidir se os três também esperam: quem não tem projeto para reabrir passaria a ver o estado vazio com um pequeno atraso | `AreaPanel.tsx`, `project-switcher.tsx`, `no-project-state.tsx` |
| Project Brain | Respondidas em 2026-12-04, todas como recomendado: DD-PB-2 a DD-PB-6 e DD-PB-8 (README §8). **Sem resposta registrada:** DD-PB-1 (vocabulário "Project Brain" e "Spock Intelligence") e DD-PB-7 (manter a D3: vetor só com ganho medido); também não há ADR do Project Brain (PB-0). **Canal vetorial (PB-8): decidido em 2026-12-06 não construir agora.** A PoC mediu o vetor em 62 perguntas; depois do canal de menção (#493, só lexical) o ganho em Recall@5 é de 0,078, sem separar do acaso, contra um custo de cerca de 130 MiB de dependências, 113 MiB de modelo e 2 GB de memória. A PoC e a especificação do download sob demanda ([PB8_DOWNLOAD_SOB_DEMANDA.md](project-brain/PB8_DOWNLOAD_SOB_DEMANDA.md)) ficam como estão; só reabre com ganho medido sobre o lexical de então. A revisão de licença do `tokenizers`, do `protobuf` e dos pesos ONNX só é necessária se reabrir. Mapa do Brain: a DD-B3D-9 (o que a vista Evolução mostra) e a DD-B3D-11 (gravar instantâneos, recomendação "não agora") em [BRAIN_3D.md §9](project-brain/BRAIN_3D.md) | [project-brain §8](project-brain/README.md) |
| Auditoria SRP | NET-S09 e RS-17, registradas no fim da auditoria | — |
| Relatórios de erro | Se entra um identificador de organização opcional, definido pelo administrador e declarado no aviso, para auditar por licença (hoje o relatório não diz quem o enviou); se o travamento sem exceção (o app ou o motor que para de responder) também passa a ser registrado (adiado pelo dono em 2026-12-02) | [ADR-0012](architecture/adr/0012-envio-de-relatorios-de-erro.md), [transparencia-de-dados.md](transparencia-de-dados.md) |

## 4. Entregas não iniciadas ou parciais

### Universal Intelligence Gateway

- **Sequência de execução (dona):** (1) Home/Boot unificados → (2) Intelligence Gateway MCP → (3) adaptador Cursor
  (Claude depois) → (4) MAF só após PoC (ADR-0018 = C enquanto isso). Detalhe em
  [universal-intelligence/universal-intelligence-roadmap.md](universal-intelligence/universal-intelligence-roadmap.md).
- **Fase 0 (documentação):** feita em 2026-12-12 — auditoria, visão, ADRs 0017–0019.
- **Auditoria do caminho real (2026-12-15):** matriz L1–L17 e sete fatias em
  [auditoria-2026-12-15-lacunas.md](universal-intelligence/auditoria-2026-12-15-lacunas.md). Fatia 1 feita (Jira conectado
  sem vínculo diz só o que falta; lista vazia não manda mais para Serviços, o quadro lê as fontes). Fatia 2 feita
  (ferramentas no contrato do gateway e nos formatos OpenAI, Anthropic e Gemini; sem chamada a provedor real). Fatia 3a feita
  ([ADR-0020](architecture/adr/0020-turno-de-conversa-com-ferramentas.md)): `conversation.turn` responde com texto do modelo,
  histórico da sessão e leituras do catálogo autorizadas a cada chamada; a Home usa o turno quando há modelo e cai no Boot sem
  ele. Testada com provedor roteirizado no transporte; nada com modelo real nem no app. Fatia 3b feita: o texto do modelo
  chega aos poucos (SSE de OpenAI, Anthropic e Gemini; compatíveis e motor local seguem de uma vez), sem segredo nem pela
  metade; testada com o fio montado à mão, sem provedor real. Fatia 4 feita: `progress.cancel` para o Boot e o turno
  (botão Parar na Home; o turno roda fora do laço do motor) e o filtro "minhas" nas tarefas abertas (pela conta conectada;
  sem saber quem é a pessoa, lista todas e diz por quê). Testada no motor e com o motor simulado, sem Jira real. Fatia 5
  feita: `ConnectionHealth` é a regra única de "a conexão serve?" (motivo da pré-checagem: credencial recusada, sem
  permissão, limite, provedor fora do ar). A usam a lista de conexões, os fatos do Boot, a pré-checagem e o passo de ferramentas
  da Home. Fonte com problema: a resposta diz que os dados são os já sincronizados. Sem GitHub ou Jira reais. Fatia 6
  feita: `spock_work_items` (tarefas abertas para a IDE, `mine`, só metadado e só fonte com nível `items`) e contratos MCP
  versionados (esquema de entrada, versão no `$id` e no `tools/list`, `versions.json` que barra mudança sem versão nova).
  Testada pelo fio do MCP, sem IDE real. Fatia 7 feita: a primeira abertura leva a `/boas-vindas` (perfil, projeto,
  conexões, modelo, resumo), nada obrigatório e conclusão com pendências; o perfil fica só na tela e ordena sugestões e
  conexões, sem dar nem tirar permissão; troca em Configurações › Geral. Testada com o motor fora do ar, não vista no app.
  Estado fino de nuvem e modelos feito: a mesma `ConnectionHealth` explica nuvem (credencial vencida, configuração
  incompleta) e modelos (chave recusada, não testada, limite, fora do ar); a tela perdeu o dicionário próprio, e chave
  recusada vira falta na pré-checagem. Sem nuvem ou provedor reais.
  Experiência inteligente (2026-12-16, branch `feat/experiencia-inteligente`): perfil de uso obrigatório na primeira abertura
  (Engenharia, Qualidade, Gestão, vários de uma vez; troca e redefinição em Configurações › Perfil de utilização), menu lateral
  só de ícones montado de uma definição única e filtrado pela união dos perfis (filtro visual, não permissão), ícones Lucide num
  mapa central, várias conversas por projeto no motor (emenda da ADR-0019: nova, retomar, renomear, buscar, arquivar, excluir
  com confirmação) e Home em conversa de largura inteira: cabeçalho compacto com seletor de projeto (status, postura, Brain),
  campo de pedido do kit (MUI `InputBase`) com Enviar/Parar, avisos junto do campo no lugar dos cartões de configuração, e
  animações GSAP só de entrada, com movimento reduzido respeitado. Licença do GSAP (não SPDX): texto oficial guardado nos
  avisos e registrado como R-19. Ícones (2026-12-16): toda a UI desktop usa o catálogo do `AppIcon`
  (Lucide, por conceito); nenhum ícone do ui-kit é importado nas telas, só sobram os que o kit desenha dentro dos próprios
  componentes (checkbox, radio, select). Abertas: conferir o SSE com cada provedor real, o
  "minhas" e o estado fino com Jira, nuvem e modelos reais, `spock_work_items` chamado de uma IDE real e ver as
  boas-vindas no app com conexões reais.
  Movimento (2026-12-17): camada GSAP ampliada em `shared/motion` (ver `docs/redesign/movimento.md`) e aplicada ao painel de execução,
  ao progresso do Boot, ao andamento do turno e ao convite da Home (rede neural discreta). `useResultReveal` ligado ao painel de
  resultado (a chegada da avaliação faz entrar Cobertura, Qualidade, Confiança e Riscos). Abertas: animar o veredito de cada
  juiz que chega como artefato da tarefa, e ver o movimento no app real.
  Onboarding de perfis redesenhado (2026-12-16, branch `feat/onboarding-perfis-redesign`): a primeira abertura virou um
  fluxo de três etapas (boas-vindas, perfis, preparação do ambiente) sobre uma rede neural em canvas (relógio do GSAP,
  parada com movimento reduzido, some em alto contraste). Cartões de perfil com uma linha de descrição; a lista de recursos
  e as conexões úteis ficam num painel lateral sob demanda. A escolha só é guardada ao abrir o Spock. A preparação confere
  motor, IA e as conexões dos perfis escolhidos e nunca bloqueia (8 s de espera, depois "sem leitura"). O mesmo
  `ProfilePicker` serve Configurações; `CheckTiles` e `ProfileSetup` saíram. Mergeado no #814; ícones unificados no
  `AppIcon` (#815); preparação vista no app desktop com motor real em 2026-12-16.
  Campos e seleção padronizados (2026-12-16, branch `fix/botoes-discretos-onboarding`): todo campo passa pelo kit e o Spock
  só troca o CSS. `InputField` (sobre o `TextField`), `SelectInput` (sobre o `SelectField`) e `ComposerField` (o campo da
  conversa, sobre o `TextField` em várias linhas) dividem o mesmo visual (`_field-skin.scss`: superfície do compositor,
  borda sutil, anel suave no foco, rótulo acima, 34 px no tamanho pequeno). Rádios e checkboxes nativos (`ChoiceTiles`,
  `OptionCard`, `SegmentedControl`, método de merge, filtro de modelos grátis) viraram `Radio`/`Checkbox` do kit. Não
  sobra `<input>`, `<select>` nem `<textarea>` cru nas telas, fora o seletor de arquivo do compositor. Cartão selecionado
  e item ativo ficam neutros (`selected-surface`, sem tom da marca), e os botões do onboarding ficam no tamanho pequeno.
  Aberto: ver no app desktop.
  Topo das áreas de trabalho (2026-12-17, branch `fix/tetos-e-icone-inteligencia`): o `Workspace` (Arquitetura, Banco de
  dados, Conhecimento, Regras e assistentes, Avaliações do sistema, Andamento) deixa a barra própria e passa a usar o
  `PageHeader` das páginas em versão `compact`: uma linha só (níveis acima como links, título, área escolhida, ações) e a
  descrição e o "Como funciona" numa segunda linha fina. Campo rotulado nas ações do cabeçalho (o período) mostra só o
  campo, com o rótulo para leitor de tela, para ficar na altura dos botões. Menu de Inteligência com ícone de cérebro;
  botões − e + de Tetos alinhados ao campo. Ações de atualizar e de ler de novo (27 telas e painéis) passam pelo `RefreshButton`, sempre com ícone e rótulo; antes havia telas só com o ícone e outras só com o texto. Visto no app real com um projeto de teste; 38 rotas conferidas por script
  (título, ações, botão da lista, estouro horizontal). Aberto: o texto do topo das áreas de trabalho começa na borda do
  botão da lista, e o conteúdo começa depois da lista lateral; alinhar os dois pede pôr o topo só sobre a coluna central.
- **Fase 1 (parcial):** Home sem AskKind obrigatório; indicadores Harness/Modelo/Conexões no cabeçalho; Boot com Harness awareness; Cursor grava `AGENTS.md` sem Codex.
- **Fase 2 (parcial):** `spock_boot` executa `engineering.knowledge_refresh` na IDE (DD-PB-8); frescor git na busca;
  fachada v0 `IntelligenceGatewayComposition` (refresh/index check compartilhados). Telemetria piece-level used/skipped no
  MCP (#683); UI de amplificação no Boot/Home (#684).
- **Fase 3 (parcial):** diagnóstico Cursor inclui `AGENTS.md` (`agents-md-missing`); painel de limites na tela Usar na IDE;
  chip “Parcial” no diagnóstico. WorkspaceSession (ADR-0019) mergeado (#681) com crumbs e refs de anexos na Home; Boot registra metadados e validação honesta (sem leitura do arquivo). Awareness Harness no cartão do Boot (ausente/drift + CTA Configurar). Honesty UI multi-IDE via `surface` (#694 Cursor+Codex; #697 Claude EndOfTurn) em aberto, sem claim RealSession/Supported. Observabilidade tools/model/juízes no BootResult (consultas do Boot + estágio/provedor; id só se a chamada gravou; juízes só se `quality.review_*` concluiu neste Boot — senão “sem dado”; sem fabricar modelo da sessão IDE nem vereditos). Falta PoC E2E numa IDE real (INT-00).
- **Item 3 (Cursor / amplificação):** `IdeContextStack` (#682), telemetria (#683), UI Boot (#684), `IIdeAdapter` (#688).
  Feito: Stop Cursor (`followup_message`, #690) e Stop Codex (`decision`/`reason`; sem RealSession).
- **Item 4 (MAF):** trancado em **C** (ADR-0018 aceita em 2026-12-13) — sem dependência `Microsoft.Agents.AI*`;
  PoC 5 só se o dono reabrir on-ramp A.

### Plataforma de engenharia com IA e hub

- **C-1 / F3 MCP v2, parcial**: erros tipados, `spock_iac_validate` honesto, `tools/list_changed` e o contrato (`outputSchema`)
  de todas as ferramentas fixas estão feitos. Prefixo `spock_` nas ferramentas antigas com alias da versão anterior.
  Falta conferir tudo com uma IDE
  real (nenhuma foi usada).
- **C-2 telemetria mínima**: **feita** em 2026-12 (`docs/auditoria-estrategica/TELEMETRIA_MINIMA_2026-12.md`) — `durationMs`, `failedRuns`, erros no Uso; MCP audita latência. **C-4 revisão do catálogo**: contínua, a cada 6 meses.
- **H0-6**: CI de release com `SpockEdition` obrigatório (`-Edition commercial`), junto com as decisões de identidade e
  licença.
- **F1, parcial**: aviso de fork, id na tela e recentes pelo id.
- **F2**: intenções MCP/`ContextEngine` incluem bootstrap, architecture, development, management, infrastructure, investigation e delivery — ver audit 2026-12; política por destino (F4) ainda aberta.
- **F4 política por destino**: **v1 feita** (`ContextConsumer` Ide/App — `docs/auditoria-estrategica/F4_CONTEXT_DESTINATION_V1_2026-12.md`); YAML multi-destino / DD-8 ainda aberto.
- **C4** (diagnóstico de IDE): parcial — tela/diagnostics e hooks existem; resources MCP com `contextVersion` feitos (`MCP_CONTEXT_RESOURCES_2026-12.md`).
- **E1**: parcialmente coberto via `spock_boot` / briefing. **D1–D3**: feitos (`spock_git_changes`, `spock_pull_request_status`, `spock_delivery_check`). **D4**: a análise do
  W2-2 cumpre o papel, mas as ferramentas `project_architecture` e `project_rules` não foram criadas.
- **P2/P3 sem início**: Q1, A1, A2, I1, I2, I3, G1, G2, G3, M1, M2, M3, W1 do [hub](engineering-intelligence-hub/ROADMAP.md).
- **Modo CLI (MM-1, MM-3, MM-4)**: não iniciado.

### Produto (ciclo 2 e evolução)

- **Etapas 3, 4 e 5 do ciclo 2**: não iniciadas (contexto por intenção; entrega conferida, equivalente a D1-D3; IaC e
  sincronização na central, escopo por marco, previsibilidade e dependências).
- **Etapa 2, parcial**: `ResourceView` nas sete telas, um só indicador de estado, `Term` em Infraestrutura, aba IDEs (ver
  seção 1) e a conferência no Tauri empacotado.
- **Fase B**: nome de exibição do projeto editável. **Fase D**: resumo do período por IA, indicadores visuais e previsão,
  histórico do assistente, uso agregado de tokens.
- **Execução sem endereço próprio**: o link do caminho da investigação abre a lista, não a execução.
- **Relatórios de erro (ADR-0012), três ajustes de código**: (1) o texto da tela de Diagnóstico diz "nenhum endereço de rede" e
  não cobre a localização aproximada que o serviço deduz da conexão; (2) o build do `master` não envia os mapas de origem da
  interface, então os erros de produção chegam minificados e a skill `corrigir-erro-do-sentry` para sem abrir PR
  ([distribuicao.md](distribuicao.md)); (3) o agente de correção por issue (`corrigir-erro-do-sentry.yml`) ainda não rodou em
  produção, e o primeiro erro real vai mostrar se as variáveis chegam ao agente e se as ferramentas liberadas bastam.
- **Regras "sempre permitir" (ADR-0013)**: o `result.actions` do resultado da execução não mostra quem aprovou (pessoa ou
  regra); só o `run.detail.actions[]` traz `approvedBy` e `ruleId`.
- **Redesign do workspace, o que sobra do pedido original**: a avaliação pelos 13 critérios (§11 do registro) não achou
  critério que falhe; as lacunas são um teste de uso com pessoas (iniciante, desenvolvedor, gestor), o leitor de tela e
  as rodadas com dados do dono (ferramenta vinculada, chave de modelo, tarefa esperando aprovação).
  Fonte: [workspace-unificado.md §11](redesign/workspace-unificado.md).
- **Entrada de pedidos: escolher arquivos do projeto para um pedido**: anexar arquivo foi avaliado e não entra, porque
  nenhum destino o recebe e o motor controla o que vai ao modelo. O caminho seguro é escolher só entre os arquivos que o
  índice já autoriza, com um campo novo no contrato do motor e a prévia de contexto mostrando a escolha. Pede decisão do
  dono. Fonte: [workspace-unificado.md §2D](redesign/workspace-unificado.md).
- **Busca: documentos e assistentes do Harness linha a linha**: avaliados e fora, por falta de destino (não há
  visualizador de documento, e o Catálogo não abre uma entrada). Entram se uma dessas telas passar a existir. Fonte:
  [workspace-unificado.md §4](redesign/workspace-unificado.md).
- **Modelos locais (Ollama)**: entregue o catálogo fechado de sete modelos (código e uso geral), a recomendação por memória
  da máquina, o download em segundo plano com andamento e cancelamento, e o modelo em uso respondendo no gateway sem chave
  (a nuvem assume se o motor local cair). Não há motor empacotado: o Spock usa o Ollama instalado no computador. Falta
  validar com um Ollama real (a rodada foi feita contra um servidor de mentira), outros motores (LM Studio, servidor da
  equipe: exigem decisão sobre endereço fora do loopback e chave) e a escolha de modelo local por finalidade.
- **Menu lateral limpo, Configurações agrupadas e página Geral**: a barra deixou de trazer atalhos fixos; o rodapé tem
  "Ferramentas" (todas as telas fixáveis, cada uma abre ao clique e se fixa por um interruptor) e Configurações, que
  agora se divide em Aplicativo e Suporte e tem "Voltar ao Spock". A página Geral entrega só o que já tem dono no
  código: reabrir o último projeto ao abrir. Estratégia do resto, em ordem de dependência: (1) preferências no host
  Tauri, em arquivo, para o motor e a tela lerem a mesma fonte; (2) iniciar com o sistema e segundo plano com bandeja,
  que pedem os plugins `autostart` e de bandeja e uma decisão sobre fechar a janela com execução em andamento;
  (3) acesso remoto e máquinas pareadas, que pedem desenho de identidade e de rede antes de qualquer tela.
- **Hub de Banco de dados**: virou tela própria do Projeto (antes era uma aba de Regras e assistentes). O explorador lista
  as tabelas do banco ativo, com filtro, e um clique abre as primeiras 100 linhas; a consulta executa com Ctrl + Enter,
  guarda as últimas 15 e copia o resultado como CSV; o diagrama marca chaves estrangeiras e realça as tabelas ligadas.
  Onda para DBA: a aba Estrutura mostra por tabela as colunas, as chaves, os índices, o tamanho e a estimativa de
  linhas (o `database.schema` passou a trazer `indexes`, `rowEstimate` e `sizeBytes`; se o motor negar a leitura das
  estatísticas, o esquema volta sem elas); "Ver plano" chama `database.explain`, que roda `EXPLAIN` sem `ANALYZE` e
  portanto não executa a consulta; as consultas salvas ficam por projeto, no `localStorage` deste computador; o diagrama
  ganhou o mapa em SVG com uma curva por chave estrangeira, ao lado dos cartões.
  Falta: o plano para SQL Server (a mensagem já diz que não há) e o SSL contra certificado não confiável (SQLite, SQL Server,
  PostgreSQL, MySQL e MariaDB foram exercitados de verdade: o SQL Server em 2026-12-06 com o driver
  `Microsoft.Data.SqlClient` 6.1.8; PostgreSQL 17, MySQL 8.4 e MariaDB 11 em 2026-12-07 no app Tauri, com consulta, estrutura,
  índices, diagrama, plano, SSL e usuário sem leitura; o MySQL e o MariaDB com `MySqlConnector` 2.4.0, e o driver subiu para
  2.6.2 em 2026-12-08 (#538) sem repetir essa rodada contra um servidor real: falta conferir a conexão, o SSL e o plano nos
  dois), levar as consultas salvas para a pasta de dados se um dia precisarem
  acompanhar a pessoa entre máquinas, e posicionar o mapa à mão para esquemas grandes.
  Redesign em área de trabalho (2026-12-05, [banco-de-dados-workspace.md](redesign/banco-de-dados-workspace.md)): lista de
  conexões e tabelas ao lado, abas Consulta, Estrutura e Diagrama, cadastro em painel lateral com validação por campo,
  estado da conexão no cabeçalho; a fundação (`Workspace`, `TabStrip`, `Splitter`, `useResizablePanel`, `layout:
  'workspace'`) é de `shared` e serve aos próximos módulos. O editor SQL já tem realce do dialeto e autocompletar pelo esquema (CodeMirror 6, MIT, SBOM e
  licenças regenerados). Falta: conferir o painel e as abas com leitor de
  tela, levar o padrão a Regras e assistentes, Arquitetura e Gestão, e as lacunas que dependem do motor
  (túnel SSH, conexão por URL, ambientes, pastas, histórico persistente).
  Conhecimento já está no padrão (2026-12-05, [conhecimento-workspace.md](redesign/conhecimento-workspace.md)): lista de áreas
  (índice, curadoria, auditoria) e o painel da escolhida; o `WorkspaceList` é de `shared`.
  Regras e assistentes também (2026-12-05, [regras-assistentes-workspace.md](redesign/regras-assistentes-workspace.md)): Harness aplicado,
  revisões, biblioteca, servidores MCP e política do hook numa lista de áreas; a jornada Configurar segue página (`NavTab.layout`).
  Arquitetura também ([arquitetura-workspace.md](redesign/arquitetura-workspace.md)): avaliação do agente, análise do Spock e plano de
  modernização numa lista de áreas, com item próprio no menu do Projeto; o painel rolável virou `WorkspacePanel`, de `shared`.
  Andamento, da Gestão, também ([gestao-andamento-workspace.md](redesign/gestao-andamento-workspace.md)): as cinco abas viraram uma lista de áreas
  com o resumo de cada uma; Portfólio, Assistente, Relatório e Uso de modelos seguem páginas. Os cinco módulos foram vistos com o motor real
  em 2026-12-06 (Banco com um SQLite de teste, o resto sem ferramenta vinculada); falta a revisão com leitor de tela e a Gestão com uma
  ferramenta vinculada de verdade (DG5).
- **Medição**: a listagem de execuções lê o diário inteiro de cada uma.
- **Adiados**: sincronização agendada, MCP de terceiros no plano do Harness, assistente de engenharia, modo de
  diagnóstico, leitura de `.specs`, coluna "conferido pelo Spock", Azure DevOps, mapa de etapas, escrita em GitHub e Jira,
  bancos, identidade.

### Interface e `@mariliz/ui-kit`

- **Ajuste na biblioteca para limpar o app (2026-12-09):** a UI ganhou skeleton na carga e tinta seletiva nos ícones de conteúdo (métricas com `iconTone`, tile por tipo na biblioteca de capacidades, categorias de Rotinas, tile teal no `ActionCard`), sem mexer nos ícones do menu. Parte disso ficou no Spock (`MetricItem.iconTone`, `CatalogCard.iconTone`, SCSS por `data-kind`) porque a ui-kit ainda não oferece o vocabulário canônico. **Pendente na lib:** ícone com tom (`Tone`) e tile opcional; `EmptyState` com slot de ícone; alinhar `LoadingState` vs skeleton de carga inicial (REF-R10); rever a cor da ajuda do `TextField` (já citada em Configurações). Depois disso, o app só consome a API da lib e remove o SCSS/props locais equivalentes. Fonte: [workspace-unificado.md §10](redesign/workspace-unificado.md).

### Ciclo de engenharia tarefa → PR: inteligência de PR e guarda de merge (EP-5, 2026-12-12)

- **Feito (PR aberto, sem merge):** `management.pullrequest.detail` lê o PR no GitHub (só `GET`: commits, diff com limite,
  checks, revisões, comentários, tarefa ligada só com prova), com lacunas e limites ditos em vez de silêncio; painel "Ver o PR no
  Spock" na execução; hook `mariliz-policy.py` recusa `gh pr merge`, merge pela API, push para branch protegido e push forçado
  para ele (Bash e PowerShell). Detalhe e limites em [pull-request-intelligence.md](engineering-pipeline/pull-request-intelligence.md).
- **Provado com o script real:** o hook (mais de 70 variações). **Só com dublê:** o conector (GitHub simulado) e a tela.
- **Falta:** ver o painel no aplicativo real; ler um PR do GitHub real (privado, token sem permissão nos checks); a lista de
  branches protegidos é fixa; Cursor e Codex não têm o hook, só o texto "não faça merge" no pedido; escrita no provedor
  (criar/comentar/aprovar/mesclar) é a EP-12 e depende da decisão DD-EP-1.

### Nuvem

- Feito em 2026-12-18: **Entrar na conta** na tela Nuvem roda o login do CLI do provedor pela pessoa (AWS SSO por código de
  dispositivo, `aws login`, `az login`, `gcloud`), com o código na tela e a conexão validada ao fim; só pelo canal da pessoa.
  Falta: ver no app real, o `az` e o `gcloud` com os CLIs reais e escolher o perfil existente no formulário (hoje a mensagem
  lista os perfis da máquina). `tools/list` dinâmico segue aberto.
- Agentes internos lendo a nuvem; novas leituras (VPC, Route53, IAM, Logs, Cost); leitura cruzada com a IaC; escrita fora
  do Terraform; mais provedores; provedores fora do executável. Fonte:
  [SPOCK_CLOUD_CONNECTORS_ROADMAP.md](plataforma/SPOCK_CLOUD_CONNECTORS_ROADMAP.md).

### Multiversão

- **MV-2** catálogo periódico e **MV-8 (c, d)** Actions nos majors atuais e Dependabot: esperam a DD-MV-1.
- **MV-9 bloqueado** por dependência entre pacotes: TypeScript 7 (`typescript-eslint` aceita só `<6.1.0`) e ESLint 10
  (`jsx-a11y` só até `^9`).
- **MV-10** (.NET 11): espera a DD-MV-3.
- Partes deixadas de fora: consulta de dependência arbitrária ao registro e comando de fim de sessão (MV-3);
  `compileSdk` do Android e catálogo de Kotlin, Swift e C++ (MV-4); faixas TS↔typescript-eslint no catálogo (MV-5, MV-6);
  `git init` no scaffold e patch exato no salto de versão.
- xUnit v3: adotar `TestContext.Current.CancellationToken` em 59 chamadas; investigar o teste intermitente
  `SafetyTests ... CLAUDE.MD.tmp`.

### Conformidade do trabalho dos agentes com o Harness (decidido em 2026-12-07; caminho 1 completo, falta só a rodada com chave real, H0-7)

- **Lacuna:** a revisão olha o diff e, por modelo, só vê o que sobra no disco; nenhum juiz diz se o trabalho de um agente de IDE
  seguiu as regras e skills que o Harness gravou no projeto, e o Spock não vê o prompt nem a conversa (quem roda o agente é a IDE).
- **Desenho escrito:** [CONFORMIDADE_DO_HARNESS.md](quality/CONFORMIDADE_DO_HARNESS.md), com três caminhos
  (1: conformidade do diff com as regras do Harness pela revisão por modelo que já existe; 2: resultado final do agente captado
  por hook; 3: eval contínuo do Harness, que depende das etapas 4 e 5 do Universal Boot) e como medir o primeiro antes de confiar.
- **Decisões do dono (2026-12-07):** o caminho 1 é o primeiro passo; o texto das regras e skills do Harness pode ir ao
  fornecedor, só na revisão por modelo; a conformidade mede aderência às regras, não a qualidade delas; a nota aparece no
  relatório da revisão; do caminho 2 só se verifica o que o hook de cada IDE entrega (seção 6.1 do desenho).
- **Feito (fatia 1 de 5):** extração da rubrica (`Quality/Conformance/HarnessRubricExtractor`): as regras e skills do Harness
  que a pessoa não modificou (pelo estado `intact` que o Harness já conhece) mais as regras `QR-*` de `rules:` que o motor prova
  por padrão. Determinística, sem modelo, nada enviado; o que ficou fora volta como omissão com o motivo.
- **Feito (fatias 2 e 5 de 5):** a pergunta de conformidade na revisão por modelo (`ModelReviewer.CheckConformanceAsync`, mesmo
  propósito `judge`, uma chamada a mais; opção própria `checkConformance`, desligada por padrão e independente de `useModel`, desde o ajuste da seção 6.6 do desenho). Vão ao modelo só as regras cujo `paths:` casa com o diff, com
  redação de segredo; o achado cita regra, trecho da regra, arquivo, linha e trecho do diff, e o que não confere é descartado e
  contado. Regra nova `QR-CNF-001`, que nunca bloqueia (o `blocking` do projeto é recusado). O resultado fica em
  `ReviewRecord.Conformance`. A revisão simples (Boot e MCP) segue sem modelo e sem enviar nada. `transparencia-de-dados.md`
  descreve o que passa a sair. Detalhe e contrato na seção 6.3 do desenho.
- **Feito (fatia 3 de 5):** a linha de conformidade no relatório, junto aos juízes, com o aviso do que mede (`ConformanceLine`): na
  tela de Qualidade, em `spock_delivery_check` e em `spock_review_changes`. Diz se rodou, não rodou (falha do modelo, rubrica vazia,
  regras que não se aplicam) ou não foi verificada (a conferência não foi pedida), os números (regras usadas, achados aceitos e descartados,
  regras fora da rubrica porque a pessoa as editou), e nunca soa como aprovação nem bloqueia. Sem tela nova.
- **Feito (fatia 4 de 5):** `intelligence/evaluations/datasets/harness-conformance.json` com 42 casos sintéticos (21
  quebram, 21 seguem; .NET e TypeScript/React; claros, sutis e armadilhas), `HarnessConformanceDatasetTests` (integridade, sem
  modelo) e o gate contra regressão `HarnessConformanceGateTests`: passa os 42 casos pela rubrica e pela pergunta ao modelo com um
  dublê que devolve o gabarito e citações defeituosas, e só impede regressão da conferência mecânica (piso 100% e zero falso
  aceite, gravação em `history.jsonl` só com `MARILIZ_RECORD_EVALS=1`). Não mede o julgamento do modelo.
- **Falta:** a rodada com chave real (H0-7) sobre o mesmo dataset, a única que mede recall e falso positivo de um modelo
  (desenho na seção 6.5 do desenho). Sem ela nenhum número de qualidade do julgamento pode ser afirmado. É a parte que resta da
  "medição de conformidade" da Q4: o que se mede sem modelo real (extração da rubrica, conferência da citação, o que nunca
  bloqueia) já está entregue e protegido pelo gate.
- **Pendência do dono (2026-12-07):** validar os hooks `stop` e `afterAgentResponse` do Cursor numa IDE real, com o roteiro da
  seção 6.1 do desenho (a documentação do Cursor não pôde ser lida pela pesquisa). Só depois disso o caminho 2 pode ser
  desenhado, e ele segue dependendo da decisão de transparência de dados.

### Auditoria arquitetural (2026-12-08)

- **Feito (#536):** 18 enums e 17 interfaces de responsabilidades distintas em arquivo próprio (as interfaces em `Interfaces/` do
  contexto); `ScrollRegion` compartilhado no lugar de sete cópias com `eslint-disable`; serializador único do `PromptBrief`;
  três avisos de nulabilidade; comentários sem etiqueta de fase ou onda (ficam só as decisões registradas, DD-* e QD-*).
  Medido e sem achado: grafo de projetos .NET correto (Core sem referências, Application→Core, Infrastructure→Application),
  duplicação de código quase nula, sem TODO nem código comentado, maior arquivo com 846 linhas.
- **Fora do #536 e feito depois:** `ProjectAudit.cs` e `GitRepositoryReader.cs` ficaram só com o serviço; as constantes e os
  registros foram para `AuditCategories.cs`, `AuditSources.cs`, `ProjectAuditTrail.cs`, `GitStates.cs`, `GitBaseSources.cs`,
  `GitErrorCodes.cs` e `GitSnapshot.cs`. Os caminhos dos dois serviços não mudaram, então os dados de avaliação e os docs que os
  citam seguem valendo. O resultado do teste de conexão do Banco não é mais repetido no cabeçalho com o painel aberto (antes os
  dois tinham `role="status"` e o leitor de tela podia anunciar duas vezes).
- **Não feito, de propósito:** as interfaces de "Store" ao lado do registro que persistem (`IBootStore` em `BootRecord.cs` e
  cerca de 30 outras) seguem a convenção do motor e ficaram.

### Preparação de repositório e ambiente isolado (2026-12-11)

- **Feito e mergeado (#612, 2026-12-11):** descoberta de repositório, base `develop → master → main`,
  `fetch` seguro, clone gerenciado, catálogo do GitHub, ciclo de vida do ambiente e métodos `repo.*` com Zod e fixtures.
  Detalhe e provas em [repository-workspace/](repository-workspace/repository-workspace-architecture.md).
- **RW-8 (cartão "Preparação do projeto" na entrega da tarefa):** mergeado (#614, 2026-12-11); testado com cliente simulado, ainda não visto no aplicativo real.
- **RW-9 (um só caminho para criar o ambiente):** mergeado (#616); o passo antigo da entrega só mostra o estado e a confirmação passou para o cartão; o host não precisou mudar (só lê `taskenv.status`). Não visto no aplicativo real.
- **RW-10 (Boot e índice por commit-base):** mergeado (#619); o `repo.prepare` e o Project Boot dizem quando o índice leu outro commit ou outro repositório; só leitura, nada reindexa. Não visto no aplicativo real.
- **RW-11 (retenção):** mergeado (#620); `repo.cleanup` planeja e limpa em lote só o abandonado e seguro, a pedido da pessoa, e o clone gerenciado sem uso. Nada automático. Não visto no aplicativo real.
- **RW-12 (executor único de git):** mergeado (#623), só refatoração; os leitores de alterações, repositório, histórico, rastreados e versões
  passam por `GitExecutor.ForReading`, e o executor não depende mais de `Quality.Git`. Sobram `SystemProbe` e `IacStateService`, com chamada própria.
- **RW-13 (clone parcial):** mergeado (#625). O clone gerenciado passa a ser parcial por padrão (`--filter=blob:none`) e, antes de criar a worktree, o Spock baixa do servidor só os arquivos da base que faltam (com o login do `gh` se o repositório for privado); sem rede, a preparação para antes de criar branch ou pasta. Submódulos e LFS continuam desligados, agora com o motivo e o que fazer escritos na resposta; o "sob pedido" ficou como pendência (RW-13b). Provado com git real sobre servidor local; não testado no GitHub real nem num repositório grande. Não visto no aplicativo real.
- **RW-14 (conexão do GitHub no `git clone`):** feito (HTTPS): o clone, a busca dos arquivos e a busca da base usam a conexão do GitHub de Serviços e, se o servidor negar, o login do `gh`. SSH e gerenciador de credenciais do sistema não foram feitos. Provado com git real e servidor local; negação simulada, não testado no GitHub real. Não visto no aplicativo real.
- **RW-13b (submódulos e LFS sob pedido):** `repo.prepare` com `submodules` e `lfs` (desligados por padrão, caixas na confirmação); só github.com, limite de 500 MB no LFS, descarte seguro de ambiente com submódulos (detalhe no roadmap do módulo).
- **RW-17 (base da tarefa escolhida, tarefas empilhadas), feito na branch `claude/base-da-tarefa-e-preparacao-65ed47`, sem PR:** quando o time não mescla um PR até revisar, a tarefa seguinte depende de uma branch ainda aberta. O `repo.resolve` passa a devolver `bases` (branches locais e do `origin`, com a marca das de outras tarefas do Spock e a escolha da regra padrão) e o cartão "Preparação do projeto" oferece a base ao criar o ambiente (padrão continua `develop`, `master`, `main`). A base fica no registro do ambiente; o contrato do pedido ao agente diz "abra o PR contra a branch X", o rascunho do PR traz "Branch de destino" e o PR sem base informada usa a do ambiente em vez da branch principal. Junto: o aviso de harness fora da base recalcula ("Conferir de novo" da pré-checagem, botão no próprio aviso e ao voltar à janela), e a primeira criação não diz mais "retomado" (textos de base e de inteligência corrigidos). **Limite:** a lista não consulta o GitHub, então não sabe qual branch tem PR aberto; mostra as branches de tarefa do Spock e as demais que o repositório já tem. Provado com git real e GitHub falso; não visto no aplicativo real.
- **RW-16 (Harness do Spock na base da tarefa):** o que o Configurar grava (`spock.yaml`, `spock.lock`, `.mcp.json`, `CLAUDE.md`, `.claude/`, `.spock/`) fica sem commit na pasta do projeto, e a worktree é cortada do commit da base: nascia sem ele, o `mariliz-runtime mcp --project-dir <worktree>` falhava e a regra H3 do pedido mandava o agente parar. Escolhido o caminho **(a), só avisar**: o motor confere (`git ls-tree` da base contra o `spock.lock` mais a declaração) se o Harness está versionado e a pessoa é avisada antes de criar o ambiente (cartão "Preparação do projeto", via `taskenv.harness` → `harness.versioning`), no resultado do `repo.prepare` (passo `harness`, aviso e linha no pedido ao agente) e no pré-flight (`harness.versioned`, só avisa). **Revisto em 2026-12-17:** a decisão de não copiar foi trocada pela persistência da inteligência (ver `docs/intelligence-persistence/README.md`): o motor leva o Harness para a branch da tarefa, num commit à parte e só com o que o lock diz que é do Spock. O texto abaixo é o histórico da decisão antiga. Antes: **não** se copiava o Harness para a worktree (opção (b), descartada): na worktree os arquivos apareceriam como não rastreados e iriam para o PR no primeiro `git add -A`; o `.mcp.json` copiado ainda apontaria para a pasta original; o `.git/info/exclude` é do repositório da pessoa e é compartilhado pelas worktrees, então não dá para escondê-los sem mexer nele; e copiar é o motor escrever onde ninguém autorizou. O aviso não bloqueia e o ambiente não é recortado de novo depois do commit: quem já criou descarta e prepara de novo. Provado com git real (`HarnessVersioningTests`, `PreflightTests`) e vitest; sem método novo no protocolo (o `taskenv.harness` ganhou o campo `versioning`, opcional no Zod). Não visto no aplicativo real. Pendente, do dono (respondido em 2026-12-17: a inteligência vai pela branch da tarefa e pelo PR): se o Configurar deve oferecer também commitar o Harness na base.
- **Persistência da inteligência (2026-12-17):** o que o Spock aplicou no projeto (Harness, regras, MCP, hooks, declaração) agora chega à branch da tarefa num commit à parte e, por ele, ao PR. `HarnessCarryPlanner` (puro, três vias sobre o `spock.lock`) planeja, `HarnessCarryService` grava pelo escopo `WriteScope.Intelligence` com desfazer, commita só se houve mudança real e mantém o estado local fora do Git por um bloco `spock.local` no `.gitignore`; `IntelligencePolicy` é a tabela única do que é compartilhável, e segredo ou caminho da máquina bloqueiam o arquivo. `repo.prepare` ganhou o passo `intelligence` (`persistIntelligence`, padrão ligado), o resultado em `workspace.intelligence` e em `environment.json`; o rascunho do PR ganhou a seção "Inteligência do projeto (Spock)"; `taskenv.harness` ganhou `intelligence` (recuperação em clone novo). Cartão da Home com criados/atualizados/reaproveitados/atenção. Documento: `docs/intelligence-persistence/README.md`. Provado com git real (`IntelligenceCarryTests`: primeiro uso, segundo uso, retomada, clone novo, segurança, edição manual) e vitest. Pendente: rodada com agente e provedor reais, ver no aplicativo real, autorização automática no clone (não é objetivo). **Lacunas fechadas (2026-12-17, segunda rodada):** (1) a inteligência criada durante a tarefa (conhecimento, decisões, arquitetura, skills, regras, agentes) é detectada na worktree com git de leitura, classificada pela `IntelligencePolicy`, com origem (Spock, agente ou pessoa) e sem commit automático (`ExecutionIntelligenceDetector`, método `taskenv.intelligence`); (2) o PR ganhou "Contexto criado durante a tarefa", "Regras, skills e agentes criados durante a tarefa" e "Dependências", só com conteúdo real; (3) a Home separa recuperados do repositório, validações feitas e pendentes, criados na tarefa e incorporados ao PR, com `Tooltip` do kit no lugar do `title`; (4) a recuperação em clone novo confere o comando `spock` e os bancos declarados sem rodar código do projeto (`MachineProbe`, só nomes de variáveis) e diz o próximo passo; a autorização da pasta segue sendo gesto da pessoa (ADR-0017); (5) revisto onde mais o ciclo lê a inteligência: o pré-flight e o pedido ao agente foram ajustados, o resumo de resultado da entrega ficou de fora por tratar de outro assunto. Provado com git real (`IntelligenceExecutionTests`), vitest e fixtures de contrato (`taskenv/intelligence.json`). Limites e o que ficou de fora: `docs/intelligence-persistence/README.md` (seções 8 a 10). **Rodada real local com agente (2026-12-18):** motor real do master, Claude Code real, projeto de teste com `origin` local. Provou o levar (15 arquivos, commit só da inteligência), o MCP usado pelo agente e o clone novo. Achou que o agente gravou a decisão em `docs/adr/` e o detector, que só olhava `.spock/`, voltou vazio; corrigido: `DecisionRecords` reconhece ADRs na raiz do repositório e o mesmo texto de orientação vai no pedido ao agente, no bloco do `CLAUDE.md`/`AGENTS.md` e na regra do Cursor (componentes dos blocos em 0.1.2). Pendente: a seção do PR com um provedor real e ver no aplicativo real (a origem "agente" é heurística).
- **Verificações do projeto no ambiente da tarefa (2026-12-17):** a segunda prova real mostrou que build e testes só rodavam na pasta original, sobre alterações locais, então a branch da tarefa nunca tinha o teste observado. `quality.review.start` (`mode: branch`) agora aceita `taskId`: revisa a branch do ambiente e roda as verificações autorizadas na worktree dele, que o git precisa provar ser do projeto (`WorkingCopyResolver`), limpa e na ponta da branch (`REVIEW_TASK_WORKTREE_*`); sem `taskId` a recusa `REVIEW_GATES_NOT_FOR_BRANCH` continua. Na tela Revisão de código, o formulário da branch ganhou "Ambiente da tarefa" (só tarefas abertas com ambiente), e a autorização dos comandos continua obrigatória. Provado com git real (`QualityGateTests`, `PipelineDoneEndToEndTests`: o ciclo reconhece revisão e testes da branch sem tocar a pasta original) e vitest; não visto no aplicativo real. Pendente: o botão no cartão do ciclo (hoje só pela tela Revisão de código) e a frescura da avaliação da entrega para revisão de pasta de trabalho fora da branch da tarefa.
- **MCP em pasta de projeto novo, sem `spock.yaml` (2026-12-17):** na rodada real de Da ideia ao projeto em modo Sessão, o `spock mcp --project-dir <pasta>` recusava subir numa pasta vazia recém-autorizada ("Nenhum spock.yaml…") e o agente via só `CONNECTION_CLOSED`: o desenho só funcionava depois de aplicar o Harness. Escolhido o desenho "a": sem nenhuma declaração na pasta nem acima, o servidor sobe em modo de projeto novo (`McpOptions.WithoutDeclaration`, `NewProjectMode`), só leitura, com `spock_project_design_*` e `spock_project_scaffold_*`; o único projeto visível é a cópia autorizada no Spock que contém a pasta (`McpProjectResolver` com `folderOnly`), nenhum outro projeto autorizado entra, e as demais ferramentas do catálogo respondem `POLICY_DENIED` explicando que falta o Harness. Declaração sem `project.id`, `--project` junto com a pasta, `spock db` e o hook continuam recusando. Depois de aplicar o Harness a conexão precisa ser reiniciada para ganhar o catálogo inteiro (o id estável é lido na partida). Provado com fio MCP real (`NewProjectModeTests`); não visto no aplicativo real com o agente.
- **Ferramentas MCP dentro do ambiente da tarefa (2026-12-15):** a rodada real mostrou que, com `mariliz-runtime mcp --project-dir <worktree do
  ambiente>`, `spock_git_changes`, `spock_review_changes` e `spock_delivery_check` liam a pasta original do projeto (branch `main`, 0 commits;
  revisão só dos arquivos novos da original), e a revisão aprovava sem ter visto o trabalho do agente. Corrigido (desenho "a"): o
  `WorkingCopyResolver` troca a pasta lida pela worktree da IDE só quando o git prova o parentesco, do lado do projeto autorizado
  (`--git-common-dir` igual **e** a worktree consta em `git worktree list` do projeto; subpasta de monorepo vira a mesma subpasta na worktree).
  Nenhum projeto novo entra na lista da pessoa; clone, repositório sem relação e `.git` copiado/forjado continuam lendo a pasta autorizada. O
  relatório da revisão continua gravado com o id do projeto, e a política de gates da entrega vem sempre da pasta autorizada (o agente não a
  afrouxa na worktree). Contratos `contracts/schemas/mcp/*` intactos (o aviso entra em `limitations`). Provado com git real em
  `TaskWorktreeToolsTests`. **Falta:** `spock_review_changes` revisa só o que não foi commitado; numa worktree em que o agente já commitou tudo
  o veredito é `not_run` ("sem alterações"), e a revisão da branch contra a base (commits da tarefa) ainda não é disparada pela IDE; ver na
  rodada real.
- **Falta:** a validação com GitHub real, repositório privado, macOS/Linux
  (RW-15 em [repository-workspace-roadmap.md](repository-workspace/repository-workspace-roadmap.md)).

### Ciclo de engenharia tarefa → PR (EP-*; roadmap em `docs/engineering-pipeline/`)

- **EP-14 (prova real), feita em 2026-12-13, parcial:** primeira rodada com Jira e GitHub reais, num projeto real, no app desktop de verdade, sobre um ticket já entregue
  (PR de prova em rascunho contra uma branch-base temporária, nunca contra o `master`, confirmado pela pessoa). **Provado no real:** pré-checagem (com 1 falso negativo: não olha o nível IDE
  da integração), ticket completo com anexos baixados, planejamento do motor, ambiente e pedido ao agente, sincronização do ciclo, revisão determinística, leitura, criação e comentário de PR no GitHub,
  preparo do QA e a tela do ciclo. **Defeitos achados:** o `master` não subia o motor (`MethodRoles` com métodos duplicados, corrigido no #691) e a tarefa sem plano aprovado pedia um
  `sourceId` ao usuário (#692). **Continua sem prova:** um agente real conduzindo o ciclo (nada dele chegou ao Spock, então só 2 dos 16 passos concluem), testes e evals sobre a mudança,
  leitura de imagem de anexo, juiz por modelo, aprovar/pedir alterações/mesclar no GitHub real, EP-11 com tarefa real, estudo de uso da tela. Relatório com números, os 16 passos e a maturidade antes e
  depois em [real-proof-report.md](engineering-pipeline/real-proof-report.md).
- **EP-14, defeitos #3 a #6 corrigidos e mesclados (2026-12-13):** a pré-checagem passa a olhar o nível IDE do vínculo Jira (#707, `ide_level_too_low`/`ide_level_needs_full`,
  sem nunca mudar o nível sozinha); o diálogo de Criar PR escolhe a base e ela entra no hash do token (#708, e `-x` deixa de valer como nome de branch); a tarefa do ciclo acompanha o
  ambiente do pedido atual, só entre pedidos da mesma tarefa e com trilha (#711); e os cartões Preparação do projeto e do agente leem o mesmo estado do ambiente (#712). Provado com
  GitHub, Jira e agente falsos e git real; **falta** rodar de novo a prova real (EP-14) com agente e GitHub reais para ver os quatro no app. Relatório:
  [real-proof-report.md](engineering-pipeline/real-proof-report.md) §3.
- **EP-15 (ligar o ciclo), em PR (2026-12-12):** antes dele nenhum fluxo criava nem alimentava a tarefa do EP-7 (só o EP-11 chamava `Create`). Agora o pedido
  aberto a partir da tarefa e a aprovação do plano abrem a tarefa (`pipeline.task.open`, falha vira aviso), `pipeline.task.sync` registra como **observado** o que o
  Spock já grava (ticket preparado, contexto, plano aprovado, ambiente, revisão, avaliação, PR) e conclui os passos que a guarda deixa, `spock_task_status` e
  `spock_task_register` dão ao agente leitura e progresso **declarado** (nunca decisão), `taskId` vira `traceId` na auditoria e no Execution Trace e a Execução mostra
  um resumo. **Falta:** rodada com agente real (INT-00/EP-14), *(Juízes, evals e risco ganharam produtor no ticket "passos do ciclo sem produtor", abaixo.)* `actor` agora vem do canal autenticado ([actor-authentication.md](engineering-pipeline/actor-authentication.md); resta o processo do mesmo usuário com motor e credencial próprios). A tela única (EP-13) está em PR, vista só em testes; estudo de UX com pessoas pendente ([engineering-cycle-screen.md](engineering-pipeline/engineering-cycle-screen.md)). Detalhe e limites em
  [harness-orchestration-architecture.md](engineering-pipeline/harness-orchestration-architecture.md#ligar-o-ciclo-ep-15).
- **Passos do ciclo sem produtor, em PR (2026-12-13):** a verificação passo a passo (16 passos, quem escreve cada um) está em
  [harness-orchestration-architecture.md](engineering-pipeline/harness-orchestration-architecture.md#quem-escreve-cada-passo-mapa-final-depois-do-ticket-de-lacunas-2026-12-13).
  `pipeline.task.sync` agora registra como **observado** risco (derivado do pedido), conhecimento e impacto (entrega de contexto e índice), mudança (git da branch e da
  worktree), testes (só da revisão com testes autorizados), juízes (determinísticos da revisão) e evals (diário do Harness; sem validação depois da mudança o item volta
  `TASK_EVAL_NOT_RUN`, "eval não executado", e o método é o `harness.validate` existente). Nenhum eval, juiz ou método novo; nada é marcado `done` sem artefato verdadeiro.
  **Feito em 2026-12-17:** viabilidade e plano técnico passam a ter produtor por regra escrita (`feasibility-rules/1`, `tech-plan-rules/1`, `basis=observed`; ver o mapa dos 16 passos). **Falta:** rodar as verificações autorizadas na worktree da tarefa (hoje `DG-004` só passa com revisão da pasta
  do projeto); critérios para `DG-001`/`DG-005`; o eval do Harness é do projeto, não da mudança; rodada com agente, Jira e GitHub reais.
- **Juízes da entrega na rodada real do projeto novo (2026-12-17):** dois achados. **(1) Critérios do backlog: feito** (branch `claude/juizes-testes-e-criterios-5d037f`, sem PR).
  O pedido que cita uma história (`US-16`) leva os critérios `- [ ] Dado ... então ...` de `.spock/arquitetura/backlog.md` ao juiz de cobertura: `spock_delivery_check`
  ganhou `story` (contrato v2), `quality.delivery.evaluate` ganhou `story`, o brief do `spock_boot` e o pedido ao agente passam o id, e a origem é `backlog`. O backlog é lido
  da pasta autorizada, nunca da cópia da tarefa; história fora do backlog não vira critério e a resposta diz isso. **Falta:** o ciclo (`pipeline.task.sync`) ainda não
  sabe a história da tarefa, porque o pedido não é guardado no registro da tarefa; hoje só o agente (ou quem chama `quality.delivery.evaluate`) a informa.
  **(2) `DG-004` com testes rodados à mão: proposta com decisões tomadas (DD-TO-1 a DD-TO-6, 2026-12-17), não implementado.** O agente registrar o resultado não é observar; o caminho honesto é o Spock rodar o script
  detectado na worktree com autorização permanente da pessoa. Desenho e decisões em
  [proposta-testes-observados.md](engineering-pipeline/proposta-testes-observados.md).
- **EP-12 (operações de PR no provedor), em PR (2026-12-13, DD-EP-1 decidida):** o Spock passa a escrever no GitHub **só a pedido da pessoa**, uma ação por vez, em duas etapas
  (`management.pullrequest.prepare` revisa sem enviar nada e devolve o texto exato, as pré-condições e uma confirmação de uso único; `.confirm` envia; `.cancel` descarta): criar
  (rascunho do Spock a partir da tarefa), atualizar, comentar, aprovar, pedir alterações e mesclar. O merge é sempre uma confirmação separada, nunca encadeada a uma aprovação, e
  aprovar a avaliação do Spock (EP-11) não aprova nem mescla o PR. Nenhum método está no MCP nem no Boot; o hook não mudou; o nível de confirmação é configurável por ação, mas só
  existe `always`. Criar e atualizar registram o PR na tarefa do ciclo. **Provado só contra um GitHub falso com estado; nada foi provado no GitHub real e a tela só foi vista em
  Vitest.** Isto substitui o "escrita no provedor é a EP-12" da linha da EP-5 acima. **Decisões pendentes:** outro nível de confirmação, revisão em linha, outros provedores.
  **Rascunho com conteúdo (2026-12-17, branch `claude/pr-corpo-com-conteudo-874192`, sem PR):** ao criar sem texto, o corpo sai por regra, sem modelo, com o que a branch muda
  (nomes e contagens do diff real, nunca conteúdo), testes, revisão e juízes com critérios, contexto usado e omitido, ativos de inteligência provados pelo motor (o uso
  pelo agente de regras, skills e MCP **não é rastreado**) e riscos e pendências (inclui avaliação da entrega incompleta); cada fato diz se foi observado pelo Spock ou
  declarado, e o que falta diz "não informado". Mesmo contrato e mesma confirmação de uso único (o texto novo tem outro hash). **Provado só com registros montados em
  memória e, para o diff, git e worktree reais; não visto numa tarefa real com agente, Jira e GitHub reais, nem na tela.** Detalhe em
  [pull-request-intelligence.md §5.7](engineering-pipeline/pull-request-intelligence.md#57-o-rascunho-que-o-motor-gera-título-e-corpo).
  Detalhe e limites em [pull-request-intelligence.md](engineering-pipeline/pull-request-intelligence.md#5-operações-de-escrita-no-provedor-ep-12).
- **EP-7 (estado da tarefa e contrato dos 16 passos), feito no motor, PR aberto, sem tela (2026-12-12):** métodos `pipeline.task.*` (create, get, list, advance, register, skip, reopen).
  A tarefa tem `taskId` estável, é idempotente por (projeto, chave) e recusa branch, worktree ou PR já
  ligados a outra (`TASK_*_DUPLICATE`). Os 16 passos são dado versionado (dono, entrada, saída, critério, aplicabilidade por tipo e
  risco, sempre com motivo na dispensa); a guarda só deixa um passo ir a `done` com a saída registrada (tipo e hash), as entradas
  dos passos obrigatórios e o critério atendido, e diz o que falta. Artefatos **observados** (contexto, revisão, avaliação da
  entrega, ambiente, plano) × **declarados** (o resto). Persistência atômica com trava entre processos, histórico preservado.
  **Falta:** carimbar `taskId` como `traceId` na auditoria e no Execution Trace; conferir o PR no provedor (o `actor` já é autenticado por canal, ver [actor-authentication.md](engineering-pipeline/actor-authentication.md));
  expor ao agente via MCP (decisão à parte); tela (EP-2/EP-8); rodar um agente de verdade pelo ciclo. Detalhe e limites em
  [harness-orchestration-architecture.md](engineering-pipeline/harness-orchestration-architecture.md#estado-da-tarefa-e-contrato-dos-16-passos).
- **EP-4 (contexto por tarefa no pedido ao agente), feito no código, a conferir (2026-12-12):** o pedido ao agente leva o foco (chave do
  ticket), a evidência do índice, quem usa os arquivos e os testes (`context.taskContext`, sem modelo) e manda chamar `spock_boot` e
  `spock_impact` antes de editar; o registro de entregas ganhou `runId`, `taskKey`, `role` e o motivo de cada item que ficou de fora
  (`omittedItems`), com registros antigos ainda legíveis; `ContextRole` (implementador, planejador, revisor) separa o que cada um
  recebe, sem mexer em `ContextConsumer`. Detalhe e limites em
  [harness-orchestration-architecture.md](engineering-pipeline/harness-orchestration-architecture.md).
  Provado com índice e git de verdade no motor e com cliente simulado na tela.
- **EP-4, falta provar (INT-00):** com um agente real, se o recorte melhora o trabalho e se o agente chama `spock_boot`/`spock_impact`; ver a tela
  de Execução no aplicativo. **Falta ligar:** o papel `reviewer` não tem chamador (a revisão só lê a versão; `spock_context_bootstrap` não tem
  `role`), o juiz em Python não tem papel próprio e a descrição/anexos do ticket ficam com o EP-1.
- **Rodada real de ponta a ponta (2026-12-15), uma tarefa de um projeto Angular feita só pelo aplicativo:** o fluxo Home → tarefa → pedido →
  Harness → ambiente → agente → PR funcionou com o Jira real. Corrigido na branch `fix/achados-rodada-esm0019-130`: o painel de anexos ganhou o botão
  de baixar (nenhuma tela chamava `integration.workitem.prepare`), "Abrir Serviços" do pré-flight abre Serviços (um mapa só, `PREFLIGHT_FIX_PATH`) e o 404
  do GitHub num repositório privado diz o que conferir na credencial. **Falta:** o Harness sem commit não chega ao ambiente da tarefa (a worktree nasce da base,
  então o MCP e os hooks do agente não existem lá); as ferramentas de git, revisão e entrega chamadas de dentro do ambiente leem a pasta original, não a
  worktree, e aprovam sem ver o trabalho do agente. A conexão GitHub por token não alcança repositório de organização sem a autorização do token;
  o login do `gh` alcança.

### Licenças

- Pacotes NuGet com aviso de vulnerabilidade no build, resolvidos em 2026-12-08 (#538, #540): `Microsoft.Data.Sqlite` 10.0.16
  (traz `SQLitePCLRaw` 2.1.14, que corrige o SQLite embarcado, CVE-2025-6965) e `MySqlConnector` 2.6.2 (GHSA-473q-m89c-ghf8).
  O build do motor agora fecha com 0 avisos e `dotnet list package --vulnerable --include-transitive` não aponta nenhum.
  Em 2026-12-11, o mesmo aviso voltou para `System.Formats.Cbor` 11.0.0 (GHSA-jhxf-6qff-p2jg, via `AWSSDK.CloudWatch`): fixado na 11.0.1 em
  `Mariliz.Infrastructure.Cloud` (INT-15 da auditoria de integração). O runtime embutido no motor autocontido (10.0.15) ainda consta como afetado pelo mesmo aviso; o 10.0.16 existe desde 2026-12-08 (SDK 10.0.405) e falta o dono instalar o SDK e subir o `global.json` (passos no roadmap da auditoria de integração, INT-15).
  Ao trocar pacote, regenerar o inventário **depois** do `dotnet restore runtime/Mariliz.sln` e com `node_modules` de verdade
  (uma junção grava o caminho do usuário nas evidências); o CI confere com `generate_sbom.py --check`.
- Riscos abertos: R-01 (P0), R-05, R-06 (EULA e repasse do VC++), R-07 (link para o fonte dos componentes MPL), R-10,
  R-11, R-12 (atribuição CC-BY), R-13, R-14, R-15 (LICENSE ao lado do OpenTofu), R-17. Fonte:
  [LICENSE_RISK_REGISTER.md](compliance/LICENSE_RISK_REGISTER.md).

## 5. Implementado, mas nunca validado de verdade

- **Integrações**: GitHub e Jira de ponta a ponta (o E2 espera um token com escopos do Jira; o login pela conta já foi visto ao vivo, abaixo); conferência da chave OpenAI.
- **GitHub pelo login do `gh`** (segunda forma de conectar, ao lado do token): coberto por testes do motor e da tela e visto ao vivo no Windows; falta o Linux/macOS (o `gh` pode guardar o login num cofre que o motor não alcança).
- **Tela Conexões › Serviços e formulário de conexão redesenhados** (cartões de integração em blocos, filtros e busca, serviços disponíveis, formulário em duas colunas com painel de ajuda): visto ao vivo em 1920, 1366 e celular. Fora desta entrega: testar a credencial antes de salvar (o motor só confere ao salvar), botão de copiar token e branch do repositório (não vem nos dados).
- **Início redesenhado, com remoção das listas e destaque de tipo nas tarefas** (#583, mergeada em 2026-12-10): cabeçalho com
  projeto ativo, indicadores só com dado real, lixeira "Remover da lista" com Desfazer em projetos recentes, atividade,
  pedidos recentes e tarefas abertas, e resumo das tarefas do Jira por tipo (bugs, funcionalidades, tarefas, épicos) e por
  sinal de atenção (prioridade alta, sem responsável, paradas há 30+ dias). A remoção só tira da lista: recentes ficam no host
  (`forget_recent_project` e `restore_recent_project`, o item esquecido fica na memória do host para o Desfazer); atividade,
  pedidos e tarefas ficam em `localStorage` (`spock.home.hidden.*`). Coberto por testes da tela, do host e do domínio; a lista
  de tarefas foi vista só numa página temporária com dados de exemplo (desktop e 375 px). **Nunca visto no aplicativo aberto**
  (Tauri com o motor): falta conferir a remoção e o Desfazer dos recentes de verdade, o botão "Trocar projeto" do cabeçalho
  (abre o seletor do menu lateral, não conferido) e o resto da Home em tablet e celular. Fora desta entrega: lixeira na
  página Atividade completa (só a Home tem), e o tipo e a prioridade do Jira são agrupados por palavras conhecidas em português
  e inglês (nome fora da lista aparece como "Outro tipo" ou sem destaque; vale conferir com os tipos do Jira real).
- **Lista de tarefas do Início sempre atualizada** (commit d3b08bcc, que entrou no `master` pelo merge do #607, e #608, mergeado
  em 2026-12-11): a lista só lê o que está sincronizado e a sincronização só rodava no botão de Serviços, então uma tarefa
  em "Fazendo" no Jira aparecia como "A fazer". Agora a lista sincroniza as fontes de tarefas ao abrir quando a leitura mais
  antiga passou de 10 minutos (ou nunca houve), tem o botão "Atualizar", e o selo mostra a hora da última sincronização
  (antes mostrava a hora em que o motor montou a resposta, o que dizia "atualizado" para uma lista velha). Na Execução, com o
  PR da tarefa à vista, as fontes de tarefas são sincronizadas em segundo plano, e "Procurar o PR" passou a esperar o fim da
  sincronização (limite de 60 s). Coberto por testes da tela, do domínio e da Execução; **nunca visto no aplicativo aberto
  com o Jira real**: falta conferir a ESM0036-186 indo para "Em andamento", o selo, o "Atualizar" e a falha de sincronização
  (conexão revogada). Limites conhecidos: a sincronização depois da entrega só dispara com a tela da Execução aberta (fora
  dela, vale a regra dos 10 minutos ao abrir o Início); o motor ainda devolve só `generatedAt` em `management.workitems`, sem
  a data da sincronização, e a interface a deduz de `integration.list`. Conferido no código em 2026-12-11: a Gestão não tem o
  rótulo "Atualizado" e mostra a hora da leitura das fontes (`items.lastSyncedAt`); `generatedAt` só aparece como "Lido" no
  diagnóstico da IDE, em Agentes, onde é a hora em que ele foi gerado. A tela da Gestão não foi aberta.
- **Jira com token com escopos** (terceiro formato de conexão, `accessMode` `scoped`, padrão na tela): o motor chama o gateway
  `api.atlassian.com/ex/jira/{cloudId}` com e-mail e token em Basic, e acha o `cloudId` em `/_edge/tenant_info` do site (conferido
  no site público ecosystem.atlassian.net). Coberto por testes do motor e da tela; **nunca rodou contra o Jira real com um token com
  escopos** (falta um token `read:jira-work` + `read:jira-user`). Motivo: a Atlassian revoga token pessoal sem uso por 90 dias a
  partir de 1º/03/2027 (changelog de 4/12/2026; fora da regra: conta de serviço e OAuth 2.0). Fora desta entrega: token de conta de
  serviço (não confirmado se aceita Basic com e-mail) e o login por OAuth, e avisar na conexão que o token está perto de ser
  revogado.
- **Jira por login com a conta Atlassian** (quarta forma de conectar, ao lado do token; cliente do servidor MCP da Atlassian, sem
  segredo no app, [desenho](plataforma/DESENHO_JIRA_OAUTH.md)): motor, contrato, host e tela implementados (passos 1 a 3) e
  **validado ao vivo em 2026-12-09** com uma conta de trabalho, um site e um projeto: login, teste, vínculo, 194 itens
  sincronizados, desconectar com revogação, entrar de novo e remover. O MCP não expõe `resolutiondate` nem `duedate`: o
  fechamento sai de `statuscategorychangedate` (184 de 184 conferidos com o histórico) e o prazo não chega, e a tela diz isso.
  Falta: renovação silenciosa depois de 8 h no aplicativo, porta variável no registro, o limite de chamadas do servidor, o teste
  de Rust do host e o cofre no Linux e no macOS. Decisão aberta: se o login passa a ser o padrão da tela (DD-JO-4).
- **Nuvem**: Azure e Google sem uma identidade de leitura real (a AWS foi validada). O login pelo CLI (**Entrar na conta**) foi
  provado com a saída real do `aws sso login`, testes de motor, tela e host; nunca de ponta a ponta no app instalado, e o `az`
  e o `gcloud` nunca rodaram de verdade.
- **Cofre** no Linux e no macOS.
- **IDEs**: Codex e Cursor reais (C3); C2 sem a resposta de um modelo em sessão logada, sem o instalador real e sem o
  `.deb` do lançador; prompts MCP na versão do cliente em uso.
- **Pacotes**: instalação real do NSIS e do `.deb`; pacotes Linux e macOS nunca rodaram, porque o CI está sem orçamento.
- **App empacotado**: indicador do menu, resumo de entrega, seção em Gestão, eventos de sincronização e tema do `Drawer`.
- **Acessibilidade com leitor de tela real** (Narrador e NVDA): a parte automatizável foi auditada em 2026-11-29 (26 telas por
  CDP: árvore de acessibilidade, foco, contraste, zoom e alto contraste emulados) e rendeu seis correções (PRs
  [#254](https://github.com/Fabinschulz/spock-studio/pull/254), [#255](https://github.com/Fabinschulz/spock-studio/pull/255),
  [#256](https://github.com/Fabinschulz/spock-studio/pull/256), [#257](https://github.com/Fabinschulz/spock-studio/pull/257),
  [#259](https://github.com/Fabinschulz/spock-studio/pull/259) e [#260](https://github.com/Fabinschulz/spock-studio/pull/260)).
  **Falta o dono** passar o [roteiro](acessibilidade/ROTEIRO-LEITOR-DE-TELA.md) (o que o leitor anuncia, a saída real do
  Terminal, alto contraste e zoom do Windows de verdade). Abertos na [auditoria](acessibilidade/AUDITORIA.md): rótulos de
  campo cortados a 400% de zoom (A11Y-07), rolagem horizontal a 320 px em Diagnóstico, Gestão e Infraestrutura (A11Y-08),
  `<form>` sem nome vindo da ui-kit (A11Y-09), alvos de 24 px na trilha de navegação e no separador do painel inferior (A11Y-10, A11Y-13).
- **Workspace unificado**: leitor de tela real (ver o item acima); computador sem projeto recente; tarefa real esperando aprovação; entrada
  de pedidos com modelo e ferramenta de IA instalados; envio de pergunta a uma ferramenta de IA; macOS e Linux; uma tarefa
  pendente de verdade no grupo Atividade da busca; uma ferramenta de IA instalada no grupo Agentes da busca (neste
  computador não há nenhuma).
- **Configurar**: conflito de arquivo, comando destrutivo, plano com proposta do agente, execução que falha ou é
  cancelada, comando de rede aprovado e leitor de tela.
- **Correções da medição da revisão (#330 e #335, 2026-12-01)**: passaram nos testes e no CI, mas nenhuma tela foi vista
  no aplicativo. Falta ver: (1) em Da ideia ao projeto, pelo agente da sessão, aprovar uma etapa, apagar ou quebrar
  `.spock/project-design.json` e clicar em "Ler de novo": a tela volta ao escopo, com "Prefiro usar o meu agente, sem
  chave" aberto e o aviso do que falhou, sem etapa nem aprovação da leitura anterior; (2) arrastar o divisor do painel
  inferior ou do painel de atividade e interromper o arrasto (Alt+Tab, soltar fora da janela, toque que vira rolagem):
  depois disso o painel não acompanha o ponteiro que só passa sobre a alça; (3) com um projeto recente salvo, recarregar
  a janela numa tela de Engenharia ou de Gestão: o aviso "Abra um projeto" não aparece enquanto o projeto é reaberto;
  (4) a partida do motor com um `journal.json` somente leitura ou travado foi vista no Windows com o binário de Debug
  (o motor sobe, avisa em stderr e marca os outros); falta no pacote instalado. Nada disso rodou no macOS.

## 6. Documentos com trecho desatualizado

Nenhum no momento. Corrigir aqui quando um documento for conferido contra o código e divergir.

## 7. Universal Boot

Entregue em 2026-11-26 e 27 (PRs #231, #234, #235, #237 e #239): fundação, retenção dos registros, capacidades e resumos,
Boots recentes com Retomar, período e quantidade tirados do pedido, `spock_boot` no MCP, modelo como segundo estágio da
intenção, segredo omitido do pedido. O desenho, as evidências e os riscos estão em [universal-boot](universal-boot/README.md)
e na [ADR-0010](architecture/adr/0010-universal-boot.md). Este é o único lugar onde as etapas e o que falta validar ficam
registrados; a seção 7.1 lista cada pendência com o que ela exige e como provar.

| Etapa | Situação | O que falta | Depende de |
| --- | --- | --- | --- |
| 0. Auditoria e arquitetura | Feita; o cartão do Início e a lista de Boots foram conferidos no aplicativo aberto | — | — |
| 1. Fundação | Feita: registro, ciclo de vida, checkpoints, recuperação, catálogo de 55 fichas, reconhecimento, permissão, plano, Project Boot, Request Boot; na Home, lista dos últimos Boots do projeto com Retomar e detalhe, conferidos no aplicativo aberto com um projeto temporário | BP-05 (projeto real), BP-06 (queda real) | — |
| 2. Capacidades do produto | Parcial: um fluxo real por domínio, só leitura e análise executam; toda capacidade direta tem resumo próprio (conferido contra a fixture do contrato) e há 55 fichas (a conversa da Home também lê o índice do projeto, `engineering.knowledge_search`), com histórico de riscos, revisões do Harness, estado, geração e drift de infraestrutura; período e quantidade tirados do pedido (indicadores, relatório, linha do tempo, auditoria, execuções); `spock_boot` no MCP (BD-3, só leitura, nível 0, 13 leituras do projeto; falta uma IDE de verdade chamar a ferramenta); reconhecimento por modelo como segundo estágio (BD-1) implementado com dublê, só onde o léxico não resolve, com a finalidade própria `boot`, teto de tokens e a mesma eval como régua | BP-02 (medir o modelo), BP-03 (IDE real), BP-04 (app com modelo e MCP), BP-08 (envio duplo no MCP), BP-09 (mais leituras no MCP), BP-11 (opções ambíguas) | Chave de modelo (H0-7), uma IDE logada com o lançador `spock`, decisões por capacidade |
| 3. Work Intelligence | Não iniciada | Gatilho de ingestão de backlog; sincronizador de roadmap; Harness State incremental; grafo de dependências e Dependency Resolution Brief; avaliação de prontidão do item | BP-14: sincronização agendada (hoje adiada); dependências e responsáveis (hoje inexistentes em Gestão); publicar o Brief num card exige **escrita em Jira ou GitHub**, o que contraria a decisão atual de só leitura |
| 4. Engenharia autônoma | Não iniciada | Work Boot, seleção de tarefas, orquestrador do Harness, execução de agentes com escrita, juízes e Pull Request | BP-15: etapa 3; nível 3 de autonomia com política explícita (ADR-0007); fronteira "a IA propõe, o motor decide" revista; validação com modelo real (H0-7) |
| 5. Automação empresarial | Não iniciada | Gatilhos contínuos, automação por organização, concorrência, priorização, indicadores gerenciais do Boot, evals contínuos | BP-16: identidade e organização (DD-2, inexistentes); etapa 4 |

Decisões do dono: BD-1 (modelo no reconhecimento), BD-2 (texto do pedido guardado com a linha de segredo omitida) e BD-3
(`spock_boot` no MCP) foram tomadas em 2026-11-27 e estão implementadas; a do escopo da auditoria também (só o Boot de
projeto é auditado). Aberta: BD-4 (identidade e retenção da auditoria, BP-01), em [universal-boot §6](universal-boot/README.md).
A auditoria (`audit.ndjson`) gira por tamanho desde 2026-12-11 (INT-17; política em [retencao-da-auditoria.md](architecture/retencao-da-auditoria.md)): 8 MB por arquivo, 10 rodados; a parte de BD-4 que continua aberta é guardar a pessoa.

### 7.1 O que falta validar, e do que cada item depende

A ideia é voltar a esta lista em outro momento e fechar um item por vez: cada linha diz o que precisa existir antes (a
dependência, que muitas vezes é do dono) e o critério de aceite. Um item só sai da lista com o resultado registrado no
documento de origem e a linha daqui removida ou marcada como feita. O detalhe de cada rodada com dado real está em
[validacao-real.md](validacao-real.md).

| Id | Pendência | Depende de | Como validar (critério de aceite) |
| --- | --- | --- | --- |
| BP-01 | Decisão BD-4: o registro do Boot e a auditoria passam a guardar a pessoa, com política de retenção | O dono; só faz sentido com identidade (DD-2, hoje inexistente) | Decisão escrita em [universal-boot §6](universal-boot/README.md); com identidade, o registro e a auditoria trazem a pessoa e há teste da retenção |
| BP-02 | Medir o segundo estágio de modelo com modelo real | Chave de modelo com limite de gasto (H0-7) e rede | Rodar `BootIntentModelEvalTests` (holdout ao vivo, passo a passo em [validacao-real.md](validacao-real.md)). Aceite: acerto com modelo não pior que sem modelo no holdout e no corpus de ajuste; no máximo 1.300 tokens de entrada e 120 de saída por pedido; resposta dentro de 20 s; poucas respostas `failed`. Saída: manter ligado, desligar, ou estender o estágio às resoluções de pontuação baixa (os 4 erros atuais do holdout são resolução errada e o estágio não os alcança) |
| BP-03 | Uma IDE de verdade chamando `spock_boot` | Lançador `spock` no PATH (instalador real, C2); `.mcp.json` do projeto com o servidor `spock` (Harness aplicado para claude-code); IDE logada. Cursor e Codex dependem do C3 e do C5 do hub | Na IDE: a ferramenta aparece; `mode: project` num projeto sem perfil diz que o perfil falta; um pedido de leitura responde; um pedido que altera algo volta como "abre a tela" sem executar; um pedido hostil não executa nada; a auditoria mostra `ide.boot` sem o texto do pedido; nada é gravado no projeto |
| BP-04 | O aplicativo aberto com o modelo e com o MCP | BP-02 (chave) e um build do motor com a inteligência empacotada (`MARILIZ_BUILD_PYTHON` no Python 3.14) | Repetir a rodada do app com CDP (motor real com `scripts/build-runtime.ps1`, `tauri dev` com `--remote-debugging-port`, pasta de dados nova em `MARILIZ_DATA_DIR`; o que a rodada anterior cobriu está em [universal-boot §4](universal-boot/README.md)): o cartão mostra "Entendido com ajuda do modelo" para um pedido que o léxico não resolve; estágio com falha cai no léxico sem erro visível; o registro traz o gasto; uma chamada de `spock_boot` com o app aberto, escrevendo em `boots/` ao mesmo tempo, não corrompe nenhum registro |
| BP-05 | Project Boot num projeto real do dono | O dono escolher um projeto (só leitura, nada de escrita) | Hash dos arquivos do projeto idêntico antes e depois; o relatório bate com o que o dono conhece (tecnologias, Harness, limitações); o perfil só aparece na pasta de dados; tempo aceitável |
| BP-06 | Queda real do processo no meio de um passo | Nada externo, só a máquina | Matar o motor durante um Boot demorado (análise de um projeto grande, `aitool.list`) e subir de novo: o Boot aparece como interrompido com Retomar, e a retomada não repete o que já foi feito. Hoje só foi simulado gravando o registro |
| BP-07 | Boot e MCP no Linux e no macOS | Máquinas reais; macOS está fora da primeira versão (ADR-0001, D2) | Rodar `BootProcessTests`, `McpBootProcessTests` e uma rodada do aplicativo em cada sistema |
| BP-08 | O MCP não barra o envio duplo: duas chamadas seguidas criam dois Boots | Decisão (serializar por projeto ou aceitar) | Teste concorrente pelo MCP com a regra escolhida |
| BP-09 | Mais leituras no MCP (decisões, relatório, linha do tempo, execuções, conhecimento, agentes, modelos, infraestrutura) | Serviços de leitura sem escrita e sem processo (hoje esses tratadores gravam ou sobem processo) e uma decisão por capacidade | Para cada uma: teste que compara o JSON do MCP com o do motor, escopo por projeto, auditoria `ide.boot` e a capacidade deixando de aparecer como indisponível |
| BP-10 | Filtros por tipo e por estado nos parâmetros do pedido | **Feito em 2026-12-01.** O pedido leva o estado da execução, o tipo da linha do tempo e a categoria da auditoria; valor fora da faixa do motor não passa, e a nota entra no título do passo | — | `BootParametersTests`, `O_filtro_pedido_vai_ao_motor_e_fica_dito_no_passo` e três frases novas em `BootIntentEvalTests` |
| BP-11 | O cartão do pedido ambíguo oferece opções que levam a "falta algo" | Decisão de UX (esconder, desabilitar ou ordenar as indisponíveis) | No app: o cartão só oferece o que dá para fazer, ou marca claramente o que não dá |
| BP-12 | Acabamentos do cartão e da execução | **Feito em 2026-12-01.** O catálogo `@reference/` e a análise `@analysis/` deixam de contar como órfãos; zero em andamento ou aguardando aprovação vira "nenhuma", e a âncora `#h:` da execução vira o nome da seção | — | `ProjectKnowledgeTests`, `BootSummariesTests` e o teste de DOM em `execution-page.test.tsx` |
| BP-13 | Reconhecimento léxico em frase nova (71% no holdout) | Frases de uso real, escritas sem olhar o reconhecedor, para formar um holdout novo (o atual já foi usado para decidir) | Holdout novo medido uma vez; ampliar fichas e termos só no corpus de ajuste |
| BP-14 | Etapa 3 (Work Intelligence): gatilho de backlog, sincronizador de roadmap, Harness State incremental, grafo de dependências, Dependency Resolution Brief, prontidão | Decisão sobre **escrita em Jira ou GitHub** (a escrita no Jira existe só para publicar o resultado de uma avaliação, com prévia e confirmação, e não vale para o Brief; ver T7c); sincronização agendada; dependências e responsáveis em Gestão. A primeira fatia, que só lê (grafo a partir dos vínculos "is blocked by" já sincronizados), não depende da escrita | Por entrega, com os critérios do desenho da etapa; começar pelo grafo de dependências lido e pela avaliação de prontidão, sem publicar nada |
| BP-15 | Etapa 4 (engenharia autônoma) | BP-14; nível 3 de autonomia com política explícita (ADR-0007); a fronteira "a IA propõe, o motor decide" revista; modelo real (H0-7) | Por entrega; o padrão é implementar automaticamente com revisão humana antes do merge |
| BP-16 | Etapa 5 (automação empresarial) | Identidade e organização (DD-2); BP-15 | Por entrega |
| BP-17 | Teto de gasto do estágio de modelo por período (hoje o teto é por chamada) | Decisão de política de custo | Teste do teto e do aviso ao atingi-lo |
| BP-18 | Build do motor com a inteligência empacotada no Python 3.14 (`MARILIZ_BUILD_PYTHON`) | Já validado no aplicativo (a inteligência subiu e o índice respondeu); falta o interpretador embarcado ser refeito do zero | Build limpo do pacote e do instalador, e a rodada do app depois dele |
| BP-20 | "Atue nas tarefas do Jira" era lido como "ver as conexões" e mandava para Serviços | **Feito em 2026-12-09 (#570).** A composição `composite.task_to_development` prepara o ambiente (pula se o Harness já está aplicado), mostra as tarefas abertas já sincronizadas (`management.workitems`, só leitura) e abre o pedido de engenharia com a tarefa escolhida; a resposta de conexões passou a dizer o estado de cada ferramenta. **Visto no app real em 2026-12-09** (Easymart.IntegracaoAnymarket, Jira vinculado e 194 issues sincronizadas): o pedido avança até "Tarefas abertas" e para em "Pedido de engenharia" por falta de provedor de IA (ver BP-21). **Falta:** a lista de tarefas ainda não foi vista com um modelo ou agente disponível; o pedido recebe só a chave e o título da tarefa (a descrição não é buscada no Jira) | Rodada no app com o Jira vinculado e o motor reconstruído; decidir se o pedido passa a buscar a descrição da tarefa | `BootNextStepTests`, `OpenItemsTests`, `BootIntentEvalTests`, `open-items.test.ts` e os dois testes novos em `home-page.test.tsx` |
| BP-19 | Um registro de Boot que não lê na partida adia a varredura inteira | **Feito em 2026-12-01.** A partida lista os ids sem abrir o arquivo e lê um a um; o que não abre é avisado e os outros seguem | — | `Boot_que_nao_le_fica_de_fora_e_o_outro_em_andamento_vira_interrompido`: dois Boots em andamento, um arquivo travado, o outro vira interrompido, o aviso cita só o travado, e na partida seguinte ele também vira |
| BP-21 | **Dois jeitos de trabalhar com a IA, lado a lado.** (1) **Chave:** a pessoa configura a chave de um provedor. (2) **Agente:** o Spock grava o MCP dele no projeto e usa o agente que a pessoa já tem (Claude Code, Cursor, Codex ou outro com modelo instalado), tanto na IDE quanto na CLI. Hoje o Início e o Boot só enxergam o caminho 1: "Pedido de engenharia" exige modelo configurado e a composição da tarefa para em "Falta configurar um provedor de IA" mesmo com o Claude Code instalado (visto no app real em 2026-12-09), e a tela Modelos de IA só oferece chave. **Primeira fatia feita em 2026-12-09 (branch `feat/bp21-pedido-sem-chave`):** a tela `/pedido` já seguia sem modelo, então o Boot deixou de exigir provedor para o "Pedido de engenharia" (e para a composição da tarefa); o resultado diz que o pedido segue pelas regras do motor e, quando há agente instalado (`BootFacts.Agents`, achado no PATH sem rodar o executável: Claude Code, Cursor Agent, Codex), qual deles trabalha sem chave. "Da ideia ao projeto", o assistente de gestão e o desenho de IaC com IA continuam exigindo provedor. **Segunda fatia (2026-12-09, branch `feat/bp21-chave-e-agente`):** o cartão `AiWaysCard` ("Duas maneiras de usar IA no Spock") mostra Chave e Agente lado a lado, com o estado de cada um, no topo de Modelos de IA e no lugar do cartão "próximo passo" do Início; o passo da IA do guia de primeiros passos passou a se chamar "Escolher como usar a IA" e vale por qualquer das duas vias (só conta agente instalado com suporte do Harness). O aviso do compositor continua olhando só a chave, porque o assistente de gestão ainda exige provedor. **Falta:** os itens (b) e (d) abaixo, e ver a lista de tarefas e o cartão no app real (não foi possível em 2026-12-09: a porta do `tauri dev` estava ocupada por outro app aberto) | O modo Sessão já existe (MCP `spock-studio`, `.mcp.json` e regras gravados pelo Harness, ferramentas `*_prepare`/`*_check`; ver [modos-de-modelo](modos-de-modelo/DESENHO.md), MM-2 e MM-5). O que falta: (a) ~~o Boot tratar o agente como alternativa a "modelo configurado"~~ (feito para o pedido de engenharia; falta fazer o mesmo, com `prepare`/`check`, para o assistente de gestão e a ideia ao projeto); (b) o pedido de engenharia, sem chave, virar a entrega ao agente: o Spock monta o contexto do projeto com a tarefa escolhida e diz como continuar no agente; (c) ~~a tela Modelos de IA e o cartão do Início mostrarem as duas opções juntas~~ (feito na segunda fatia; falta ver no app real); (d) Cursor e Codex (hoje só o Claude Code tem desenho de CLI, MM-3). **Decisões do dono:** DD-MM-2 (qual vale por padrão), DD-MM-4 (termos da assinatura) e como o Início entrega a tarefa ao agente (abrir a IDE ou o terminal, ou só deixar o contexto pronto em `.spock/`) | Sem chave, com um agente instalado e o MCP gravado no projeto, "atue nas tarefas do Jira" chega à entrega ao agente com a tarefa escolhida; teste de Boot com os fatos "agente disponível, sem modelo"; rodada no app real |
| BP-22 | **UX: o que a pessoa precisa para o fluxo andar fica acima da dobra.** Usuário leigo quase não rola a página, então a pendência que bloqueia o fluxo e o botão que a resolve ficam na primeira tela, antes do estado geral e dos detalhes. Visto em 2026-12-09: em Serviços, o formulário de vincular o projeto ao Jira fica no fim, abaixo de dois cartões longos; em Modelos de IA, a chave só aparece depois da lista de provedores | Revisar as telas do fluxo da tarefa (Início, Serviços, Modelos de IA, Configurar) em 1440×900 e em 900×650; levar para o topo a ação bloqueadora do projeto aberto e recolher o resto. Princípio vale para toda tela nova, junto dos de [configuracoes.md](redesign/configuracoes.md) | Em 900×650 o botão da ação que destrava o fluxo aparece sem rolar, conferido no app aberto (e, se der, por um teste que mede se o botão primário está dentro da janela) |
| BP-23 | **Da análise ao PR: a tarefa chega ao agente e volta conferida.** Hoje a Execução só analisa (contexto, plano, impacto); não escreve código, não cria branch e não abre PR, e os conectores de Jira e GitHub só leem. **Fatia 1 mergeada em 2026-12-10 (#593, só interface):** o guia da Execução mostra o caminho inteiro (Pedido → … → Análise pronta → Implementação → Entrega (PR)); "Implementar com o agente" abre o cartão com os três gestos (copiar o pedido ao agente, abrir o agente na pasta do projeto, voltar e "Conferir a entrega", que leva à Qualidade com a barra de retorno de volta à execução); o pedido leva a tarefa, a análise e as regras (branch `spock/<chave>-<título>`, `spock_review_changes` e `spock_delivery_check` antes do PR, PR sem merge); a entrega fica lembrada só neste computador. **Fatia 2 feita em 2026-12-10 (branch `feat/execucao-entrega-pr`, só leitura):** o método `management.taskdelivery` procura, no que o Spock já sincronizou do GitHub, o PR da tarefa (pela branch exata `spock/<chave>-<título>`, ou pela chave do Jira no título ou na branch; no máximo 5) e devolve estado (rascunho, aberto, mesclado, fechado), checks contados e revisões; a Execução, depois de entregue ao agente, fecha "Implementação", põe "Entrega (PR)" em andamento (ou concluída se mesclado) e mostra os chips; "Procurar o PR" sincroniza as fontes com pull requests e lê de novo; sem achar, diz o motivo (GitHub não ligado, sincronização que não terminou, só os 30 PRs abertos mais recentes têm detalhe). Nenhuma escrita nova. **Fatia 3 feita em 2026-12-10 (branch `feat/execucao-ambiente-da-tarefa`, empilhada na da fatia 2):** os métodos `taskenv.status` e `taskenv.prepare` (só a interface chama; fora do catálogo do Boot e do MCP) criam, a pedido da pessoa e depois de ela ver o que será criado, uma worktree do repositório do projeto na branch `spock/<chave>-<título>`, a partir da branch padrão (`origin/HEAD`, `main` ou `master`), na pasta de dados do Spock (`tasks/<20 letras da branch>-<6 hex>/worktree`; curto de propósito, ver abaixo), e guardam o pedido ao agente ao lado dela, nunca dentro. A pasta do projeto, a árvore de trabalho e a branch aberta não mudam; o git só grava a branch nova e o registro da worktree. Os hooks do projeto não rodam, nada vai à rede, repetir devolve o mesmo ambiente, e uma pasta alheia no lugar não é apagada. O pedido que a pessoa copia passa a mandar o agente trabalhar só nessa pasta. **Rodada real em 2026-12-10 (clone de um conector .NET do dono, app com motor real):** análise, ambiente e entrega ao agente funcionaram e a pasta do projeto ficou idêntica. Achou um defeito, já corrigido: no Windows a opção de caminho longo só valia na criação, e o git de quem trabalha na worktree recusava arquivos acima de 259 caracteres (branch de 40 letras num projeto com caminhos de 142 já passava). O caminho do ambiente agora tem só um trecho da branch e um hash, e o pedido guardado ao lado da pasta já manda trabalhar nela. Ainda sobra: projeto cujos próprios caminhos passam de uns 200 caracteres continua dependendo do suporte a caminhos longos do Windows. Não visto: PR achado de verdade (pede GitHub ligado), análise com modelo, Linux e macOS. **Fatia 4 feita em 2026-12-10 (branch `feat/execucao-abrir-o-agente`):** com o ambiente pronto, o cartão oferece "Abrir <agente> no ambiente" (Claude Code, Codex ou Cursor Agent, os que têm início interativo conhecido). Depois da confirmação, que diz que o terminal integrado atual é substituído e que as permissões são as do próprio agente, o host abre o terminal na pasta da worktree e digita uma linha fixa (`<binário> "Leia o arquivo ../pedido-ao-agente.md e execute o que ele pede."`) depois que o shell aquietou. A tela manda só projeto, branch e id do agente: a pasta e o pedido vêm do motor (`taskenv.status`) e o host confere que existem e que o pedido está ao lado da pasta; nenhum texto da tarefa chega ao shell, o ambiente do terminal continua sem variáveis com cara de segredo (o agente usa o login dele) e o Spock não passa flag de permissão nenhuma. Abrir o agente conta como entrega: a execução passa a procurar o PR. Testes do host rodam um shell de verdade; **não visto:** o agente real abrindo pelo botão no app e o primeiro aviso de confiança de pasta de cada ferramenta (é dela, não do Spock). **Correção do PATH (2026-12-10, branch `fix/terminal-achar-o-agente`):** o terminal digita o nome do agente (`claude`), mas o Claude Code que o app do Claude instala (`%LOCALAPPDATA%\Claude-Data\...\claude-code\<versão>\<hash>\claude.exe`) não está no PATH do shell, então a linha falhava com "comando não encontrado" mesmo com o agente instalado. O host agora procura o binário nos lugares conhecidos (`terminal/locate.rs`, só olha pastas, nunca executa nada) e acrescenta a pasta dele ao PATH do terminal só quando o nome falta; quem já o tem no PATH não muda. Testes do host cobrem a busca e a regra de acrescentar. Ainda não visto com o clique real no app. **Regra do dono, pedida em 2026-12-10 depois da rodada real: o harness do projeto é obrigatório no caminho da análise ao PR.** (1) Projeto que já tem harness (instruções do agente, skills, agentes, regras, gates de commit, ciclo de especificação, lint do harness): toda tarefa entregue pelo Spock passa por ele, e a entrega só aparece como conferida se isso foi medido; (2) projeto sem harness: o Spock o configura de ponta a ponta, com aprovação da pessoa e nada gravado sem ela. Em três fatias, cada uma com PR próprio. **Fatia 5a feita em 2026-12-10 (branch `feat/execucao-harness-do-projeto`):** o método `taskenv.harness` (só a interface chama, só lê; fora do catálogo do Boot e do MCP) detecta, pelo nome e pela presença dos arquivos, o harness que o projeto já tem (`CLAUDE.md`, `.claude/CLAUDE.md`, `AGENTS.md`, skills, agentes, regras, hooks, scripts de gate como `check_commit`, `validate_spec`, `check_proofs`, `harness_lint` e hooks de git, pasta `.specs/`) e diz `configured`, `minimal` ou `absent`, sem executar nada do projeto. O pedido ao agente ganha o trecho "HARNESS DO PROJETO (obrigatório)": ler as instruções por inteiro, seguir o ciclo, rodar os gates antes de cada commit e do PR, parar e avisar se os arquivos não estiverem na worktree (não versionados), listar no PR o que rodou; o harness vence as orientações genéricas, menos a branch própria, `spock_review_changes`, `spock_delivery_check` e o não fazer merge. Sem harness, o pedido manda seguir o código existente; sem conseguir ler, manda ler as instruções se existirem. O motor não adivinha o comando de cada gate: quem o diz é a documentação do projeto. **Fatia 5b feita em 2026-12-10 (branch `feat/execucao-harness-na-entrega`, empilhada na da 5a):** a revisão da Qualidade lê o harness do projeto (o mesmo detector) e o que o diff fez com ele e grava em `ReviewRecord.ProjectHarness`; `HarnessFollowLine` monta a linha que a tela de Qualidade ("Quem avaliou", ao lado da conformidade) e o `spock_delivery_check` (entrada `harness`) mostram. Três estados: `no_harness` (o projeto não tem), `not_measured` (padrão: tem harness e o Spock não mediu se foi seguido) e `not_followed` (o diff apagou ou renomeou peça do harness). **Não existe "seguido":** o Spock não roda os gates do projeto nem lê a conversa do agente, e a linha diz isso em todo estado e que passar pelos juízes do Spock (QR-*, arquitetura, critérios, verificações) não é seguir o harness do projeto. Mede e mostra: peças do harness que o diff alterou ou apagou (gate ou hook editado: o resultado dele não vale como medida), gates que o projeto tem e que o Spock não rodou, e se o diff deixou rastro em `.specs/`. No `spock_delivery_check` nunca entra em "conferido"; apagar peça é pendência, o resto é "não verificável". Não bloqueia a entrega. A revisão em modo branch ou commit lê o harness da pasta de hoje. Não entrou em `spock_review_changes`. **Fatia 5b2 feita em 2026-12-10 (branch `feat/execucao-rodar-gates-do-projeto`):** o catálogo de verificações da Qualidade passa a oferecer, só lendo arquivos, o gate de lint do harness do projeto: um script `harness_lint`, `lint_harness` ou `check_harness` (`.py`, `.js`, `.mjs`, `.cjs`, até a 6ª pasta, fora de `.claude/worktrees/`; Python pelo ambiente virtual do projeto quando existe) ou um script do `package.json` com esse fim (`harness:lint`, `lint:harness`, `check:harness`, `harness`). Vem primeiro na lista, tipo `harness`, id `harness:<script>`, e roda pelo mesmo caminho das outras verificações: só com a caixa "Autorizo rodar os comandos marcados neste computador", como processo filho sem sandbox, com o comando montado pelo motor e mostrado antes. Os gates que pedem argumento (`check_commit`, `validate_*`, `check_proofs`) e os hooks de git não são oferecidos: o motor não inventa argumento e um hook pode reescrever arquivos. A linha do harness ganhou o estado `gates_passed` ("Lint do harness passou"): só aparece se o gate rodou, com autorização, e passou; a manchete diz "o resto não foi medido", os detalhes listam o que rodou e os gates que o Spock não rodou, e o aviso continua dizendo que passar pelos juízes do Spock não é seguir o harness. Gate que falhou ou estourou o prazo vira `not_followed`; gate que não rodou (sem autorização, sem a ferramenta, cancelado) continua `not_measured`, nunca aprovação; apagar peça do harness vale mais que o gate ter passado. No `spock_delivery_check`, `project-harness` entra em "conferido" só com `gates_passed` (o gate também aparece como verificação), em pendência com `not_followed` e em "não verificável" nos demais; o aviso segue como entrada própria. **Continua sem existir "seguido" inteiro:** o ciclo de especificação, os gates com argumento e a conversa do agente seguem sem medida. **Fatia 5b3 feita em 2026-12-10 (branch `feat/execucao-gates-da-especificacao`):** com a skill de especificação instalada no projeto (`.claude/skills/tlc-spec-driven/scripts/validate_spec.py`), o catálogo oferece uma verificação por funcionalidade que tem `spec.md` em `.specs/features/<f>/` (até 5, em ordem de nome; nomes com espaço ou símbolo ficam de fora), tipo `spec`, id `spec:<f>`, comando `python <validate_spec.py> .specs/features/<f> --root .` montado pelo motor; a pessoa marca a da tarefa e a regra da autorização é a mesma do lint. O `validate_spec` só lê o `spec.md` e não escreve nada. O `check_proofs` **não** é oferecido: ele roda todos os testes da funcionalidade e grava `proofs.md` no projeto, o que o Spock não faz sem uma tela própria que mostre isso. Um `validate_spec` de outro projeto, com linha de comando que o Spock não conhece, também não é oferecido. Passou entra na linha do harness como `gates_passed` (a manchete diz o que passou: o lint, a validação da especificação ou os dois, sempre com "o resto não foi medido"; o rótulo da tela virou "Gates do harness passaram"); falhou ou estourou o prazo vira `not_followed` ("a especificação não passou no validate_spec"); não rodou continua `not_measured`. O script rodado deixa de aparecer em "o Spock não rodou N gates". Limites: a pessoa escolhe a funcionalidade (o catálogo não conhece o diff, então com mais de 5 funcionalidades a da tarefa pode ficar fora da lista); passar no `validate_spec` diz que o `spec.md` está bem formado, não que a entrega o cumpre. Ainda a fazer: oferecer só a funcionalidade que o diff tocou, rodar `check_proofs` com tela própria, a conferência de conformidade com o Harness sem depender só de provedor de IA, e ver os gates rodando no app real. **Fatia 5c feita em 2026-12-10 (branch `feat/execucao-configurar-harness`, empilhada na da 5b):** sem escrita nova. O cartão "Implementar com o agente" mostra, pelo `taskenv.harness`, "Projeto sem harness" ou "Harness do projeto incompleto" (estado `absent` ou `minimal`) e o botão "Configurar o harness do projeto", que leva à tela Harness (`#/projeto/harness`) com a barra de retorno de volta à execução. É o fluxo que já existe de Configurar projeto: o Spock monta a proposta, a pessoa revisa e aprova, e só depois ele grava; nada é gravado pelo cartão. Com harness configurado o cartão só avisa que o pedido o torna obrigatório e que a Qualidade mostra o que foi lido. Limites: a tela Harness abre no projeto selecionado, que pode não ser o da execução; o pedido ao agente já copiado antes de configurar não se atualiza (copiar de novo depois de voltar); o harness montado pelo Spock é o do catálogo dele, não o ciclo de especificação e os gates que um projeto monta por conta própria. Achado da rodada real ainda aberto: a busca do pedido não trouxe os arquivos certos.

**Falta da fatia 3:** remover o ambiente pela tela (hoje só `git worktree remove` à mão); o `.mcp.json` e a configuração do agente só chegam à worktree se estiverem versionados. **Falta no BP-23:** (1) PR achado sem a sincronização manual (hoje o PR só aparece depois de uma sincronização; sem acompanhamento em segundo plano); (2) fila de N tarefas: **o motor do planejamento (EP-3) e a tela de seleção e plano (EP-2, em PR) estão feitos; ver `docs/engineering-pipeline/multi-task-planning-architecture.md`**: os métodos `planning.analyze`, `planning.adjust`, `planning.get`, `planning.versions` e `planning.approve` recebem N tarefas e devolvem o grafo de dependências com a evidência de cada aresta (fato, observação ou palpite), a classificação por tarefa (dependente, relacionada, independente, conflitante, bloqueada), fases derivadas do conteúdo, a estratégia de paralelismo com a razão de cada decisão (limite configurável, padrão 2, só com isolamento por worktree e arquivo identificado), riscos por sinal e estimativa só com histórico; o plano é versionado em disco, a aprovação fica ligada ao hash e mudar a seleção gera versão nova preservando a anterior. Provado com git e arquivos reais; o índice nos testes é um substituto. **Tela (EP-2):** na lista de tarefas em aberto dá para marcar uma, várias ou todas (respeitando o filtro), desmarcar e limpar, por teclado e leitor de tela, e a seleção sobrevive a abrir o detalhe e a filtrar; cada linha mostra chave, título, tipo, prioridade, status, responsável e origem, com os sinais "ambiente criado", "em execução" e "PR" só de dado que o Spock já tem; filtro "só minhas" quando a conta é conhecida; total real e aviso de corte em 30 com "Carregar mais"; "Planejar" abre o painel do plano com classificação, evidência (declarado, observado ou palpite), fases, paralelismo, riscos e estimativa, "Tirar do plano" gera versão nova e "Aprovar" liga ao hash. Uma tarefa marcada segue o fluxo de abrir pedido; várias nunca iniciam execução. Campos novos e opcionais em `management.workitems` (descrição, critérios, pai, componentes, vínculos, PR, `viewers`, `limit`). Provado com vitest, teste .NET e fixture regenerada pelo motor, e visto no navegador com respostas simuladas a partir das fixtures de ouro; **não visto no app real com motor e Jira reais**. **Falta:** criar um ambiente por tarefa e rodar em paralelo de fato (EP-7), ligar a seleção ao tracker (EP-1), registro do plano na auditoria do projeto e testar com índice e projeto reais (BP-14); (3) o agente já abre por clique (fatia 4), mas a pessoa ainda acompanha e aprova dentro dele; rodar sem a pessoa na frente é o BP-15 (autonomia com política e revisão humana antes do merge). **Decisões do dono ainda abertas:** quem abre o PR (o agente com `gh`, ou o Spock com aprovação) e se o Spock pode comentar e mover a tarefa no Jira | BP-21(b), BP-14, BP-15, ADR-0007 | Visto no app real com um agente instalado: cartão, pedido copiado, branch criada pelo agente, PR achado pelo Spock com checks e revisões, e conferência em Qualidade |

## 8. Engineering Quality Intelligence (Q0 a Q7)

Desenho, contratos e o que está provado em [quality](quality/README.md); decisão na
[ADR-0011](architecture/adr/0011-engineering-quality-intelligence.md). Uma onda por vez, cada uma com o seu PR; a ordem só muda
com dependência técnica comprovada. A referência é a categoria das ferramentas de revisão por IA, sem dependência de nenhuma.

| Onda | Situação | Prioridade |
| --- | --- | --- |
| Q0 Estabilização da fundação | Parcial: o PR #231 e os seguintes do Boot estão mergeados e a suíte do Boot passa; as pendências BP-02 a BP-07 da seção 7.1 seguem abertas | Alta |
| Q1 Revisão nativa | **Primeira fatia entregue**: leitor de alterações, revisão das alterações locais, de uma branch e de um commit, contrato de achados, 15 regras, juízes determinísticos, histórico, tela e Boot; a revisão pode partir de um item sincronizado (Jira, GitHub) e ler os critérios de aceite da descrição (2026-12-01), e a revisão por modelo recebe as linhas do mesmo arquivo ao redor de cada alteração; faltam o contexto de outros arquivos, o leitor de `.gitattributes` e a revisão fora da pasta do projeto | Alta |
| Q2 Multi-juiz e execução de qualidade | **Parcial (2026-11-28; medição por SZZ em 2026-11-30 e com modelo em 2026-12-01, pelo Claude Code CLI, antes e depois do contexto no modelo: precisão entre os decididos de 16% para 42% numa amostra de 20 achados, que não prova, [medicao.md](quality/medicao.md); falta o conjunto inteiro, repetir a rodada e uma amostra maior):** revisão por modelo e conferência de critérios (hipóteses com evidência no diff), verificações do projeto com autorização (Node, .NET, Python, Go, Rust e Java, 2026-11-29), decisões por achado, assinatura da entrega e pedido de correção; a rodada ao vivo no gateway foi feita em 2026-11-28 (1 cenário). Faltam o Regression e o Dependency Judge mais finos | Alta |
| Q3 Segurança | **Primeira fatia (2026-11-29):** SCA das dependências alteradas no diff, consultando o OSV só com pedido explícito por revisão; SAST só avaliado, sem instalar nada ([avaliação](quality/avaliacao-sca-sast.md)). Faltam arquivo de bloqueio, dependência transitiva, Maven e Gradle, alcance do código, licenças e abandono | Média |
| Q4 Governança de regras | **Duas entregas (2026-11-30):** QD-1 resolvida (opção B, seção `rules:` no `spock.yaml`); modelo canônico, `QR-*` mapeadas, leitor, resolvedor com piso e ajustes de gravidade e modo valendo no veredito (o projeto pode pedir que uma regra bloqueie). Conformidade com o Harness: o caminho 1 do desenho [CONFORMIDADE_DO_HARNESS.md](quality/CONFORMIDADE_DO_HARNESS.md) está entregue (extração da rubrica, pergunta ao modelo, linha no relatório, transparência de dados, dataset e gate contra regressão); falta medir o julgamento do modelo, que só uma rodada com chave real (H0-7) mede. Faltam exceções com responsável e prazo, tela das regras, essa rodada e a camada de organização (DD-2) | Média |
| Q5 Inteligência de software | Não iniciada | Média |
| Q6 Revisão de Pull Request | Não iniciada | Baixa |
| Q7 Qualidade autônoma | Não iniciada; espera Q2 e a etapa 4 do Boot | Baixa |

### Q0 — Estabilização da fundação

- **Objetivo:** só ampliar a qualidade sobre um Boot que se prova.
- **Escopo:** fechar BP-02 (medir o estágio de modelo), BP-03 (IDE real chamando `spock_boot`), BP-04 (aplicativo com modelo e
  MCP), BP-05 (Project Boot num projeto real), BP-06 (queda real). Um classificador léxico só (hoje há mais de um); nada de
  reconhecimento por modelo sem medir o léxico antes. Linha de base das evals com modelo real (H0-7).
- **Aceite:** os critérios de cada BP em 7.1; uma capacidade nova (como a de revisão) se registra, é reconhecida, tem a
  disponibilidade avaliada e executa com a permissão certa, provado por teste e no aplicativo aberto.
- **Depende de:** chave de modelo, IDE logada, projeto real escolhido pelo dono. **Risco:** medir o holdout já usado.
- **Evidência esperada:** relatórios em [validacao-real.md](validacao-real.md).

### Q1 — Revisão nativa (entregue em parte)

- **Entregue:** `quality.review.start/list/detail`; Working Tree Review, Branch Review (base sempre explícita) e Commit Review
  (`mode: "commit"`, contra o primeiro pai; commit raiz recusado com mensagem clara; a análise de arquitetura não roda, porque
  lê a pasta de trabalho de hoje); achados com
  arquivo, linha, evidência e confiança por critério; deduplicação, descarte de linha que mudou, gerado/binário/terceiros
  fora da leitura; juízes de Segurança, Arquitetura, Qualidade, Regressão e Entrega; relatório, histórico e tela `/qualidade`;
  capacidades `quality.review_changes`, `quality.review_branch` e `quality.review_commit`; eval com gabarito (`code-review.json`).
- **Entregue depois (2026-12-01):** a revisão parte de um item sincronizado (`quality.item.list` e `quality.item.criteria`), lê os
  critérios de aceite do texto da descrição sem modelo e grava a origem (`review.origin`); a revisão por modelo recebe também o
  arquivo ao redor de cada alteração e exige o cenário que faz o achado falhar; `spock_delivery_check` entrega à IDE o estado da
  revisão que a Qualidade já apurou; a Gestão acende o risco "Entrega com pendência" a partir da última revisão de cada item
  ([README §3.1](quality/README.md)).
- **Falta:** contexto de outros arquivos na revisão (chamadores, símbolos, o índice), porque hoje o contexto é só do mesmo arquivo;
  a classificação do item por tipo (feature, bug, tarefa) e item na revisão iniciada pelo Boot ou pelo MCP, que hoje não recebe
  nenhum; item sincronizado antes de a descrição ser lida só tem critérios depois da próxima sincronização; leitor de
  `.gitattributes` (`linguist-generated`); revisão de arquivos fora da pasta do projeto.
- **Aceite do que falta:** cada item com teste sobre um repositório git de verdade e uma linha no [quality](quality/README.md).
- **Risco:** os detectores são padrões e não medem qualidade; sem linha de base sobre alterações reais, a eval só impede regressão.
- **Evidência esperada:** uma revisão de alterações reais do dono, comparada com o que a pessoa teria apontado.

### Q2 — Multi-juiz e execução de qualidade

- **Objetivo:** juízes que dependem de dados novos e verificações que rodam de verdade.
- **Escopo:** revisão por modelo (finalidade própria, teto de tokens, resposta em contrato, achado só vale com arquivo, linha e
  trecho que existem no diff, sempre como hipótese); Regression, Dependency e Final Delivery com mais critérios; catálogo de
  ferramentas de qualidade por stack (comando, versão, diretório, prazo, risco); execução de build, testes, lint e typecheck
  com lista fechada, aprovação e limites, sem afirmar isolamento que o processo filho não tem.
- **Aceite:** execução bloqueada por falta de ferramenta nunca é aprovada; comando só vem do projeto ou do usuário; relatório
  com comando, versão, duração, saída redigida e estado (`passed`, `failed`, `blocked`, `not_run`, `timed_out`, `cancelled`).
- **Depende de:** QD-2, QD-3, a decisão 3 do ciclo 2 e a chave de modelo. **Risco:** executar código do projeto na máquina da pessoa.
- **Evidência esperada:** rodada real num projeto .NET e num React, mais a comparação de modelos nos mesmos casos.

### Q3 — Segurança

- **Entregue (2026-11-29):** a [avaliação de SCA e SAST](quality/avaliacao-sca-sast.md) e a primeira fatia do SCA: dependências
  acrescentadas ou alteradas nos manifestos do diff, consultadas ao OSV só com o pedido explícito da pessoa (a lista de pacotes e
  versões sai do computador, e a tela diz isso), como achados `security` no mesmo contrato; falha de rede é "não rodou". SAST
  (Semgrep ou Opengrep): só avaliação, sem instalar nem empacotar; a licença das regras do Semgrep não permite redistribuí-las.
- **Escopo:** SAST (avaliar licença e cobertura por stack antes de escolher), SCA (dependências diretas e transitivas, CVEs,
  abandono, licenças, a partir de fontes públicas), normalizados no mesmo contrato de achados, sem duplicar o scanner atual.
- **Aceite:** o catálogo de compatibilidade de versões não é tratado como SCA; ferramenta só entra com plano, origem, licença e aprovação.
- **Depende de:** Q2 (execução). **Risco:** licença e taxa de ferramentas; falso positivo de dependência.

### Q4 — Governança de regras

- **Entregue (2026-11-30, primeira entrega):** a QD-1 foi resolvida pela opção B ([comparativo](quality/qd-1-comparativo.md)).
  `Quality/Rules` tem o modelo canônico (id, escopo, gravidade, confiança, tipo de validação, modo, obrigatória), as `QR-*`
  mapeadas sem mudar nenhum comportamento, o leitor da seção `rules:` do `spock.yaml` e o resolvedor com o piso (o projeto
  endurece, nunca afrouxa uma regra obrigatória). O relatório diz o que leu e conferiu; o veredito não muda.
- **Entregue (2026-11-30, segunda entrega):** os ajustes aceitos de `rules:` valem no veredito. O achado ganha `mode`; o veredito, os
  juízes, as decisões da pessoa e o pedido de correção usam o modo. O projeto pode pedir `blocking` para uma regra heurística (o
  relatório diz que bloqueia por regra do projeto e a tela mostra à parte); nunca afrouxa o piso.
- **Falta:** exceção com responsável, prazo e plano aprovado, tela das regras, a medição do julgamento do modelo na conformidade
  com o Harness (rodada com chave real, H0-7; o resto da conformidade já está entregue, ver a seção do Harness acima) e as camadas
  de cima (DD-2).

- **Escopo:** modelo canônico de regra (id, escopo, severidade, tipo de validação, modo informativo/aviso/bloqueante,
  exceção com responsável, histórico); hierarquia organização, portfólio, projeto, repositório, diretório, stack e tipo de
  atividade, com precedência e sem regra local contornando uma obrigatória; medição de conformidade; o Harness segue
  projetando regras nas IDEs. O modelo nunca altera regra obrigatória; sugestão de regra passa por revisão humana.
- **Aceite:** as regras `QR-*` viram o primeiro conjunto do modelo; uma exceção autorizada fica registrada e aparece no relatório.
- **Depende de:** QD-1 e de identidade/organização (DD-2) para as camadas de cima. **Risco:** criar um segundo sistema de configuração.

### Q5 — Inteligência de software

- **Escopo:** evals de contexto de código (Recall@K, MRR, precisão, contaminação, frescor, cobertura de símbolos, dependências,
  context fit) antes de qualquer embedding ou mudança de armazenamento; análise estrutural por AST onde compensar; contexto
  multirrepositório só com controle de acesso entre projetos, sem afrouxar o isolamento de hoje.
- **Aceite:** comparação com o SQLite FTS5 atual no mesmo dataset antes de trocar qualquer coisa.
- **Depende de:** Q1 (dataset de revisão) e de uma decisão do dono sobre escopo entre projetos. **Risco:** vazar contexto entre projetos.

### Q6 — Revisão de Pull Request

- **Escopo:** leitura do PR no GitHub (metadados, base e head, arquivos, diff, comentários, checks); contrato de escrita
  separado do de leitura e desligado por padrão (escopo de credencial, identidade, aprovação, auditoria, idempotência e
  controle de duplicação); Azure DevOps só se for suportado; adaptador opcional e isolado de uma ferramenta de código aberto,
  depois de avaliar licença, manutenção, segurança, consumo de modelo e substituição pelo mecanismo nativo.
- **Aceite:** nenhum comentário sem autorização; a ausência do adaptador não tira nada do núcleo.
- **Depende de:** a decisão sobre escrita em GitHub e Jira (BP-14). **Risco:** permissão de escrita ampliada globalmente.

### Q7 — Qualidade autônoma

- **Escopo:** devolver os achados ao agente que implementou, ciclo de correção com limite de tentativas, revisão e gates de
  novo a cada volta, histórico por ciclo; o agente não altera o resultado dos juízes, não remove teste nem enfraquece regra,
  e não corrige fora do escopo original; integração com o Work Boot e o Boot autônomo; monitoramento e evals contínuos.
- **Aceite:** achados corrigíveis sozinhos e os que exigem pessoa definidos por regra; o ciclo termina em aprovado, no limite
  ou como inconclusivo.
- **Depende de:** Q2, a etapa 4 do Boot (BP-15) e o nível 3 de autonomia com política explícita (ADR-0007). **Risco:** autonomia sem freio.

### Pendências da frente de qualidade (conferido em 2026-12-01)

Tudo que a frente de qualidade deixou em aberto, num lugar só, para retomar sem reler as ondas. O que já está entregue está nas
seções acima e em [quality](quality/README.md).

**Código, sem decisão do dono**

- **Q1:** contexto de outros arquivos na revisão (hoje só o mesmo arquivo); classificação do item por tipo e item na revisão do
  Boot ou do MCP; leitor de `.gitattributes` (`linguist-generated`); revisão de arquivos fora da pasta do projeto.
- **Q2:** Regression e Dependency Judge com mais critérios; ampliar a medição da revisão por modelo (já feita com 10 commits
  com defeito e 5 controles): conjunto inteiro de 30 commits ou mais, rodada repetida para medir a variação e amostra maior
  classificada ([medicao.md](quality/medicao.md)); rodar de verdade `go`, `mvn`, `gradle`, `pytest`, `mypy` e `cargo clippy`, que hoje só
  valem pela descoberta e pelo comando montado (provados com um executor de mentira); sandbox real para as verificações.
- **Q3:** SCA em arquivo de bloqueio e dependência transitiva; Maven e Gradle; alcance do código; licenças e abandono; SAST
  só depois de escolher a ferramenta (licença das regras do Semgrep).
- **Q4:** exceção com responsável, prazo e plano aprovado; tela das regras; medição do julgamento do modelo na conformidade (rodada com chave real, H0-7).
- **Q5:** evals de contexto de código antes de qualquer embedding; análise estrutural por AST; contexto multirrepositório.
- **Q7:** ciclo de correção e revalidação; depende de Q2 e do Boot autônomo (BP-15).
- **Q0:** BP-02 a BP-07 da seção 7.1 (medir o estágio de modelo, IDE real chamando `spock_boot`, aplicativo com modelo e MCP,
  projeto real, queda real do processo, Linux e macOS).

**Depende do dono**

- **Revisão num repositório real do dono:** nenhuma foi feita; é a evidência que a Q1 espera e a única que mede se o relatório
  bate com o que a pessoa teria apontado.
- **Mais de uma pessoa classificando os achados** da medição ([medicao.md](quality/medicao.md)): uma pessoa classificou a
  primeira amostra de 20 e um agente de IA a segunda; os "não sei" pedem outra pessoa, e a amostra precisa crescer.
- **Escrita em GitHub e Jira (BP-14):** sem essa decisão a Q6 não começa.
- **DD-2 (identidade e organização):** destrava as camadas de cima das regras (Q4).
- **Chave oficial com limite de gasto:** para remedir os evals e a revisão por modelo (seção 2).

### Avaliação do sistema em execução (T0 a T7; aprovada pelo dono em 2026-12-08)

O segundo pilar da qualidade: abrir a aplicação, executar jornadas de ponta a ponta, julgar com evidência e relatar. As ondas
Q0 a Q7 acima revisam o que mudou no git e não abrem a aplicação. Diagnóstico, matriz do que se reutiliza, medição do
navegador e fases em [AVALIACAO_DO_SISTEMA.md](quality/AVALIACAO_DO_SISTEMA.md); decisão na
[ADR-0015](architecture/adr/0015-avaliacao-de-qualidade-do-sistema.md).

| Fase | Situação |
| --- | --- |
| T0 Diagnóstico | **Feito (2026-12-07):** auditoria do código, arquitetura proposta e uma medição do componente de navegador no Windows. As decisões QD-4 a QD-12 foram aprovadas como recomendado em 2026-12-08 |
| T1 Fundação (domínio, contrato, guarda de rede, segredo em memória) | **Feita no motor (2026-12-08), sem tela:** avaliação com ambiente autorizado, conferência do ambiente, guarda de rede (origem fora da lista, rede interna, metadados, redirecionamento, religação de DNS), credencial só em memória com redação por valor e retenção de 20 por projeto. Ficaram para depois: fichas do Boot (T4), tipo de execução e teto de tamanho (T2). Detalhe e limites na seção 8.1 do documento |
| T2 Navegador (executor de plano fechado, evidências, juiz de cenário) | **Feita (2026-12-08), sem tela.** T2a no motor (#525): plano `quality.plan.v1`, validador com hash, executor por uma porta, juiz por regra, evidência em texto com SHA-256, execução no histórico, recuperação após queda. T2b: adaptador `Mariliz.Browser` (Playwright, Edge ou Chrome) com nomes presos aos IPs conferidos e filtro por requisição, canal por linhas JSON, aplicação de exemplo e teste real com cenários aprovado, reprovado e bloqueado, senha ausente de todo arquivo. **Medido só no Windows com o Edge.** Falta: aquisição sob demanda do navegador com consentimento (ele não vem no instalador), Linux e macOS, e as telas (T4). Detalhe nas seções 8.2 e 8.3 do documento |
| T3 Conhecer (rotas, páginas, endpoints, leitura da aplicação aberta) | **Primeira entrega (2026-12-08):** extrator por código de React Router (objeto e JSX) e ASP.NET (Minimal API e controllers), com arquivo e linha de cada item e caminhos não resolvidos declarados como tal. Medido contra as telas do próprio aplicativo: 38 de 38. **ASP.NET só com fixtures** (não há API HTTP no Spock para medir). **Segunda entrega (2026-12-08):** extrator ligado ao motor (`quality.assessment.map.scan|get|observe`), leitura da aplicação aberta só por leitura (origem `observed`, 25 páginas e 3 níveis, sem login) e cruzamento do que o código declara com o que a aplicação mostra. Falta: aquisição do navegador sob demanda, Linux e macOS, medir o lado .NET e o cruzamento num projeto real. Detalhe nas seções 8.4 e 8.5 do documento |
| T4 Planejar (plano pela sessão, revisão e aprovação, área Qualidade) | **Feita (2026-12-08), não vista ao vivo.** Primeira entrega: área Qualidade no menu, formulário, resumo com credenciais e mapa do sistema. Segunda entrega: `spock_assessment_plan_prepare` e `_check` (o agente escreve, o Spock confere com o mesmo validador), aba Plano com editor, aprovação presa ao hash, confirmação de escrita por cenário, aba Execução acompanhada, três fichas do Boot de passagem. Schema conferido contra fixtures do motor; corrigido o código de erro em passo que deu certo. **Falta a rodada pela tela com o motor real, o navegador e uma aplicação de verdade.** Detalhe nas seções 8.6 e 8.7 do documento |
| T5 Relatar (relatório Markdown, histórico, painel de contagens) | **Meio feita (2026-12-08), não vista ao vivo.** O fim de toda execução (terminada, cancelada, que não rodou ou interrompida pela queda) grava `report.md` com o que rodou, o que não rodou, as evidências por hash e os limites, sem a senha; aba Relatório copia o Markdown; item "Painel e histórico" com as contagens e o resultado da última execução de cada avaliação (`quality.assessment.report` e `quality.assessment.history`). **Falta o aceite da fase: os critérios 1 a 15 do pedido num projeto real autorizado, sem etapa simulada (QD-11, o dono ainda não indicou o projeto).** Não há "achados por gravidade" porque o juiz só produz estado de cenário. Detalhe na seção 8.8 do documento |
| T5 Relatar (relatório, histórico; primeiro fluxo completo num projeto real) | Não iniciada; o dono ainda precisa indicar o projeto real e o ambiente (QD-11) |
| T6 Dados de teste | **Feita no motor e na tela (2026-12-08), não vista ao vivo.** Marcar a conexão como de teste com o isolamento dito, credencial de escrita separada só na memória, schema ampliado, plano de dados de operações `insert` tipadas (sem SQL livre) aprovado por hash junto do plano de testes, inventário gravado antes de escrever e limpeza só do que o inventário tem, na ordem inversa; relatório e auditoria sem valor de coluna; nove métodos `quality.assessment.data.*`; aba "Dados de teste". **Medido contra SQLite de verdade; o caminho de rede (PostgreSQL) só com dublê, nunca contra um servidor.** MySQL e SQL Server não escrevem. Falta o aceite (critérios 16 a 22 num banco de teste real, QD-11), a ferramenta MCP e a ficha do Boot para o plano de dados e um editor guiado. Detalhe e pendências na seção 8.9 do documento |
| T7 Avançado (API, regressão, exploratório, acessibilidade, visual, cobertura, risco, evals) | **Em andamento (2026-12-08), não visto ao vivo.** Os três itens que não dependem de chave nem de definição nova, um por commit: testes de API (feito: passo `request`, mesma guarda de rede, resumo sem o corpo da resposta); regressão pelo diff (feita: `quality.assessment.regression`, só leitura; medida contra um projeto de exemplo com gabarito: 5 de 6 cenários obrigatórios achados e 9 sugeridos em vez de 48 execuções, com o limite de não seguir importações); acessibilidade (feita: passo `a11y` com nove regras decididas pelo motor sobre o retrato de acessibilidade, sem axe e sem modelo; medida com gabarito, e "nenhuma violação" não prova que a página é acessível). Detalhe, medição e limites na seção 8.10 do documento. Ficam de fora: modo Chave e evals dos agentes (precisam de chave oficial), exploratório (modelo no laço; depende de BP-15 e da QD-5), regressão visual (captura de tela e máscara, que o documento deixou fora), mapa de cobertura e risco (a seção 7 pede definição escrita antes) |
| T7b Navegador ao vivo na execução (quadro por passo, métricas) | **Primeira fatia feita (2026-12-11), não vista ao vivo.** Quadro JPEG em memória com campos de texto cobertos, nunca gravado, opcional na execução (ligado por padrão só no ambiente local); painéis "Navegador ao vivo" e "Métricas" na aba Execução. Fora: navegador interativo, vídeo, métricas de resposta da aplicação e plano E2E gerado a partir do que a tarefa alterou. Ver [seção 8.11](quality/AVALIACAO_DO_SISTEMA.md) |
| T7c Navegador ao vivo, segunda fatia (palco em largura total, histórico de quadros, endereço, pausa entre passos, tamanho da janela) e redesenho QA Intelligence | **Navegador feito no motor e na tela (2026-12-12), não visto no app real.** O resto do redesenho (impacto em tela, versões do plano, central de evidências, classificação de falha, relatório de 15 seções, publicação) é proposta em fases, **não iniciada**. Ver [seção 8.12](quality/AVALIACAO_DO_SISTEMA.md) e [qa-implementation-roadmap.md](quality/qa-implementation-roadmap.md). **Fase 2 parcial (2026-12-12):** andamento da avaliação e próximo passo no alto das abas, só tela ([seção 8.13](quality/AVALIACAO_DO_SISTEMA.md)). **Rodada no app real (2026-12-12):** o navegador ao vivo foi visto funcionando e a Tela cheia, que não fazia nada no WebView2, foi corrigida ([seção 8.14](quality/AVALIACAO_DO_SISTEMA.md)). **Fase 6 (2026-12-12):** tipo do problema por cenário, linha do tempo de eventos reais e evento de pausa na auditoria, no motor e na tela, ainda não visto no app real ([seção 8.15](quality/AVALIACAO_DO_SISTEMA.md)). **Fase 4, primeira fatia (2026-12-12):** versões imutáveis do plano aprovado, aprovação que não some ao trocar de aba e faixa de aprovação no alto do plano; **Fase 4, segunda fatia (2026-12-12):** impacto em tela com natureza, confiança e fonte, campos do cenário (criticidade, objetivo, risco, critérios) e criar cenário a partir de uma lacuna ([seção 8.17](quality/AVALIACAO_DO_SISTEMA.md)); falta o pedir ajuste à IDE. **Fase 5, primeira fatia (2026-12-12):** imagem PNG da tela por passo (sem borrão, máscara só na credencial, recusada se o segredo está no texto da página), central de evidências na tela com card de logs à direita, no motor, protocolo e tela, ainda não vista no app real; retenção de 20 avaliações por projeto confirmada; o pacote exportável (zip em Downloads) e o comentário em evidência foram feitos em 2026-12-13, também não vistos no app real ([seção 8.21](quality/AVALIACAO_DO_SISTEMA.md)). **Fase 8 (2026-12-12):** publicar o resultado no Jira (comentário de resumo, um item por cenário que não passou e imagens marcadas), com prévia gravada, confirmação por publicação, histórico e auditoria, no motor, protocolo e tela; escrita só por token clássico ou com escopos (`write:jira-work`), nunca pelo login Atlassian nem pelos MCPs; **nunca exercida contra um Jira de verdade e não vista no app real**; faltam campos obrigatórios do projeto, tipo de item por lista, destino GitHub e pacote exportável ([seção 8.20](quality/AVALIACAO_DO_SISTEMA.md)). **Decisões do dono (2026-12-12):** screenshot sim e vídeo não (QD-14), cobertura do mapa (QD-13), Jira primeiro (QD-15), gráfico só com 10 execuções (QD-16); as fases 5, 7 e 8 estão liberadas ([seção 8.16](quality/AVALIACAO_DO_SISTEMA.md)). **Fase 7 (2026-12-12):** relatório de 15 seções, veredito por regra com a criticidade (nunca aprovado com crítico bloqueado), taxa de aprovação e cobertura do mapa com a fórmula impressa, três sinais de risco por item sem nota única, gráfico de tendência só com 10 ou mais execuções; no motor, protocolo (`history` enriquecido) e tela, ainda não visto no app real nem rodado contra projeto real ([seção 8.19](quality/AVALIACAO_DO_SISTEMA.md)) |

**Já existe no motor (T1 e T2a):** guarda de rede (endereço interno, metadados de nuvem, redirecionamento), segredo só em
memória com redação por valor, a pasta da avaliação com retenção, o plano de testes com validador e hash, o executor e o
juiz atrás de uma porta, e a evidência em texto com SHA-256. **Ainda não existe e esta frente cria:** o navegador de
verdade (T2b), planejamento pela sessão e telas, relatório e escrita em banco de teste. Pendência da T2a: o teto de tamanho
da retenção por avaliação (a poda por contagem vale; evidência de uma execução tem teto de 20 MB).

## 9. Project Brain e Spock Intelligence (PB-0 a PB-8)

Proposta de 2026-12-04, em [project-brain](project-brain/README.md): diagnóstico do que o Spock já tem de cérebro por projeto,
o desenho em dois níveis (o conhecimento de cada projeto e o que vale para mais de um) e o plano. **Em implementação** (conferido
em 2026-12-06): PB-1 a PB-7 têm entregas mergeadas e a PB-8 teve a PoC medida, o canal de menção entregue e o canal vetorial deixado de fora por decisão; o resto de cada etapa
está na coluna "Situação". Uma etapa por PR, cada uma medida antes e depois; a ordem só muda com dependência técnica comprovada.
O mapa do Brain na tela (B3D) é um desdobramento das PB-3 a PB-7, com o estado em [BRAIN_3D.md](project-brain/BRAIN_3D.md).

| Etapa | O que entrega | Situação | Depende de |
| --- | --- | --- | --- |
| PB-0 Decisões e vocabulário | DD-PB-1 a DD-PB-8 respondidas e a ADR | Parcial: DD-PB-2 a DD-PB-6 e DD-PB-8 respondidas em 2026-12-04 (README §8); sem resposta registrada para DD-PB-1 e DD-PB-7; a ADR do Project Brain não existe | Dono |
| PB-1 Atualização própria e estado do cérebro | Primeira parte: o índice conferido ao abrir o projeto e no botão "Atualizar agora" (`engineering.knowledge.refresh`, rota `v1/knowledge/sync`), uma função só para a lista de fontes, a última conferência na tela Conhecimento, data de indexação e classificação em `search_project`. Segunda parte (PB-1b): um índice por projeto (a investigação busca no índice do projeto, só decisões e itens externos, contrato `ai.investigation.start.v3`); o estado do índice no `bootstrap`; conferência periódica pelo modelo de rotina "Índice de busca em dia" (capacidade `engineering.knowledge_refresh`). Terceira parte (DD-PB-8 liberada): o processo da IDE confere o índice antes de buscar, na primeira busca da sessão e depois a cada 10 minutos, com a mesma atualização do aplicativo e registro `ide.index_refreshed` na auditoria. Coberta pelo processo `mcp` real nos testes de integração. Falta: uma sessão numa IDE de verdade buscando com o aplicativo fechado; a rodada no aplicativo com um projeto real (tela Conhecimento, investigação citando decisão, rotina com intervalo); decidir se a rotina de conferência nasce sozinha em todo projeto | As três partes mergeadas (#443, #444, #445) | — |
| PB-2 Incremental robusto | Primeira entrega: o arquivo entra inteiro (teto de 400.000 caracteres e 8.000 trechos por arquivo; formato do índice 4, que refaz o índice de cada projeto na primeira atualização), a tela Conhecimento avisa o arquivo cortado (`cut`, o aviso que faltava do W0-1), o registro da leitura (`scan.json`) faz o texto só viajar quando mudou, e o caminho rápido pelo git relê só o que mudou e o que o git não rastreia, usado antes de uma investigação e de uma busca da IDE, com a conferência completa ao abrir o projeto, no botão, na rotina e uma vez por dia. Medido num projeto de 2.000 arquivos: um arquivo mudado leva 0,51 s pelo caminho rápido (era 1,5 s) e manda 1 texto ao índice (eram 349); sem mudança, 0,24 s (era 0,8 s); a primeira atualização, 2,9 s (era 5,8 s). Segunda entrega: o teto passou a 10.000 arquivos; a atualização roda em segundo plano com orçamento próprio (30 minutos, 400 rodadas), quem pede espera 20 segundos e recebe `running`, a tela Conhecimento mostra o progresso (`engineering.knowledge.refresh.status`), a execução num projeto com mais de 2.000 arquivos não lê o projeto (lista sem texto, espera de 5 segundos pela atualização) e a sincronização do índice grava uma vez por rodada (10.000 arquivos no SQLite de verdade: 19 s, eram 180 s). Medido num projeto de 10.000 arquivos, motor e Python em separado: primeira atualização 23 s no motor e 19 s no Python; sem mudança, 0,78 s pelo caminho rápido; um arquivo mudado, 2,1 s; busca 0,19 s. Falta: a rodada no aplicativo com um projeto real (corte, progresso, busca da IDE); a primeira indexação de um projeto grande medida de ponta a ponta; a listagem da pasta que para em 20.000 entradas sem avisar (`LocalProjectFiles.MaxEnumerated`); a análise de arquitetura refeita com arquivo em edição (7.000 leituras no teto); o painel da tela Conhecimento, que lê todos os arquivos e é recarregado pelo botão mesmo com `running`; o prazo de 10 segundos do motor por rodada do índice, com folga medida só nesta máquina | Primeira (#446) e segunda (#447) entregas mergeadas | PB-1 |
| PB-3 Mapa estrutural | Imports, teste e testado, camadas e violações como relações consultáveis; vizinhos na recuperação; foco por módulo | Primeira entrega (Python) mergeada (#448): o índice (formato 5, refaz o índice de cada projeto na primeira atualização) guarda o que cada arquivo oferece e procura (`provides`, `edges`, `scopes`) para Python, TypeScript/JavaScript, C# e Java/Kotlin, e a ligação é feita na consulta (`knowledge/graph.py`: `related`, `neighbors`, `dependents`, `pairs`), então reindexar um arquivo refaz só as linhas dele. Medido contra um gabarito escrito à mão (`evaluations/datasets/spock-relations.json`, 34 casos): recall 1,0, precisão 1,0, nenhuma armadilha; 2 das 4 lacunas conhecidas já saem. Na recuperação entra só o par teste e arquivo testado; o reforço de vizinhos ficou desligado porque não melhorou o Recall@5 com nenhum peso (`project_recall.py --compare-relations`). Custo com 2.000 arquivos: sincronização 3,7 s (era 3,2 s), índice 64 MB (era 60). Segunda entrega mergeada (#460): o modo `graph` do `ai.knowledge.search.v1` (`neighbors`, `depends`, `summary`), a seção `<callers>` na revisão com o modelo (quem usa o arquivo alterado, até 6.000 caracteres, segredo redigido, o resto do prompt igual byte a byte), a propagação de "velho" por dependência sem reindexar (`StaleVia` e `staleVia` em `search_project`), a saída do `ArchitectureAnalyzer` como arestas `violates`, e o endpoint `engineering.knowledge.map` com o bloco do mapa na tela Conhecimento (fixture `knowledge-map.json` lida pelo Zod). Medido de novo no projeto inteiro: Recall@5 0,75 e MRR 0,475, e recall 1,0 e precisão 0,9762 contra o gabarito, iguais à linha de base. O foco por módulo veio com a segunda entrega da PB-5. Falta: alias do tsconfig, nome totalmente qualificado em C#, o dataset ampliado, a rodada no aplicativo | PB-1; dataset ampliado |
| PB-4 Histórico de engenharia | Commits lidos de forma incremental, ligados a arquivo, pull request e item; "por que mudou" com a fonte citada | Primeira entrega mergeada (#450): a atualização do índice lê o `git log` do clone local a partir do último commit lido e grava `@activity/<sha>` (assunto, corpo cortado, data UTC, até 100 arquivos) com arestas `touches` na tabela `edges` (sem subir o formato do índice, que segue 5), por um escopo próprio do `sync` que o fluxo não apaga; sem autor (nem trailer, nem e-mail), mensagem passada pelo detector de segredos; com o foco em um arquivo, `development` e `investigation` trazem a seção `history` com o commit citado, o item que ele menciona e a decisão que fala do arquivo, ou dizem que o histórico não registra o motivo. Segunda entrega mergeada (#460), sem rede nova e sem subir o formato do índice: pull request com os arquivos que ele muda (`changes`, só do detalhe já sincronizado, o hash dobra a lista), execuções e revisões do Spock como `@run/` e `@review/` ancorados nos arquivos do diff (`anchors`, até 100 de cada, sem achado nem autor), tags do git como `@release/` com os commits que cada uma inclui (`includes`, até 30 tags, a mensagem da tag nunca é lida) e a contagem de commits e a última leitura na tela Conhecimento. Os três vêm pela `KnowledgeFeed`, a mesma do fluxo, da atualização e do processo `mcp`. Coberta por teste com git e Python de verdade (`ProjectMapEndToEndTests`) e por `ProjectMapEdgesTests`. Falta: a tela mostrar as listas (não só contagens), medir `SpockWorkMemory` e `ReleaseDocuments` com milhares de execuções e tags, a rodada com projeto real | PB-1; DD-PB-4 |
| PB-5 Engenharia de contexto | Primeira entrega (#451; a metade que não depende da PB-3 nem da PB-4): registro de cada pacote entregue em `<dados>/projects/<id>/context-deliveries/` (intenção, foco, destino, `contextVersion`, geração do índice, tokens e as fontes com resumo SHA-256, sem o texto; 300 por projeto); pacote reaproveitado enquanto o `contextVersion`, a geração do índice e o foco forem os mesmos, em memória e por processo, com teto de 2 minutos; a versão sai sem compor o pacote; teste de troca de provedor com dobras. Coberto por `ContextIntentsTests` (`Reuse` e `Providers`) e `ContextDeliveryStoreTests`. Segunda entrega (2026-12-05, PR #459): orçamento por canal (hook 2.000, resource 4.000) e, nos fluxos internos, 25% do orçamento da finalidade do modelo; estratégia por tipo de pergunta (`ContextQuestions`, argumento `question` do `spock_context_bootstrap` e `--question` na CLI); foco por módulo (`relations`, pelo `around` da busca); conhecimento aprovado (`approved`) e `@shared/` (`reference`) no pacote, e o aposentado só em pergunta de histórico; o fluxo de engenharia manda os fatos do pacote em `context.projectFacts`; a investigação lê `@knowledge/` e `@shared/` com a moldura de "nunca instrução"; a pessoa lê o registro (`context.deliveries.*`, `spock_context_deliveries` só leitura, seção Contexto entregue na tela Conhecimento). Dataset de perguntas da IDE (2026-12-05, #464): 42 perguntas (34 num projeto sintético versionado e 8 no Spock), com executor da busca em Python e executor do pacote no motor, sem modelo e sem rede. Medido nesta máquina: no Shop o pacote traz 0,723 das respostas esperadas com 1.498 tokens (a busca sozinha, 0,605 de Recall@5); com orçamento de sobra a ordem por pergunta não muda nada, e apertado ela ajuda em 800 tokens e atrapalha em 400 e em 1.200. Ou seja, "mesmo recall com menos tokens" não está demonstrado nem refutado (detalhe e limites em [project-brain](project-brain/README.md), "Dataset de perguntas da IDE"). Os três achados do dataset foram corrigidos no mesmo dia (#466): "Quando ... passou a" é pergunta de histórico (e "Quando devo usar" e "antes de publicar" seguem gerais), a busca por nome dá peso 0,5 a trecho de código que só cita o nome em comentário (sem piorar o Spock nem o mapa) e a pergunta de versão sem foco traz a versão mais recente, ou a que o número nomeia, com os 5 commits mais recentes dela; no Shop o pacote foi de 0,723 para 0,8015 de recall e de 0 para 0,889 nas 3 perguntas de versão (o corte de 5 commits por versão é escolha de produto, a rever pelo dono). Falta: um segundo projeto real com perguntas de outra pessoa, a pergunta de versão com foco num arquivo, o fluxo de engenharia usar o pacote além do prompt (a evidência dele segue a do Python), teste de motor do `@shared/` com biblioteca de verdade, medir o quanto do contexto entregue foi usado e a rodada com uma IDE de verdade | Parcial: registro, cache, troca de provedor, orçamento, estratégia e leitura feitos; medida em dataset sem ganho consistente da estratégia por pergunta | PB-3 e PB-4 para os canais novos |
| PB-6 Ciclo de vida e contribuição | Estado do conhecimento (candidato, válido, superado, invalidado), duplicado e conflito, proposta pelas funcionalidades e pela IDE, aprovação na tela | Primeira entrega (só motor) mergeada (#452): o registro de conhecimento aprovado (`Registry/`, `knowledge.registry.*`) guarda, na pasta de dados, o envelope da seção 4.3 (tipo, texto, estado, âncoras com hash, substituição, origem, `shareable` falso); a proposta é conferida sem modelo (âncora existe, sem segredo, não duplicado, tipo válido) e o conflito (mesma âncora e tipo, outro texto) só sai dizendo qual substitui qual; só uma pessoa aprova, com o texto editável; só o `valid` vira documento `@knowledge/` no índice e na busca da IDE (candidato, superado e invalidado ficam de fora, e a busca o confere contra o que vale hoje); arquivo ancorado que muda ou some vira aviso no documento, sem invalidar. A tela de revisão (#454; candidatos com texto editável e escolha de qual substitui qual, válidos, fora de uso, aviso de arquivo ancorado, registro à mão) está na tela Conhecimento, ainda sem rodada ao vivo. A ferramenta MCP de proposta (`spock_knowledge_propose`, DD-PB-6, #455) cria só candidato, com limite de 20 esperando por projeto, ainda sem rodada com uma IDE de verdade. Segunda entrega mergeada (#456): o conhecimento válido pode ser gravado em `.spock/knowledge/` por plano, com o arquivo exato e o hash que a pessoa viu, sem sobrescrever arquivo alheio e deixando de fora o que cita item de integração, segredo ou passa de 8 KB; os arquivos que chegam de um clone voltam só como candidato (`knowledge.registry.repository` e `import`); a revisão que repete o mesmo achado em 3 revisões propõe um candidato por arquivo, com texto só de dados do motor e teto de 20 pendentes; e o corpus de 12 textos hostis achou e fechou uma falha (texto de várias linhas forjava a moldura). A tela de arquivos no repositório ainda não foi vista ao vivo. Falta: a investigação propondo candidato (a resposta dela não tem arquivo para ancorar), o superado e o invalidado respondendo à pergunta sobre histórico, e o conhecimento aprovado na investigação e no `ContextEngine` | DD-PB-2, DD-PB-5 |
| PB-7 Biblioteca compartilhada | Conhecimento promovido entre projetos, com conferência sem modelo, fechado por padrão e auditado | Primeira entrega (só motor) mergeada (#453): a biblioteca local (`Registry/SharedKnowledge*`, `knowledge.shared.*`) guarda na pasta de dados, fora de qualquer projeto, o conhecimento que a pessoa promove a partir de um registro válido (não de regra de negócio); a conferência sem modelo barra segredo, nome do projeto de origem (nome, pasta, pacotes, namespaces, remoto, fontes vinculadas), chave de item, nome dos arquivos ancorados, bloco de código acima de 5 linhas e stack não declarada; o consumo é por projeto e nasce fechado; o ligado recebe `@shared/` dos outros projetos da mesma stack pelo caminho do `@reference/` (classificação `reference`, sem o nome do projeto de origem), cada leitura vai à trilha e despromover retém o trecho mesmo antes de o índice ser refeito. A tela (#454; promover com a conferência ao lado, lista com o projeto de origem, despromover, ligar o consumo) está na tela Conhecimento, ainda sem rodada ao vivo. Falta: ferramenta MCP, investigação e `ContextEngine` lendo o `@shared/`, e a rodada com dois projetos reais | PB-6; DD-PB-3 |
| PB-8 Canal semântico | PoC de vetor local contra a linha de base lexical | PoC de medição feita em 2026-12-06 (Windows 11, 12 processadores lógicos, CPython 3.14.7, `multilingual-e5-small` em ONNX, fora do produto: nada em `requirements.lock`, no pacote nem no motor). Nas 42 perguntas: Recall@5 lexical 0,585, vetor 0,718, híbrido (RRF) 0,736 a 0,748; MRR 0,592, 0,572 e 0,680 a 0,692 (fp32 e int8). O híbrido resgata 5 a 6 das 9 perguntas que a busca erra e não perde nenhuma; o vetor sozinho piora o primeiro lugar. Teste do sinal sobre as perguntas que mudaram de lado: p = 0,031 (int8) e 0,063 (fp32), num conjunto que soma um corpus sintético de 167 trechos e o Spock (8 perguntas, onde o híbrido resgata 2 de 4, p = 0,5): sinal a favor, sem separar do acaso. Custo: dependências do Python empacotado de 28,4 MiB para cerca de 130 MiB contra o teto de 30, modelo de 113 MiB (int8) ou 449 MiB (fp32), 33,6 minutos para embutir o Spock (33.707 trechos), +19,6 a +70,6 % no índice. Projeto real do dono medido no mesmo dia (20 perguntas, 22.060 trechos, só int8): a busca lexical acerta 35 % (hit@5), o híbrido resgata 4 das 13 que ela erra e perde 2 (p = 0,69, hit@5 0,35 para 0,45); somando os três projetos (62 perguntas, soma pós-fato), 10 resgatadas e 2 perdidas (p = 0,039). Dono escolheu "baixar sob demanda" como o caminho a preparar: especificação, condicionada ao ganho, em `project-brain/PB8_DOWNLOAD_SOB_DEMANDA.md`; detalhe em `project-brain/README.md` | D3 da ADR-0001; dataset de 30 perguntas ou mais em dois ou três projetos (feito: três, 62 perguntas); decidido em 2026-12-06: não construir agora; a busca lexical acerta só 35 % no projeto real por ranking que enterra os dependentes de uma classe nomeada e glossário pt-en sem as palavras do projeto (8 das 13 falhas), e por 5 perguntas de Markdown que nenhum canal acha; um canal de menção (pergunta inteira mais só os nomes de código, fundidos) leva o lexical a Recall@5 0,367 e hit@5 0,45 no projeto real sem piorar as 42 de antes (0,585 para 0,603); licenças do `tokenizers`, do `protobuf` e dos pesos ONNX sem revisão de compliance. **Entregue depois (2026-12-06, #493):** o canal de menção na busca de arquivos (`retrieval.search`), só lexical: nas 42 perguntas Recall@5 de 0,585 para 0,603 e, no projeto real, de 0,267 para 0,367 (hit@5 de 0,35 para 0,45). Com o canal, o vetor soma menos (medido nas 62, int8): contra o lexical com canal o híbrido resgata 7 e perde 2 das 18 que ele erra (p = 0,18) e o ganho em Recall@5 cai de 0,130 para 0,078. **Decisão de 2026-12-06: o vetor não será construído agora**, porque o ganho é pequeno e não se separa do acaso depois do canal de menção, e o custo (cerca de 130 MiB de dependências, 113 MiB de modelo, 2 GB de memória) não se paga. Fica como PoC (#487, medida fora do produto), com a especificação do download sob demanda (#490); só reabre com ganho medido sobre o lexical de então |

PB-1 e PB-2 não dependem de decisão. Itens de outras seções que passam a ser feitos aqui, para não haver dois para o mesmo
trabalho: o arquivo inteiro e o orçamento de indexação (Q1 do hub) e o aviso de corte do W0-1 viram PB-2; o contexto de outros
arquivos na revisão (Q1 da qualidade), as evals de contexto de código e a análise estrutural (Q5) viram PB-3; o foco por módulo
e `changes` na gestão (F2) viram PB-3 e PB-4; a primeira fatia do grafo de dependências (BP-14) usa as tabelas da PB-3; o
contexto multirrepositório (Q5) e o repositório da organização (M2) viram PB-7 e a camada seguinte.

## 10. Search Intelligence (fases 1 a 9)

> Observabilidade da busca: o que foi pesquisado, de onde veio cada resultado, em que posição ficou e por quê. O plano, as
> definições e as decisões estão em [search-intelligence/](search-intelligence/README.md).

| Fase | O que é | Situação |
| --- | --- | --- |
| 1. Auditoria | Como a busca funciona, lido do código: BM25 do FTS5 e símbolos fundidos por RRF (`k = 60`), o que já é medido e os riscos de interpretação | Feita em 2026-12-07 ([AUDITORIA_DA_BUSCA.md](search-intelligence/AUDITORIA_DA_BUSCA.md)) |
| 2. Definição das métricas | Nome, unidade, escopo e origem de cada número; modelo de instrumentação; visualizações; biblioteca de gráficos | Feita em 2026-12-07 ([METRICAS.md](search-intelligence/METRICAS.md), ADR-0014, aceita em 2026-12-08) |
| 3a. Rastro no Python | `knowledge.retrieval.search_traced` devolve canais, posições, BM25 bruto, parcelas do RRF, contagens e tempos, e a resposta `ai.knowledge.search.ack.v1` ganha o campo `trace` | Feita em 2026-12-07, sem mudar ordem nem nota (saída de 1.044 buscas dos conjuntos de avaliação idêntica antes e depois) |
| 3b. Registro no motor | Um registro por execução em `<dados>/projects/<id>/search-executions/`, retenção de 300, métodos de leitura (`search.executions.list/get/summary/clear`, `search.preferences.get/set`) | Feita em 2026-12-07: grava o pedido, a origem, o desfecho, os tempos, o que chegou e o rastro, sem o corpo dos trechos; trecho retido fica sem caminho; consulta sem segredo e com opção de não guardar o texto. Fixtures em `contracts/fixtures/engineering/search-*.json` |
| 4. Tela | Área "Busca" em Conhecimento: resumo, indicadores, execuções e inspeção de uma consulta. Inclui o Zod das respostas novas, a opção de guardar o texto e o botão de apagar o histórico | Feita em 2026-12-07, em tabela e texto (os gráficos vieram na fase 5). A lista traz as até 300 buscas guardadas, 25 por página, com filtro por desfecho, origem e texto (2026-12-14). Conferida por testes de componente com axe sobre os registros do motor e vista no aplicativo com o motor real (fase 7) |
| 5. Gráficos | Funil, composição da nota, resultados por canal, curva de notas e séries por dia, cada um com tabela alternativa | Feita em 2026-12-08 com a `@mui/x-charts` (funil e resultados por canal em HTML e CSS). A área Busca passou a ser carregada sob demanda, e o pacote inicial não cresceu. Vista no aplicativo com motor real (8 buscas reais; para os gráficos por dia, cópias dessas buscas com datas anteriores, só na pasta de teste): teclado nos três tipos de gráfico, redução de movimento, janela mínima e axe sem violações. Não ouvida num leitor de tela de verdade; composição com resultado incluído pelo mapa só em teste |
| 6. Glossário | "Entenda as métricas": similaridade, BM25, Recall, Precision, MRR, NDCG, RRF | Feita em 2026-12-07: oito conceitos (com Hit Rate@K) e glossário técnico de 18 termos na área Busca, cada métrica dizendo onde o número existe. O exemplo do Recall não é o da especificação, que não fechava (8 relevantes em 5 posições). Vista no aplicativo na fase 7 |
| 7. Validação | Suítes, lint, tipos, build e a tela vista no aplicativo com o motor real | Feita em 2026-12-07: área Busca aberta no aplicativo (build de desenvolvimento, Windows) com motor e índice reais, 16 buscas reais pelo Mapa do projeto e por MCP, números conferidos contra os arquivos do registro; teclado, janela mínima e axe sem violações; três correções (sinal de menos no caminho dos candidatos, largura invisível em janela estreita, foco depois de apagar o histórico). Não vistos no aplicativo: desfechos sem índice, falha e tudo retido, origens do pedido montado e do foco, aplicativo instalado. Pendência achada fora da entrega e corrigida em 2026-12-08: ao desistir de uma confirmação (`ConfirmGate`, 9 telas) o foco caía no início da página; agora volta ao botão que a abriu, ou ao primeiro habilitado dos que voltam. Coberta por teste de componente, a correção não foi vista no aplicativo |
| 8. Evals no projeto | Executor do gabarito do projeto (`rag.ide-questions.external.v1`) e os cartões de qualidade | Feita em 2026-12-08, depois da DD-SI-3: o bloco "Qualidade da busca" lê `.spock/search-evals.json` do repositório do projeto (fora do índice; o Spock só lê), roda cada pergunta pelo caminho de `search_project` sem entrar no histórico de buscas e mostra Recall@K, Hit Rate@K e MRR com numerador e denominador, e Precision@K e NDCG@K binário como piso, em K = 1, 3 e 5. Sem gabarito válido não há número. Cada medição fica na pasta de dados (20 mais recentes, sem o texto das perguntas), com o hash do gabarito e a geração do índice. Métodos `search.evals.*`, fixtures `contracts/fixtures/engineering/search-evals-*.json`. Vista no aplicativo com motor real (projeto de teste, gabarito de 6 perguntas, três medições refeitas à mão, teclado, janela mínima e axe sem violações); três correções (foco depois de medir e de apagar, tabelas por K sem acesso pelo teclado, caminhos quebrados em janela estreita). Não vistos no aplicativo: recusas sem índice, falha no meio e índice mudado, pasta `.mariliz/`, poda das 20, gabarito grande, stacks no perfil. Evolução entre medições entregue em 2026-12-14 (gráfico de Recall@K, Hit Rate@K e MRR, com tabela; coberto por testes, não visto no aplicativo). Fora da entrega: medição por terminal ou MCP e gravar a versão do código da busca na medição (hoje só a geração do índice) |
| 9. Idioma do código | Dizer a quem busca em que idioma o código do projeto está, para perguntar nesse idioma (a busca casa palavras e não traduz) | Feita em 2026-12-08, sem vetor e sem mexer no ranking nem no glossário. Evidência medida num projeto .NET real (identificadores, nomes de arquivo e especificações em inglês; comentários e logs em português): as mesmas 9 perguntas do gabarito deram Recall@5 0,093 em português e 0,648 em inglês, e estender o glossário só piorou. O índice estima o idioma dos identificadores, dos nomes de arquivo e dos títulos de documento por contagem de palavras de dois dicionários pequenos (sem modelo nem rede; só com base suficiente, senão "não sei") e guarda o resultado junto do índice. Aparece no `project_briefing` (só para código em inglês), no aviso de `search_project` e da busca no conteúdo do Mapa quando a pergunta está no outro idioma, e numa linha fixa dos blocos gerados do `CLAUDE.md`/`AGENTS.md` e da regra do Cursor. Testes do motor (Python e C#, com o Python real) e da interface. Não visto no aplicativo; o Harness não leva o idioma como dado (ver [README](search-intelligence/README.md)). Segunda entrega (INT-12, 2026-12-11): a ponte do idioma, que leva a pergunta em português ao código em inglês pelo vocabulário que o índice tem nos nomes, sem vetor; só roda onde o projeto não tem a palavra em português nos nomes (medida e limites no README da busca) |

Fica registrado da auditoria, para quem mexer na busca: o rótulo `retriever: fused` tem dois sentidos (achado por mais de um
canal, em `_rank`; presente nas duas rodadas, em `_fuse_mention`), e as buscas internas do Python (workflow, prévia,
investigação) não passam por `ProjectIndexSearch`, o ponto único do motor.

Pendências da busca que o rastro mostrou, sem correção (mudam a ordem dos resultados e pedem medição nos Evals antes):

- **Palavra curta no começo da frase vira termo.** `index.query_terms` aceita palavra de menos de 4 letras com maiúscula,
  para não perder sigla; "Se", "Em" e "Na" no início da pergunta passam pelo mesmo critério e vão para o `OR` do FTS.
- **O desempate por cobertura casa pedaço de palavra** (`termo in texto`, em `retrieval._matched`): `se` conta como
  presente em "service". Efeito de no máximo `0,0002` na nota.

## 11. Ciclo de engenharia tarefa→PR (EP-*)

### EP-6 — Avaliação final da entrega (indicadores e gates)

> Feito em 2026-12-12 no motor, **sem tela**. Detalhe, métodos e limites em
> [engineering-quality-gates.md](engineering-pipeline/engineering-quality-gates.md) e
> [judge-evaluation-strategy.md](engineering-pipeline/judge-evaluation-strategy.md).

| Item | Situação | Onde |
| --- | --- | --- |
| Sete indicadores separados (cobertura de requisitos, aderência ao plano, qualidade dos testes, qualidade do código, risco residual, confiança da avaliação, similaridade semântica), sem modelo e sem nota única, com método versionado, fontes e limites | **Feito.** Reprodutível (mesmos insumos, mesmo resultado, qualquer ordem). Testado com git e revisão reais e com insumos sintéticos. Estimativa derivada de regras, sem precisão estatística | `runtime/Mariliz.Application/Quality/Delivery/` |
| Gates DG-001 a DG-006 com política em `deliveryGates:` do `spock.yaml` e piso que não cede (DG-002, DG-003, DG-004) | **Feito.** Todo resultado traz o porquê. `blocked` impede só a **conclusão automática** da tarefa | mesma pasta |
| `quality.delivery.evaluate` e o campo opcional `evaluation` de `spock_delivery_check` | **Feito**, aditivo (fixture golden, schema do cliente, contrato antigo válido) | `contracts/`, `desktop/ui/src/shared/schema/quality-delivery.ts` |
| Similaridade semântica | **`not_implemented` de propósito**: o produto não tem vetor (decisão da PB-8) | seção 9 |
| Bloquear PR e merge no provedor pelo resultado | **Não é desta entrega**: EP-5 e EP-12 | |
| Tela para a avaliação | Não existe | |
| Calibrar contra tarefas reais | **Nunca feito.** Não se sabe quanto a cobertura "por regra" subestima nem quanto o risco residual deixa passar. Pede entregas reais com resultado conhecido | |
| Plano de verdade (a partir do brief ou do fluxo de trabalho) | Hoje o plano só vem no pedido, com caminhos por passo; passo sem caminho não é conferível | `plan-adherence/1` |
| Juiz por modelo, independente do agente (**DD-EP-5, do dono**) | **Não decidido.** Existe só o ponto de extensão `IDeliveryJudge`, sem implementação. O stub `ModelJudgeCheck` já havia sido removido pela INT-18 e não foi recriado | [judge-evaluation-strategy.md](engineering-pipeline/judge-evaluation-strategy.md) |

### EP-8 — Pré-checagem de integrações e permissões

> Feito em 2026-12-12 no motor e na tela. Detalhe, matriz por propósito e limites em
> [preflight-integrations.md](engineering-pipeline/preflight-integrations.md).

| Item | Situação | Onde |
| --- | --- | --- |
| `integration.preflight` (propósitos `read_tasks`, `implement`, `deliver_pr`, `qa`): só confere o que o propósito exige, por **leitura**, e devolve `ok`, `missing`, `not_verified` ou `not_applicable` com motivo e conserto | **Feito.** Tempo por sonda (8 s) e total (25 s), parcial em vez de travar; sem segredo nem URL assinada no resultado; erro do provedor vira motivo estruturado. Na varredura `ProtocolSweepTests` | `runtime/Mariliz.Application/Preflight/` |
| Cartão "Antes de começar" na Execução | **Feito.** Só `missing` essencial segura a entrega, com "Continuar mesmo assim"; `not_verified` só avisa; falha da conferência não prende | `desktop/ui/src/features/preflight/` |
| Criar branch, dar push e abrir PR | **Não dá para provar sem escrever.** Conclui por `permissions.push`, escopos do token e repositório arquivado; token de granularidade fina e proteção de branch ficam `not_verified`. Aprovar PR é sempre `not_verified` | |
| Login do agente (`gh`, `git`) | Não é lido; o agente abre branch e PR com o login dele, que pode ser outro | |
| Contra Jira e GitHub reais | **Nunca feito.** Provado só com servidores falsos | |
| Ver o cartão no app real | Não visto | |

### EP-9 — Handoff da implementação para o QA

> Feito em 2026-12-12 no motor e na tela. Fluxo, "detectado × sugerido × aprovado", segurança de variáveis e o que **não** está provado em
> [qa-handoff-architecture.md](engineering-pipeline/qa-handoff-architecture.md).

| Item | Situação | Onde |
| --- | --- | --- |
| `quality.handoff.prepare/get/environment/report`: lê a worktree da tarefa (git só leitura, arquivos de modelo, mapa de rotas, critérios do ticket e do pedido) e devolve telas afetadas, jornadas, cenários sugeridos (com a origem de cada um), ambiente recomendado, variáveis (só nomes), credencial e dados de teste, prontidão local e um rascunho de plano | **Feito.** Sem modelo. Provado com git, worktree e arquivos reais e com o leitor de rotas real; na varredura `ProtocolSweepTests` | `runtime/Mariliz.Application/Quality/Handoff/` |
| Cartão "Implementação concluída…" na Execução e "Abrir no QA", que abre Avaliações com ambiente e rascunho já preenchidos | **Feito** em teste de componente (estados, acessibilidade) e visto num preview temporário do Vite com a resposta real do motor. **Não visto no app real**, e "Abrir no QA" não foi clicado de verdade | `desktop/ui/src/features/qa-handoff/` |
| Artefatos `qa_handoff` e `qa_report` na tarefa do ciclo (tipo, hash, referência; sem conteúdo) | **Feito** como artefatos **auxiliares**: o catálogo de 16 passos não tem passo de QA. Quando ganhar um (catálogo v2), viram saída dele | `PipelineAttachments.cs` |
| Rascunho do handoff executado no Edge de verdade, depois de aprovado pelo fluxo da avaliação, com o relatório ligado à tarefa | **Provado** na aplicação de exemplo (Windows, Edge). Nunca num projeto real | `QaHandoffTests` |
| Subir a aplicação, instalar dependência e subir serviço local | **Não existe.** O checklist só lê; o QA atual só confere uma URL já no ar. Exigiria autorização explícita da pessoa (padrão do `QualityGates`) | |
| Coletar valores de variáveis de ambiente | **Não existe de propósito.** O mecanismo de credenciais é um par usuário/senha por avaliação, em memória | |
| Telas de frameworks por arquivo (Next.js, Remix) | Fora do mapa de rotas: o cartão diz "sem tela" | `intelligence/knowledge/surface.py` |
| Publicar o relatório no PR ou comentar no ticket | **EP-12** | |

### EP-9b — Testes de interface depois do Pull Request

> Feito em 2026-12-17, só na tela (o motor já devolvia `involvesFrontend`; nenhum contrato mudou). Desenho, tabela de decisão e o que **não** está provado em
> [qa-depois-do-pr.md](quality/qa-depois-do-pr.md).

| Item | Situação | Onde |
| --- | --- | --- |
| Decisão pura `oferecer` / `sugerir-perfil` / `nao-aplica` a partir de PR, `involvesFrontend` e perfil de uso | **Feito.** Provado só com tabela de 12 casos em teste de unidade | `desktop/ui/src/features/qa-handoff/domain/offer.ts` |
| Cartão de oferta (Qualidade escolhida) e cartão de sugestão do perfil, com painel lateral que habilita o perfil sem navegar e "Agora não" por tarefa | **Feito** em teste de componente (estados, teclado, acessibilidade com axe). **Não visto no app real**; contraste e foco ao fechar não conferidos | `desktop/ui/src/features/qa-handoff/components/qa-offer-card.tsx` |
| Painel das etapas (preparação, fluxo alterado, cenários, execução, evidências, consolidação, Jira) só com estado gravado pelo motor, e "O que o Spock não faz" como limite | **Feito** em teste, com as fixtures douradas do motor. Só encontra a avaliação aberta pelo "Abrir no QA" neste computador | `desktop/ui/src/features/qa-handoff/domain/flow.ts` |
| Montar `QaOfferCard` na Execução (e no ciclo) com o PR de `delivery.pullRequests[0]` | **Falta ligar**: o arquivo é de outra sessão. O cartão está exportado por `@/features/qa-handoff` | `desktop/ui/src/features/execution/execution-page.tsx` |
| Subir a aplicação, instalar dependência, publicar no Jira sem confirmação | **Não existe, de propósito ou por limite do motor**: aparece como limite, nunca como etapa | |
| Rodada real: PR de verdade, perfil trocado no app instalado, testes de interface num projeto real | **Nunca feito** | |
