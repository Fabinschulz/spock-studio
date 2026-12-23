import evaluationFixture from '@contracts/fixtures/golden/quality-delivery-evaluation.json';
import { describe, expect, it } from 'vitest';

import { deliveryEvaluationResultSchema, type DeliveryEvaluation } from '@/shared/schema';
import type { PipelineTask } from '@/shared/schema/pipeline';
import { baseIterations, baseReadiness, baseTask, withArtifacts, withSteps } from '@/test/cycle-engine';

import { deriveCycle } from '../../domain/cycle-stages';
import {
  contextDeliveryIdOf,
  deriveDeliveryResult,
  hasResult,
  reviewIdOf,
  type DeliveryResultInput
} from '../../domain/delivery-result';
import type { Indicator, Reading, ResultSection, SectionId } from '../../domain/delivery-result-types';

const { evaluation: golden } = deliveryEvaluationResultSchema.parse(evaluationFixture);

const ready = (value: DeliveryEvaluation): Reading<DeliveryEvaluation> => ({ state: 'ready', value });
const absent: Reading<never> = { state: 'absent' };

type ArtifactPatch = Parameters<typeof withArtifacts>[1][number];
const artifact = (kind: string, basis: 'observed' | 'declared', facts: Record<string, string>, stepId = 'x') =>
  ({ kind, basis, facts, stepId, superseded: false }) satisfies ArtifactPatch;

function derive(task: PipelineTask, overrides: Partial<DeliveryResultInput> = {}) {
  const stages = deriveCycle({ task, readiness: baseReadiness, iterations: baseIterations });
  return deriveDeliveryResult({
    task,
    stages,
    evaluation: absent,
    context: { state: 'absent' },
    ...overrides
  });
}

const sectionOf = (model: ReturnType<typeof derive>, id: SectionId): ResultSection =>
  model.sections.find((item) => item.id === id)!;
const indicatorOf = (model: ReturnType<typeof derive>, section: SectionId, id: string): Indicator =>
  sectionOf(model, section).indicators.find((item) => item.id === id)!;

/** O retrato do motor dispensa juízes e evals; para dizer "não executado" eles precisam ser exigidos. */
const requiring = (task: PipelineTask, ...ids: string[]) =>
  withSteps(
    task,
    Object.fromEntries(ids.map((id) => [id, { applicability: 'required' as const, state: 'pending' as const }]))
  );

const everythingObserved: PipelineTask = withArtifacts(baseTask, [
  artifact('change_set', 'observed', { committed: '3', uncommitted: '1', head: 'abc' }),
  artifact('impact_map', 'observed', { targets: '2', dependents: '4', tests: '1' }),
  artifact('review_report', 'observed', { verdict: 'approved', findings: '0' }),
  artifact('test_report', 'observed', { result: 'passed', runs: '2', failed: '0' }),
  artifact('judge_verdict', 'observed', { verdict: 'approved', ran: '3', not_run: '1', model: '0' }),
  artifact('eval_report', 'observed', { result: 'passed', scope: 'project', passed: '4', failed: '0', not_run: '0' }),
  artifact('context_package', 'observed', { role: 'implementer', sources: '6', omitted: '2' }),
  artifact('knowledge_refs', 'observed', { knowledge: '2', decisions: '1' }),
  artifact('pull_request', 'observed', { state: 'open', draft: 'false' })
]);
const withPullRequest: PipelineTask = {
  ...everythingObserved,
  branch: 'feat/abc-1-frete',
  pullRequest: { number: 12, url: 'https://github.com/org/repo/pull/12' }
};

const observedTests: DeliveryEvaluation = {
  ...golden,
  indicators: {
    ...golden.indicators,
    tests: {
      ...golden.indicators.tests,
      execution: 'passed',
      runs: [
        { id: 'r1', kind: 'test', state: 'passed' },
        { id: 'r2', kind: 'test', state: 'passed' }
      ]
    }
  }
};

