import assessmentFixture from '@contracts/fixtures/golden/quality-assessment.json';
import executionFixture from '@contracts/fixtures/golden/quality-assessment-execution.json';
import listFixture from '@contracts/fixtures/golden/quality-assessment-list.json';
import mapFixture from '@contracts/fixtures/golden/quality-assessment-map.json';
import proposalRejectedFixture from '@contracts/fixtures/golden/quality-assessment-plan-proposal-rejected.json';
import proposalFixture from '@contracts/fixtures/golden/quality-assessment-plan-proposal.json';
import planRejectedFixture from '@contracts/fixtures/golden/quality-assessment-plan-rejected.json';
import planFixture from '@contracts/fixtures/golden/quality-assessment-plan.json';
import { describe, expect, it } from 'vitest';

import {
  assessmentListSchema,
  assessmentViewSchema,
  executionResultSchema,
  planProposalResultSchema,
  planSubmissionSchema,
  surfaceMapResultSchema
} from './quality-assessment';

// As respostas vêm do motor de verdade (teste de contrato no motor): o desenho da tela não é escrito à mão.
describe('contrato do motor · avaliação do sistema (fixtures golden)', () => {
  it('a avaliação traz o ambiente, a conferência, as etapas e só o estado das credenciais', () => {
    const view = assessmentViewSchema.parse(assessmentFixture);
    expect(view.assessment.check.authenticationHint).toBe('login_redirect');
    expect(view.assessment.stages.map((stage) => stage.name)).toContain('planning');
    expect(view.credentials).toEqual({ provided: true, expiresAt: expect.any(String) });
    expect(Object.keys(view.credentials).sort()).toEqual(['expiresAt', 'provided']);
  });

  it('a lista traz o resumo de cada avaliação', () => {
    expect(assessmentListSchema.parse(listFixture).assessments[0]).toMatchObject({
      kind: 'local',
      environment: 'done'
    });
  });

  it('o mapa guarda a origem de cada item e o cruzamento entre o código e a aplicação aberta', () => {
    const { map } = surfaceMapResultSchema.parse(mapFixture);
    expect(map?.items.map((item) => item.origin)).toEqual(expect.arrayContaining(['code', 'observed']));
    expect(map?.items.find((item) => item.kind === 'broken_link')?.from).toBe('/');
    expect(map?.comparison?.confirmed).toEqual(['/', '/pedidos']);
    expect(map?.observation).toMatchObject({ truncated: false, maxPages: 25 });
    expect(surfaceMapResultSchema.parse({ map: null }).map).toBeNull();
  });

  it('o plano aceito traz a impressão e os cenários; o recusado traz todos os problemas', () => {
    const accepted = planSubmissionSchema.parse(planFixture);
    expect(accepted.plan?.hash).toMatch(/^[0-9a-f]{64}$/);
    expect(accepted.plan?.plan.scenarios[0]?.steps.map((step) => step.kind)).toEqual(['open', 'wait_visible']);
    const rejected = planSubmissionSchema.parse(planRejectedFixture);
    expect(rejected).toMatchObject({ accepted: false, plan: null });
    expect(rejected.problems[0]).toMatchObject({ code: 'PLAN_EMPTY', where: 'scenarios' });
  });

  it('o plano que o agente gravou volta conferido: o aceito traz a impressão, o recusado traz os problemas e nenhum plano', () => {
    const valid = planProposalResultSchema.parse(proposalFixture).proposal;
    expect(valid).toMatchObject({ valid: true, path: '.spock/assessment-plan.json', problems: [] });
    expect(valid?.hash).toMatch(/^[0-9a-f]{64}$/);
    const invalid = planProposalResultSchema.parse(proposalRejectedFixture).proposal;
    expect(invalid).toMatchObject({ valid: false, plan: null, hash: null });
    expect(invalid?.problems[0]).toMatchObject({ code: 'SCENARIO_WITHOUT_EXPECTATION', where: 'scenarios[0]' });
    expect(planProposalResultSchema.parse({ proposal: null }).proposal).toBeNull();
  });

  it('a execução diz o estado de cada cenário e passo, e um passo feito não leva código de erro', () => {
    const { execution } = executionResultSchema.parse(executionFixture);
    expect(execution?.totals.passed).toBe(1);
    expect(execution?.scenarios[0]?.steps.every((step) => step.code === null)).toBe(true);
    expect(execution?.scenarios[0]?.evidence[0]?.sha256).toMatch(/^[0-9a-f]{64}$/);
  });

  it('recusa um formato inesperado em vez de aceitar em silêncio', () => {
    expect(assessmentViewSchema.safeParse({ assessment: {}, credentials: { provided: true } }).success).toBe(false);
  });
});
