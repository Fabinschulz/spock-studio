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

Cada avaliação ou resposta gera uma rodada imutável, com hash conferido (rodada adulterada vai para quarentena ou é ignorada, sem derrubar as outras). A
rodada guarda quem agiu (o canal, `person`), quando, de onde a pessoa disse que veio a informação (analista, cliente, documentação, time dono, outra), o nome ou
a área que ela digitou (**não conferido**: o app não tem identidade de usuário), o que abriu e o que fechou. Reavaliar sem mudança no ticket não cria rodada.
Resposta que não passou na conferência fica registrada, com o motivo, e não conta. Resposta válida mas incompleta fecha a pergunta e abre uma de seguimento ligada
à original (até 2 seguimentos; depois a pergunta fica aberta dizendo o que falta).

## Onde fica guardado: cache, spec da tarefa e ticket

O histórico é parte da tarefa, não do disco da pessoa. Há três lugares, cada um com um papel:

| Lugar | O que guarda | Quando existe |
|---|---|---|
| **Cache local** `projects/<id>/readiness/<CHAVE>/rNNNN.json` e `record.json` | Só o que a barreira precisa para funcionar sem rede e sem ambiente: a última rodada, mais o estado do registro (onde está a spec, o que já foi dito ao ticket). Reconstruível. | Sempre. Antes de a spec existir, guarda também as rodadas antigas, porque é o único lugar delas na máquina. |
| **Spec da tarefa** `<pasta de estado>/tasks/<CHAVE>/prontidao/rNNNN-<hash8>.md` na branch | O histórico inteiro: perguntas, porquês, quem costuma responder, respostas, quem respondeu, quando, a fonte, dispensas com motivo e, no fim, o registro da rodada com o hash. Viaja no pull request. | Depois que o ambiente da tarefa (a worktree e a branch) existe. |
| **Comentário no ticket** | O estado, as perguntas obrigatórias em aberto, o que já foi respondido e as dispensas, em texto curto. Termina com um marcador `spock-prontidao: CHAVE rodada=N estado=... obrigatorias=N hash=...`. | Só quando a pessoa pede e confirma (botão "Registrar no ticket"). Um por rodada. |

**Pasta com nome genérico, dentro do Harness do projeto.** `<pasta de estado>/tasks/<CHAVE>/` é a pasta da tarefa; hoje só tem `prontidao/`. A pasta de estado é a
que o projeto já usa: `.spock` ou, em projeto configurado antes da troca de nome, `.mariliz` (o nome vem do `HarnessNaming`, nunca fixo no código; a leitura aceita os dois e a
escrita usa o do projeto). Documentação, estados e releases da mesma tarefa ganham pastas irmãs depois (direção, não construída).

**Por que um arquivo por rodada e não um `prontidao.md` só.** Um arquivo único teria conflito de Git toda vez que duas pessoas respondessem ao mesmo tempo, que é o caso que
a spec precisa suportar. Com um arquivo por rodada, nomeado com número e começo do hash, o Git junta sem conflito e a leitura une as rodadas de mesmo número. O agente lê a
pasta inteira (o briefing manda).

## Por que não em `.specs/`: a spec do TLC e a prontidão são coisas diferentes

"Spec" no Spock também é o ciclo TLC (`tlc-spec-driven`): `.specs/STATE.md` e `.specs/features/<funcionalidade>/spec.md|design.md|tasks.md|validation.md`. A pasta da funcionalidade só nasce
na fase Specify, dentro do ambiente, e o nome é livre: não há elo entre a chave do ticket e a pasta. A trava da prontidão roda antes do passo Ambiente, então a spec do TLC não existe
quando ela decide. Por isso a prontidão **não escreve em `.specs/`**:

- `ProjectHarness.SpecCycle` é "a pasta `.specs/` existe", e a conformidade da entrega cobra rastro em `.specs/` de todo PR. Criar a pasta num projeto que dispensou o TLC (ou que
  tem processo próprio) geraria falso alerta de não conformidade.