describe('hasResult', () => {
  it('sem mudança, avaliação nem pull request, o painel não aparece', () => {
    expect(hasResult(baseTask)).toBe(false);
  });

  it.each(['change_set', 'test_report', 'review_report', 'judge_verdict', 'eval_report', 'pull_request'])(
    'aparece quando o ciclo já tem %s',
    (kind) => {
      expect(hasResult(withArtifacts(baseTask, [artifact(kind, 'observed', {})]))).toBe(true);
    }
  );

  it('um artefato substituído não conta', () => {
    const task = withArtifacts(baseTask, [{ ...artifact('change_set', 'observed', {}), superseded: true }]);
    expect(hasResult(task)).toBe(false);
  });

  it('aparece quando há PR ligado ou a tarefa terminou', () => {
    expect(hasResult({ ...baseTask, pullRequest: { number: 3, url: null } })).toBe(true);
    expect(hasResult({ ...baseTask, status: 'done' })).toBe(true);
  });

  it('as referências de leitura vêm dos artefatos vigentes', () => {
    const task = withArtifacts(baseTask, [
      artifact('review_report', 'observed', {}),
      artifact('context_package', 'observed', {})
    ]);
    expect(reviewIdOf(task)).toBe('ref-0');
    expect(contextDeliveryIdOf(task)).toBe('ref-1');
    expect(reviewIdOf(baseTask)).toBeNull();
  });
});

describe('deriveDeliveryResult · tudo observado', () => {
  const model = derive(withPullRequest, { evaluation: ready(observedTests) });

  it('as seções saem separadas e sem nota única', () => {
    expect(model.sections.map((item) => item.id)).toEqual([
      'changes',
      'progress',
      'coverage',
      'quality',
      'intelligence',
      'confidence',
      'risks',
      'pullRequest'
    ]);
    // Os textos de gate vêm do motor (ex.: "cobertura 50%" de um critério); o painel em si nunca soma nem inventa percentual.
    const text = JSON.stringify([model.summary, model.sections.flatMap((item) => item.indicators)]);
    expect(text).not.toMatch(/\d\s?%/);
    // "Garantia" só aparece para dizer o que a leitura NÃO garante.
    for (const mention of text.matchAll(/.{0,50}garant\w*/gi)) expect(mention[0]).toMatch(/não|nenhum/i);
  });

  it('testes observados mostram executados e aprovados, com selo "observed"', () => {
    const tests = indicatorOf(model, 'quality', 'tests');
    expect(tests).toMatchObject({ origin: 'observed', value: '2 de 2 execuções passaram', tone: 'success' });
  });

  it('a mudança e o impacto trazem só as contagens do artefato', () => {
    expect(indicatorOf(model, 'changes', 'change-set')).toMatchObject({
      origin: 'observed',
      value: '3 arquivos em commits · 1 ainda sem commit'
    });
    expect(indicatorOf(model, 'changes', 'impact').value).toBe(
      '2 arquivos analisados · 4 dependentes · 1 teste relacionado'
    );
    expect(indicatorOf(model, 'changes', 'change-set').help).toMatch(/só contagens/);
  });

  it('cobertura, plano e confiança saem da avaliação, cada um com o limite na dica', () => {
    expect(indicatorOf(model, 'coverage', 'criteria')).toMatchObject({
      origin: 'observed',
      value: '1 de 2 critérios',
      tone: 'warning'
    });
    expect(indicatorOf(model, 'coverage', 'criteria').help).toMatch(/Limite:/);
    expect(indicatorOf(model, 'progress', 'plan').value).toBe('1 de 2 passos do plano');
    expect(indicatorOf(model, 'confidence', 'confidence').value).toBe('Confiança alta');
    expect(indicatorOf(model, 'confidence', 'confidence').help).toMatch(/não é a chance de a entrega estar certa/);
  });

  it('a lista de critérios separa pendentes e atendidos', () => {
    const lists = sectionOf(model, 'coverage').lists;
    expect(lists.find((list) => list.id === 'criteria-pending')!.items).toHaveLength(1);
    expect(lists.find((list) => list.id === 'criteria-met')!.items[0]).toMatch(/CalculaFrete/);
  });

  it('os gates DG-001..DG-007 aparecem um a um e o resumo conta cada estado', () => {
    const gates = indicatorOf(model, 'confidence', 'gates');
    expect(gates.value).toBe('5 passaram · 2 sem insumo · 0 bloqueiam');
    const list = sectionOf(model, 'confidence').lists.find((item) => item.id === 'gates-list')!;
    expect(list.items.map((item) => item.slice(0, 6))).toEqual([
      'DG-001',
      'DG-002',
      'DG-003',
      'DG-004',
      'DG-005',
      'DG-006',
      'DG-007'
    ]);
  });

  it('o PR traz link, estado e branch de origem; o destino é "sem dado"', () => {
    const pr = sectionOf(model, 'pullRequest');
    expect(pr.link).toBe('https://github.com/org/repo/pull/12');
    expect(pr.indicators.find((item) => item.id === 'pr-state')).toMatchObject({
      label: 'Pull request #12',
      value: 'Aberto',
      origin: 'observed'
    });
    expect(pr.indicators.find((item) => item.id === 'pr-source')!.value).toBe('feat/abc-1-frete');
    expect(pr.indicators.find((item) => item.id === 'pr-target')).toMatchObject({
      origin: 'no_data',
      value: 'Sem dado'
    });
  });

  it('contexto, conhecimento e juízes dizem de onde vêm', () => {
    expect(indicatorOf(model, 'intelligence', 'context').value).toBe('6 fontes entregues · 2 de fora');
    expect(indicatorOf(model, 'intelligence', 'knowledge').value).toBe('2 itens aprovados · 1 decisão');
    expect(indicatorOf(model, 'intelligence', 'judges')).toMatchObject({
      origin: 'observed',
      value: 'Parecer final aprovado · 3 juízes rodaram, 1 não'
    });
  });

  it('os evals são do projeto, não da mudança', () => {
    const evals = indicatorOf(model, 'intelligence', 'evals');
    expect(evals.origin).toBe('observed');
    expect(evals.note).toMatch(/projeto, não da mudança/);
    expect(evals.help).toMatch(/do projeto, não da mudança/);
  });
});

