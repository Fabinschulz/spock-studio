import usageFixture from '@contracts/fixtures/runs/run-usage.json';
import { describe, expect, it } from 'vitest';

import { runUsageSchema } from '@/shared/schema';

import { sharedRunsNote, unrecordedNote } from '../../domain/usage-notes';

const usage = runUsageSchema.parse(usageFixture);

describe('avisos do uso de modelos', () => {
  it('avisa das execuções antigas que não registraram o modelo, no singular e no plural, e some sem nenhuma', () => {
    expect(unrecordedNote({ ...usage.totals, runsWithoutBreakdown: 0 })).toBeNull();
    expect(unrecordedNote({ ...usage.totals, runsWithoutBreakdown: 1 })).toMatch(
      /^1 execução antiga não registrou o modelo/
    );
    expect(unrecordedNote({ ...usage.totals, runsWithoutBreakdown: 3 })).toMatch(
      /^3 execuções antigas não registraram o modelo/
    );
  });

  it('explica em uma frase por que a soma dos projetos pode passar do total, só quando há pergunta ao portfólio', () => {
    expect(sharedRunsNote(usage.byProject)).toMatch(/a soma dos projetos pode passar do total/);
    expect(sharedRunsNote(usage.byProject.map((project) => ({ ...project, sharedRuns: 0 })))).toBeNull();
    expect(sharedRunsNote([])).toBeNull();
  });

  it('com um projeto só, a frase não fala em soma de projetos', () => {
    const note = sharedRunsNote([usage.byProject[0]!]);

    expect(note).toMatch(/cobrem vários projetos/);
    expect(note).not.toMatch(/soma/);
  });
});
