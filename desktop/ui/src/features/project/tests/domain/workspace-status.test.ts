import { describe, expect, it } from 'vitest';

import type { HarnessStatus, ProjectArchitecture, ProjectKnowledge } from '@/shared/schema';

import { architectureStatusText, harnessStatusText, knowledgeStatusText } from '../../domain/workspace-status';

const harness = (overrides: Partial<HarnessStatus>) =>
  ({ applied: true, lockReadable: true, intact: 9, modified: 0, missing: 0, ...overrides }) as HarnessStatus;

describe('harnessStatusText', () => {
  it('conta o que está íntegro e soma modificado à mão e ausente em "pedem atenção"', () => {
    expect(harnessStatusText(harness({ modified: 1, missing: 1 }))).toBe('9 componentes íntegros, 2 pedem atenção');
  });

  it('concorda no singular e não fala de atenção quando nada a pede', () => {
    expect(harnessStatusText(harness({ intact: 1, modified: 1 }))).toBe('1 componente íntegro, 1 pede atenção');
    expect(harnessStatusText(harness({}))).toBe('9 componentes íntegros');
  });

  it('sem Harness aplicado ou com o lock ilegível, não conta componente nenhum', () => {
    expect(harnessStatusText(harness({ applied: false }))).toBe('Harness ainda não aplicado');
    expect(harnessStatusText(harness({ lockReadable: false }))).toBe('Lock do Harness ilegível');
  });
});

describe('knowledgeStatusText', () => {
  const knowledge = (overrides: Partial<ProjectKnowledge>) =>
    ({ indexState: 'read', indexed: 42, ...overrides }) as ProjectKnowledge;

  it('diz quantos arquivos estão no índice quando ele foi lido', () => {
    expect(knowledgeStatusText(knowledge({}))).toBe('42 arquivos no índice');
    expect(knowledgeStatusText(knowledge({ indexed: 1 }))).toBe('1 arquivo no índice');
  });

  it('sem a leitura do índice, não inventa a contagem', () => {
    expect(knowledgeStatusText(knowledge({ indexState: 'runtimeStopped' }))).toBe('Índice sem leitura agora');
  });
});

describe('architectureStatusText', () => {
  const NOW = new Date('2026-12-19T15:00:00').getTime();
  const architecture = (assessment: unknown) =>
    ({ report: { analyzedAt: '2026-12-18T09:30:00' }, assessment }) as unknown as ProjectArchitecture;

  it('sem avaliação gravada, diz que ainda não há', () => {
    expect(architectureStatusText(architecture(null), NOW)).toBe('Sem avaliação ainda');
  });

  it('com avaliação, diz o estado dela e a data da última análise do código, que é a única que a tela tem', () => {
    expect(architectureStatusText(architecture({ valid: true }), NOW)).toBe(
      'Avaliação conferida · código analisado ontem às 09:30'
    );
    expect(architectureStatusText(architecture({ valid: false }), NOW)).toBe(
      'Avaliação com verificações falhando · código analisado ontem às 09:30'
    );
  });
});
