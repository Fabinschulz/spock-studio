import { describe, expect, it } from 'vitest';

import { buildAgentPrompt } from '../../domain/agent-handoff';
import { splitPromptSections } from '../../domain/prompt-sections';

const input = {
  runId: 'run-1',
  goal: 'Atuar na tarefa APP-123: Corrigir o timeout',
  task: { key: 'APP-123', title: 'Corrigir o timeout' },
  branch: 'spock/fix/APP-123-corrigir-o-timeout',
  summary: 'Uma etapa.',
  impact: { schema: 'engineering.impact.v1', areas: ['servico'], risks: [], evidence: [] },
  taskId: 'tsk-1'
} as unknown as Parameters<typeof buildAgentPrompt>[0];

describe('splitPromptSections', () => {
  it('lê o pedido ao agente por seções sem mudar uma letra do texto', () => {
    const prompt = buildAgentPrompt(input);

    const sections = splitPromptSections(prompt);

    expect(sections.map((section) => section.text).join('\n')).toBe(prompt);
  });

  it('reconhece as seções do pedido na ordem em que aparecem', () => {
    const ids = splitPromptSections(buildAgentPrompt(input)).map((section) => section.id);

    expect(ids).toEqual([
      'intro',
      'task',
      'original',
      'analysis',
      'slice',
      'harness',
      'reading',
      'autonomy',
      'cycle',
      'progress',
      'steps',
      'evidence',
      'finish'
    ]);
  });

  it('TAREFA DO CICLO não é lida como TAREFA, e cada seção conta as linhas com texto', () => {
    const sections = splitPromptSections('Abre\n\nTAREFA: A - b\n\nTAREFA DO CICLO: tsk-1.\nConsulte.\n');

    expect(sections.map((section) => section.id)).toEqual(['intro', 'task', 'cycle']);
    expect(sections[2]).toMatchObject({ lines: 2 });
  });

  it('um texto sem nenhum título conhecido é uma seção só', () => {
    expect(splitPromptSections('Qualquer coisa\nem duas linhas')).toEqual([
      expect.objectContaining({ id: 'intro', lines: 2 })
    ]);
  });
});
