/** O pedido de uma tarefa escolhida na lista: o objetivo já escrito pelo Spock e o tipo do item de origem. */
export interface TaskRequestDraft {
  goal: string;
  taskType?: string;
}
