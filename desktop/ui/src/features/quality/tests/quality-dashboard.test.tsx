import listFixture from '@contracts/fixtures/golden/quality-list.json';
import reviewFixture from '@contracts/fixtures/golden/quality-review.json';
import { render, screen, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { MemoryRouter } from 'react-router';
import { describe, expect, it } from 'vitest';

import { ProjectSelectionProvider } from '@/features/project-selection';
import type { EngineClient } from '@/shared/api';
import { AppProviders } from '@/shared/components';
import { expectNoA11yViolations } from '@/test/a11y';

import { QualityPage } from '../quality-page';

const loja = { projectId: 'p-000000000001', displayName: 'Loja', displayPath: '~\\Loja' };

const summary = (
  id: string,
  createdAt: string,
  counts: Record<string, unknown>,
  extra: Record<string, unknown> = {}
) => ({
  ...listFixture.reviews[0],
  id,
  createdAt,
  counts: { ...listFixture.reviews[0]!.counts, ...counts },
  ...extra
});

function fakeEngine(replies: Record<string, unknown> = {}): EngineClient {
  return {
    async request(method, _params, schema) {
      const reply: Record<string, unknown> = {
        'quality.review.start': reviewFixture,
        'quality.review.detail': reviewFixture,
        'quality.review.list': listFixture,
        'quality.gates.list': { gates: [], modelAvailable: false },
        'quality.checks.list': { checks: [], runLimit: 3 },
        ...replies
      };
      return schema.parse(reply[method]);
    },
    async onEvent() {
      return () => undefined;
    }
  };
}

async function openReport(replies: Record<string, unknown> = {}) {
  const view = render(
    <AppProviders>
      <ProjectSelectionProvider picker={{ pick: vi.fn() }}>
        <MemoryRouter>
          <QualityPage client={fakeEngine(replies)} project={loja} />
        </MemoryRouter>
      </ProjectSelectionProvider>
    </AppProviders>
  );
  await userEvent.click(await screen.findByRole('button', { name: 'Revisar alterações locais' }));
  await screen.findByRole('region', { name: 'Panorama' });
  return view;
}

describe('painel da revisão', () => {
  it('conta só o que o motor devolveu: o que não rodou não vira aprovado e não há nota inventada', async () => {
    const { container } = await openReport();

    const kpis = screen.getByRole('list', { name: 'Indicadores da revisão' });
    expect(within(kpis).getByRole('button', { name: 'Verificações: 8. Ver por dimensão' })).toBeInTheDocument();
    // Duas com ressalvas e nenhuma aprovada limpa; as cinco que não rodaram ficam fora.
    expect(within(kpis).getByRole('button', { name: 'Aprovadas: 2. Ver por dimensão' })).toBeInTheDocument();
    expect(within(kpis).getByRole('button', { name: 'Sem resultado: 5. Ver por dimensão' })).toBeInTheDocument();
    expect(within(kpis).getByRole('button', { name: /^Concluídas: 38 ?%/ })).toBeInTheDocument();
    expect(within(kpis).getByRole('button', { name: 'Críticos: 1. Ver na lista' })).toBeInTheDocument();
    expect(within(kpis).getByRole('button', { name: 'Médios: 2. Ver na lista' })).toBeInTheDocument();
    expect(within(kpis).getByRole('button', { name: 'Recomendações em aberto: 0. Ver na lista' })).toBeInTheDocument();
    expect(container).not.toHaveTextContent(/quality score/i);
    // Com uma só revisão não há anterior comparável: nenhuma tendência.
    expect(container).not.toHaveTextContent(/a mais que na anterior|a menos que na anterior/);
  });

  it('o resultado geral junta o veredito, a entrega e o que corrigir primeiro', async () => {
    await openReport();

    const result = screen.getByRole('region', { name: 'Resultado geral' });
    expect(within(result).getByText('Reprovada')).toBeInTheDocument();
    expect(within(result).getByText('Bloqueada')).toBeInTheDocument();
    const priority = within(result).getByRole('list', { name: 'Achados prioritários' });
    expect(within(priority).getAllByRole('listitem')[0]).toHaveTextContent(
      'Credencial de um provedor no código alterado'
    );
  });

  it('os gráficos dizem os números por escrito e têm a tabela', async () => {
    await openReport();

    expect(
      screen.getByRole('figure', { name: /Crítico: 1; Grave: 0; Médio: 2; Baixo: 0; Informativo: 0/ })
    ).toBeInTheDocument();
    expect(screen.getByRole('figure', { name: /Confiabilidade: 2; Segurança: 1/ })).toBeInTheDocument();
    expect(
      screen.getByRole('img', {
        name: /Aprovadas: 0; Aprovadas com ressalvas: 2; Reprovadas: 1; Inconclusivas: 0; Não executadas: 5/
      })
    ).toBeInTheDocument();
    expect(screen.getAllByText('Ver em tabela')).toHaveLength(2);
    const severityTable = screen.getByRole('table', { name: /Achados por gravidade/ });
    expect(within(severityTable).getByRole('row', { name: /Médio\s*2/ })).toBeInTheDocument();
  });

  it('um indicador filtra a lista, e o filtro sai com um clique, sem apagar achado', async () => {
    await openReport();

    await userEvent.click(screen.getByRole('button', { name: 'Críticos: 1. Ver na lista' }));

    expect(screen.getByText('Mostrando 1 de 3 achados.')).toBeInTheDocument();
    const confirmed = screen.getByRole('region', { name: 'Problemas confirmados' });
    expect(within(confirmed).getByText('Credencial de um provedor no código alterado')).toBeInTheDocument();
    const toCheck = screen.getByRole('region', { name: 'A conferir' });
    expect(within(toCheck).queryByText('Erro engolido por um tratamento vazio')).not.toBeInTheDocument();
    expect(
      within(screen.getByRole('region', { name: 'A conferir' })).getByText('Nenhum achado com este filtro.')
    ).toBeInTheDocument();

    await userEvent.click(screen.getByRole('button', { name: 'Remover filtro: Gravidade: Crítico' }));

    expect(screen.getByText('Mostrando 3 de 3 achados.')).toBeInTheDocument();
    expect(within(toCheck).getByText('Erro engolido por um tratamento vazio')).toBeInTheDocument();
  });

  it('filtra por categoria e junta com a gravidade', async () => {
    await openReport();
    const bySeverity = screen.getByRole('group', { name: 'Filtrar por gravidade' });
    const byCategory = screen.getByRole('group', { name: 'Filtrar por categoria' });

    await userEvent.click(within(byCategory).getByRole('button', { name: /Confiabilidade/ }));
    expect(screen.getByText('Mostrando 2 de 3 achados.')).toBeInTheDocument();

    await userEvent.click(within(bySeverity).getByRole('button', { name: /Crítico/ }));
    expect(screen.getByText('Mostrando 0 de 3 achados.')).toBeInTheDocument();
  });

  it('cada dimensão é um juiz, sem nota própria, e abre os achados dele', async () => {
    await openReport();

    const dimensions = screen.getByRole('region', { name: 'Qualidade por dimensão' });
    expect(within(dimensions).getByRole('heading', { name: 'Segurança' })).toBeInTheDocument();
    expect(within(dimensions).queryByRole('heading', { name: 'Entrega' })).not.toBeInTheDocument();
    expect(dimensions).not.toHaveTextContent(/\d+\s*\/\s*100|pontos/);

    await userEvent.click(within(dimensions).getByRole('button', { name: 'Ver os 1 achado de Segurança' }));

    expect(screen.getByText('Mostrando 1 de 3 achados.')).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Remover filtro: Dimensão: Segurança' })).toBeInTheDocument();
  });

  it('os detalhes do achado ficam sob demanda, com a evidência e a decisão dentro', async () => {
    await openReport();

    const confirmed = screen.getByRole('region', { name: 'Problemas confirmados' });

    expect(within(confirmed).getByText('Evidência e decisão')).toBeInTheDocument();
    expect(within(confirmed).getByText(/Ação recomendada:/)).toBeInTheDocument();
  });

  describe('histórico e tendência', () => {
    const current = listFixture.reviews[0]!;
    const earlier = summary('rev-000000000001', '2026-11-09T12:00:00+00:00', {
      findings: 5,
      confirmed: 3,
      needsCheck: 2,
      bySeverity: { critical: 2, high: 0, medium: 3, low: 0, informational: 0 }
    });

    it('compara com a revisão anterior do mesmo tipo e mostra a tendência', async () => {
      await openReport({ 'quality.review.list': { reviews: [current, earlier] } });

      expect(screen.getByRole('button', { name: 'Críticos: 1. Ver na lista' })).toHaveTextContent(
        '▼ 1 a menos que na anterior'
      );
      const history = screen.getByRole('region', { name: 'Revisões anteriores' });
      expect(within(history).getByText('Melhorando')).toBeInTheDocument();
      expect(within(history).getByText('▼ 2 a menos')).toBeInTheDocument();
      expect(within(history).getByText('Sem revisão anterior comparável')).toBeInTheDocument();
      expect(within(history).getByRole('figure', { name: /de 5 para 3/ })).toBeInTheDocument();
    });

    it('um commit não se compara com revisão de outro tipo', async () => {
      const commit = summary(
        'rev-000000000002',
        '2026-11-09T18:00:00+00:00',
        {},
        { mode: 'commit', head: 'abc1234', base: 'abc1233' }
      );
      await openReport({ 'quality.review.list': { reviews: [current, commit] } });

      const history = screen.getByRole('region', { name: 'Revisões anteriores' });
      expect(within(history).queryByText('Melhorando')).not.toBeInTheDocument();
      expect(within(history).queryByRole('figure')).not.toBeInTheDocument();
      expect(history).toHaveTextContent('A evolução aparece quando há duas revisões do mesmo tipo');
      expect(screen.getByRole('button', { name: 'Críticos: 1. Ver na lista' })).not.toHaveTextContent('na anterior');
    });

    it('a revisão aberta entra na comparação mesmo antes de o histórico recarregar', async () => {
      await openReport({ 'quality.review.list': { reviews: [earlier] } });

      expect(screen.getByRole('button', { name: 'Críticos: 1. Ver na lista' })).toHaveTextContent(
        '▼ 1 a menos que na anterior'
      );
    });
  });

  it('sem violação de acessibilidade com o painel aberto', async () => {
    const { container } = await openReport();

    await expectNoA11yViolations(container);
  });
});
