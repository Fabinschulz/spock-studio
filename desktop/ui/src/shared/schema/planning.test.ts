import adjustFixture from '@contracts/fixtures/golden/planning-adjust.json';
import analyzeFixture from '@contracts/fixtures/golden/planning-analyze.json';
import approveFixture from '@contracts/fixtures/golden/planning-approve.json';
import versionsFixture from '@contracts/fixtures/golden/planning-versions.json';
import { describe, expect, it } from 'vitest';
import { planningOutcomeResultSchema, planningPlanResultSchema, planningVersionsResultSchema } from './planning';

// As fixtures são o que o motor respondeu de verdade (git e arquivos reais, índice ausente), geradas por PlanningContractTests.
describe('contrato do planejamento multi-tarefa (fixtures do motor)', () => {
  it('o plano analisado traz classificação, evidência, fases e cronograma', () => {
    const { plan, created } = planningOutcomeResultSchema.parse(analyzeFixture);

    expect(created).toBe(true);
    expect(plan).toMatchObject({ version: 1, parentVersion: null, status: 'proposed' });
    const byKey = Object.fromEntries(plan.content.items.map((item) => [item.key, item]));
    expect(byKey['ABC-1']?.classification).toBe('independent');
    expect(byKey['ABC-3']).toMatchObject({ classification: 'dependent', dependsOn: ['ABC-1'] });
    expect(byKey['ABC-2']).toMatchObject({ classification: 'conflicting', conflictsWith: ['ABC-5'] });
    expect(byKey['ABC-4']?.classification).toBe('blocked');
    expect(byKey['ABC-4']?.blockers.length).toBeGreaterThan(0);
    expect(plan.content.blocked).toEqual(['ABC-4']);
  });

  it('toda aresta e todo bloqueio carregam a evidência e dizem se é fato ou palpite', () => {
    const { plan } = planningOutcomeResultSchema.parse(analyzeFixture);

    expect(plan.content.edges.length).toBeGreaterThan(0);
    for (const edge of plan.content.edges) {
      expect(edge.evidence.length).toBeGreaterThan(0);
      for (const evidence of edge.evidence) expect(['declared', 'observed', 'inferred']).toContain(evidence.basis);
    }
  });

  it('as fases vêm do conteúdo e o cronograma explica cada decisão de paralelismo', () => {
    const { plan } = planningOutcomeResultSchema.parse(analyzeFixture);

    expect(plan.content.phases.map((phase) => phase.items)).toEqual([['ABC-1', 'ABC-2', 'ABC-5'], ['ABC-3']]);
    expect(plan.content.schedule.isolation.available).toBe(true);
    for (const step of plan.content.schedule.steps) expect(step.reason.length).toBeGreaterThan(0);
    expect(plan.content.schedule.steps.some((step) => step.mode === 'parallel')).toBe(true);
    expect(plan.content.estimate.status).toBe('not_estimated');
    expect(plan.content.code.indexed).toBe(false);
  });

  it('ajustar a seleção devolve a versão 2 ligada à 1', () => {
    const { plan } = planningOutcomeResultSchema.parse(adjustFixture);

    expect(plan).toMatchObject({ version: 2, parentVersion: 1, status: 'proposed' });
    expect(plan.content.selection).not.toContain('ABC-4');
  });

  it('o histórico lista a versão anterior como substituída, preservada', () => {
    const { versions } = planningVersionsResultSchema.parse(versionsFixture);

    expect(versions.map((version) => version.status)).toEqual(['superseded', 'proposed']);
    expect(versions[0]).toMatchObject({ supersededBy: 2 });
  });

  it('a aprovação fica ligada ao hash do conteúdo', () => {
    const { plan } = planningPlanResultSchema.parse(approveFixture);

    expect(plan.status).toBe('approved');
    expect(plan.approvedHash).toBe(plan.contentHash);
    expect(plan.approvedAt).not.toBeNull();
  });
});
