import type { ProjectHarness } from '@/shared/schema';
import { describe, expect, it } from 'vitest';

import { branchFor, buildAgentPrompt, taskOf } from '../../domain/agent-handoff';
import { readinessBrief } from '../../domain/harness-brief';

const base: ProjectHarness = {
  projectId: 'p-1',
  state: 'configured',
  instructions: ['CLAUDE.md'],
  skills: [],
  agents: [],
  rules: [],
  gates: [],
  hooks: false,
  specCycle: false,
  managedBySpock: false
};

describe('prontidão da tarefa no pedido ao agente', () => {
  it('manda ler a pasta da tarefa na pasta de estado do Harness, sem tocar em .specs/ quando o projeto não tem o ciclo', () => {
    const text = readinessBrief('APP-7', base).join('\n');

    expect(text).toContain('.spock/tasks/APP-7/prontidao/');
    expect(text).toContain('.mariliz/tasks/APP-7/prontidao/');
    expect(text).toContain('requisito confirmado');
    expect(text).toContain('Não edite esses arquivos');
    expect(text).toContain('Este projeto não tem ciclo de especificação');
    expect(text).toContain('Não crie .specs/');
  });

  it('com o ciclo de especificação, leva as respostas para a tabela de premissas e para as fontes da spec, e a aprovação fica com a pessoa', () => {
    const text = readinessBrief('APP-7', { ...base, specCycle: true }).join('\n');

    expect(text).toContain('"Assumptions & Open Questions"');
    expect(text).toContain('"Confirmed?" em y');
    expect(text).toContain('"Sources"');
    expect(text).toContain('nunca marque a spec como aprovada');
  });

  it('sem saber se o projeto tem o ciclo, diz as duas possibilidades e não afirma nenhuma', () => {
    const text = readinessBrief('APP-7', null).join('\n');

    expect(text).toContain('Se o projeto tiver ciclo de especificação');
    expect(text).not.toContain('Este projeto não tem ciclo');
  });

  it('sem chave de ticket não há prontidão para citar', () => {
    expect(readinessBrief(null, base)).toEqual([]);
  });

  it('entra no pedido ao agente depois da leitura obrigatória do ticket e antes da autonomia, e sem travessão', () => {
    const task = taskOf('Atuar na tarefa APP-7: Corrigir o timeout');
    const text = buildAgentPrompt({
      runId: 'run-9',
      goal: 'Atuar na tarefa APP-7: Corrigir o timeout',
      task,
      branch: branchFor(task, 'run-9'),
      summary: null,
      impact: null,
      harness: base
    });

    expect(text.indexOf('PRONTIDÃO DA TAREFA')).toBeGreaterThan(text.indexOf('LEITURA OBRIGATÓRIA'));
    expect(text.indexOf('PRONTIDÃO DA TAREFA')).toBeLessThan(text.indexOf('AUTONOMIA:'));
    expect(readinessBrief('APP-7', base).join('\n')).not.toMatch(/[\u2014\u2013]/);
  });
});
