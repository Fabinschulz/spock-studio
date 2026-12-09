/** Pontos de partida para quem não sabe como escrever o pedido: dizem o que mudar ou analisar e onde. */
export const GOAL_EXAMPLES: readonly string[] = [
  'Descrever o impacto de trocar o contrato de autenticação',
  'Avaliar os riscos de atualizar o framework web para a próxima versão',
  'Mapear o que depende do módulo de cobrança antes de refatorá-lo'
];

/** O resumo das opções do pedido, para decidir sem abrir o grupo se elas precisam de ajuste. */
export function optionsSummary({ impact, requiresApproval }: { impact: boolean; requiresApproval: boolean }): string {
  return [
    impact ? 'com análise de impacto' : 'sem análise de impacto',
    requiresApproval ? 'pausa para aprovação' : 'sem pausa para aprovação'
  ].join(' · ');
}