- Um arquivo do Spock em `.specs/` faria a checagem "o diff deixou rastro em .specs/" passar sem o ciclo ter sido seguido.
- Um `spec.md` meio preenchido quebra o `validate_spec.py`, que o Spock roda como verificação por funcionalidade, e `**Approved**:` é palavra da pessoa: o Spock não pode forjar.
- O TLC manda não criar arquivo vazio nem andaime.

O escopo de escrita da spec da tarefa (`WriteScope.TaskSpec`) só aceita `<pasta de estado>/tasks/<CHAVE>/prontidao/rNNNN-<hash8>.md`; qualquer outro caminho, `.specs/` inclusive, é recusado.

**O que cada projeto vê:**

| Projeto | O que acontece |
|---|---|
| Sem Harness | A pasta `.spock/tasks/<CHAVE>/prontidao/` é o único arquivo novo que o Spock cria; o agente a lê, sem processo paralelo. Nada em `.specs/`. |
| Harness do time, sem TLC | Igual: a pasta de estado do projeto recebe a prontidão; o Harness do time não é tocado (`IsHarnessFile` é falso para ela, então não conta como alteração de peça do Harness). |
| Harness do time, com TLC | A prontidão continua fora de `.specs/`. O briefing do agente manda, na fase Specify, levar as respostas para a tabela "Assumptions & Open Questions" do `spec.md` (coluna "Confirmed?" em y) e citar ticket e comentário em "Sources". O TLC já exige zero pergunta aberta antes da aprovação: a prontidão é a mesma regra, aplicada à tarefa antes do ambiente. A aprovação da spec continua sendo da pessoa. |
| Harness criado pelo Spock | A pasta de estado é a do próprio Spock; a prontidão entra nela sem mudar o contrato do Harness (o lock não a lista, então o levar da inteligência não a copia nem a sobrescreve). |

**Como a política do Spock trata a pasta (provado em teste):** classifica como conhecimento compartilhável (nunca entra no bloco `spock.local` do `.gitignore`); não é `ExecutionKind`,
então não aparece no resumo de inteligência executada do PR (é o registro da tarefa, não conhecimento criado durante o trabalho; ela aparece no diff do PR como qualquer arquivo);
o levar da inteligência é guiado pelo lock do Harness e não a alcança; segredo e caminho absoluto são recusados nos dois destinos.

**Uma ordem de verdade, dita na tela:** o comentário no ticket é o registro que todos veem (o analista só vê o ticket e o painel, nunca o repositório); a spec na branch é o registro de
auditoria e viaja no PR; a cópia local só acelera e se refaz dos dois. O comentário do Spock leva o marcador, e a leitura do ticket **ignora os comentários marcados do próprio Spock**
(senão as perguntas que ele escreveu "responderiam" a si mesmas e a tarefa seria liberada sem resposta; há teste). Tela, texto copiado, spec e comentário montam as perguntas dos mesmos
campos, com os mesmos rótulos ("Por que importa", "Quem costuma responder") e na mesma ordem; o que muda é a moldura: o texto copiado é um pedido a quem responde, o comentário é o estado
com o marcador. Não há teste automático que compare os textos dos quatro lugares letra a letra.

**O arquivo é para gente.** O topo é markdown curto (estado, perguntas, respostas) e pode ser lido e comentado no PR. O bloco `## Registro da rodada` é o que o
Spock lê, conferido pelo hash: editar o texto de cima não muda o que o Spock lê; editar o bloco invalida a rodada.

