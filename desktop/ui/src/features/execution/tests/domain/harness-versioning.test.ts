import type { ProjectHarness } from '@/shared/schema';
import { describe, expect, it } from 'vitest';

import { harnessNotVersioned, missingFilesText } from '../../domain/harness-versioning';

const harness: ProjectHarness = {
  projectId: 'p-1',
  state: 'configured',
  instructions: ['CLAUDE.md'],
  skills: [],
  agents: [],
  rules: [],
  gates: [],
  hooks: true,
  specCycle: false,
  managedBySpock: true
};

describe('Harness do Spock na base da tarefa', () => {
  it('só "faltando" vira aviso, com os arquivos e o texto do motor', () => {
    const notice = harnessNotVersioned({
      ...harness,
      versioning: {
        state: 'missing',
        missingFiles: ['spock.yaml', '.mcp.json'],
        message: 'Commite o Harness em develop.'
      }
    });

    expect(notice).toEqual({ files: ['spock.yaml', '.mcp.json'], message: 'Commite o Harness em develop.' });
  });

  it('versionado, sem Harness aplicado, sem saber e motor antigo não avisam', () => {
    for (const state of ['versioned', 'not_applied', 'unknown'] as const) {
      expect(harnessNotVersioned({ ...harness, versioning: { state, missingFiles: [], message: '' } })).toBeNull();
    }
    expect(harnessNotVersioned({ ...harness, versioning: null })).toBeNull();
    expect(harnessNotVersioned(harness)).toBeNull();
    expect(harnessNotVersioned(null)).toBeNull();
  });

  it('lista no máximo seis nomes e conta o resto', () => {
    const files = Array.from({ length: 9 }, (_, index) => `f${index}`);

    expect(missingFilesText(files.slice(0, 2))).toBe('f0, f1');
    expect(missingFilesText(files)).toBe('f0, f1, f2, f3, f4, f5 e mais 3');
  });
});
