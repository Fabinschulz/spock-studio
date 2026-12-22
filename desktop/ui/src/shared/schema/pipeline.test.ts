import createFixture from '@contracts/fixtures/golden/pipeline-task-create.json';
import handoffFixture from '@contracts/fixtures/golden/pipeline-task-handoff.json';
import openFixture from '@contracts/fixtures/golden/pipeline-task-open.json';
import syncFixture from '@contracts/fixtures/golden/pipeline-task-sync.json';
import listFixture from '@contracts/fixtures/golden/pipeline-task-list.json';
import progressFixture from '@contracts/fixtures/golden/pipeline-task-progress.json';
import { describe, expect, it } from 'vitest';
import {
  pipelineArtifactSchema,
  pipelineHandoffResultSchema,
  pipelineListResultSchema,
  pipelineOpeningSchema,
  pipelineOutcomeResultSchema,
  pipelineSyncResultSchema,
  pipelineTaskResultSchema
} from './pipeline';

// As fixtures são o que o motor respondeu de verdade (arquivos reais), geradas por PipelineContractTests.
describe('contrato da tarefa do ciclo (fixtures do motor)', () => {
  it('a tarefa criada carrega os 16 passos do contrato, com o dono, a entrada e a saída de cada um', () => {
    const { task, created, readiness } = pipelineOutcomeResultSchema.parse(createFixture);

    expect(created).toBe(true);
    expect(task.steps).toHaveLength(16);
    expect(task.steps.map((step) => step.order)).toEqual(Array.from({ length: 16 }, (_, index) => index + 1));
    expect(readiness).toHaveLength(16);
    expect(task).toMatchObject({
      status: 'open',
      currentStep: 'intake',
      classification: { kind: 'bugfix', risk: 'low', basis: 'declared' }
    });
    for (const step of task.steps) {
      expect(step.output.length).toBeGreaterThan(0);
      expect(step.criterion.length).toBeGreaterThan(0);
    }
  });

  it('o passo dispensado pela política sempre traz o motivo, nunca em silêncio', () => {
    const { task } = pipelineOutcomeResultSchema.parse(createFixture);
    const dismissed = task.steps.filter((step) => step.applicability === 'dismissed');

    expect(dismissed.length).toBeGreaterThan(0);
    for (const step of dismissed) {
      expect(step).toMatchObject({ state: 'skipped', stateBasis: 'policy' });
      expect(step.stateReason).toBeTruthy();
    }
  });

  it('depois de registrar a saída e concluir, o artefato tem tipo e hash e o passo seguinte diz o que falta', () => {
    const { task, readiness } = pipelineTaskResultSchema.parse(progressFixture);

    expect(task.steps[0]).toMatchObject({ id: 'intake', state: 'done' });
    expect(task.currentStep).toBe('context');
    expect(task.artifacts[0]).toMatchObject({ kind: 'ticket_snapshot', basis: 'declared', superseded: false });
    expect(task.artifacts[0]?.hash).toMatch(/^[0-9a-f]{16,64}$/);
    const context = readiness.find((item) => item.stepId === 'context');
    expect(context).toMatchObject({ canStart: true, canComplete: false });
    expect(context?.missing[0]).toMatchObject({ kind: 'output', ref: 'context_package' });
    expect(task.history.some((item) => item.kind === 'step' && item.to === 'done')).toBe(true);
  });

  it('a lista resume o andamento de cada tarefa', () => {
    const { tasks } = pipelineListResultSchema.parse(listFixture);

    expect(tasks.map((item) => item.key)).toEqual(['ABC-2', 'ABC-1']);
    expect(tasks[0]).toMatchObject({
      status: 'open',
      requiredDone: 0,
      requiredTotal: 9,
      branch: null,
      pullRequest: null
    });
  });
});

// O EP-15 liga o ciclo: abrir nunca vira erro, sincronizar mostra o que cada adaptador leu e o handoff vira um artefato auxiliar.
describe('contrato do ciclo ligado (fixtures do motor)', () => {
  it('abrir devolve o id da tarefa e nenhum aviso quando deu certo', () => {
    expect(pipelineOpeningSchema.parse(openFixture)).toMatchObject({ created: true, warning: null, status: 'open' });
  });

  it('sincronizar devolve a tarefa e uma linha por adaptador, sem registrar o que não existe', () => {
    const { items, task } = pipelineSyncResultSchema.parse(syncFixture);

    expect(items.map((item) => item.source)).toEqual([
      'ticket_snapshot',
      'context_delivery',
      'context_knowledge',
      'context_impact',
      'risk_rules',
      'plan',
      'task_environment',
      'branch_changes',
      'review',
      'review_tests',
      'review_judges',
      'harness_evals',
      'delivery_evaluation',
      'pull_request'
    ]);
    expect(items.every((item) => item.result !== 'registered')).toBe(true);
    expect(task.artifacts).toHaveLength(0);
  });

  it('o handoff diz se registrou e se mudou, sem texto do pedido', () => {
    expect(pipelineHandoffResultSchema.parse(handoffFixture)).toMatchObject({ registered: true, changed: true });
  });

  it('o artefato lido do mapa leva os testes a rodar e os pontos cegos, e o de antes continua lendo sem eles', () => {
    const base = {
      id: 'a1',
      stepId: 'impact',
      kind: 'impact_map',
      hash: 'a'.repeat(64),
      ref: 'ctxd-20261212T090100000Z-3e47dd55',
      basis: 'observed',
      source: 'context_impact',
      facts: { targets: '1', dependents: '1', tests: '1', blind_spots: '1' },
      registeredAt: '2026-12-12T09:01:00+00:00',
      registeredBy: 'engine',
      superseded: false
    };
    const impact = {
      reach: {
        depth: 2,
        graphRevision: 4,
        omitted: 0,
        staleChecked: true,
        staleFiles: 0,
        dependents: [{ path: 'src/a.ts', distance: 1, strength: 'strong' }]
      },
      tests: [{ path: 'tests/a.test.ts', distance: 1, strength: 'probable' }],
      blindSpots: [{ kind: 'approximation', detail: 'O mapa é uma aproximação.', where: null }]
    };

    const withImpact = pipelineArtifactSchema.parse({ ...base, impact });
    const without = pipelineArtifactSchema.parse(base);

    expect(withImpact.impact?.tests.map((file) => file.path)).toEqual(['tests/a.test.ts']);
    expect(withImpact.impact?.blindSpots[0]?.kind).toBe('approximation');
    expect(without.impact).toBeUndefined();
  });
});
