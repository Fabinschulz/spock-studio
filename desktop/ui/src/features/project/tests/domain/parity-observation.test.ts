import dataFixture from '@contracts/fixtures/golden/quality-assessment-data.json';
import listFixture from '@contracts/fixtures/golden/quality-assessment-list.json';
import scenariosFixture from '@contracts/fixtures/engineering/modernization-parity-scenarios.json';
import { describe, expect, it } from 'vitest';

import { NO_DATA_APPROVAL } from '@/features/quality-assessment';
import { assessmentListSchema, dataViewResultSchema, modernizationParityScenariosSchema } from '@/shared/schema';

import {
  EMPTY_DRAFT,
  OUTCOME,
  capabilityCheckText,
  citedCapability,
  hasOwnPath,
  noDataReason,
  observeBlockers,
  observeRequest,
  runnableAssessments,
  sameCommonSteps,
  scenarioPath,
  sideResult,
  totalsText,
  unconfirmedWrites,
  type ObserveDraft,
  type SideData
} from '../../domain/parity-observation';

const review = modernizationParityScenariosSchema.parse(scenariosFixture).scenarios!;
const [own, written, , unknown] = review.scenarios;
const withPlan = dataViewResultSchema.parse(dataFixture).data;
const planHash = withPlan.plan!.hash;

const NO_PLAN: SideData = { view: { ...withPlan, plan: null }, state: 'ready' };
const WITH_PLAN: SideData = { view: withPlan, state: 'ready' };
const noData = { legacy: NO_PLAN, modern: NO_PLAN };

const chosen: ObserveDraft = {
  ...EMPTY_DRAFT,
  assessments: { legacy: 'asm-000000000001', modern: 'asm-000000000002' },
  approvedHash: review.hash
};

describe('comportamento observado · o que a pessoa lê dos cenários', () => {
  it('separa o caminho de cada lado dos passos comuns, e os comuns são os mesmos nos dois', () => {
    expect(scenarioPath(own!, 'legacy').own.map((step) => step.kind)).toEqual(['open', 'click']);
    expect(scenarioPath(own!, 'modern').own.map((step) => step.kind)).toEqual(['open']);
    expect(scenarioPath(own!, 'legacy').common).toEqual(scenarioPath(own!, 'modern').common);
    expect(sameCommonSteps(own!)).toBe(true);
    expect(hasOwnPath(own!)).toBe(true);
    expect(hasOwnPath(written!)).toBe(false);
  });

  it('a funcionalidade que a leitura não conhece aparece pelo id que o cenário cita', () => {
    expect(citedCapability(own!.legacyCapability, own!.legacyCapabilityId)).toBe('/entrar');
    expect(citedCapability(unknown!.legacyCapability, unknown!.legacyCapabilityId)).toBe(unknown!.legacyCapabilityId);
  });

  it('diz quando os pares não foram conferidos, e cala quando foram ou quando o arquivo foi recusado', () => {
    expect(capabilityCheckText(review)).toBeNull();
    expect(capabilityCheckText({ ...review, capabilities: 'partial' })).toMatch(/veio cortada/);
    expect(capabilityCheckText({ ...review, capabilities: 'not_checked' })).toMatch(/não foram conferidos/);
    expect(capabilityCheckText({ ...review, valid: false, capabilities: 'not_checked' })).toBeNull();
  });
});