describe('deriveDeliveryResult · só declarado pelo agente', () => {
  const task = withArtifacts(baseTask, [
    artifact('change_set', 'declared', { committed: '9', uncommitted: '0' }),
    artifact('test_report', 'declared', { result: 'passed', runs: '5', failed: '0' }),
    artifact('review_report', 'declared', { verdict: 'approved', findings: '0' }),
    artifact('judge_verdict', 'declared', { verdict: 'approved', ran: '2', not_run: '0', model: '0' }),
    artifact('pull_request', 'declared', { state: 'open' })
  ]);
  const model = derive({ ...task, pullRequest: { number: 7, url: null } });

  it('testes declarados não viram números nem verde, e dizem que não foram conferidos', () => {
    const tests = indicatorOf(model, 'quality', 'tests');
    expect(tests).toMatchObject({ origin: 'declared', value: 'Declarado: passaram', tone: 'neutral' });
    expect(tests.note).toBe('Declarado pelo agente, não conferido pelo Spock.');
    expect(tests.value).not.toMatch(/\d/);
  });

  it('nada declarado é pintado de verde', () => {
    const declared = model.sections.flatMap((item) => item.indicators).filter((item) => item.origin === 'declared');
    expect(declared.length).toBeGreaterThanOrEqual(5);
    for (const item of declared) {
      expect(item.tone).not.toBe('success');
      expect(item.note).toBe('Declarado pelo agente, não conferido pelo Spock.');
    }
  });

  it('um teste declarado como falho vira aviso, não veredito', () => {
    const failing = withArtifacts(baseTask, [artifact('test_report', 'declared', { result: 'failed' })]);
    const tests = indicatorOf(derive(failing), 'quality', 'tests');
    expect(tests).toMatchObject({ value: 'Declarado: falharam', tone: 'warning' });
  });

  it('o PR sem link mostra só o que o artefato disse', () => {
    const pr = sectionOf(model, 'pullRequest');
    expect(pr.link).toBeNull();
    expect(pr.indicators[0]).toMatchObject({ origin: 'declared', value: 'Aberto' });
  });
});

