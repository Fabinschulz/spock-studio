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

**Fase 2: estado e conversa contextual** (a fazer)

- Conversation State: a sessão de conversa aceita partes tipadas (texto, lista de tarefas, pedido de conexão, plano,
  progresso, avaliação), cada uma apontando para um registro persistido.
- Task State: o registro do Boot ganha estado de espera (`aguardando` uma conexão) e a seleção de tarefas. Ao voltar da
  configuração, a Home retoma o pedido com `boot.resume`, sem a pessoa repetir nada.
- Estado só de tela (rascunho, seleção ainda não confirmada) sobe para um provedor acima das rotas: a navegação não
  destrói uma operação.
- Lista de tarefas e seleção dentro da mensagem (reaproveitando `TaskBoard`), cartão "configurar o Jira" na conversa.

**Fase 3: orquestração** (a fazer)

- O motor emite eventos por etapa do Boot pelo mesmo canal dos runs; a interface mostra etapas com os cinco estados
  (pendente, em andamento, concluída, atenção, falhou). Hoje o Boot responde de uma vez e as etapas só chegam no fim.
- Plano de trabalho como parte da conversa.

**Fase 4: avaliação e testes** (a fazer)

- Juízes e validações na conversa, sem marcar "aprovado" com avaliação pendente.
- Testes compatíveis com cada projeto; navegador ao vivo quando o projeto tiver testes de interface.

## Limites conhecidos

- O Boot não tem cancelamento: não há botão de parar no campo até o motor oferecer a operação.
- Não há seleção de modelo por pedido: o campo só mostra o que está configurado e leva a Conexões › Modelos.
- A faixa de situação ainda usa rótulos técnicos (Harness); renomear fica para a passagem de vocabulário da Fase 2.
- O cartão de resultado ainda mostra o aviso de harness e o checklist com identificadores internos.
