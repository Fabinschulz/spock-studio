import type { McpServer } from '@/shared/schema';
import { describe, expect, it } from 'vitest';

import { envBreakdown, reachBreakdown, summarizeMcp, transportInfo } from '../../domain/mcp-summary';

const server = (overrides: Partial<McpServer>): McpServer => ({
  name: 'x',
  transport: 'stdio',
  runs: 'npx',
  env: [],
  literalSecrets: [],
  ...overrides
});

describe('resumo dos servidores MCP', () => {
  it('conta por onde roda e quantos têm credencial escrita no arquivo', () => {
    const summary = summarizeMcp([
      server({ transport: 'stdio', literalSecrets: [{ where: 'env.TOKEN', why: 'x' }] }),
      server({ transport: 'stdio' }),
      server({ transport: 'http' }),
      server({ transport: 'sse' }),
      server({ transport: 'websocket' })
    ]);

    expect(summary).toEqual({ total: 5, local: 2, remote: 2, unknown: 1, withLiteralSecrets: 1 });
    expect(reachBreakdown(summary)).toBe('2 locais · 2 remotos · 1 de tipo não identificado');
  });

  it('não lista o que não existe', () => {
    expect(reachBreakdown(summarizeMcp([server({ transport: 'http' })]))).toBe('1 remoto');
    expect(reachBreakdown(summarizeMcp([]))).toBe('');
  });

  it('um tipo novo aparece como veio, sem dizer o que significa', () => {
    expect(transportInfo('websocket')).toMatchObject({ label: 'websocket', reach: 'unknown' });
  });

  it('diz quantas variáveis vêm do ambiente', () => {
    const env = [
      { name: 'A', referenced: true },
      { name: 'B', referenced: false }
    ];
    expect(envBreakdown(server({ env }))).toBe('2 variáveis · 1 vem do ambiente');
    expect(envBreakdown(server({ env: [{ name: 'A', referenced: true }] }))).toBe('1 variável · 1 vem do ambiente');
  });
});
