import fixture from '@contracts/fixtures/golden/quality-handoff.json';
import { describe, expect, it } from 'vitest';

import { qaHandoffSchema } from '@/shared/schema';

import { qaFlowLimits, qaFlowSteps, type FlowAssessment, type FlowExecution, type FlowInput } from '../../domain/flow';

// O motor devolveu esta fixture de verdade: 1 tela tocada, 2 cenários (1 executável), nenhuma alteração sem commit.
const handoff = qaHandoffSchema.parse(fixture.handoff);

const stage = (name: string, state: string, reason: string | null = null) => ({ name, state, reason });
const assessment = (...stages: ReturnType<typeof stage>[]): FlowAssessment => ({ stages });
const execution = (overrides: Partial<FlowExecution> = {}): FlowExecution => ({
  state: 'finished',
  totals: { passed: 1, failed: 1, blocked: 0, inconclusive: 0, notRun: 0 },
  scenarios: [{ evidence: [{}, {}] }, { evidence: [] }],
  ...overrides
});

function steps(overrides: Partial<FlowInput> = {}) {
  const input: FlowInput = {
    handoff,
    assessment: null,
    execution: null,
    publications: [],
    jira: { status: 'ready' },
    ...overrides
  };
  return Object.fromEntries(qaFlowSteps(input).map((step) => [step.id, step]));
}

describe('qaFlowSteps', () => {
  it('lista as sete etapas na ordem, e nenhuma é "subir a aplicação"', () => {
    const ids = qaFlowSteps({
      handoff,
      assessment: null,
      execution: null,
      publications: [],
      jira: { status: 'ready' }
    }).map((step) => step.id);
    expect(ids).toEqual(['prepare', 'flow', 'scenarios', 'execution', 'evidence', 'report', 'jira']);
  });

  it('antes de qualquer avaliação, só a leitura da worktree está concluída e o resto espera', () => {
    const result = steps();
    expect(result.prepare?.state).toBe('done');
    expect(result.flow?.state).toBe('done');
    expect(result.flow?.detail).toBe('1 tela do mapa de rotas foi tocada.');
    expect(result.scenarios?.detail).toMatch(/2 cenários sugeridos; 1 roda sem texto seu/);
    expect(result.execution?.state).toBe('waiting');
    expect(result.evidence?.state).toBe('waiting');
    expect(result.report?.state).toBe('waiting');
    expect(result.jira?.state).toBe('waiting');
  });

  it('alteração sem commit pede atenção na preparação', () => {
    const result = steps({ handoff: { ...handoff, change: { ...handoff.change, uncommittedChanges: true } } });
    expect(result.prepare?.state).toBe('attention');
    expect(result.prepare?.detail).toMatch(/sem commit/);
  });

  it('sem tela tocada, diz o motivo do mapa em vez de inventar uma', () => {
    const result = steps({
      handoff: {
        ...handoff,
        screens: [],
        routeMap: { ...handoff.routeMap, available: false, reason: 'Sem rotas no projeto.' }
      }
    });
    expect(result.flow).toMatchObject({ state: 'attention', detail: 'Sem rotas no projeto.' });
  });

  it('sem cenário, não sugere nenhum', () => {
    const result = steps({ handoff: { ...handoff, scenarios: [] } });
    expect(result.scenarios?.state).toBe('attention');
  });

  it('avaliação criada mas sem execução: a execução ainda espera a aprovação do plano', () => {
    const result = steps({ assessment: assessment(stage('environment', 'done'), stage('execution', 'pending')) });
    expect(result.execution).toMatchObject({ state: 'waiting' });
    expect(result.execution?.detail).toMatch(/depois da sua aprovação/);
  });

  it('execução em andamento, concluída e bloqueada seguem o estado gravado pelo motor', () => {
    expect(steps({ assessment: assessment(stage('execution', 'running')) }).execution?.state).toBe('running');

    const done = steps({
      assessment: assessment(stage('execution', 'done'), stage('report', 'done')),
      execution: execution()
    });
    expect(done.execution).toMatchObject({ state: 'done' });
    expect(done.execution?.detail).toMatch(/1 cenário passou, 1 falharam, 0 bloqueados/);
    expect(done.report?.state).toBe('done');

    const blocked = steps({ assessment: assessment(stage('execution', 'blocked', 'O endereço não respondeu.')) });
    expect(blocked.execution).toMatchObject({ state: 'attention', detail: 'O endereço não respondeu.' });
  });

  it('conta as evidências gravadas e avisa quando não há nenhuma', () => {
    expect(steps({ execution: execution() }).evidence).toMatchObject({ state: 'done' });
    expect(steps({ execution: execution() }).evidence?.detail).toBe('2 evidências gravadas na execução.');
    expect(steps({ execution: execution({ scenarios: [{ evidence: [] }] }) }).evidence?.state).toBe('attention');
  });

  it('Jira: sem conexão de escrita é indisponível; sem consulta é "não deu para conferir"; publicado é concluído', () => {
    expect(steps({ jira: { status: 'none', reason: null } }).jira?.state).toBe('unavailable');
    expect(steps({ jira: { status: 'none', reason: 'O token é só de leitura.' } }).jira?.detail).toBe(
      'O token é só de leitura.'
    );
    expect(steps({ jira: { status: 'unknown' } }).jira?.state).toBe('unknown');
    expect(steps({ jira: { status: 'ready' }, publications: [{ state: 'previewed' }] }).jira?.state).toBe('waiting');
    expect(steps({ jira: { status: 'ready' }, publications: [{ state: 'published' }] }).jira?.state).toBe('done');
  });

  it('o Jira disponível nunca promete publicar sozinho', () => {
    expect(steps().jira?.detail).toMatch(/só envia depois da sua confirmação/);
  });
});

describe('qaFlowLimits', () => {
  it('diz que o Spock não sobe a aplicação, cita o comando que o projeto declara e repete os limites do motor', () => {
    const limits = qaFlowLimits(handoff);
    expect(limits[0]).toMatch(/não sobe a aplicação nem instala dependências/);
    expect(limits[0]).toContain('npm run dev  (em web/)');
    expect(limits[1]).toMatch(/não lê os valores das variáveis/);
    expect(limits).toEqual(expect.arrayContaining(handoff.limitations));
  });

  it('sem comando declarado, o limite continua dito', () => {
    const limits = qaFlowLimits({ ...handoff, readiness: { ...handoff.readiness, startCommands: [] } });
    expect(limits[0]).toBe(
      'O Spock não sobe a aplicação nem instala dependências. Ela precisa estar rodando antes da execução.'
    );
  });
});
