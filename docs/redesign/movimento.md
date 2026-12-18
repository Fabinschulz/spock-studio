# Sistema de movimento

O movimento do Spock comunica **atividade** (algo está acontecendo), **transição** (algo mudou) ou **resultado** (algo ficou
pronto). Tudo o que não comunica uma dessas três coisas fica parado. O GSAP (3.15.1) é a única fonte de animação de componente;
o CSS só cuida de estado visual (hover, foco) e da barra do `RatioMeter` (transição de `inline-size`, que o kit já tinha).

## Regras

1. **Elegante e curto.** Nenhuma transição passa de 0,4 s (`MAX_TRANSITION`). Em sequência, o intervalo encolhe para a
   sequência inteira caber no teto (`staggerFor`).
2. **Só opacidade e transform.** Nada que force o navegador a recalcular o layout.
3. **Nada contínuo na leitura.** Não há pulso, giro nem loop infinito em texto ou lista. O passo em andamento do Boot tem um
   anel parado; o texto "em andamento" já diz o estado. O fundo de rede da Home é ambiente: ver abaixo.
4. **Nunca simular progresso.** O movimento só segue evento ou dado confirmado pelo motor. Sem dado novo, nada se mexe, e nada
   anima na primeira leitura: o que já estava lá fica no lugar.
5. **Movimento reduzido desliga tudo.** Com `prefers-reduced-motion: reduce`, ou sem `matchMedia`, nenhum tween nasce, o
   conteúdo já está no estado final e o fundo de rede da Home nem é criado. Se a pessoa muda a preferência no meio do uso, o
   que estava em curso é desfeito na hora.
6. **Reversível.** Toda animação passa por `useMotion` (`gsap.matchMedia` + `revert()`): sai junto com o componente, com a
   mudança de dependência e com a preferência de movimento reduzido. Nada vaza.

## Peças (`desktop/ui/src/shared/motion/`)

| Peça | Para quê |
| --- | --- |
| `useMotion(scope, setup, deps)` | A base. Cria o contexto do `matchMedia` e o desfaz no cleanup. |
| `useMotionAllowed()` | Decidir o que renderizar (um fundo que não existe com movimento reduzido). |
| `useChangeMotion(scope, key, setup)` | Anima quando `key` muda, nunca na montagem. Selo, fase, passo atual. |
| `useArrivals(scope, selector, keys, animate)` | Anima só os itens de chave nova (`data-motion-key`). Passos, leituras, avisos. |
| `useResultReveal(scope, ready, { cards, conclusions })` | Resultado que acabou de chegar. Ligado ao painel de resultado; ver "Resultado" abaixo. |
| `changeIn`, `arriveIn`, `markIn`, `noticeIn`, `revealCards`, `concludeIn` | Os movimentos em si. Devolvem `null` se `motionAllowed()` for falso. |
| `tickWhileVisible(tick)`, `createFrameGate(maxFps)` | Relógio de ambiente: só com a aba à vista e com teto de quadros. |
| `NeuralBackdrop` | Fundo de rede em canvas (antes só da primeira abertura), com `intensity`, `maxNodes`, `maxFps`, `reducedMotion`. |

Cada hook aceita os seletores do componente que o usa; o componente decide **o que** se move, o helper decide **como**.

## Onde está aplicado

| Onde | Movimento | Motivo |
| --- | --- | --- |
| Painel de execução (`execution-panel.tsx`) | Selo de estado e frase do passo atual reacendem (`changeIn`); a etapa atual da linha do tempo reacende; aviso novo entra de cima (`noticeIn`); a barra de passos anda pela transição do `RatioMeter` quando o valor real muda | Transição |
| Progresso do Boot (`boot-progress-list.tsx`) | Frase da fase reacende; passo novo entra (`arriveIn`); marca do passo que o motor mudou de estado assenta (`markIn`) | Atividade e transição |
| Andamento do turno (`conversation-turn-view.tsx`) | Etapa reacende; cada leitura concluída entra | Atividade |
| Convite da Home (`ConversationWelcome`) | Rede neural discreta (intensidade 0,8, mais apagada atrás do texto, até 26 pontos, 24 quadros por segundo), pausa com a aba escondida, some quando a conversa começa | Ambiente (só no estado vazio) |
| Conversa abrindo (`conversation-timeline.tsx`) | Skeleton no formato da conversa, em vez de texto solto | Carregamento |

O fundo de rede é o único movimento que corre sem evento. Fica só no convite vazio, em baixa intensidade, atrás do texto e com
máscara que o apaga nas bordas; some assim que existe uma mensagem, pausa com a aba escondida e não existe com movimento
reduzido nem em alto contraste.

## Resultado: o gancho ligado ao painel de resultado

`useResultReveal` está ligado em `DeliveryResultView` (`features/engineering-cycle/components/delivery-result.tsx`). Quando a
avaliação do motor deixa de carregar e chega pronta (`evaluated` passa de falso a verdadeiro com o painel aberto), entram em
sequência os cartões das leituras que só existem depois dela (Cobertura, Qualidade, Confiança e Riscos, marcados com
`data-section`) e, logo depois, os selos de origem deles (`data-verdict`) assentam. O que já estava no painel (Alterações,
Progresso, Inteligência, Pull request) não se mexe.

- Painel reaberto, que já nasce com a avaliação, não anima. Sem revisão no ciclo (`absent`) também não: não há o que esperar.
- Com movimento reduzido nenhum tween é criado e o painel aparece completo.
- O escopo do movimento é um wrapper com `display: contents`, que não muda o layout nem a estrutura que o leitor de tela encontra.

Limites: o veredito de cada juiz que chega como artefato da tarefa (e não pela avaliação) ainda não anima; hoje só a chegada da
avaliação anima. Ligar isso pede uma chave por indicador, com `useArrivals` ou `useChangeMotion`, numa próxima entrega.

## Como testar

`src/test/motion.ts` traz `mockMotionPreference(allowed)` (o jsdom não tem `matchMedia`; sem a chamada nada anima, que é o padrão)
e `resetMotionAfterEach()`. Os testes conferem o primeiro quadro (o `gsap.from` aplica o estado inicial na hora), a ausência de
tween com movimento reduzido e que `revert` desfaz tudo. O jsdom não mede tempo nem pinta: a fluidez e o custo de CPU se veem no
navegador.
