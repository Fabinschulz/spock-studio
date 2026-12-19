import { describe, expect, it } from 'vitest';

import { engineeringRequestFormDefaults, engineeringRequestFormSchema } from '../../domain/form-schema';
import { GOAL_EXAMPLES, optionsSummary } from '../../domain/goal-examples';

describe('apoio ao preenchimento do pedido', () => {
  it('todo exemplo de objetivo é um pedido válido', () => {
    for (const goal of GOAL_EXAMPLES) {
      expect(engineeringRequestFormSchema.safeParse({ ...engineeringRequestFormDefaults, goal }).success).toBe(true);
    }
  });

  it('o resumo das opções diz o estado de cada uma, ligada ou não', () => {
    expect(optionsSummary(engineeringRequestFormDefaults)).toBe('com análise de impacto · sem pausa para aprovação');
    expect(optionsSummary({ impact: false, requiresApproval: true })).toBe(
      'sem análise de impacto · pausa para aprovação'
    );
  });
});
