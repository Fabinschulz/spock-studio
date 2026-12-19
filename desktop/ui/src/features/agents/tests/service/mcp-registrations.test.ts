import { beforeEach, describe, expect, it } from 'vitest';

import { readMcpRegistrations, recordMcpRegistration } from '../../service/mcp-registrations';

describe('registro do MCP feito pela tela', () => {
  beforeEach(() => window.localStorage.clear());

  it('guarda por projeto e por ferramenta', () => {
    recordMcpRegistration('p-1', 'claude-code', new Date('2026-12-10T12:00:00Z'));
    recordMcpRegistration('p-1', 'cursor', new Date('2026-12-10T12:05:00Z'));
    recordMcpRegistration('p-2', 'codex', new Date('2026-12-10T12:10:00Z'));

    expect(readMcpRegistrations('p-1')).toEqual([
      { ide: 'claude-code', at: '2026-12-10T12:00:00.000Z' },
      { ide: 'cursor', at: '2026-12-10T12:05:00.000Z' }
    ]);
    expect(readMcpRegistrations('p-2')).toHaveLength(1);
    expect(readMcpRegistrations('p-3')).toEqual([]);
  });

  it('registrar de novo troca a data em vez de repetir a ferramenta', () => {
    recordMcpRegistration('p-1', 'claude-code', new Date('2026-12-10T12:00:00Z'));
    recordMcpRegistration('p-1', 'claude-code', new Date('2026-12-11T09:00:00Z'));

    expect(readMcpRegistrations('p-1')).toEqual([{ ide: 'claude-code', at: '2026-12-11T09:00:00.000Z' }]);
  });

  it('um conteúdo guardado fora do formato é ignorado', () => {
    window.localStorage.setItem('spock.ide.registered.p-1', '{ não é json');
    expect(readMcpRegistrations('p-1')).toEqual([]);

    window.localStorage.setItem('spock.ide.registered.p-1', JSON.stringify([{ ide: 1 }, { ide: 'cursor', at: 'x' }]));
    expect(readMcpRegistrations('p-1')).toEqual([{ ide: 'cursor', at: 'x' }]);
  });
});
