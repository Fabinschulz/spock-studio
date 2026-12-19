import { describe, expect, it } from 'vitest';

import type { AiTool } from '@/shared/schema';

import { describeReadiness, describeToolAvailability, toolBlurb, toolLogoProvider } from '../../domain/tool-view';

const claude: AiTool = {
  id: 'claude-code',
  name: 'Claude Code',
  binary: 'claude',
  installed: true,
  version: '2.1.0',
  harnessSupport: true
};
const cursor: AiTool = {
  ...claude,
  id: 'cursor',
  name: 'Cursor Agent',
  binary: 'cursor-agent',
  installed: false,
  version: null
};

describe('ferramentas de IA · apresentação', () => {
  it('uma instalada diz a versão; uma ausente diz o comando que não achou, sem afirmar que não está instalada', () => {
    expect(describeToolAvailability(claude)).toEqual({ label: 'Instalada', tone: 'success', detail: 'versão 2.1.0' });
    expect(describeToolAvailability({ ...claude, version: null }).detail).toBe('versão não informada');
    expect(describeToolAvailability(cursor)).toEqual({
      label: 'Não encontrada',
      tone: 'neutral',
      detail: 'comando cursor-agent não encontrado neste computador'
    });
  });

  it('cada ferramenta tem uma linha de descrição, e uma desconhecida cai no comando dela', () => {
    expect(toolBlurb(claude)).toMatch(/Anthropic/);
    expect(toolBlurb({ ...claude, id: 'novo', binary: 'novo-cli' })).toBe('Ferramenta de linha de comando (novo-cli).');
  });

  it('a marca vem do fornecedor, e o Cursor, sem marca no conjunto, usa o próprio id', () => {
    expect(toolLogoProvider(claude)).toBe('anthropic');
    expect(toolLogoProvider(cursor)).toBe('cursor');
  });

  it('diz o que falta para enviar: a ferramenta, o pedido ou os dois', () => {
    expect(describeReadiness(null, '  ')).toBe('Escolha uma ferramenta instalada e escreva o pedido para enviar.');
    expect(describeReadiness(null, 'oi')).toBe('Escolha uma ferramenta instalada para enviar.');
    expect(describeReadiness('Claude Code', '')).toBe('Escreva o pedido para enviar.');
    expect(describeReadiness('Claude Code', 'oi')).toBe(
      'Pronto: o pedido vai para Claude Code. Ctrl+Enter também envia.'
    );
  });
});
