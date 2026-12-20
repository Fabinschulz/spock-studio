# Tarefa impedida (prontidão para implementar)

Uma tarefa que vai ser processada fica **impedida** quando mexe em algo que importa no sistema e o ticket não diz o que é preciso para implementar com
precisão. O Spock gera as perguntas, quem busca a resposta (analista, cliente, documentação, time dono do sistema) registra na tela, e o Spock reavalia até a
tarefa ficar **implementável**. Nada aqui é a "obstrução do trabalho em andamento" do `engineering.blockers` (ADR-0021): aquilo investiga branch, PR e
checks; isto avalia o pedido antes de começar.

## O que o motor decide, e com o quê

| Decisão | Como é tomada | Precisa de modelo? |
| --- | --- | --- |
| Há impacto no sistema? | `TaskSignalReader` (tipo, risco, sinais de contrato, migração, acesso, manifesto e escopo amplo) mais o mapa de dependentes do projeto, quando responde | Não |
| Quais perguntas obrigatórias nascem | Sete regras escritas (`ReadinessRules`): descrição, critérios de aceite, contrato, migração de dados, regras de acesso, regra de negócio sem fonte, dependência aberta | Não |
| Perguntas opcionais | Três regras (sem evidência no projeto, escopo amplo, arquivo citado que não existe) | Não |
| Perguntas extras | O modelo, só se houver um configurado e a pessoa pedir; sempre opcionais, nunca bloqueiam, sempre marcadas "Sugerida pelo modelo" | Sim |
| A resposta conta? | Conferência escrita: não vazia, não evasiva ("não sei", "depois"), não repete a pergunta, sem segredo, traz os elementos que a regra pede | Não |
| Estado da tarefa | Pergunta obrigatória aberta é a única coisa que impede `implementable`; dado ausente (ticket não lido) é `not_assessed` e nunca libera | Não |

O resultado é determinístico: o mesmo ticket com as mesmas respostas dá a mesma decisão. Sem modelo configurado a tela diz "Perguntas por modelo
indisponíveis: nenhum modelo configurado" e as perguntas das regras seguem valendo.

## Registro e rastreabilidade

Cada avaliação ou resposta grava uma rodada imutável em `projects/<id>/readiness/<CHAVE>/rNNNN.json` (hash conferido; rodada adulterada vai para
quarentena e some da lista sem derrubar as outras). A rodada guarda quem agiu (o canal, `person`), quando, de onde a pessoa disse que veio a informação
(analista, cliente, documentação, time dono, outra), o nome ou a área que ela digitou (**não conferido**: o app não tem identidade de usuário), o que abriu e o
que fechou. Reavaliar sem mudança no ticket não cria rodada. Resposta que não passou na conferência fica registrada, com o motivo, e não conta. Resposta
válida mas incompleta fecha a pergunta e abre uma de seguimento ligada à original (até 2 seguimentos; depois a pergunta fica aberta dizendo o que falta).

## Barreira

`task.readiness.get|evaluate|answer|dismiss`. Leitura é aberta; avaliar, responder e dispensar exigem a pessoa.

**O que a barreira recusa.** Tarefa avaliada como impedida, com pergunta obrigatória sem resposta, não é liberada para implementar. A guarda mora em um lugar
só (`ReadinessGateGuard`, chamada pelo `PipelineService` e pelo ciclo), então vale para qualquer porta:

| Porta | O que acontece com a tarefa impedida |
| --- | --- |
| `pipeline.task.handoff` (botão "Implementar com o agente", `RecordHandoff`) | Recusa com `TASK_BLOCKED` e a mensagem diz quantas perguntas faltam; nenhum artefato de handoff é gravado |
| Passo Ambiente: `pipeline.task.register` do ambiente, `pipeline.task.sync` da fonte `task_environment` e a troca de ambiente | Registro recusado com `TASK_BLOCKED`; o `sync` devolve o item como `pending` com o código e o motivo |
| MCP e IDE: `spock_task_register` do passo `implementation` (a porta do agente) | Recusa com `TASK_BLOCKED`; o agente lê o motivo na resposta da ferramenta |
| Tela de Execução | O botão "Implementar com o agente" some; entra "Responder as perguntas da tarefa" e o painel de perguntas aparece na própria execução |

