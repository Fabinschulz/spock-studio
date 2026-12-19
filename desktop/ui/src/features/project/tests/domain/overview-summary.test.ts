import { describe, expect, it } from 'vitest';

import type { Discovery } from '@/shared/schema';

import { capabilityTotals, countManaged, gitMetric, stackMetric } from '../../domain/overview-summary';

const entry = (name: string, managed: boolean) => ({ name, path: `.claude/${name}`, managed, issue: null });
const withInventory = (inventory: Partial<Discovery['inventory']>) =>
  ({
    inventory: { agents: [], skills: [], hooks: [], rules: [], mcpServers: [], evals: [], ...inventory }
  }) as Discovery;

describe('capabilityTotals', () => {
  it('soma os seis tipos: gerenciadas sobre o total', () => {
    const discovery = withInventory({
      agents: [entry('a', true), entry('b', false)],
      skills: [entry('c', true)],
      evals: [entry('d', true), entry('e', false), entry('f', false)]
    });
    expect(capabilityTotals(discovery)).toEqual({ managed: 3, total: 6 });
    expect(countManaged(discovery)).toBe(3);
  });

  it('sem nada nos seis tipos, é zero de zero', () => {
    expect(capabilityTotals(withInventory({}))).toEqual({ managed: 0, total: 0 });
  });
});

const git = (over: Partial<Parameters<typeof gitMetric>[0]>) => ({
  isRepository: true,
  hasUncommittedChanges: false,
  changedPaths: [],
  ...over
});
const stack = (name: string, version: string | null = null) =>
  ({ id: name, name, root: '.', version, confidence: 'high', evidence: [], notes: [] }) as Parameters<
    typeof stackMetric
  >[0][number];

describe('gitMetric', () => {
  it('pasta sem repositório', () => {
    expect(gitMetric(git({ isRepository: false, hasUncommittedChanges: null }))).toMatchObject({
      value: 'Sem git',
      warn: false
    });
  });

  it('repositório limpo', () => {
    expect(gitMetric(git({}))).toMatchObject({ value: 'Limpo', warn: false });
  });

  it('conta os arquivos mudados e pede atenção', () => {
    expect(gitMetric(git({ hasUncommittedChanges: true, changedPaths: ['a'] }))).toMatchObject({
      value: '1 alteração',
      warn: true
    });
    expect(gitMetric(git({ hasUncommittedChanges: true, changedPaths: ['a', 'b'] }))).toMatchObject({
      value: '2 alterações',
      warn: true
    });
  });

  it('mudança sem lista de arquivos não inventa um número', () => {
    expect(gitMetric(git({ hasUncommittedChanges: true }))).toMatchObject({ value: 'Com mudanças', warn: true });
  });
});

describe('stackMetric', () => {
  it('sem stack detectada', () => {
    expect(stackMetric([])).toMatchObject({ value: 'Nenhuma' });
  });

  it('uma stack: o nome é o valor e a versão é a dica', () => {
    expect(stackMetric([stack('.NET', 'net10.0')])).toEqual({ value: '.NET', hint: 'net10.0', warn: false });
    expect(stackMetric([stack('.NET')]).hint).toBe('Versão não declarada');
  });

  it('várias stacks: a contagem é o valor e os nomes são a dica', () => {
    expect(stackMetric([stack('.NET'), stack('React')])).toEqual({ value: '2', hint: '.NET, React', warn: false });
  });
});
