import type { ProjectHarness } from '@/shared/schema';
import { describe, expect, it } from 'vitest';

import { branchFor, buildAgentPrompt, taskOf } from '../../domain/agent-handoff';
import { harnessBrief } from '../../domain/harness-brief';

const none: ProjectHarness = {
  projectId: 'p-1',
  state: 'absent',
  instructions: [],
  skills: [],
  agents: [],
  rules: [],
  gates: [],
  hooks: false,
  specCycle: false,
  managedBySpock: false
};

const full: ProjectHarness = {
  ...none,
  state: 'configured',
  instructions: ['.claude/CLAUDE.md'],
  skills: ['tlc-spec-driven'],
  agents: ['verificador', 'revisor'],
  rules: ['dotnet'],
  gates: ['scripts/check_commit.py', 'scripts/harness_lint.py'],
  specCycle: true
};

describe('trecho do harness no pedido ao agente', () => {
  it('com harness completo, torna obrigatório ler as instruções, seguir o ciclo e rodar os gates', () => {
    const text = harnessBrief(full).join('\n');

    expect(text).toContain('HARNESS DO PROJETO (obrigatório');
    expect(text).toContain('instruções para o agente (.claude/CLAUDE.md)');
    expect(text).toContain('1 skill (tlc-spec-driven)');
    expect(text).toContain('2 agentes (verificador, revisor)');
    expect(text).toContain('ciclo de especificação em .specs/');
    expect(text).toContain('leia por inteiro as instruções do projeto (.claude/CLAUDE.md)');
    expect(text).toContain('Rode os gates do projeto');
    expect(text).toContain('scripts/check_commit.py, scripts/harness_lint.py');
    expect(text).toContain('nunca enfraqueça, pule nem apague teste ou gate');
    expect(text).toContain('o harness vence, exceto');
    expect(text).toContain('não fazer merge');
  });

  it('só com o arquivo de instruções não inventa gates', () => {
    const text = harnessBrief({ ...none, state: 'minimal', instructions: ['AGENTS.md'] }).join('\n');

    expect(text).toContain('leia por inteiro as instruções do projeto (AGENTS.md)');
    expect(text).not.toContain('Rode os gates');
    expect(text).toContain('Rode as verificações que as instruções do projeto pedem');
  });

  it('sem harness, diz que não há e manda seguir o código existente', () => {
    const text = harnessBrief(none).join('\n');

    expect(text).toContain('não encontrou instruções');
    expect(text).toContain('não invente processo novo');
    expect(text).not.toContain('obrigatório');
  });

  it('sem saber (leitura falhou), pede só que leia as instruções se existirem', () => {
    const text = harnessBrief(null).join('\n');

    expect(text).toContain('Se o projeto tiver instruções para o agente');
    expect(text).not.toContain('não encontrou');
  });

  it('lista no máximo seis nomes e marca o resto', () => {
    const many = Array.from({ length: 9 }, (_, index) => `skill-${index}`);
    const text = harnessBrief({ ...full, skills: many }).join('\n');

    expect(text).toContain('9 skills (skill-0, skill-1, skill-2, skill-3, skill-4, skill-5, …)');
  });

  it('com o Harness do Spock fora da base, diz que o Spock o leva num commit à parte e manda não apagar nem recriar', () => {
    const text = harnessBrief({
      ...full,
      versioning: { state: 'missing', missingFiles: ['spock.yaml', '.mcp.json'], message: 'texto do motor' }
    }).join('\n');

    expect(text).toContain('ATENÇÃO (H3)');
    expect(text).toContain('(spock.yaml, .mcp.json) não está versionado na base da tarefa');
    expect(text).toContain('O Spock o leva para a branch da tarefa, num commit à parte');
    expect(text).toContain('Não o apague, não o recrie e não o misture ao código da tarefa');
    expect(text).toContain('pare e avise a pessoa');
  });

  it('com o Harness versionado, ou sem saber, o pedido não ganha o aviso', () => {
    for (const versioning of [
      { state: 'versioned' as const, missingFiles: [], message: '' },
      { state: 'unknown' as const, missingFiles: [], message: '' },
      null
    ]) {
      expect(harnessBrief({ ...full, versioning }).join('\n')).not.toContain('ATENÇÃO (H3)');
    }
  });

  it('o texto da interface não usa travessão', () => {
    const missing = { ...full, versioning: { state: 'missing' as const, missingFiles: ['spock.yaml'], message: '' } };
    for (const harness of [null, none, full, missing])
      expect(harnessBrief(harness).join('\n')).not.toMatch(/[\u2014\u2013]/);
  });

  it('entra no pedido ao agente antes das regras de como trabalhar', () => {
    const task = taskOf('Atuar na tarefa APP-123: Corrigir o timeout');
    const text = buildAgentPrompt({
      runId: 'run-9',
      goal: 'Atuar na tarefa APP-123: Corrigir o timeout',
      task,
      branch: branchFor(task, 'run-9'),
      summary: null,
      impact: null,
      harness: full
    });

    expect(text.indexOf('HARNESS DO PROJETO')).toBeGreaterThan(-1);
    expect(text.indexOf('HARNESS DO PROJETO')).toBeLessThan(text.indexOf('COMO TRABALHAR:'));
  });
});
