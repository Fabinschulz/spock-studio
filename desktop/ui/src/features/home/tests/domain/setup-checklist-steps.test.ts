import { describe, expect, it } from 'vitest';

import { nextSetupStep, SETUP_STEPS, type SetupStatus } from '../../domain/setup-checklist-steps';

const status = (overrides: Partial<SetupStatus>): SetupStatus => ({
  project: false,
  prepare: false,
  model: false,
  tools: false,
  ...overrides
});

describe('próximo passo dos primeiros passos', () => {
  it('é o primeiro que falta, na ordem da lista', () => {
    expect(nextSetupStep(status({}))?.id).toBe('project');
    expect(nextSetupStep(status({ project: true }))?.id).toBe('prepare');
    expect(nextSetupStep(status({ project: true, prepare: true }))?.id).toBe('model');
    expect(nextSetupStep(status({ project: true, prepare: true, model: true }))?.id).toBe('tools');
  });

  it('não há próximo passo quando tudo está feito', () => {
    expect(nextSetupStep(status({ project: true, prepare: true, model: true, tools: true }))).toBeNull();
  });

  it('um passo que o motor ainda não confirmou para a busca, em vez de pular para o seguinte', () => {
    expect(nextSetupStep(status({ project: true, prepare: null, model: false }))).toBeNull();
  });

  it('os ids da ordem são os da lista', () => {
    expect(SETUP_STEPS.map((step) => step.id)).toEqual(['project', 'prepare', 'model', 'tools']);
  });
});
