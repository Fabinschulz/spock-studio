import { describe, expect, it } from 'vitest';

import type { Routine } from '@/shared/schema';

import { draftIsReady, emptyDraft, toDraft } from '../../domain/draft';

const routine: Routine = {
  id: 'rtn-1',
  projectId: 'p-1',
  name: 'Resumo',
  description: 'Perfil',
  trigger: 'interval',
  intervalHours: 24,
  eventKind: null,
  enabled: true,
  version: 2,
  steps: [
    {
      id: 'step-1',
      capabilityId: 'engineering.project_overview',
      input: {},
      onFailure: 'continue',
      retryLimit: 0
    }
  ],
  createdAt: '2026-12-01T00:00:00Z',
  updatedAt: '2026-12-01T00:00:00Z'
};

describe('draft', () => {
  it('monta um rascunho vazio pronto para o formulário', () => {
    expect(emptyDraft()).toEqual({
      name: '',
      description: '',
      enabled: true,
      trigger: 'manual',
      steps: []
    });
  });

  it('copia a rotina salva para o formulário', () => {
    expect(toDraft(routine)).toMatchObject({
      id: 'rtn-1',
      name: 'Resumo',
      trigger: 'interval',
      intervalHours: 24,
      steps: [{ capabilityId: 'engineering.project_overview', onFailure: 'continue' }]
    });
  });

  it('só fica pronto com nome e ao menos um passo', () => {
    expect(draftIsReady(emptyDraft())).toBe(false);
    expect(draftIsReady({ ...emptyDraft(), name: 'X' })).toBe(false);
    expect(draftIsReady({ ...emptyDraft(), name: 'X', steps: [{ capabilityId: 'platform.audit' }] })).toBe(true);
  });
});