describe('deriveDeliveryResult · sem testes', () => {
  it('sem artefato nem execução observada, os testes ficam "Não executado"', () => {
    const task = withArtifacts(baseTask, [artifact('change_set', 'observed', { committed: '1', uncommitted: '0' })]);
    const tests = indicatorOf(derive(task, { evaluation: ready(golden) }), 'quality', 'tests');
    expect(tests).toMatchObject({ origin: 'not_run', value: 'Não executado', tone: 'warning' });
    expect(tests.note).toMatch(/não os roda/);
  });

  it('o passo de testes dispensado vira "Não se aplica", nunca "Não executado"', () => {
    const task = withSteps(withArtifacts(baseTask, [artifact('change_set', 'observed', {})]), {
      tests: { applicability: 'dismissed', applicabilityReason: 'Só documentação.' }
    });
    expect(indicatorOf(derive(task), 'quality', 'tests')).toMatchObject({
      origin: 'not_applicable',
      value: 'Não se aplica'
    });
  });

  it('build, análise estática e cobertura de código não existem no ciclo: "Sem dado", nunca verde', () => {
    const quality = sectionOf(derive(withPullRequest, { evaluation: ready(golden) }), 'quality');
    for (const id of ['build', 'static', 'code-coverage']) {
      const item = quality.indicators.find((entry) => entry.id === id)!;
      expect(item).toMatchObject({ origin: 'no_data', value: 'Sem dado', tone: 'warning' });
    }
  });

  it('arquivos com teste ao lado não são chamados de cobertura', () => {
    const pairing = indicatorOf(derive(withPullRequest, { evaluation: ready(golden) }), 'quality', 'pairing');
    expect(pairing.value).toBe('1 de 1');
    expect(pairing.help).toMatch(/não é cobertura de código/);
  });
});

describe('deriveDeliveryResult · sem juízes', () => {
  it('sem parecer, "Não executado"; com a avaliação mas sem pareceres, o mesmo', () => {
    const task = requiring(
      withArtifacts(baseTask, [artifact('review_report', 'observed', { verdict: 'approved' })]),
      'judges'
    );
    const judges = indicatorOf(derive(task, { evaluation: ready(golden) }), 'intelligence', 'judges');
    expect(judges).toMatchObject({ origin: 'not_run', value: 'Não executado' });
    expect(
      sectionOf(derive(task), 'intelligence').lists.find((list) => list.id === 'intelligence-gaps')!.items
    ).toEqual(expect.arrayContaining([expect.stringMatching(/^Juízes:/)]));
  });

  it('juiz de modelo no meio nunca vira verde e o rótulo diz que é subjetivo', () => {
    const task = withArtifacts(baseTask, [
      artifact('judge_verdict', 'observed', { verdict: 'approved', ran: '2', not_run: '0', model: '1' })
    ]);
    const judges = indicatorOf(derive(task), 'intelligence', 'judges');
    expect(judges.tone).toBe('neutral');
    expect(judges.note).toMatch(/subjetiva, não uma garantia/);
  });

  it('os pareceres da avaliação saem um a um', () => {
    const withOpinions: DeliveryEvaluation = {
      ...golden,
      opinions: [
        { judgeId: 'architecture', independence: 'deterministic', verdict: 'approved', reason: 'Sem violação.' }
      ]
    };
    const task = withArtifacts(baseTask, [artifact('review_report', 'observed', {})]);
    const list = sectionOf(derive(task, { evaluation: ready(withOpinions) }), 'intelligence').lists.find(
      (item) => item.id === 'opinions'
    )!;
    expect(list.items).toEqual(['architecture (deterministic): approved. Sem violação.']);
  });
});

