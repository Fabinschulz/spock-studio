import runListVerdict from '@contracts/fixtures/runs/run-list-verdict.json';
import { describe, expect, it } from 'vitest';

import { runListSchema, type RunItem } from '@/shared/schema';

import { describeVerdict, NO_VERDICT_LABEL, NOT_APPLICABLE_LABEL } from '../../domain/run-verdict';

const withVerdict = (verdict: RunItem['verdict']) => ({ verdict });

describe('describeVerdict', () => {
  it('diz sempre a fonte: nunca um chip só "Aprovada"', () => {
    const view = describeVerdict(withVerdict({ source: 'code_review', status: 'approved' }));
    expect(view).toMatchObject({
      sourceLabel: 'Revisão de código',
      label: 'Aprovada',
      tone: 'success',
      hasVerdict: true
    });
    expect(view?.text).toBe('Revisão de código: Aprovada');
    expect(describeVerdict(withVerdict({ source: 'judge', status: 'passed' }))?.text).toBe(
      'Avaliação por modelo: Atingiu o mínimo'
    );
  });

  it('o juiz abaixo do mínimo é aviso, não falha, e que não rodou não conta como veredito', () => {
    expect(describeVerdict(withVerdict({ source: 'judge', status: 'below_minimum' }))).toMatchObject({
      label: 'Abaixo do mínimo',
      tone: 'warning',
      hasVerdict: true
    });
    expect(describeVerdict(withVerdict({ source: 'judge', status: 'not_run' }))).toMatchObject({
      label: 'Não rodou',
      tone: 'neutral',
      hasVerdict: false
    });
  });

  it('a revisão reprovada, com ressalvas e inconclusiva têm tons próprios', () => {
    const tone = (status: string) => describeVerdict(withVerdict({ source: 'code_review', status }))?.tone;
    expect(tone('rejected')).toBe('danger');
    expect(tone('approved_with_warnings')).toBe('warning');
    expect(tone('inconclusive')).toBe('neutral');
  });

  it('"sem veredito" e "não se aplica" são coisas diferentes, com textos diferentes', () => {
    const none = describeVerdict(withVerdict({ source: 'code_review', status: 'none' }));
    const notApplicable = describeVerdict(withVerdict(null));
    expect(none).toMatchObject({ label: NO_VERDICT_LABEL, text: 'Revisão de código: Sem veredito', hasVerdict: false });
    expect(notApplicable).toMatchObject({ label: NOT_APPLICABLE_LABEL, text: NOT_APPLICABLE_LABEL, source: null });
    expect(none?.help).not.toBe(notApplicable?.help);
  });

  it('motor sem o campo não ganha chip: sem dado não vira "não se aplica"', () => {
    expect(describeVerdict({})).toBeNull();
  });

  it('um valor novo do motor aparece como veio, sem derrubar a linha', () => {
    expect(describeVerdict(withVerdict({ source: 'novo', status: 'estranho' }))).toMatchObject({
      sourceLabel: 'novo',
      label: 'estranho',
      tone: 'neutral'
    });
  });

  it('a ajuda de cada fonte diz o que o veredito vale', () => {
    expect(describeVerdict(withVerdict({ source: 'code_review', status: 'approved' }))?.help).toContain(
      'ao fim da execução'
    );
    expect(describeVerdict(withVerdict({ source: 'judge', status: 'passed' }))?.help).toContain(
      'não decide o resultado'
    );
  });

  it('o id da revisão vem junto, mas a linha vale mesmo sem ele (revisão podada)', () => {
    expect(
      describeVerdict(withVerdict({ source: 'code_review', status: 'approved', reviewId: 'rv-1' }))?.reviewId
    ).toBe('rv-1');
    expect(describeVerdict(withVerdict({ source: 'code_review', status: 'approved' }))?.reviewId).toBeNull();
  });

  it('lê a fixture do motor: uma execução de cada fonte e um tipo sem veredito', () => {
    const runs = runListSchema.parse(runListVerdict).runs;
    const byId = Object.fromEntries(runs.map((run) => [run.runId, describeVerdict(run)?.text]));
    expect(byId).toEqual({
      'run-1': 'Revisão de código: Aprovada com ressalvas',
      'run-2': 'Avaliação por modelo: Atingiu o mínimo',
      'run-3': 'Avaliação por modelo: Não rodou',
      'run-4': 'Revisão de código: Sem veredito',
      'run-5': NOT_APPLICABLE_LABEL
    });
  });
});
