import { describe, expect, it } from 'vitest';

import { diagnosticsFixture, ideFixture } from '@/test/ide-diagnostics-fixture';
import { ideDiagnosticsSchema } from '@/shared/schema';

import { mcpStatus } from '../../domain/mcp-status';

const diagnostics = (ides = diagnosticsFixture().ides) => ideDiagnosticsSchema.parse({ ...diagnosticsFixture(), ides });

const NOT_SEEN = [
  ideFixture({ id: 'claude-code', name: 'Claude Code', configured: false }),
  ideFixture({ id: 'cursor', name: 'Cursor', configured: false }),
  ideFixture({ id: 'codex', name: 'Codex CLI', configured: false })
];

describe('estado do MCP', () => {
  it('enquanto o motor não respondeu, só se diz que está conferindo', () => {
    expect(mcpStatus(undefined, [])).toEqual({ state: 'checking' });
  });

  it('sem resposta do motor e sem registro, não se afirma que falta', () => {
    expect(mcpStatus(null, [])).toEqual({ state: 'unknown' });
  });

  it('com o motor respondendo e nenhuma ferramenta ligada, falta configurar', () => {
    expect(mcpStatus(diagnostics(NOT_SEEN), [])).toEqual({ state: 'missing' });
  });

  it('a ferramenta que consultou o Spock conta como ligada, com a data da última consulta', () => {
    const status = mcpStatus(diagnostics(), []);

    expect(status).toEqual({
      state: 'configured',
      tools: ['Claude Code', 'Cursor'],
      lastUsedAt: '2026-10-05T13:00:00Z'
    });
  });

  it('o registro feito pela tela vale mesmo antes da primeira consulta', () => {
    const status = mcpStatus(diagnostics(NOT_SEEN), [{ ide: 'claude-code', at: '2026-12-10T12:00:00Z' }]);

    expect(status).toEqual({ state: 'configured', tools: ['Claude Code'], lastUsedAt: null });
  });

  it('o registro vale também quando o motor não respondeu, e o nome vem do catálogo', () => {
    expect(mcpStatus(null, [{ ide: 'gemini', at: '2026-12-10T12:00:00Z' }])).toEqual({
      state: 'configured',
      tools: ['Gemini CLI'],
      lastUsedAt: null
    });
  });

  it('os arquivos do Harness no projeto também contam como ligados', () => {
    const status = mcpStatus(
      diagnostics([ideFixture({ id: 'cursor', name: 'Cursor', configured: true }), NOT_SEEN[0]!]),
      []
    );

    expect(status).toEqual({ state: 'configured', tools: ['Cursor'], lastUsedAt: null });
  });
});