describe('deriveDeliveryResult · avaliação incompleta ou ausente', () => {
  const incomplete: DeliveryEvaluation = {
    ...golden,
    indicators: {
      ...golden.indicators,
      coverage: { ...golden.indicators.coverage, state: 'not_measurable', reason: 'Sem critérios de aceite.' },
      confidence: { ...golden.indicators.confidence, state: 'not_measurable', reason: 'Poucos indicadores.' }
    }
  };
  const task = withArtifacts(baseTask, [artifact('review_report', 'observed', { verdict: 'approved' })]);

  it('indicador não medido é "Sem dado" com o motivo do motor, nunca zero', () => {
    const model = derive(task, { evaluation: ready(incomplete) });
    expect(indicatorOf(model, 'coverage', 'criteria')).toMatchObject({
      origin: 'no_data',
      value: 'Sem dado',
      note: 'Sem critérios de aceite.',
      tone: 'warning'
    });
    expect(indicatorOf(model, 'confidence', 'confidence')).toMatchObject({ origin: 'no_data', value: 'Sem dado' });
  });

  it('diz que a avaliação está incompleta e lista o que ficou sem medida', () => {
    const model = derive(task, { evaluation: ready(incomplete) });
    expect(indicatorOf(model, 'confidence', 'completeness')).toMatchObject({ value: '4 de 6', tone: 'warning' });
    expect(indicatorOf(model, 'confidence', 'completeness').note).toMatch(/incompleta/);
    const missing = sectionOf(model, 'risks').lists.find((list) => list.id === 'unmeasured-list')!;
    expect(missing.items.join(' ')).toMatch(/Sem critérios de aceite\./);
  });

  it('sem revisão registrada, tudo da avaliação é "Sem dado" com o motivo', () => {
    const model = derive(baseTask, { evaluation: absent });
    for (const [sec, id] of [
      ['coverage', 'criteria'],
      ['progress', 'plan'],
      ['confidence', 'confidence'],
      ['confidence', 'gates']
    ] as const) {
      expect(indicatorOf(model, sec, id)).toMatchObject({ origin: 'no_data', value: 'Sem dado' });
    }
    expect(indicatorOf(model, 'coverage', 'criteria').note).toMatch(/Ainda não há revisão/);
  });

  it('avaliação em leitura ou que falhou não vira zero nem verde', () => {
    const loading = indicatorOf(derive(task, { evaluation: { state: 'loading' } }), 'coverage', 'criteria');
    expect(loading).toMatchObject({ origin: 'no_data', value: 'Lendo…' });
    const failed = indicatorOf(derive(task, { evaluation: { state: 'unavailable' } }), 'coverage', 'criteria');
    expect(failed.note).toMatch(/Não consegui ler/);
    expect(failed.tone).toBe('warning');
  });

  it('critério sem nenhum item não é "0 de 0" verde', () => {
    const empty: DeliveryEvaluation = {
      ...golden,
      indicators: { ...golden.indicators, coverage: { ...golden.indicators.coverage, total: 0, covered: 0, items: [] } }
    };
    const criteria = indicatorOf(derive(task, { evaluation: ready(empty) }), 'coverage', 'criteria');
    expect(criteria.value).toBe('Nenhum critério encontrado');
    expect(criteria.tone).not.toBe('success');
  });

  it('critérios inferidos do texto avisam que a leitura é menos firme', () => {
    const inferred: DeliveryEvaluation = {
      ...golden,
      indicators: { ...golden.indicators, coverage: { ...golden.indicators.coverage, criteriaOrigin: 'inferred' } }
    };
    expect(indicatorOf(derive(task, { evaluation: ready(inferred) }), 'coverage', 'criteria').note).toMatch(
      /menos firme/
    );
  });

  it('avaliação antiga mostra o aviso de código mudado', () => {
    const stale = indicatorOf(
      derive(task, { evaluation: ready({ ...golden, freshness: 'stale' }) }),
      'confidence',
      'freshness'
    );
    expect(stale).toMatchObject({ tone: 'danger' });
    expect(stale.value).toMatch(/pode estar velha/);
  });

  it('um gate que bloqueia aparece como tal e avisa o que ele não bloqueia', () => {
    const blocked: DeliveryEvaluation = {
      ...golden,
      gates: {
        ...golden.gates,
        blocksAutomaticCompletion: true,
        results: golden.gates.results.map((gate, index) => (index === 0 ? { ...gate, status: 'blocked' } : gate))
      }
    };
    const gates = indicatorOf(derive(task, { evaluation: ready(blocked) }), 'confidence', 'gates');
    expect(gates.value).toMatch(/1 bloqueia/);
    expect(gates.tone).toBe('danger');
    expect(gates.note).toMatch(/PR e o merge seguem no provedor/);
  });
});