Tarefa que nunca foi avaliada passa: sem avaliação o Spock não conhece pergunta nenhuma e não inventa impedimento (o estado é `not_assessed`, dito como tal). A
tela lê só a avaliação já gravada; quem barra de verdade é o motor, então uma tela desatualizada não libera nada.

**O que a barreira não cobre.** Criar o ambiente pela branch (`repo.prepare`) não passa pela tarefa do ciclo: ele nasce do pedido, não de uma chave de ticket, e
a barreira recusa o registro dele na tarefa, não o `git worktree`. Quem roda o agente por fora do Spock, sem passar por nenhuma porta acima, não é barrado: o
Spock não controla o que a pessoa faz no próprio terminal.

**Dispensar.** Só pergunta **opcional** se dispensa, com motivo escrito de 20 ou mais caracteres, que fica registrado na rodada e aparece no texto copiado
("Perguntas opcionais dispensadas"). Pergunta obrigatória não se dispensa por método nenhum (`READINESS_REQUIRED_NOT_DISMISSABLE`, e a tela nem mostra o
botão): só fecha com resposta suficiente ou quando o ticket passa a dizer o que faltava. Uma obrigatória cujo seguimento se esgotou fica aberta, dizendo o
que falta.

## Tela

Painel "Pronta para implementar?" no topo do detalhe do ciclo (feature `task-readiness`): estado, perguntas numeradas com origem, porquê e quem costuma
responder, formulário de resposta, histórico de rodadas e "Como o Spock decidiu". O botão "Copiar contexto da tarefa impedida" (e "Copiar
pergunta", por pergunta) monta texto curto e educado em português: o que a tarefa pede, por que está parada, as perguntas numeradas, o impacto em uma
linha e uma frase explicando os termos técnicos que o próprio texto usa. Teclado, foco visível e anúncio "Copiado".

## Decisões

Respondidas pelo dono em 2026-12-20: **D3** só dispensa opcional; **D4** a barreira vale no motor (handoff, passo Ambiente, porta do agente) e na tela; **D5** v1
só para tarefa com ticket sincronizado e lido por inteiro. **D1** (sete regras obrigatórias e três opcionais), **D2** (pergunta de modelo nunca bloqueia), **D6**
(reavaliação sob demanda) e **D7** (sem identidade de usuário, o "quem respondeu" é texto livre) seguem como no desenho.

## Provado e não provado

**Provado em teste:** regras, avaliador, respostas evasivas, seguimentos, estados, idempotência e adulteração em disco (testes do motor com
disco real e ticket sincronizado simulado); obrigatória não dispensável (avaliador e método), opcional dispensada com motivo, tarefa impedida recusada no
handoff, no registro do ambiente, na troca de ambiente, no `sync` e na porta do agente, e liberada depois de respondida (serviço real do ciclo com disco real);
botão escondido e painel na Execução (Vitest); contrato do protocolo e golden contra o Zod; texto copiado, formulário, cópia com
anúncio e acessibilidade (Vitest com o golden do motor).

**Não visto no aplicativo real:** a tela aberta com um ticket real, o mapa de dependentes com projeto indexado real (nos testes o mapa não responde e o impacto
diz "Sem dado"), o modelo real sugerindo perguntas, Jira ou GitHub reais, Linux e macOS.

## Fora desta entrega

**Pedido em texto livre da Home (sem ticket): segunda etapa, pendente.** Hoje a avaliação é por chave de ticket sincronizado; um pedido digitado na Home não tem chave
e portanto não é avaliado nem barrado. Também ficam de fora: anexar arquivo à resposta (hoje só link ou nome de documento); reavaliar sozinho quando o ticket
muda; usar o `engineering.impact.v1` do fluxo Python como entrada extra; barrar a criação do ambiente pelo nome da branch (`repo.prepare`).
