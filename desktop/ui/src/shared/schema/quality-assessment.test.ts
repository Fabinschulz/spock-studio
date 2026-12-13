import assessmentFixture from '@contracts/fixtures/golden/quality-assessment.json';
import executionFixture from '@contracts/fixtures/golden/quality-assessment-execution.json';
import evidenceImageFixture from '@contracts/fixtures/golden/quality-assessment-evidence-image.json';
import commentSetFixture from '@contracts/fixtures/golden/quality-evidence-comment-set.json';
import packageExportFixture from '@contracts/fixtures/golden/quality-package-export.json';
import packagePreviewFixture from '@contracts/fixtures/golden/quality-package-preview.json';
import frameFixture from '@contracts/fixtures/golden/quality-assessment-frame.json';
import historyCoverageFixture from '@contracts/fixtures/golden/quality-assessment-history-coverage.json';
import historyFixture from '@contracts/fixtures/golden/quality-assessment-history.json';
import listFixture from '@contracts/fixtures/golden/quality-assessment-list.json';
import mapFixture from '@contracts/fixtures/golden/quality-assessment-map.json';
import proposalRejectedFixture from '@contracts/fixtures/golden/quality-assessment-plan-proposal-rejected.json';
import proposalFixture from '@contracts/fixtures/golden/quality-assessment-plan-proposal.json';
import planRejectedFixture from '@contracts/fixtures/golden/quality-assessment-plan-rejected.json';
import planGetFixture from '@contracts/fixtures/golden/quality-assessment-plan-get.json';
import planFixture from '@contracts/fixtures/golden/quality-assessment-plan.json';
import regressionFixture from '@contracts/fixtures/golden/quality-assessment-regression.json';
import reportFixture from '@contracts/fixtures/golden/quality-assessment-report.json';
import { describe, expect, it } from 'vitest';

