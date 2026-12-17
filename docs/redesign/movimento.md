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
| `useResultReveal(scope, ready, { cards, conclusions })` | Resultado que acabou de chegar. Ver "Resultado" abaixo. |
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
| Convite da Home (`ConversationWelcome`) | Rede neural discreta (intensidade 0,6, até 26 pontos, 24 quadros por segundo), pausa com a aba escondida, some quando a conversa começa | Ambiente (só no estado vazio) |
| Conversa abrindo (`conversation-timeline.tsx`) | Skeleton no formato da conversa, em vez de texto solto | Carregamento |

O fundo de rede é o único movimento que corre sem evento. Fica só no convite vazio, em baixa intensidade, atrás do texto e com
máscara que o apaga nas bordas; some assim que existe uma mensagem, pausa com a aba escondida e não existe com movimento
reduzido nem em alto contraste.

## Resultado: o gancho pronto, ainda sem uso

`useResultReveal` está pronto e testado, mas **não está ligado a nenhuma tela**. Ele existe para o painel de resultado da tarefa
e para os Juízes: quando `ready` passa de falso a verdadeiro (o dado acabou de existir), os cartões entram em sequência
(`revealCards`) e os vereditos assentam logo depois (`concludeIn`). Painel que já nasce pronto (reaberto) não anima, e com `ready`
falso nada se move.

Para ligar, no componente que desenha o resultado (hoje `features/engineering-cycle/components/delivery-result.tsx` e a visão
dos juízes dentro dele):

```tsx
const ref = useRef<HTMLDivElement>(null);
useResultReveal(ref, model.state === 'ready', { cards: '[data-card]', conclusions: '[data-verdict]' });
// ...
<div ref={ref}> ... cada cartão com data-card, cada selo de veredito com data-verdict ... </div>
```

`ready` deve ser verdadeiro só quando o motor entregou a avaliação (nunca durante `loading`).

## Como testar

`src/test/motion.ts` traz `mockMotionPreference(allowed)` (o jsdom não tem `matchMedia`; sem a chamada nada anima, que é o padrão)
e `resetMotionAfterEach()`. Os testes conferem o primeiro quadro (o `gsap.from` aplica o estado inicial na hora), a ausência de
tween com movimento reduzido e que `revert` desfaz tudo. O jsdom não mede tempo nem pinta: a fluidez e o custo de CPU se veem no
navegador.
