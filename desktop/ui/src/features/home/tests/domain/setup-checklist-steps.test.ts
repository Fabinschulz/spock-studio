import { describe, expect, it } from 'vitest';

import { SETUP_STEPS } from '../../domain/setup-checklist-steps';

describe('primeiros passos', () => {
  it('os ids da ordem são os da lista', () => {
    expect(SETUP_STEPS.map((step) => step.id)).toEqual(['project', 'prepare', 'model', 'tools']);
  });
});
