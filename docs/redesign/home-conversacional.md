# Home conversacional

A Home (antes "Centro") é o lugar onde a pessoa descreve o que precisa e o Spock organiza o caminho. Princípio: a
complexidade fica na inteligência do Spock, não na interface. Este documento registra o plano por fases e o que já foi feito.

## Regras que valem para todas as fases

1. A superfície principal não usa o vocabulário interno (Boot, capacidade, harness, MCP, RAG, juiz, pipeline). O detalhe
   técnico continua disponível, mas recolhido ("Ver como o Spock chegou nisso"). Um teste da Home falha se esses termos
   aparecerem no estado padrão.
2. A escolha do tipo de atividade não está no caminho padrão: o Spock interpreta o texto.
3. Um pré-requisito que falta vira uma ação só, no contexto do pedido, e não uma lista de configuração.
4. Progresso só mostra o que o motor confirmou. Nada de etapa ou percentual simulado.
5. Nenhuma tela some: histórico, atividades e situação do projeto abrem sob demanda (painel lateral).

## Camadas

| Camada | Onde vive hoje |
| --- | --- |
| 1. Conversa | `features/home`, `features/workspace-session` (conversa e atalhos guardados no motor, por projeto) |
| 2. Orquestração | Boot do motor (`runtime/Mariliz.Application/Boot`): interpretação, plano, permissão, brief |
| 3. Conhecimento | `features/context`, Project Brain, busca; juízes no resultado do Boot |

A interface só pede e mostra; interpretar, conferir permissão e executar é do motor.

## Fases

**Fase 1: fundação visual (feita neste ramo)**

- Centro renomeado para Home (navegação, textos e testes).
- Tokens `--radius-xl` e `--color-composer-*`; campo de pedido novo (`RequestComposer`): superfície única arredondada,
  altura que cresce com o texto, anexar, conectar serviços, indicação do modelo e envio em ícone. A lógica do pedido não mudou.
- Home enxuta: pergunta, campo, quatro sugestões e "Recursos do projeto". Situação do projeto (pílula) e histórico e
  atividades abrem em painel lateral. O próximo passo do guia continua à vista enquanto falta.
- O contexto técnico do resultado fica recolhido.

**Fase 2: estado e conversa contextual** (primeira entrega feita no ramo `feat/home-fase-2-estado`)

Feito:

- **Estado acima das rotas.** `ConversationProvider` (em `app/root.tsx`) guarda uma conversa por projeto
  (`features/conversation-state`): o pedido em andamento e o último resultado, o pedido em espera, as tarefas marcadas na
  lista e o rascunho do campo. Sair da Home e voltar não perde nada; um pedido que ainda roda termina e o resultado fica
  guardado. O resultado cai na conversa do projeto do pedido, não na do que estiver aberto quando ele termina.
- **Pedido em espera (Task State `aguardando`).** Quando o motor barra um pedido por falta de Jira/GitHub ou de modelo
  (`needsInput` com rota de Serviços ou Modelos) e reconheceu a atividade, a Home guarda o texto e a atividade. Um aviso
  na Home diz que o Spock retoma sozinho; a saída para configurar leva o caminho de volta (`ReturnBar`).
- **Retomada.** Ao abrir a Home, ao voltar o foco para a janela e sob pedido ("Já conectei, tentar agora"), a Home pergunta
  ao motor (`boot.capabilities`) se a atividade já está disponível. Estando, refaz o pedido com o texto original e a atividade
  reconhecida (`boot.start`), e só a resposta nova entra na conversa. Uma espera de antes de abrir o aplicativo (guardada
  em `localStorage`, vale 24 h) não retoma sozinha: espera a pessoa pedir.
- Sem mudança de contrato com o motor: a retomada é um pedido novo sobre fatos novos, não um `boot.resume`.

**Passada de vocabulário** (ramo `feat/home-vocabulario`)

- **Faixa de situação:** "Harness" virou "Ambiente" ("Pronto" ou "A preparar"); o modelo mostra "Configurado" ou "Pelo seu assistente"
  em vez de "Provedor" e "Agente". O nome acessível passou de "Postura da inteligência" para "Situação do projeto".
- **Aviso do ambiente no cartão:** "Harness de Engenharia" virou "Ambiente do projeto", com texto montado pelo estado e pela
  contagem que o motor manda ("O Spock ainda não preparou o ambiente…", "3 arquivos preparados pelo Spock foram alterados…").
  O texto do motor, que fala de Harness, fica para quem lê o detalhe.
- **Plano do pedido (antes "Checklist"):** cada passo aparece pelo nome ("Reunir o contexto do projeto", "Rodar os testes"…) e não
  pelo id; o porquê de cada passo, que cita ferramentas e MCP, fica em "Por que cada passo", recolhido. "Limitações do brief" virou
  "Limites deste plano", sem o código entre colchetes. Um passo novo que o motor traga e que não tenha nome aqui aparece pelo id.
- Teste: a faixa aberta também não pode ter Boot, MCP, RAG, Harness, capacidade, pipeline ou "Provedor".