describe('comportamento observado · o pedido de execução', () => {
  it('só entram na escolha as avaliações abertas com o ambiente conferido', () => {
    const [open] = assessmentListSchema.parse(listFixture).assessments;
    const all = [
      open!,
      { ...open!, id: 'asm-2', state: 'cancelled' },
      { ...open!, id: 'asm-3', environment: 'pending' }
    ];

    expect(runnableAssessments(all).map((item) => item.id)).toEqual([open!.id]);
  });

  it('lista o que falta, um por lado, e nada falta quando tudo foi escolhido e aprovado', () => {
    const idle: SideData = { view: null, state: 'idle' };

    expect(observeBlockers(review, EMPTY_DRAFT, { legacy: idle, modern: idle }, false)).toEqual([
      'Escolha a avaliação do sistema do legado.',
      'Escolha a avaliação do sistema do moderno.',
      'Marque que leu e aprova os cenários.'
    ]);
    expect(observeBlockers(review, chosen, noData, false)).toEqual([]);
    expect(observeBlockers(review, chosen, noData, true)).toEqual([
      'Há uma observação em andamento: espere as duas execuções terminarem.'
    ]);
  });

  it('o plano de dados de um lado pede a aprovação daquele lado, e a de um não vale para o outro', () => {
    const data = { legacy: NO_PLAN, modern: WITH_PLAN };

    expect(observeBlockers(review, chosen, data, false)).toEqual(['Aprove o plano de dados de teste do moderno.']);
    const approved: ObserveDraft = {
      ...chosen,
      data: { legacy: NO_DATA_APPROVAL, modern: { approvedHash: planHash, acceptShared: false } }
    };
    expect(observeBlockers(review, approved, data, false)).toEqual([]);
    expect(observeRequest(review, approved, data)).toMatchObject({
      legacyData: null,
      modernData: { planHash, acceptShared: false }
    });
  });

  it('a aprovação vale para a impressão lida: com outro arquivo ela deixa de valer', () => {
    const changed = { ...review, hash: 'b'.repeat(64) };

    expect(observeBlockers(changed, chosen, noData, false)).toEqual(['Marque que leu e aprova os cenários.']);
    expect(observeBlockers({ ...review, valid: false, hash: null }, chosen, noData, false)).toEqual([
      'Os cenários gravados não passam na conferência.'
    ]);
  });

  it('dados que ainda não chegaram ou que falharam seguram o pedido', () => {
    const loading: SideData = { view: null, state: 'loading' };
    const failed: SideData = { view: null, state: 'failed' };

    expect(observeBlockers(review, chosen, { legacy: loading, modern: failed }, false)).toEqual([
      'Lendo os dados de teste do legado.',
      'Não foi possível ler os dados de teste do moderno. Escolha a avaliação de novo.'
    ]);
  });

  it('o pedido leva a impressão, as duas avaliações e só os cenários com escrita que foram confirmados', () => {
    const draft = { ...chosen, confirmed: ['cliente-novo', 'entrar'] };

    expect(observeRequest(review, draft, noData)).toEqual({
      scenariosHash: review.hash,
      legacyAssessmentId: 'asm-000000000001',
      modernAssessmentId: 'asm-000000000002',
      confirmedScenarios: ['cliente-novo'],
      legacyData: null,
      modernData: null
    });
    expect(observeRequest(review, EMPTY_DRAFT, noData)).toBeNull();
    expect(unconfirmedWrites(review, [])).toBe(1);
    expect(unconfirmedWrites(review, ['cliente-novo'])).toBe(0);
  });
});

describe('comportamento observado · o desfecho', () => {
  it('Sem dado é neutro e o motivo diz o que faltou', () => {
    expect(OUTCOME.no_data).toMatchObject({ label: 'Sem dado', tone: 'neutral' });
    expect(OUTCOME.agree.tone).toBe('success');
    expect(OUTCOME.diverge.tone).toBe('danger');
    expect(noDataReason('both_failed')).toMatch(/Falhou nos dois lados/);
    expect(noDataReason('modern_not_observed')).toBe('Não rodou até o fim no moderno.');
    expect(noDataReason(null)).toBe('');
  });

  it('o lado em andamento e o lado sem resultado têm nome próprio, sem virar reprovação', () => {
    expect(sideResult({ state: 'running', code: null })).toEqual({ label: 'Executando', tone: 'info' });
    expect(sideResult({ state: 'missing', code: 'execution_missing' })).toEqual({
      label: 'Sem execução',
      tone: 'neutral'
    });
    expect(sideResult({ state: 'missing', code: null })).toEqual({ label: 'Sem dado', tone: 'neutral' });
    expect(sideResult({ state: 'passed', code: null })).toEqual({ label: 'Passou', tone: 'success' });
    expect(sideResult({ state: 'not_run', code: null }).tone).toBe('neutral');
  });

  it('o total é contagem, nunca proporção', () => {
    expect(totalsText({ agree: 1, diverge: 2, noData: 0 })).toBe('1 cenário concorda, 2 divergem, 0 sem dado');
    expect(totalsText({ agree: 2, diverge: 1, noData: 3 })).toBe('2 cenários concordam, 1 diverge, 3 sem dado');
  });
});
