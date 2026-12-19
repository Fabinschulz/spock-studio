import { describe, expect, it } from 'vitest';

import { AUTO_IDLE_DAYS_OPTIONS, describeLastRun } from '../../domain/auto-cleanup';

describe('limpeza automática: o que foi feito da última vez', () => {
  it('diz que ainda não rodou', () => {
    expect(describeLastRun(null)).toBe('Ainda não rodou.');
  });

  it('nomeia cada branch que saiu', () => {
    const at = '2026-12-20T12:00:00+00:00';
    const one = { workspaceId: 'a', projectName: 'p', branch: 'spock/fix/APP-1-x' };
    const two = { workspaceId: 'b', projectName: 'p', branch: 'spock/feat/APP-2-y' };

    expect(describeLastRun({ at, removed: [one], failed: [], clones: [] })).toContain(
      '1 ambiente saiu (spock/fix/APP-1-x)'
    );
    expect(describeLastRun({ at, removed: [one, two], failed: [], clones: [] })).toContain(
      '2 ambientes saíram (spock/fix/APP-1-x, spock/feat/APP-2-y)'
    );
  });

  it('nomeia cada clone que saiu', () => {
    const at = '2026-12-20T12:00:00+00:00';
    const clone = { cloneId: 'c1', repository: 'acme/projeto' };

    expect(describeLastRun({ at, removed: [], failed: [], clones: [clone] })).toContain('1 clone saiu (acme/projeto)');
    expect(
      describeLastRun({ at, removed: [], failed: [], clones: [clone, { cloneId: 'c2', repository: 'acme/outro' }] })
    ).toContain('2 clones saíram (acme/projeto, acme/outro)');
  });

  it('diz quando nada saiu e o motivo do que não pôde sair', () => {
    const at = '2026-12-20T12:00:00+00:00';

    expect(describeLastRun({ at, removed: [], failed: [], clones: [] })).toContain('nenhum ambiente saiu');
    expect(
      describeLastRun({ at, removed: [], failed: ['spock/x: pasta aberta em outro programa'], clones: [] })
    ).toContain('1 não pôde sair: spock/x: pasta aberta em outro programa');
  });

  it('as opções de idade começam na da limpeza pedida à mão, nunca abaixo', () => {
    expect(Math.min(...AUTO_IDLE_DAYS_OPTIONS)).toBe(14);
  });
});
