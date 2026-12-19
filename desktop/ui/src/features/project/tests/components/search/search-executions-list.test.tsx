import listFixture from '@contracts/fixtures/engineering/search-executions-list.json';
import { render, screen, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { describe, expect, it, vi } from 'vitest';

import { AppProviders } from '@/shared/components';
import { searchExecutionListSchema, type SearchExecutionSummary } from '@/shared/schema';
import { expectNoA11yViolations } from '@/test/a11y';

import { SearchExecutionsTable } from '../../../components/search/search-executions-table';

const template = searchExecutionListSchema.parse(listFixture).executions[0]!;

const OUTCOMES = ['delivered', 'empty', 'withheld'] as const;

/**
 * 60 buscas sintéticas, só para este teste, da mais nova para a mais antiga. Desfecho gira entre três (20 de cada),
 * a origem alterna (30 de cada) e o texto é: nenhum quando o índice é múltiplo de 5 (12 buscas), "Decisão de frete N"
 * quando é múltiplo de 7 e não de 5 (7 buscas), "consulta N" nas demais.
 */
const synthetic: SearchExecutionSummary[] = Array.from({ length: 60 }, (_, index) => ({
  ...template,
  id: `srch-synthetic-${String(index).padStart(4, '0')}`,
  executedAt: new Date(Date.UTC(2026, 11, 7, 12, 0, 0) - index * 60_000).toISOString(),
  outcome: OUTCOMES[index % 3]!,
  origin: index % 2 === 0 ? 'ide.search' : 'app.search',
  query: index % 5 === 0 ? null : index % 7 === 0 ? `Decisão de frete ${index}` : `consulta ${index}`
}));

const renderTable = (executions: SearchExecutionSummary[] = synthetic, stored: number = executions.length) => {
  const onInspect = vi.fn();
  const view = render(
    <AppProviders>
      <SearchExecutionsTable executions={executions} stored={stored} selectedId={null} onInspect={onInspect} />
    </AppProviders>
  );
  return { ...view, onInspect };
};

const bodyRows = () =>
  within(screen.getByRole('region', { name: 'Buscas guardadas' }))
    .getAllByRole('row')
    .slice(1);
const status = () => screen.getByRole('status');
const inspectFor = (text: string) => screen.queryByRole('button', { name: new RegExp(`: ${text}$`) });

describe('Conhecimento · Busca · lista de buscas guardadas', () => {
  it('mostra 25 por página, diz de onde a onde vai e passa no axe', async () => {
    const { container } = renderTable();

    expect(bodyRows()).toHaveLength(25);
    expect(status()).toHaveTextContent('Buscas 1 a 25 de 60. Página 1 de 3.');
    expect(inspectFor('consulta 1')).toBeInTheDocument();
    expect(inspectFor('consulta 26')).not.toBeInTheDocument();
    const pager = screen.getByRole('navigation', { name: 'Páginas das buscas guardadas' });
    expect(within(pager).getByRole('button', { name: 'Página anterior' })).toBeDisabled();
    expect(within(pager).getByRole('button', { name: 'Próxima página' })).toBeEnabled();
    expect(pager).toHaveTextContent('Página 1 de 3');
    await expectNoA11yViolations(container);
  });

  it('a próxima página traz as seguintes, e na última o botão desliga e o foco não se perde', async () => {
    const user = userEvent.setup();
    renderTable();

    await user.click(screen.getByRole('button', { name: 'Próxima página' }));
    expect(status()).toHaveTextContent('Buscas 26 a 50 de 60. Página 2 de 3.');
    expect(bodyRows()).toHaveLength(25);
    expect(inspectFor('consulta 26')).toBeInTheDocument();
    expect(inspectFor('consulta 1')).not.toBeInTheDocument();
    // O botão que o teclado acabou de usar continua com o foco enquanto ainda vale.
    expect(screen.getByRole('button', { name: 'Próxima página' })).toHaveFocus();

    await user.click(screen.getByRole('button', { name: 'Próxima página' }));
    expect(status()).toHaveTextContent('Buscas 51 a 60 de 60. Página 3 de 3.');
    expect(bodyRows()).toHaveLength(10);
    expect(screen.getByRole('button', { name: 'Próxima página' })).toBeDisabled();
    // Ele acabou de desligar: o foco passa ao botão ao lado, não vai para o início da tela.
    expect(screen.getByRole('button', { name: 'Página anterior' })).toHaveFocus();

    await user.click(screen.getByRole('button', { name: 'Página anterior' }));
    expect(status()).toHaveTextContent('Buscas 26 a 50 de 60. Página 2 de 3.');
  });

  it('o filtro vale para todas as buscas, não só a página à vista, e volta à primeira página', async () => {
    const user = userEvent.setup();
    renderTable();
    await user.click(screen.getByRole('button', { name: 'Próxima página' }));
    expect(status()).toHaveTextContent('Página 2 de 3');

    await user.click(
      within(screen.getByRole('group', { name: 'Filtrar por desfecho' })).getByRole('button', { name: /Nada casou/ })
    );

    // 20 buscas de desfecho "empty", todas numa página só: o filtro olhou as 60, e a página voltou à primeira.
    expect(status()).toHaveTextContent('Buscas 1 a 20 de 20, entre 60 guardadas. Página 1 de 1.');
    expect(bodyRows()).toHaveLength(20);
    for (const row of bodyRows()) expect(row).toHaveTextContent('Nada casou');
    expect(screen.queryByRole('navigation', { name: 'Páginas das buscas guardadas' })).not.toBeInTheDocument();
  });

  it('os critérios se combinam e cada opção diz quantas buscas daria com os outros em vigor', async () => {
    const user = userEvent.setup();
    renderTable();

    await user.click(
      within(screen.getByRole('group', { name: 'Filtrar por origem' })).getByRole('button', {
        name: /IDE · search_project/
      })
    );
    // 30 buscas da IDE: os desfechos giram em três, então são 10 de cada.
    expect(status()).toHaveTextContent('Buscas 1 a 25 de 30, entre 60 guardadas. Página 1 de 2.');
    const outcomes = screen.getByRole('group', { name: 'Filtrar por desfecho' });
    expect(within(outcomes).getByRole('button', { name: /Entregou/ })).toHaveTextContent('10');
    expect(within(outcomes).getByRole('button', { name: /Nada casou/ })).toHaveTextContent('10');

    await user.click(within(outcomes).getByRole('button', { name: /Tudo retido/ }));
    expect(status()).toHaveTextContent('Buscas 1 a 10 de 10, entre 60 guardadas. Página 1 de 1.');
    for (const row of bodyRows()) {
      expect(row).toHaveTextContent('Tudo retido');
      expect(row).toHaveTextContent('IDE · search_project');
    }
  });

  it('o texto da consulta filtra sem distinguir acento e maiúscula, e avisa das buscas sem texto guardado', async () => {
    const user = userEvent.setup();
    renderTable();

    await user.type(screen.getByRole('searchbox', { name: 'Buscar no texto das consultas' }), 'DECISAO');

    expect(status()).toHaveTextContent('Buscas 1 a 7 de 7, entre 60 guardadas. Página 1 de 1.');
    expect(bodyRows()).toHaveLength(7);
    expect(inspectFor('Decisão de frete 7')).toBeInTheDocument();
    expect(
      screen.getByText(/12 buscas guardadas não têm o texto da consulta .* elas não aparecem em busca por texto\./)
    ).toBeInTheDocument();
  });

  it('sem nenhuma busca no filtro, diz isso e o botão limpa tudo', async () => {
    const user = userEvent.setup();
    renderTable();

    await user.type(
      screen.getByRole('searchbox', { name: 'Buscas no texto das consultas'.replace('Buscas', 'Buscar') }),
      'xilofone'
    );

    expect(status()).toHaveTextContent('Nenhuma busca neste filtro, entre 60 guardadas.');
    expect(within(screen.getByRole('region', { name: 'Buscas guardadas' })).queryAllByRole('row')).toHaveLength(1);

    await user.click(screen.getByRole('button', { name: 'Limpar filtros' }));

    expect(status()).toHaveTextContent('Buscas 1 a 25 de 60. Página 1 de 3.');
    expect(screen.getByRole('searchbox', { name: 'Buscar no texto das consultas' })).toHaveValue('');
    expect(screen.queryByRole('button', { name: 'Limpar filtros' })).not.toBeInTheDocument();
  });

  it('lista curta não ganha paginador nem aviso de filtro, e a legenda ainda diz quando há mais guardadas', () => {
    renderTable(synthetic.slice(0, 4), 250);

    expect(screen.queryByRole('navigation', { name: 'Páginas das buscas guardadas' })).not.toBeInTheDocument();
    expect(status()).toHaveTextContent('Buscas 1 a 4 de 4 (250 guardadas). Página 1 de 1.');
    expect(screen.getByRole('region', { name: 'Buscas guardadas' })).toHaveTextContent(
      'As 4 mais recentes das 250 guardadas'
    );
    expect(screen.queryByRole('button', { name: 'Limpar filtros' })).not.toBeInTheDocument();
  });

  it('inspecionar continua abrindo a busca certa na página e no filtro de agora', async () => {
    const user = userEvent.setup();
    const { onInspect } = renderTable();

    await user.click(screen.getByRole('button', { name: 'Próxima página' }));
    await user.click(inspectFor('consulta 26')!);

    expect(onInspect).toHaveBeenCalledWith('srch-synthetic-0026');
  });

  it('com a lista recarregada menor, a página pedida vira a última que existe', async () => {
    const user = userEvent.setup();
    const view = renderTable();
    await user.click(screen.getByRole('button', { name: 'Próxima página' }));
    await user.click(screen.getByRole('button', { name: 'Próxima página' }));
    expect(status()).toHaveTextContent('Página 3 de 3');

    view.rerender(
      <AppProviders>
        <SearchExecutionsTable
          executions={synthetic.slice(0, 30)}
          stored={30}
          selectedId={null}
          onInspect={() => undefined}
        />
      </AppProviders>
    );

    expect(status()).toHaveTextContent('Buscas 26 a 30 de 30. Página 2 de 2.');
    expect(bodyRows()).toHaveLength(5);
  });
});