**Duas pessoas respondendo ao mesmo tempo.** O nome do arquivo leva o número da rodada e o começo do hash. Duas respostas simultâneas, cada uma na sua cópia,
geram `r0002-aaaa.md` e `r0002-bbbb.md`: nomes diferentes, então o Git junta sem conflito. Na leitura, rodadas de mesmo número e conteúdo diferente viram uma só, igual em
qualquer máquina: as perguntas são unidas pelo id, as respostas somadas e uma pergunta fechada em uma das cópias continua fechada. Os dois arquivos originais não são
mexidos; a rodada seguinte parte da junção. Limite conhecido: se a resposta de uma pessoa fechou uma pergunta e a da outra, sobre a mesma pergunta, abriu um
seguimento, o seguimento continua aberto até alguém respondê-lo ou reavaliar.

**O problema de ordem (a barreira vem antes do ambiente).** A tarefa é barrada no passo Ambiente, então a branch pode não existir quando se responde. O fluxo:

1. *Antes do ambiente:* a fonte da verdade é o cache local, e o comentário no ticket é o registro compartilhado. A tela diz "a spec ainda não existe".
2. *Quando o ambiente passa a existir* (registro ou troca de ambiente no ciclo), o Spock grava na spec todas as rodadas que só estavam na máquina e faz um commit só
   dos arquivos da spec (`chore(spock): registra a prontidão da tarefa CHAVE`), na branch que ele criou, sem hooks do projeto.
3. *Depois:* cada rodada nova vai para a spec e para o commit. Só quando a spec está gravada e commitada o cache local apaga as rodadas antigas e fica com a última.
4. *Cache perdido, outra máquina, clone novo:* a leitura reconstrói o histórico da spec da branch. Sem spec e sem cache, mas com um comentário do Spock no ticket
   dizendo "impedida", a barreira continua valendo (a tela diz que o histórico não está aqui e manda reavaliar). Um comentário que diz "pronta" nunca libera nada:
   qualquer pessoa escreve no ticket, então o ticket só pode manter a barreira, nunca abri-la.

**Comentário no ticket (EP-12).** Só o motor do app escreve no provedor; MCP e IDE nunca. O botão "Registrar no ticket" mostra o texto exato; só o botão de confirmar
envia, e a confirmação vale para aquela prévia (hash). Um comentário por rodada: rodada já registrada (pelo estado local ou por um comentário com o marcador que
o ticket sincronizado já traz) não envia de novo. O Spock não repete sozinho: se o provedor falhar, o estado fica "falhou" com a orientação de conferir o ticket
(uma escrita cortada pode ter chegado); se o envio não termina com resposta, fica "enviando" e a tela manda conferir antes de tentar de novo. O comentário do próprio Spock
é reconhecido pelo marcador e não entra como texto do ticket nas regras. A ação é auditada (chave, rodada e desfecho, nunca o texto).

**Segredo e caminho desta máquina.** Resposta com segredo ou caminho absoluto (`C:\Users\...`, `/home/...`) é recusada antes de gravar em qualquer lugar, com a razão e o
que fazer (tirar o valor, usar caminho relativo). O que vem do próprio ticket (descrição, critérios, comentários, anexos lidos) tem segredo e caminho absoluto removidos
antes de entrar em rodada. A spec e a prévia do comentário passam de novo pelo detector de segredos e pela checagem de caminho; se algo ainda assim passar, a spec
recusa gravar e o estado diz o que remover e que é preciso reavaliar.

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
linha e uma frase explicando os termos técnicos que o próprio texto usa. Teclado, foco visível e anúncio "Copiado". Abaixo do histórico, "Onde fica registrado" diz se a spec da tarefa já foi gravada na branch e o que já foi
dito ao ticket; "Registrar no ticket" abre o texto exato do comentário e só envia depois de confirmar (sem botão quando a tarefa não tem ticket que escreva).

## Decisões