import {
  assessmentListSchema,
  assessmentViewSchema,
  planResultSchema,
  regressionResultSchema,
  executionResultSchema,
  evidenceCommentSetResultSchema,
  evidenceImageSchema,
  frameResultSchema,
  historyResultSchema,
  packageExportResultSchema,
  packagePreviewResultSchema,
  planProposalResultSchema,
  planSubmissionSchema,
  reportResultSchema,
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

  it('o quadro ao vivo traz a imagem em base64 e de que passo ela é; sem quadro, nulo', () => {
    const { frame } = frameResultSchema.parse(frameFixture);
    expect(frame).toMatchObject({ mime: 'image/jpeg', scenarioId: 'home', stepIndex: 2 });
    expect(frame?.seq).toBeGreaterThan(0);
    expect(frameResultSchema.parse({ frame: null }).frame).toBeNull();
  });

  it('a imagem de evidência traz o PNG em base64 com a impressão que o resultado registrou', () => {
    const image = evidenceImageSchema.parse(evidenceImageFixture);
    expect(image).toMatchObject({ mime: 'image/png' });
    expect(image.sha256).toMatch(/^[0-9a-f]{64}$/);
  });

  it('o comentário gravado volta com a lista da execução e o aviso de segredo coberto', () => {
    const set = evidenceCommentSetResultSchema.parse(commentSetFixture);
    expect(set.redacted).toBe(false);
    expect(set.comments[0]).toMatchObject({ scenarioId: 'home', stepIndex: 1 });
  });

  it('o pacote diz o que leva e, depois de gravado, onde ficou e com que impressão', () => {
    const preview = packagePreviewResultSchema.parse(packagePreviewFixture).package;
    expect(preview).toMatchObject({ nonLocal: false, environmentKind: 'local' });
    expect(preview.images).toBeGreaterThan(0);
    const made = packageExportResultSchema.parse(packageExportFixture).package;
    expect(made.fileName).toMatch(/^spock-avaliacao-asm-[0-9a-f]+-\d{8}-\d{4}\.zip$/);
    expect(made.sha256).toMatch(/^[0-9a-f]{64}$/);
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

  it('a leitura do plano traz as versões aprovadas, e um motor sem elas vale como nenhuma', () => {
    const read = planResultSchema.parse(planGetFixture);
    expect(read.versions[0]).toMatchObject({ number: 1, changes: null });
    expect(read.versions[0]?.scenarios[0]?.hash).toMatch(/^[0-9a-f]{12}$/);
    expect(planResultSchema.parse({ plan: null }).versions).toEqual([]);
  });

  it('um plano escrito antes dos campos do cenário segue lendo, e os campos novos são lidos quando existem', () => {
    const old = planResultSchema.parse(planGetFixture).plan?.plan.scenarios[0];
    expect(old).toBeDefined();
    expect(old).not.toHaveProperty('criticality');

    const scenario = { ...old, criticality: 'critical', acceptance: ['Mostra o título'], origin: 'tela /a' };
    const read = planResultSchema.parse({
      plan: { ...planGetFixture.plan, plan: { ...planGetFixture.plan.plan, scenarios: [scenario] } }
    });
    expect(read.plan?.plan.scenarios[0]).toMatchObject({
      criticality: 'critical',
      acceptance: ['Mostra o título'],
      origin: 'tela /a'
    });
  });

  it('a regressão traz o impacto com natureza, confiança e fonte, e um motor sem ele vale como lista vazia', () => {
    const { regression } = regressionResultSchema.parse(regressionFixture);
    expect(regression.impact[0]).toMatchObject({ nature: 'fact', confidence: 'high', scenarioIds: ['pedidos'] });
    expect(regression.unknown).toEqual([]);
    const legacy = { ...regressionFixture.regression, impact: undefined, unknown: undefined };
    expect(regressionResultSchema.parse({ regression: legacy }).regression.impact).toEqual([]);
  });

  it('a execução diz o estado de cada cenário e passo, e um passo feito não leva código de erro', () => {
    const { execution } = executionResultSchema.parse(executionFixture);
    expect(execution?.totals.passed).toBe(1);
    expect(execution?.scenarios[0]?.steps.every((step) => step.code === null)).toBe(true);
    expect(execution?.scenarios[0]?.evidence[0]?.sha256).toMatch(/^[0-9a-f]{64}$/);
  });

  it('o relatório vem em Markdown, sem a senha, com a execução e o plano a que se refere', () => {
    const { report } = reportResultSchema.parse(reportFixture);
    expect(report?.markdown.startsWith('# Relatório da avaliação do sistema')).toBe(true);
    expect(report?.planHash).toMatch(/^[0-9a-f]{64}$/);
    expect(reportResultSchema.parse({ report: null }).report).toBeNull();
  });

  it('o histórico traz as contagens e o resultado da última execução de cada avaliação', () => {
    const { history } = historyResultSchema.parse(historyFixture);
    expect(history.counts).toMatchObject({ assessments: 1, executed: 1, scenarios: { passed: 1, failed: 0 } });
    expect(history.items[0]).toMatchObject({ executionState: 'finished', hasReport: true });
  });

  it('o histórico traz veredito, taxa e a série de tendência; sem cobertura a cobertura é nula', () => {
    const { history } = historyResultSchema.parse(historyFixture);
    expect(history.coverage).toBeNull();
    expect(history.trendMinimum).toBe(10);
    expect(history.items[0]).toMatchObject({ verdict: expect.any(String) });
    expect(history.trend).toHaveLength(history.counts.executed);
  });

  it('a cobertura traz a data do mapa e os três sinais de risco por item, sem nota', () => {
    const { history } = historyResultSchema.parse(historyCoverageFixture);
    const coverage = history.coverage;
    expect(coverage?.mapScannedAt).toMatch(/^\d{4}-\d{2}-\d{2}T/);
    expect(coverage?.summary).toMatchObject({ total: 5, covered: 2, pages: 4, endpoints: 1 });
    expect(Object.keys(coverage?.items[0] ?? {}).sort()).toEqual(
      ['changes', 'covered', 'hasScenario', 'item', 'lastResult', 'scenarioIds'].sort()
    );
  });

  it('um histórico de um motor sem a fase 7 ainda é aceito, com a cobertura nula e a série vazia', () => {
    const { history } = historyResultSchema.parse({
      history: { counts: historyFixture.history.counts, items: [] }
    });
    expect(history).toMatchObject({ trend: [], trendMinimum: 10, coverage: null });
  });

  it('recusa um formato inesperado em vez de aceitar em silêncio', () => {
    expect(assessmentViewSchema.safeParse({ assessment: {}, credentials: { provided: true } }).success).toBe(false);
  });
});
