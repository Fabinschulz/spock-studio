import blockersFixture from '@contracts/fixtures/golden/engineering-blockers.json';
import { render, screen, within } from '@testing-library/react';
import { describe, expect, it, vi } from 'vitest';

import { AppProviders } from '@/shared/components';
import { blockerReportSchema, type BlockerReport } from '@/shared/schema';
import { expectNoA11yViolations } from '@/test/a11y';

import { BlockersMatrix } from '../../components/blockers-matrix';

vi.mock('@/shared/api', async (importOriginal) => ({
  ...(await importOriginal<Record<string, unknown>>()),
  openExternalLink: vi.fn()
}));

/** O relatório sai do motor (golden do teste C#); a interface só o lê, então o Zod real tem de aceitá-lo. */
const report = (): BlockerReport => blockerReportSchema.parse(blockersFixture);

const renderMatrix = (value: BlockerReport) =>
  render(
    <AppProviders>
      <BlockersMatrix report={value} />
    </AppProviders>
  );

describe('BlockersMatrix', () => {
  it('lê o golden do motor com o schema da interface', () => {
    expect(() => blockerReportSchema.parse(blockersFixture)).not.toThrow();
  });

  it('mostra a matriz com item, origem, estado, impacto e ação, e separa as categorias', () => {
    renderMatrix(report());

    const table = screen.getByRole('table', { name: 'Bloqueantes e pendências' });
    for (const header of ['Item', 'Origem', 'Estado', 'Impacto', 'Ação necessária']) {
      expect(within(table).getByRole('columnheader', { name: header })).toBeInTheDocument();
    }
    const rows = within(table).getAllByRole('row').slice(1);
    expect(rows).toHaveLength(report().items.length);
    expect(within(table).getAllByText('Bloqueio confirmado').length).toBe(report().counts.confirmedBlocks);
    expect(within(table).getAllByText('Dependência pendente').length).toBe(report().counts.pendingDependencies);
  });

  it('resume os totais por categoria e diz de qual atividade se trata', () => {
    renderMatrix(report());

    const counts = screen.getByRole('list', { name: 'Resumo por categoria' });
    expect(within(counts).getByText(/bloqueios confirmados/)).toBeInTheDocument();
    expect(within(counts).getByText(/dependências pendentes/)).toBeInTheDocument();
    expect(screen.getByText(/tarefa APP-12/)).toBeInTheDocument();
  });

  it('guarda a evidência de cada item, com o trecho e o lugar de onde veio', () => {
    renderMatrix(report());

    expect(screen.getAllByText('Evidência').length).toBe(report().items.length);
    expect(screen.getAllByText(/aguardando resposta do cliente sobre o valor mínimo/).length).toBeGreaterThanOrEqual(1);
  });

  it('lista as fontes consultadas e diz a que não pôde ser lida', () => {
    renderMatrix(report());

    const disclosure = screen.getByText('Fontes consultadas').closest('details');
    expect(disclosure).not.toBeNull();
    const consulted = within(disclosure as HTMLElement);
    for (const source of report().sources) expect(consulted.getByText(source.label)).toBeInTheDocument();
    // O Harness não estava disponível na rodada do golden: a matriz diz isso em vez de contar como "sem achados".
    expect(consulted.getByText(/Indisponível/)).toBeInTheDocument();
  });

  it('sem itens, diz que nada foi achado nas fontes lidas em vez de calar ou inventar', () => {
    renderMatrix({
      ...report(),
      items: [],
      counts: {
        confirmedBlocks: 0,
        pendingDependencies: 0,
        risks: 0,
        validationsNotRun: 0,
        insufficientInfo: 0,
        total: 0
      },
      otherInProject: 0
    });

    expect(screen.getByText('Nenhum bloqueio nem pendência nas fontes consultadas')).toBeInTheDocument();
    expect(screen.queryByRole('table')).not.toBeInTheDocument();
    expect(screen.getByText('Fontes consultadas')).toBeInTheDocument();
  });

  it('não tem violações de acessibilidade', async () => {
    const { container } = renderMatrix(report());
    await expectNoA11yViolations(container);
  });
});
