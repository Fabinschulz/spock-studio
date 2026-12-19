import auditFixture from '@contracts/fixtures/audit/audit.json';
import { describe, expect, it } from 'vitest';

import { projectAuditTrailSchema } from '@/shared/schema';

import { formatAuditTrail } from '../../domain/format-audit';

const trail = projectAuditTrailSchema.parse(auditFixture);

describe('trilha em texto', () => {
  it('uma linha por entrada, com a data, a categoria pelo nome que a tela usa e a origem', () => {
    const text = formatAuditTrail(trail.entries, trail.categories);

    expect(text.split('\n')[0]).toBe(
      `Trilha de auditoria: ${trail.entries.length} entradas, da mais recente à mais antiga.`
    );
    expect(text).toContain('- 2026-11-10T12:00:00+00:00 · Acesso a fontes · Fonte desvinculada do projeto: acme/app');
    expect(text).toContain('  O que estava sincronizado dela foi apagado deste computador.');
    expect(text).toContain('  Origem: arquivo de auditoria, linha 10');
    expect(text).toMatch(/Origem: diário da execução ex-000000000001/);
  });

  it('uma categoria que a lista não conhece aparece pelo id, e uma entrada só é "entrada" no singular', () => {
    const text = formatAuditTrail([{ ...trail.entries[0]!, category: 'nova' }], []);

    expect(text).toContain('Trilha de auditoria: 1 entrada, da mais recente');
    expect(text).toContain('· nova ·');
  });
});