describe('deriveDeliveryResult · sem PR', () => {
  it('sem pull request, a seção diz "Sem dado" e não inventa estado', () => {
    const model = derive(everythingObserved, { evaluation: absent });
    const pr = sectionOf(model, 'pullRequest');
    // O artefato existe, mas a tarefa não tem PR ligado: só o estado do artefato aparece.
    expect(pr.link).toBeNull();
    const none = derive(withArtifacts(baseTask, [artifact('change_set', 'observed', {})]));
    expect(sectionOf(none, 'pullRequest').indicators[0]).toMatchObject({
      origin: 'no_data',
      value: 'Sem dado',
      note: 'Nenhum pull request está ligado a esta tarefa.'
    });
  });

  it('PR ligado mas ainda não lido: não afirma estado', () => {
    const task: PipelineTask = { ...baseTask, pullRequest: { number: 4, url: null }, branch: 'feat/x' };
    expect(sectionOf(derive(task), 'pullRequest').indicators[0]).toMatchObject({
      origin: 'no_data',
      value: 'Ligado à tarefa'
    });
  });
});

describe('deriveDeliveryResult · inteligência', () => {
  const task = withArtifacts(baseTask, [artifact('context_package', 'observed', { sources: '3', omitted: '1' })]);

  it('os itens que ficaram de fora saem com o motivo do registro de contexto', () => {
    const context = {
      state: 'ready' as const,
      value: {
        sources: [
          {
            section: 'evidence',
            source: 'index',
            ref: 'src/Frete.cs#L1',
            hash: 'h',
            classification: 'code',
            freshness: 'fresh',
            observedAt: null
          }
        ],
        omittedItems: [
          { section: 'evidence', ref: 'src/Grande.cs#L1', code: 'budget', reason: 'Estourou o orçamento de contexto.' }
        ]
      } as never
    };
    const lists = sectionOf(derive(task, { context }), 'intelligence').lists;
    expect(lists.find((list) => list.id === 'context-omitted')!.items).toEqual([
      'evidence: src/Grande.cs#L1: Estourou o orçamento de contexto.'
    ]);
    expect(lists.find((list) => list.id === 'context-sources')!.items[0]).toMatch(/src\/Frete\.cs/);
  });

  it('itens de fora sem o registro lido viram lacuna, sem motivo inventado', () => {
    const gaps = sectionOf(derive(task, { context: { state: 'unavailable' } }), 'intelligence').lists.find(
      (list) => list.id === 'intelligence-gaps'
    )!;
    expect(gaps.items).toEqual(expect.arrayContaining([expect.stringMatching(/motivo de cada um não pôde ser lido/)]));
  });

  it('sem contexto nem conhecimento registrados: "Sem dado", nunca zero fontes', () => {
    const model = derive(withArtifacts(baseTask, [artifact('change_set', 'observed', {})]));
    expect(indicatorOf(model, 'intelligence', 'context')).toMatchObject({ origin: 'no_data', value: 'Sem dado' });
    expect(indicatorOf(model, 'intelligence', 'knowledge')).toMatchObject({ origin: 'no_data', value: 'Sem dado' });
  });

  it('evals incompletos ou não rodados não aparecem como aprovados', () => {
    const incomplete = withArtifacts(baseTask, [
      artifact('eval_report', 'observed', {
        result: 'incomplete',
        scope: 'project',
        passed: '1',
        failed: '0',
        not_run: '2'
      })
    ]);
    expect(indicatorOf(derive(incomplete), 'intelligence', 'evals')).toMatchObject({
      value: 'Evals incompletos (1 passaram, 0 falharam, 2 sem rodar)',
      tone: 'warning'
    });
    expect(indicatorOf(derive(requiring(baseTask, 'evals')), 'intelligence', 'evals')).toMatchObject({
      origin: 'not_run',
      value: 'Não executado'
    });
    expect(indicatorOf(derive(baseTask), 'intelligence', 'evals')).toMatchObject({
      origin: 'not_applicable',
      value: 'Não se aplica'
    });
  });
});

