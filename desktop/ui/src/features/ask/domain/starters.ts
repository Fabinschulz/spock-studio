import type { AskKind } from './intent';

/**
 * Um jeito de começar um pedido: o cartão preenche a entrada com um exemplo e marca o tipo, e quem decide editar e enviar é a
 * pessoa. Clicar nunca inicia nada, o mesmo princípio da entrada de pedidos.
 */
export interface AskStarter {
  kind: AskKind;
  title: string;
  /** O que o Spock Studio faz com o pedido, em uma frase. */
  description: string;
  /** O texto que entra na entrada: um pedido que já funciona, para a pessoa trocar o assunto pelo dela. */
  example: string;
}

export const ASK_STARTERS: readonly AskStarter[] = [
  {
    kind: 'request',
    title: 'Pedir uma mudança',
    description: 'Mostra o impacto no projeto antes de mexer em qualquer arquivo.',
    example: 'Verifique o impacto de trocar o contrato de autenticação'
  },
  {
    kind: 'agent',
    title: 'Entender o código',
    description: 'Um agente de IA lê o projeto e responde, sem alterar nada.',
    example: 'Explique como funciona o fluxo de um pedido neste projeto'
  },
  {
    kind: 'assistant',
    title: 'Acompanhar a entrega',
    description: 'Riscos, prazos e previsão, separando fato de interpretação.',
    example: 'Quais riscos podem atrasar a próxima entrega?'
  },
  {
    kind: 'idea',
    title: 'Começar uma ideia',
    description: 'Especificação, arquitetura e backlog, uma etapa por vez.',
    // Termina em espaço: a pessoa continua a frase em vez de apagar um exemplo.
    example: 'Quero criar um novo sistema para '
  }
];
