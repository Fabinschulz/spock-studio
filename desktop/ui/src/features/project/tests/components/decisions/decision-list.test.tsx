import destinationDecisions from '@contracts/fixtures/engineering/modernization-destination-decisions.json';
import decisionList from '@contracts/fixtures/management/decision-list.json';
import { render, screen, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { describe, expect, it } from 'vitest';

import { AppProviders } from '@/shared/components';
import { decisionListSchema, type DecisionSummary } from '@/shared/schema';
import { expectNoA11yViolations } from '@/test/a11y';

import { DecisionList } from '../../../components/decisions/decision-list';
import { DECISION_ROW_CAP } from '../../../components/decisions/decision-table';

const NOW = Date.parse('2026-12-19T12:00:00Z');
const DAY = 24 * 60 * 60 * 1000;
const base = decisionListSchema.parse(decisionList).decisions[0]!;

const make = (id: string, title: string, ageDays: number, origin: string | null): DecisionSummary => ({
  ...base,
  id,
  title,
  runs: [],
  recordedAt: new Date(NOW - ageDays * DAY).toISOString(),
  origin
});

const renderList = (decisions: DecisionSummary[]) =>
  render(
    <AppProviders>
      <DecisionList decisions={decisions} now={NOW} />
    </AppProviders>
  );

const rowsOf = () => within(screen.getByRole('table')).getAllByRole('row').slice(1);

describe('Decisões registradas · tabela', () => {
  const decisions = [
    make('d1', 'Adiar a release', 1, 'manual'),
    make('d2', 'Modernização S1: Prender o comportamento', 10, 'modernization'),
    make('d3', 'Decisão antiga', 60, null)
  ];

  it('lista uma linha por decisão, com a origem que o motor deu e "Sem dado" onde ele não deu', () => {
    renderList(decisions);

    const rows = rowsOf().map((row) => row.textContent);
    expect(rows).toHaveLength(3);
    expect(rows[0]).toContain('Adiar a release');
    expect(rows[0]).toContain('Registrada por uma pessoa');
    expect(rows[0]).toContain('Nenhuma');
    expect(rows[1]).toContain('Plano de modernização');
    expect(rows[2]).toContain('Sem dado');
  });

  it('filtra por origem e por período, mostra o que filtra e limpa tudo de uma vez', async () => {
    const user = userEvent.setup();
    renderList(decisions);

    await user.click(
      within(screen.getByRole('group', { name: 'Filtrar decisões por origem' })).getByRole('button', {
        name: /Plano de modernização/
      })
    );
    expect(rowsOf()).toHaveLength(1);
    expect(screen.getByText('1 de 3 decisões')).toBeVisible();

    await user.click(
      within(screen.getByRole('group', { name: 'Filtrar decisões por período' })).getByRole('button', {
        name: /Últimos 7 dias/
      })
    );
    expect(screen.getByText(/Nenhuma decisão com estes filtros/)).toBeVisible();
    expect(screen.queryByRole('table')).toBeNull();

    await user.click(screen.getByRole('button', { name: /Limpar/ }));
    expect(rowsOf()).toHaveLength(3);
  });

  it('abrir a linha mostra o texto, o motivo, as execuções ligadas e quantos fatos do dia ficaram guardados', async () => {
    const user = userEvent.setup();
    renderList([{ ...base, origin: 'manual' }]);

    const toggle = screen.getByRole('button', { name: 'Adiar a release' });
    expect(toggle).toHaveAttribute('aria-expanded', 'false');
    await user.click(toggle);

    expect(toggle).toHaveAttribute('aria-expanded', 'true');
    expect(screen.getByText('Adiar a release 1.0 em uma semana.')).toBeVisible();
    expect(screen.getByText('Por quê: Três itens bloqueados.')).toBeVisible();
    expect(screen.getByText(/^Execuções relacionadas: .+\(.+\), .+\(.+\)\.$/)).toBeVisible();
    expect(screen.getByText('2 fatos do dia guardados com a decisão.')).toBeVisible();

    await user.click(toggle);
    expect(screen.queryByText('Adiar a release 1.0 em uma semana.')).toBeNull();
  });

  it('a decisão do destino abre com os campos estruturados, "Sem dado" onde falta e quem substitui quem', async () => {
    const user = userEvent.setup();
    renderList(decisionListSchema.parse(destinationDecisions).decisions);

    const rows = rowsOf().map((row) => row.textContent);
    expect(rows[0]).toContain('Destino da modernização');

    await user.click(screen.getByRole('button', { name: /Node\.js 26/ }));
    const current = within(screen.getByRole('table', { name: 'Versões candidatas do destino' }));
    const node = within(current.getByRole('row', { name: /^Node\.js/ }));
    expect(node.getByText('LTS')).toBeVisible();
    expect(node.getByText('Suporte ativo')).toBeVisible();
    expect(node.getByText('30/04/2029')).toBeVisible();
    expect(node.getByText('26 (é a candidata)')).toBeVisible();
    expect(
      within(current.getByRole('row', { name: /^Flutter/ })).getByText('Sem dado (tecnologia fora do catálogo)')
    ).toBeVisible();
    expect(screen.getByText('Substitui a decisão dec-000000000001.')).toBeVisible();

    await user.click(screen.getByRole('button', { name: /Node\.js 24/ }));
    expect(screen.getByText('Substituída por dec-000000000002: não é mais o destino que vale.')).toBeVisible();
    const previous = within(screen.getByRole('table', { name: 'Versões candidatas do destino' }));
    expect(within(previous.getByRole('row', { name: /^Node\.js/ })).getByText('Em manutenção')).toBeVisible();
    expect(
      within(previous.getByRole('row', { name: /^Node\.js/ })).getByText('26 (a candidata é outra)')
    ).toBeVisible();
    expect(screen.getByText('PostgreSQL 16 gerenciado')).toBeVisible();
    expect(screen.getByText('Angular 22: Ninguém da equipe conhece.')).toBeVisible();
    expect(screen.getByText('Loja Web (p-000000000002)')).toBeVisible();
  });

  it('passa de trinta decisões: mostra as trinta primeiras e o resto entra por "Ver mais"', async () => {
    const user = userEvent.setup();
    renderList(
      Array.from({ length: DECISION_ROW_CAP + 5 }, (_, index) => make(`d${index}`, `Decisão ${index}`, index, 'manual'))
    );

    expect(rowsOf()).toHaveLength(DECISION_ROW_CAP);
    expect(screen.getByText(`Mostrando ${DECISION_ROW_CAP} de ${DECISION_ROW_CAP + 5} decisões.`)).toBeVisible();

    await user.click(screen.getByRole('button', { name: 'Ver mais 5' }));
    expect(rowsOf()).toHaveLength(DECISION_ROW_CAP + 5);
  });

  it('não tem violações de acessibilidade', async () => {
    const { container } = renderList(decisions);
    await expectNoA11yViolations(container);
  });
});