describe('deriveDeliveryResult · resumo', () => {
  it('diz o pedido, o que foi feito e o resultado a partir dos registros', () => {
    const model = derive(withPullRequest, { title: 'Calcular o frete', evaluation: ready(observedTests) });
    expect(model.summary.request).toContain('ABC-1: Calcular o frete');
    expect(model.summary.done).toMatch(
      /passos obrigatórios do ciclo concluídos; 3 arquivos alterados em commits; pull request #12 ligado\./
    );
    expect(model.summary.outcome).toMatch(/^Em andamento: /);
  });

  it('sem título conhecido, só a chave', () => {
    expect(derive(withPullRequest).summary.request).toMatch(/^ABC-1 \(/);
  });
});

describe('deriveDeliveryResult · idade das leituras', () => {
  const stale = withArtifacts(baseTask, [
    {
      ...artifact('change_set', 'observed', { committed: '0', uncommitted: '0' }),
      registeredAt: '2026-11-10T11:38:00+00:00'
    },
    {
      ...artifact('pull_request', 'observed', { state: 'open', draft: 'true' }),
      registeredAt: '2026-11-10T14:00:00+00:00'
    }
  ]);

  it('cada leitura vista traz a hora em que o registro foi feito', () => {
    const change = indicatorOf(derive(stale), 'changes', 'change-set');
    expect(change.seenAt).toBe('2026-11-10T11:38:00+00:00');
  });

  it('a leitura das alterações anterior ao pull request avisa que pode estar velha', () => {
    const model = derive(stale);
    expect(indicatorOf(model, 'changes', 'change-set').note).toMatch(/anterior ao pull request/);
    expect(model.summary.done).toMatch(/leitura anterior ao pull request/);
  });

  it('com a leitura das alterações posterior ao pull request, nada é sinalizado', () => {
    const fresh = withArtifacts(baseTask, [
      { ...artifact('pull_request', 'observed', { state: 'open' }), registeredAt: '2026-11-10T14:00:00+00:00' },
      {
        ...artifact('change_set', 'observed', { committed: '3', uncommitted: '0' }),
        registeredAt: '2026-11-10T15:00:00+00:00'
      }
    ]);
    expect(indicatorOf(derive(fresh), 'changes', 'change-set').note).toBeNull();
    expect(derive(fresh).summary.done).not.toMatch(/anterior/);
  });

  it('sem registro não há idade: a leitura ausente não inventa hora', () => {
    expect(indicatorOf(derive(baseTask), 'changes', 'change-set').seenAt).toBeNull();
  });
});

describe('deriveDeliveryResult · riscos', () => {
  it('lista pendências do ciclo e o que a avaliação registrou, sem somar numa nota', () => {
    const model = derive(withPullRequest, { evaluation: ready(golden) });
    const risks = sectionOf(model, 'risks');
    expect(risks.indicators.find((item) => item.id === 'residual')!.value).toBe('7 riscos');
    expect(risks.lists.find((list) => list.id === 'risk-items')!.items).toHaveLength(7);
    expect(risks.lists.find((list) => list.id === 'pending')!.items.length).toBeGreaterThan(0);
  });

  it('"nenhum registrado" não é dito como "sem risco"', () => {
    const none: DeliveryEvaluation = {
      ...golden,
      indicators: { ...golden.indicators, risk: { ...golden.indicators.risk, total: 0, items: [], byKind: [] } }
    };
    const residual = indicatorOf(derive(withPullRequest, { evaluation: ready(none) }), 'risks', 'residual');
    expect(residual.value).toBe('Nenhum registrado');
    expect(residual.help).toMatch(/não quer dizer que não haja risco/);
  });

  it('passo falho vira indicador de passo parado, com o motivo do motor', () => {
    const task = withSteps(withPullRequest, { tests: { state: 'failed', stateReason: 'Sem ambiente.' } });
    const risks = sectionOf(derive(task), 'risks');
    expect(risks.indicators.find((item) => item.id === 'stopped')).toMatchObject({ tone: 'danger' });
    expect(risks.lists.find((list) => list.id === 'stopped-list')!.items).toEqual(['Testes: Sem ambiente.']);
  });
});
