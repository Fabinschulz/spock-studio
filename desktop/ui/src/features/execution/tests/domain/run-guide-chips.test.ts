import { describe, expect, it } from 'vitest';

import { deriveGuide } from '../../domain/run-guide';
import { base, finishedWithEvidence } from '../support/run-guide-fixtures';

describe('deriveGuide · chips do resultado', () => {
  it('resume o resultado em chips curtos', () => {
    expect(deriveGuide(finishedWithEvidence()).chips).toEqual([
      { id: 'model', label: 'Sem modelo', tone: 'neutral' },
      { id: 'changes', label: 'Nada alterado', tone: 'neutral' },
      { id: 'evidence', label: '1 trecho', tone: 'neutral' }
    ]);
    expect(deriveGuide(base()).chips).toEqual([]);
  });
});
