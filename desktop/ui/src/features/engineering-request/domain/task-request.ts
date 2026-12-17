/** O pedido de uma tarefa escolhida na lista: o objetivo já escrito pelo Spock, o tipo do item de origem e o Boot que mostrou a lista. */
export interface TaskRequestDraft {
  goal: string;
  taskType?: string;
  /** Ausente quando a lista veio de um turno de conversa, que não tem Boot. */
  bootId?: string;
}