**Memória da lista de tarefas** (ramo `feat/home-memoria-das-tarefas`)

- O plano aberto e a tarefa em prévia ficam na conversa do projeto (`taskView`, ao lado de `selection`), então sair da Home e
  voltar encontra a lista como foi deixada: tarefas marcadas, plano aberto e a tarefa em prévia. Fechar também é lembrado.
- Reabrir o plano pede ao motor a mesma análise, e o motor devolve a que já existe (a mesma seleção não vira um segundo plano),
  então a volta não duplica nada. Se a pessoa tinha ajustado o plano, a análise reaberta parte da seleção marcada agora.
- Um plano guardado cuja seleção sumiu (tarefas removidas ou concluídas enquanto a pessoa estava fora) não reabre, nem depois,
  ao marcar outra tarefa; uma prévia de tarefa que saiu da lista não abre nada.
- A memória vive no aplicativo e se perde ao fechá-lo, como a marcação das tarefas.

**A vez do Spock na conversa** (ramo `feat/home-partes-tipadas`)

- O que era empilhado abaixo do campo agora é a vez do Spock dentro da conversa (a lista "Conversa deste projeto"), antes do
  campo, que fica no fim como numa conversa: o andamento, o aviso de falha e o resultado com suas partes (lista de tarefas,
  cartão de conexão que falta, plano, o contexto recolhido). Mudou onde as coisas ficam, não o que a pessoa consegue fazer.
- O pedido da pessoa aparece na conversa desde o envio, enquanto o motor trabalha (o estado "em andamento" passou a guardar o
  texto), e fica até a sessão guardar a mensagem dela: não pisca entre o andamento e o resultado, e uma retomada não o repete.
- O resultado fica sempre num lugar só, no fim da conversa, antes e depois de a sessão guardar a mensagem do Spock: mudar de
  lugar na árvore remontaria a lista de tarefas e a recarregaria. A mensagem do Boot que está à vista deixa de oferecer o
  botão "Ver resultado" e a manchete, que o cartão já traz no título; fechar o resultado traz os dois de volta. Abrir um resultado antigo o mostra no fim, como a vez atual.
- A conversa agora existe também enquanto o primeiro pedido roda e sem a sessão disponível: o resultado não depende mais de a
  sessão ter gravado a mensagem para aparecer.
- O aviso de espera (`AwaitingNotice`) continua sob o campo: fala do estado da conversa, não de uma mensagem.

Falta:

- Partes tipadas guardadas na sessão: hoje a conversa guarda só o texto e o `bootId` de cada mensagem, e o resultado com suas
  partes é remontado do Boot que está na memória. Um resultado antigo volta pelo "Ver resultado", que pede o Boot ao motor.
  Guardar as partes no contrato da sessão só vale se isso passar a faltar.
- A espera só vive no aplicativo (memória e `localStorage`): se o motor passar a guardar o estado da tarefa, ela migra para lá.

Decidido: o texto que o motor escreve continua falando em Harness (nomes das consultas, como "Estado do Harness", o resumo de
uma consulta de ambiente e as linhas de "Pendente" no detalhe). É o nome do produto para as IDEs e os agentes, e trocar o texto
mudaria o que eles recebem pelo MCP. A Home evita o termo só na própria interface; o texto do motor fica para quem lê o detalhe.

**Fase 3: andamento real do pedido** (primeira entrega feita no ramo `feat/home-fase-3-progresso`, empilhada sobre a Fase 2)

Feito:

- **Eventos do motor por etapa.** O Boot publica o andamento no mesmo canal de eventos que as execuções já usam
  (`engine_event` no host, sem mudança no Rust): `boot.state` a cada transição gravada no registro, `boot.plan` quando o
  plano existe e `boot.step` quando um passo começa e quando termina. Só sai o que aconteceu: cada `boot.state` é um
  checkpoint que o registro também gravou, na mesma ordem (testado). Quem acompanha falhar nunca derruba nem atrasa o pedido.
- **Canal por pedido.** `boot.start`, `boot.project` e `boot.resume` aceitam `progressId` (até 64 caracteres entre letras,
  números, `-` e `_`); os eventos saem com esse id como `runId`. Sem `progressId`, nada é publicado. O pedido continua
  respondendo só no fim: o canal existe porque o id do registro só nasce dentro do motor.
- **Interface.** `useBoot` gera o canal, escuta antes de pedir e guarda o andamento na sessão da conversa (sobrevive à
  navegação, Fase 2). A Home mostra a fase ("Entendendo o pedido…", "Montando o plano…", "Executando os passos…") e a
  lista de passos com a situação de cada um (aguardando, em andamento, feito, não se aplica, não deu certo, bloqueado).
  Sem evento ainda, só a frase do início; se não der para escutar, o pedido segue e o resultado vem igual.
- Os passos já dados como feitos pelo planejador (reconhecer, conferir) aparecem como feitos no plano: é o que o motor diz.

Falta:

