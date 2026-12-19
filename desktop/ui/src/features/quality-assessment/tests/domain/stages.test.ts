import { describe, expect, it } from 'vitest';

import { environmentReady, nextStep, stageTab } from '../../domain/stages';

const NAMES = ['environment', 'understanding', 'planning', 'approval', 'data', 'execution', 'judgment', 'report'];

function stagesWith(states: Record<string, string>) {
  return NAMES.map((name) => ({ name, state: states[name] ?? 'pending', reason: null }));
}

describe('Qualidade · próximo passo da avaliação', () => {
  it('sem o ambiente conferido, o próximo passo é o ambiente, e diz quando a conferência falhou', () => {
    expect(nextStep(stagesWith({}), false)).toMatchObject({ tab: 'summary', stage: 'environment' });
    expect(nextStep(stagesWith({ environment: 'failed' }), false)?.text).toMatch(/não passou/);
  });

  it('com o ambiente pronto e sem plano, o próximo passo é o plano', () => {
    expect(nextStep(stagesWith({ environment: 'done' }), false)).toMatchObject({ tab: 'plan', stage: 'planning' });
  });

  it('com o plano salvo e sem aprovação, o próximo passo é aprovar, sem exigir o mapa nem os dados', () => {
    const step = nextStep(stagesWith({ environment: 'done', planning: 'done' }), false);
    expect(step).toMatchObject({ tab: 'plan', stage: 'approval' });
  });

  it('execução em andamento leva à aba Execução, mesmo com a aprovação ainda marcada como pendente', () => {
    const step = nextStep(stagesWith({ environment: 'done', planning: 'done', execution: 'running' }), false);
    expect(step).toMatchObject({ tab: 'execution', stage: 'execution' });
  });

  it('execução que não terminou aponta para o que a bloqueou', () => {
    const step = nextStep(
      stagesWith({ environment: 'done', planning: 'done', approval: 'done', execution: 'blocked' }),
      false
    );
    expect(step).toMatchObject({ tab: 'execution' });
    expect(step?.text).toMatch(/bloqueou/);
  });

  it('com o relatório pronto, o próximo passo é lê-lo', () => {
    const step = nextStep(
      stagesWith({ environment: 'done', planning: 'done', approval: 'done', execution: 'done', report: 'done' }),
      false
    );
    expect(step).toMatchObject({ tab: 'report', stage: 'report' });
  });

  it('avaliação cancelada não tem próximo passo', () => {
    expect(nextStep(stagesWith({}), true)).toBeNull();
  });

  it('cada etapa do motor leva a uma aba, e uma etapa desconhecida cai no resumo', () => {
    expect(NAMES.map(stageTab)).toEqual(['summary', 'map', 'plan', 'plan', 'data', 'execution', 'execution', 'report']);
    expect(stageTab('algo-novo')).toBe('summary');
  });
});

describe('Qualidade · ambiente pronto', () => {
  it('só vale quando a etapa do ambiente terminou', () => {
    expect(environmentReady(stagesWith({ environment: 'done' }))).toBe(true);
    expect(environmentReady(stagesWith({ environment: 'failed', planning: 'done' }))).toBe(false);
    expect(environmentReady([])).toBe(false);
  });
});
