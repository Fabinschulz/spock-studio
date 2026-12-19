import { describe, expect, it } from 'vitest';

import { baseIterations, baseReadiness, baseTask, done, noDecisions, withSteps } from '@/test/cycle-engine';
import type { PipelineSyncItem, PipelineTask } from '@/shared/schema/pipeline';

import { deriveCycle, STAGE_STEPS } from '../../domain/cycle-stages';
import { deriveExecutionPanel, formatAgo, formatSpan } from '../../domain/execution-panel';

const START = Date.parse(baseTask.createdAt);
const minutes = (count: number) => START + count * 60_000;

function panel(task: PipelineTask, now: number, syncItems: PipelineSyncItem[] = [], allStagesDone = false) {
  const derived = deriveCycle({ task, readiness: baseReadiness, iterations: noDecisions, syncItems });
  // QA e Entrega saem de artefatos e decisões da pessoa, não de passos: para "terminada" o teste as dá como concluídas.
  const stages = allStagesDone ? derived.map((stage) => ({ ...stage, state: 'done' as const })) : derived;
  return deriveExecutionPanel({ task, stages, syncItems, now });
}

describe('deriveExecutionPanel', () => {
  it('conta só passos obrigatórios e feitos, sem percentual', () => {
    const model = panel(baseTask, minutes(12));

    expect(model.stepsTotal).toBe(9);
    expect(model.stepsDone).toBe(1);
    // `context` é passo da Engenharia, mas a etapa atual ainda é o Planejamento: o painel diz a etapa do passo, não a da faixa.
    expect(model.currentStep).toEqual({
      id: 'context',
      name: expect.any(String),
      owner: 'engine',
      stageTitle: 'Engenharia',
      waitsForRecord: false
    });
    expect(model.currentStage?.id).toBe('planning');
  });

  it('o tempo no ciclo vai da criação da tarefa ao agora, e para no último registro quando termina', () => {
    expect(panel(baseTask, minutes(12)).elapsedMs).toBe(12 * 60_000);
    expect(panel(baseTask, START - 5_000).elapsedMs).toBe(0);

    const everything = withSteps(baseTask, {});
    const finishedTask = {
      ...everything,
      status: 'done' as const,
      currentStep: null,
      steps: everything.steps.map((step) =>
        step.applicability === 'dismissed' ? step : { ...step, state: 'done' as const }
      ),
      history: [...everything.history, { ...everything.history[0]!, at: '2026-11-10T12:45:00+00:00' }]
    };
    const model = panel(finishedTask, minutes(600), [], true);
    expect(model.finished).toBe(true);
    expect(model.status).toBe('done');
    expect(model.elapsedMs).toBe(45 * 60_000);
    expect(model.currentStep).toBeNull();
  });

  it('data inválida não vira número: o tempo fica indisponível', () => {
    expect(panel({ ...baseTask, createdAt: 'ontem' }, minutes(3)).elapsedMs).toBeNull();
  });

  it('a última atividade é o registro mais novo da trilha', () => {
    const task = {
      ...baseTask,
      history: [
        ...baseTask.history,
        { ...baseTask.history[0]!, at: '2026-11-10T12:30:00+00:00', kind: 'step' as const }
      ]
    };
    expect(panel(task, minutes(40)).lastActivityAt).toBe('2026-11-10T12:30:00+00:00');
  });

  it('diz de quem é a vez e quando cada um registrou por último', () => {
    const atImplementation = done(
      baseTask,
      'context',
      'feasibility',
      'knowledge',
      'impact',
      'risk',
      'tech_plan',
      'workspace'
    );
    const task = { ...atImplementation, currentStep: 'implementation' };
    const model = panel(task, minutes(30));

    const agent = model.actors.find((actor) => actor.id === 'agent')!;
    expect(agent.state).toBe('now');
    expect(agent.lastSignalAt).toBe('2026-11-10T12:00:00+00:00');
    const engine = model.actors.find((actor) => actor.id === 'engine')!;
    expect(engine.state).toBe('waiting');
    expect(engine.lastSignalAt).toBe('2026-11-10T12:00:00+00:00');
  });

  it('um ator que nunca registrou fica sem sinal, e não ganha um "trabalhando" inventado', () => {
    const task = {
      ...baseTask,
      currentStep: 'implementation',
      history: baseTask.history.filter((entry) => entry.actor !== 'agent')
    };
    const agent = panel(task, minutes(30)).actors.find((actor) => actor.id === 'agent')!;
    expect(agent.lastSignalAt).toBeNull();
  });

  it('a criação da tarefa não conta como sinal de quem a criou', () => {
    const person = panel(baseTask, minutes(1)).actors.find((actor) => actor.id === 'person')!;
    expect(person.lastSignalAt).toBeNull();
  });

  it('o último sinal de quem trabalha ignora o que o próprio Spock registra ao reler', () => {
    const task = {
      ...baseTask,
      history: [
        ...baseTask.history,
        { ...baseTask.history[0]!, actor: 'agent' as const, at: '2026-11-10T12:10:00+00:00', kind: 'step' as const },
        {
          ...baseTask.history[0]!,
          actor: 'engine' as const,
          at: '2026-11-10T18:00:00+00:00',
          kind: 'artifact' as const
        }
      ]
    };
    const model = panel(task, minutes(600));
    expect(model.lastActivityAt).toBe('2026-11-10T18:00:00+00:00');
    expect(model.lastWorkSignalAt).toBe('2026-11-10T12:10:00+00:00');
  });

  it('sem sinal do agente nem da pessoa, não há último sinal de quem trabalha', () => {
    const task = {
      ...baseTask,
      history: baseTask.history.filter((entry) => entry.actor === 'engine')
    };
    expect(panel(task, minutes(30)).lastWorkSignalAt).toBeNull();
  });

  it('conta só passos obrigatórios, na barra e em cada etapa, para as duas contas baterem', () => {
    const model = panel(baseTask, minutes(1));
    const required = baseTask.steps.filter((step) => step.applicability === 'required');
    expect(model.stepsTotal).toBe(required.length);
    for (const row of model.stages.filter((stage) => stage.stepsTotal > 0)) {
      expect(row.stepsTotal).toBe(required.filter((step) => STAGE_STEPS[row.id].includes(step.id)).length);
    }
    // Um passo opcional pendente não deixa a etapa "incompleta" na contagem.
    const planning = model.stages.find((stage) => stage.id === 'planning')!;
    expect(planning.stepsDone).toBeLessThanOrEqual(planning.stepsTotal);
  });

  it('passo do Spock parado com motivo da leitura vira aviso e não "vez do Spock"', () => {
    const reading: PipelineSyncItem = {
      source: 'engine',
      stepId: 'context',
      result: 'pending',
      advanced: false,
      code: null,
      detail: 'Precisa de um modelo de IA que esta máquina não tem.'
    };
    const model = panel(baseTask, minutes(5), [reading]);
    expect(model.currentStep?.waitsForRecord).toBe(true);
    const alert = model.alerts.find((item) => item.id === 'record-context')!;
    expect(alert.tone).toBe('warning');
    expect(alert.detail).toContain('Precisa de um modelo de IA que esta máquina não tem.');
    expect(alert.detail).toContain('Atualizar só relê');
  });

  it('passo do Spock pendente sem motivo da leitura não ganha aviso: é só a espera normal', () => {
    const model = panel(baseTask, minutes(5));
    expect(model.currentStep?.waitsForRecord).toBe(false);
    expect(model.alerts.some((item) => item.id.startsWith('record-'))).toBe(false);
  });

  it('passo falho derruba o estado geral e vira alerta com o motivo do motor', () => {
    const task = withSteps(baseTask, { context: { state: 'failed', stateReason: 'Sem índice do projeto.' } });
    const model = panel(task, minutes(5));

    expect(model.status).toBe('failed');
    expect(model.alerts).toContainEqual(expect.objectContaining({ tone: 'danger', detail: 'Sem índice do projeto.' }));
  });

  it('passo bloqueado vira "bloqueado"; sem motivo registrado o painel diz isso', () => {
    const model = panel(withSteps(baseTask, { context: { state: 'blocked', stateReason: null } }), minutes(5));

    expect(model.status).toBe('blocked');
    expect(model.alerts[0]?.detail).toBe('O motor não registrou o motivo.');
  });

  it('a vez da pessoa pede atenção', () => {
    const task = { ...done(baseTask, 'context', 'feasibility'), currentStep: 'plan_validation' };
    const personStep = withSteps(task, { plan_validation: { applicability: 'required', state: 'pending' } });
    const model = panel({ ...personStep, currentStep: 'plan_validation' }, minutes(5));

    expect(model.status).toBe('attention');
    expect(model.alerts.map((alert) => alert.title)).toContain('Falta a sua decisão');
  });

  it('leitura que falhou na sincronização aparece como alerta, não como silêncio', () => {
    const model = panel(baseTask, minutes(5), [
      { source: 'git', stepId: 'workspace', result: 'failed', advanced: false, code: 'GIT_FAIL', detail: 'Sem acesso.' }
    ]);

    expect(model.status).toBe('attention');
    expect(model.alerts).toContainEqual(expect.objectContaining({ title: 'O Spock não conseguiu ler git' }));
  });

  it('com passo rodando e nenhum alerta o estado é "em andamento"', () => {
    const model = panel(withSteps(baseTask, { context: { state: 'running' } }), minutes(5));
    expect(model.status).toBe('running');
  });

  it('separa o que o Spock observou do que o agente declarou, ignorando artefato substituído', () => {
    const first = baseTask.artifacts[0]!;
    const task = {
      ...baseTask,
      artifacts: [
        first,
        { ...first, id: 'a2', basis: 'observed' as const },
        { ...first, id: 'a3', basis: 'observed' as const, superseded: true }
      ]
    };
    expect(panel(task, minutes(1)).evidence).toEqual({ observed: 1, declared: 1 });
  });

  it('a duração da etapa só aparece quando ela terminou e o motor carimbou começo e fim', () => {
    const planning = ['context', 'feasibility', 'knowledge', 'impact', 'risk', 'tech_plan'];
    const stamped = withSteps(
      done(baseTask, 'context', 'feasibility', 'knowledge', 'impact', 'risk', 'tech_plan'),
      Object.fromEntries(
        planning.map((id, index) => [
          id,
          { startedAt: `2026-11-10T12:0${index}:00+00:00`, finishedAt: `2026-11-10T12:0${index + 1}:00+00:00` }
        ])
      )
    );
    const rows = panel(stamped, minutes(30)).stages;
    // `context` é da Engenharia: o Planejamento vai do início de Viabilidade ao fim de Plano técnico.
    expect(rows.find((row) => row.id === 'planning')?.durationMs).toBe(5 * 60_000);
    expect(rows.find((row) => row.id === 'engineering')?.durationMs).toBeNull();
    expect(panel(baseTask, minutes(30)).stages.find((row) => row.id === 'planning')?.durationMs).toBeNull();
  });

  it('etapas sem passo do contrato não trazem contagem', () => {
    const rows = panel(baseTask, minutes(1)).stages;
    expect(rows.find((row) => row.id === 'qa')?.stepsTotal).toBe(0);
    expect(rows.find((row) => row.id === 'delivery')?.stepsTotal).toBe(0);
  });

  it('não depende das decisões da pessoa para contar passos', () => {
    const stages = deriveCycle({ task: baseTask, readiness: baseReadiness, iterations: baseIterations });
    expect(deriveExecutionPanel({ task: baseTask, stages, now: minutes(1) }).stepsTotal).toBe(9);
  });
});

describe('formatSpan e formatAgo', () => {
  it('escolhe a unidade pela ordem de grandeza', () => {
    expect(formatSpan(20_000)).toBe('menos de 1 min');
    expect(formatSpan(12 * 60_000)).toBe('12 min');
    expect(formatSpan(65 * 60_000)).toBe('1 h 05 min');
    expect(formatSpan((51 * 60 + 5) * 60_000)).toBe('2 d 3 h');
  });

  it('"há" para o passado, "agora" para menos de um minuto ou futuro, nulo para data inválida', () => {
    expect(formatAgo('2026-11-10T12:00:00+00:00', Date.parse('2026-11-10T12:04:00+00:00'))).toBe('há 4 min');
    expect(formatAgo('2026-11-10T12:00:00+00:00', Date.parse('2026-11-10T12:00:30+00:00'))).toBe('agora');
    expect(formatAgo('2026-11-10T12:10:00+00:00', Date.parse('2026-11-10T12:00:00+00:00'))).toBe('agora');
    expect(formatAgo('lixo', 0)).toBeNull();
  });
});