- Cancelar: o motor ainda não tem a operação, então não há botão de parar.
- O plano de trabalho como parte da conversa (hoje o checklist continua no cartão do resultado).
- O andamento só existe enquanto o pedido roda; depois, quem fala é o registro (o detalhe do pedido já traz os passos).
- Percentual ou estimativa de tempo: de propósito não há. O motor não sabe quanto cada passo leva.

**Fase 4: avaliação e testes** (primeira entrega feita no ramo `feat/home-fase-4-avaliacao`, empilhada sobre a Fase 3)

Feito:

- **Revisão que não rodou por inteiro não é aprovação.** Quando a revisão das alterações termina sem todos os juízes, o resumo
  do motor deixa de dizer "Revisão concluída: nenhum problema encontrado" e passa a dizer "Revisão parcial: o que rodou não achou
  problema, mas faltaram verificações. Isto ainda não é uma aprovação" (e "parcial com ressalvas" quando há pontos a conferir).
  O juiz final que não rodou não conta como verificação faltando.
- **O que faltou fica à vista.** O resultado do Boot passa a listar "Avaliação incompleta. Não rodaram: …" no que está pendente, e o
  cartão da Home mostra isso num aviso fora do detalhe recolhido. Sem parecer de revisão no pedido, ou com a revisão completa,
  não há aviso.

**Segunda entrega: o parecer de cada juiz na conversa** (ramo `feat/home-juizes-pela-conversa`)

- Pedir uma revisão pela Home ("revise as alterações antes do commit") já passa pelo Boot; agora o resultado traz o veredito de
  cada juiz como dado do motor, e não só texto: `result.judges.verdicts` (id, nome e veredito, sem o motivo, que pode citar o
  projeto), gravado também no passo (`steps[].judges`). O juiz final é o resumo e não entra na lista.
- O cartão da Home mostra "Quem avaliou" à vista: cada juiz com "aprovou", "aprovou com ressalvas", "reprovou", "inconclusivo" ou
  "não rodou". O aviso de avaliação incompleta continua, ao lado.
- Contrato: `verdicts` e `judges` entram em `spock_boot.output.schema.json` como campos opcionais (registros antigos e outros
  pedidos seguem válidos).

Falta:

- Rodar as verificações do projeto (build, testes, lint) pela conversa: elas executam código do projeto, então continuam num
  atalho para a tela Qualidade, onde a pessoa escolhe e autoriza cada uma.
- Revisar uma branch ou um commit pela conversa: precisa da referência, hoje também vai para a tela.
- Testes compatíveis com cada projeto e navegador ao vivo quando o projeto tiver testes de interface: o motor já tem a avaliação
  do sistema (cenários, navegador ao vivo, veredito), mas a Home ainda não propõe nem acompanha isso.

**Preparar o ambiente (Harness) pela Home** (ramo `feat/preparar-harness-pela-conversa`)

- O aviso "as regras da IA deste projeto ainda não foram preparadas" deixou de ser só um link: "Preparar agora" lê o projeto
  (`project.discover`), planeja (`harness.plan`) e mostra, no próprio campo, quantos arquivos entram, para quais IDEs e a lista deles.
  Nada é gravado antes do clique em "Gravar N arquivos"; só então `harness.apply` roda e a Home acompanha até o fim.
- O que entra é o mesmo ponto de partida que Configurar já deixa marcado: criar e atualizar. Remoção, conflito com arquivo da pessoa
  e comandos (a estrutura de especificação mexe fora da pasta do projeto) **nunca** são aprovados por este caminho; o aviso diz
  quantos ficaram de fora e "Escolher o que muda" leva a Configurar, que continua inteira.
- Gravação desfeita (`rolledBack`) ou que não terminou não conta como preparada; resultado com ressalvas diz isso. O status da
  Home é relido depois de gravar (`useSetupStatus().refresh`).
- Sem mudança no motor: reaproveita o planejador e o aplicador de Configurar.

- **O pedido volta sozinho.** Quando o resultado de um pedido avisa que o ambiente não foi preparado, o cartão oferece "Preparar e
  continuar". Ele abre o mesmo aviso do campo (lê, mostra os arquivos, diz que o pedido continua depois de gravar) e, só depois do
  clique em gravar, refaz o pedido com o texto da pessoa e a atividade que o motor reconheceu. "Agora não", fechar o resultado,
  gravação desfeita ou outro pedido na tela encerram a espera: nada volta por engano. Sem atividade reconhecida não há o que
  refazer, então o botão não aparece e o aviso segue mandando para Configurar.

Falta: o turno de conversa com modelo ainda não menciona o Harness ausente (só a faixa acima do campo); o Project Boot não é usado
por este caminho.

## Limites conhecidos

- O Boot não tem cancelamento: não há botão de parar no campo até o motor oferecer a operação.
- Não há seleção de modelo por pedido: o campo só mostra o que está configurado e leva a Conexões › Modelos.
- O texto que o motor escreve (nomes de consultas, resumos e linhas de pendência) fala em Harness por decisão: é o nome que as IDEs
  e os agentes recebem pelo MCP; ver a Fase 2.