Respondidas pelo dono em 2026-12-20: **D8** o histórico não pesa o disco da pessoa: vai para a spec da própria tarefa, na branch, e para o comentário do ticket quando
houver ticket (ver "Onde fica guardado"); **D3** só dispensa opcional; **D4** a barreira vale no motor (handoff, passo Ambiente, porta do agente) e na tela; **D5** v1
só para tarefa com ticket sincronizado e lido por inteiro. **D1** (sete regras obrigatórias e três opcionais), **D2** (pergunta de modelo nunca bloqueia), **D6**
(reavaliação sob demanda) e **D7** (sem identidade de usuário, o "quem respondeu" é texto livre) seguem como no desenho.

## Provado e não provado

**Provado em teste:** regras, avaliador, respostas evasivas, seguimentos, estados, idempotência e adulteração em disco (testes do motor com
disco real e ticket sincronizado simulado); obrigatória não dispensável (avaliador e método), opcional dispensada com motivo, tarefa impedida recusada no
handoff, no registro do ambiente, na troca de ambiente, no `sync` e na porta do agente, e liberada depois de respondida (serviço real do ciclo com disco real);
spec gravada com a rodada e relida, commit só dos arquivos da spec, cache reconstruído da spec e do comentário do ticket, cache compactado só depois da spec, duas
respostas simultâneas juntadas sem perder resposta, segredo e caminho absoluto recusados na resposta, na spec e no comentário, comentário só com confirmação sobre a
prévia, uma vez por rodada, sem repetir sozinho, falha e envio interrompido ditos, fluxo sem ambiente criado ainda e barreira igual com spec, cache e ticket (serviço real
com git real; o provedor é um dublê da porta que escreve); pasta no nome novo e no nome legado do Harness, `.specs/` nunca criada nem tocada e escrita fora do desenho recusada, a pasta
não é peça do Harness nem rastro de `.specs/` na conformidade, classificada como conhecimento compartilhável e fora do `ExecutionKind`, e o levar da inteligência não a alcança; o briefing do agente com e sem ciclo de especificação (Vitest); botão escondido e painel na Execução (Vitest); registro na tela com prévia, confirmação, falha e acessibilidade
(Vitest); contrato do protocolo e golden contra o Zod; texto copiado, formulário, cópia com
anúncio e acessibilidade (Vitest com o golden do motor).

**Não visto no aplicativo real:** um agente de verdade lendo a pasta e levando as respostas para a tabela do `spec.md` (o briefing só foi provado como texto), a tela aberta com um ticket real, um comentário de verdade chegando ao Jira, o commit na branch de uma tarefa real com o agente trabalhando ao lado, o mapa de dependentes com projeto indexado real (nos testes o mapa não responde e o impacto
diz "Sem dado"), o modelo real sugerindo perguntas, Jira ou GitHub reais, Linux e macOS.

**Decisões abertas com o dono:** (1) o Spock commita sozinho a spec na branch da tarefa (como já faz ao levar a inteligência); a alternativa é só gravar o arquivo e
deixar o commit para quem trabalha na tarefa. (2) Resposta de negócio sensível (nome de cliente, regra comercial) vai para o repositório e para o ticket; o Spock só barra
segredo e caminho da máquina, não o conteúdo de negócio: vale decidir se repositórios públicos precisam de um aviso a mais. (3) Quando o ambiente já existe, a spec basta e o
comentário continua opcional; a alternativa é registrar no ticket automaticamente a cada rodada, o que a regra do EP-12 não permite sem confirmação.

## Fora desta entrega

**Pedido em texto livre da Home (sem ticket): segunda etapa, pendente.** Hoje a avaliação é por chave de ticket sincronizado; um pedido digitado na Home não tem chave
e portanto não é avaliado nem barrado. Também ficam de fora: anexar arquivo à resposta (hoje só link ou nome de documento); reavaliar sozinho quando o ticket
muda; usar o `engineering.impact.v1` do fluxo Python como entrada extra; barrar a criação do ambiente pelo nome da branch (`repo.prepare`); documentação, estados e releases da tarefa na mesma pasta `.spock/tasks/<CHAVE>/` (só a prontidão existe hoje).
