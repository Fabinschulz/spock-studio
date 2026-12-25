import completeFixture from '@contracts/fixtures/engineering/modernization-complete.json';
import gatesFixture from '@contracts/fixtures/engineering/modernization-gates.json';
import { describe, expect, it } from 'vitest';

import { modernizationCompleteSchema, modernizationGatesSchema } from './modernization-gates';

// As duas respostas vêm do motor de verdade (teste de protocolo no motor, com a paridade lida e os cenários observados).
describe('contrato do motor · portões do plano de modernização (fixture)', () => {
  it('traz o vínculo de cada passo e os quatro portões do passo que entrega uma funcionalidade', () => {
    const { gates } = modernizationGatesSchema.parse(gatesFixture);

    expect(gates.pairId).toBe('pair-000000000001');
    expect(gates.steps.map((step) => [step.stepId, step.link, step.completable])).toEqual([
      ['S1', 'unlinked', false],
      ['S2', 'linked', true]
    ]);
    const [unlinked, linked] = gates.steps;
    expect(unlinked?.gates).toEqual([]);
    expect(unlinked?.blocked).toContain('não diz qual funcionalidade entrega');
    expect(linked?.capability).toMatchObject({ route: '/entrar', state: 'implemented', validation: 'validated' });
    expect(linked?.gates.map((gate) => `${gate.id}:${gate.status}`)).toEqual([
      'contract:passed',
      'behavior:passed',
      'checks:passed',
      'review:passed'
    ]);
    expect(linked?.blocked).toBeNull();
  });

  it('a conclusão volta no passo, que segue aprovado, e os portões dizem que ele já foi concluído', () => {
    const { modernization, gates } = modernizationCompleteSchema.parse(completeFixture);

    const state = modernization.steps.find((step) => step.stepId === 'S2');
    expect(state?.status).toBe('approved');
    expect(state?.completion).toMatchObject({ pairId: 'pair-000000000001', decisionId: 'dec-000000000003' });
    expect(modernization.plan?.pairId).toBe('pair-000000000001');
    expect(modernization.plan?.steps.map((step) => step.capability ?? null)).toEqual([
      null,
      'capability:entry_point:lib/app_router.dart#ep:page /entrar'
    ]);
    const linked = gates.steps.find((step) => step.stepId === 'S2');
    expect(linked?.completable).toBe(false);
    expect(linked?.blocked).toContain('já foi concluído');
  });

  it('não aceita portão fora do vocabulário, estado que não existe nem portão sem motivo', () => {
    type Loose = { gates: { steps: { gates: { id: string; status: string; reason: string }[] }[] } };
    const change = (edit: (gate: Loose['gates']['steps'][number]['gates'][number]) => void) => {
      const copy = structuredClone(gatesFixture) as Loose;
      edit(copy.gates.steps[1]!.gates[0]!);
      return modernizationGatesSchema.safeParse(copy).success;
    };

    expect(change((gate) => (gate.id = 'performance'))).toBe(false);
    expect(change((gate) => (gate.status = 'approved'))).toBe(false);
    expect(change((gate) => (gate.reason = ''))).toBe(false);
  });
});
