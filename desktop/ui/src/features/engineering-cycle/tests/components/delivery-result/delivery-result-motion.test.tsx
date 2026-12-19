import evaluationFixture from '@contracts/fixtures/golden/quality-delivery-evaluation.json';
import { cleanup, render } from '@testing-library/react';
import { afterEach, describe, expect, it } from 'vitest';

import { deliveryEvaluationResultSchema } from '@/shared/schema';
import { expectNoA11yViolations } from '@/test/a11y';
import { baseIterations, baseReadiness, baseTask, withArtifacts } from '@/test/cycle-engine';
import { mockMotionPreference, resetMotionAfterEach } from '@/test/motion';

import { deriveCycle } from '../../../domain/cycle-stages';
import { deriveDeliveryResult } from '../../../domain/delivery-result';
import { DeliveryResultView } from '../../../components/delivery-result/delivery-result';

const { evaluation } = deliveryEvaluationResultSchema.parse(evaluationFixture);

afterEach(cleanup);
resetMotionAfterEach();

const task = withArtifacts(baseTask, [
  { kind: 'change_set', basis: 'observed', facts: { committed: '3', uncommitted: '0' }, superseded: false },
  { kind: 'review_report', basis: 'observed', facts: { verdict: 'approved', findings: '0' }, superseded: false }
]);
const stages = deriveCycle({ task, readiness: baseReadiness, iterations: baseIterations });
const model = deriveDeliveryResult({
  task,
  stages,
  evaluation: { state: 'ready', value: evaluation },
  context: { state: 'absent' }
});

const section = (container: HTMLElement, id: string) => container.querySelector<HTMLElement>(`[data-section="${id}"]`)!;
const hidden = (element: Element) => (element as HTMLElement).style.opacity === '0';

describe('DeliveryResultView · movimento do resultado', () => {
  it('painel que já nasce com a avaliação não anima: o que não é novidade fica no lugar', () => {
    mockMotionPreference(true);
    const { container } = render(<DeliveryResultView model={model} evaluated />);

    expect(container.querySelectorAll('[style*="opacity"]')).toHaveLength(0);
  });

  it('enquanto a avaliação não chegou nada se move, e ao chegar só as leituras que dependem dela entram', () => {
    mockMotionPreference(true);
    const { container, rerender } = render(<DeliveryResultView model={model} evaluated={false} />);
    expect(container.querySelectorAll('[style*="opacity"]')).toHaveLength(0);

    rerender(<DeliveryResultView model={model} evaluated />);

    for (const id of ['coverage', 'quality', 'confidence', 'risks']) expect(hidden(section(container, id))).toBe(true);
    for (const id of ['changes', 'progress', 'intelligence', 'pullRequest'])
      expect(hidden(section(container, id))).toBe(false);
  });

  it('os selos de origem das leituras avaliadas assentam depois dos cartões, e os das outras seguem parados', () => {
    mockMotionPreference(true);
    const { container, rerender } = render(<DeliveryResultView model={model} evaluated={false} />);
    rerender(<DeliveryResultView model={model} evaluated />);

    const seals = (id: string) => Array.from(section(container, id).querySelectorAll<HTMLElement>('[data-verdict]'));
    expect(seals('confidence').length).toBeGreaterThan(0);
    expect(seals('confidence').every(hidden)).toBe(true);
    expect(seals('progress').every((seal) => !hidden(seal))).toBe(true);
  });

  it('com movimento reduzido nada anima e o painel já aparece completo', () => {
    mockMotionPreference(false);
    const { container, rerender } = render(<DeliveryResultView model={model} evaluated={false} />);
    rerender(<DeliveryResultView model={model} evaluated />);

    expect(container.querySelectorAll('[style*="opacity"]')).toHaveLength(0);
    expect(container.querySelectorAll('[style*="transform"]')).toHaveLength(0);
  });

  it('o escopo do movimento e o selo não mudam a estrutura que o leitor de tela encontra', async () => {
    mockMotionPreference(true);
    const { container } = render(<DeliveryResultView model={model} evaluated />);

    expect(container.querySelectorAll('section[aria-labelledby]').length).toBeGreaterThanOrEqual(8);
    await expectNoA11yViolations(container);
  });
});
