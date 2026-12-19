import { describe, expect, it } from 'vitest';

import { overviewNextStep } from '../../domain/next-step';

describe('overviewNextStep', () => {
  it('sem nada aplicado pelo Spock, o próximo passo é preparar o projeto', () => {
    expect(overviewNextStep(0, 0)).toMatchObject({ action: 'Preparar o projeto', to: '/configurar' });
    expect(overviewNextStep(0, 5)).toMatchObject({ action: 'Preparar o projeto' });
  });

  it('preparado e sem execuções, o próximo passo é o primeiro pedido', () => {
    expect(overviewNextStep(3, 0)).toMatchObject({ action: 'Fazer um pedido', to: '/pedido' });
  });

  it('preparado e com execuções, diz que nada está pendente, sem botão', () => {
    const step = overviewNextStep(3, 2);
    expect(step.title).toBe('Nada pendente');
    expect(step.action).toBeUndefined();
    expect(step.to).toBeUndefined();
  });
});
