import { describe, expect, it } from 'vitest';

import { readProjectTab, writeProjectTab } from '../../domain/project-tabs';

describe('abas do projeto na URL', () => {
  it('sem parâmetro, abre a visão geral', () => {
    expect(readProjectTab(new URLSearchParams())).toBe('overview');
  });

  it('lê cada aba pelo nome em português', () => {
    expect(readProjectTab(new URLSearchParams('aba=capacidades'))).toBe('capabilities');
    expect(readProjectTab(new URLSearchParams('aba=integracoes'))).toBe('integrations');
    expect(readProjectTab(new URLSearchParams('aba=execucoes'))).toBe('runs');
    expect(readProjectTab(new URLSearchParams('aba=governanca'))).toBe('governance');
  });

  it('um valor que não é aba cai na visão geral', () => {
    expect(readProjectTab(new URLSearchParams('aba=qualquer'))).toBe('overview');
    expect(readProjectTab(new URLSearchParams('aba=overview'))).toBe('overview');
  });

  it('escrever uma aba troca só o parâmetro dela', () => {
    expect(writeProjectTab(new URLSearchParams('x=1'), 'runs').toString()).toBe('x=1&aba=execucoes');
    expect(writeProjectTab(new URLSearchParams('x=1&aba=execucoes'), 'governance').toString()).toBe(
      'x=1&aba=governanca'
    );
  });

  it('a visão geral é a aba sem parâmetro', () => {
    expect(writeProjectTab(new URLSearchParams('aba=capacidades&x=1'), 'overview').toString()).toBe('x=1');
  });
});
