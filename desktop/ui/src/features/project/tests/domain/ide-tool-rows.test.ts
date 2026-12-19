import { describe, expect, it } from 'vitest';

import { ideDiagnosticsSchema } from '@/shared/schema';
import { diagnosticsFixture } from '@/test/ide-diagnostics-fixture';

import { ideToolRows } from '../../domain/ide-tool-rows';

const NOW = Date.parse('2026-12-19T12:00:00Z');
const rows = ideToolRows(ideDiagnosticsSchema.parse(diagnosticsFixture()), NOW);

describe('ferramentas de IA do projeto', () => {
  it('uma linha por ferramenta, na ordem do motor', () => {
    expect(rows.map((row) => row.id)).toEqual(['claude-code', 'cursor', 'codex']);
  });

  it('diz a última consulta com o tipo e a ferramenta MCP chamada', () => {
    expect(rows[0]!.lastQuery).toMatch(/^Última consulta .+ \(ferramenta MCP: spock_project_briefing\)$/);
  });

  it('sem consulta registrada, diz isso', () => {
    expect(rows.find((row) => row.id === 'codex')!.lastQuery).toBe('Nenhuma consulta registrada neste projeto');
  });

  it('leva as divergências no texto do motor e o estado de configuração', () => {
    const cursor = rows.find((row) => row.id === 'cursor')!;
    expect(cursor.divergences.length).toBeGreaterThan(0);
    expect(rows.find((row) => row.id === 'codex')!.configured).toBe(false);
  });
});
