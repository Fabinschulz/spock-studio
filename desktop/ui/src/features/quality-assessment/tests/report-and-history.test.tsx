import assessmentFixture from '@contracts/fixtures/golden/quality-assessment.json';
import coverageFixture from '@contracts/fixtures/golden/quality-assessment-history-coverage.json';
import historyFixture from '@contracts/fixtures/golden/quality-assessment-history.json';
import listFixture from '@contracts/fixtures/golden/quality-assessment-list.json';
import reportFixture from '@contracts/fixtures/golden/quality-assessment-report.json';
import { render, screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { MemoryRouter } from 'react-router';
import { describe, expect, it, vi } from 'vitest';

import type { EngineClient } from '@/shared/api';
import { AppProviders } from '@/shared/components';
import { expectNoA11yViolations } from '@/test/a11y';

import { AssessmentsPage } from '../assessments-page';

const project = { projectId: 'p-000000000001', displayName: 'Svc', displayPath: '~\\Svc' };

type Call = { method: string; params: Record<string, unknown> };

interface Fake {
  report?: unknown;
  history?: unknown;
}

/** Um motor de mentira só no transporte: as respostas são as que o motor de verdade devolveu no teste de contrato. */
function clientFor({ report = reportFixture.report, history = historyFixture.history }: Fake = {}) {
  const calls: Call[] = [];
  const client: EngineClient = {
    async request(method, params, schema) {
      calls.push({ method, params });
      switch (method) {
        case 'quality.assessment.list':
          return schema.parse({ assessments: listFixture.assessments });
        case 'quality.assessment.detail':
          return schema.parse({
            assessment: assessmentFixture.assessment,
            credentials: { provided: false, expiresAt: null }
          });
        case 'quality.assessment.report':
          return schema.parse({ report });
        case 'quality.assessment.history':
          return schema.parse({ history });
        default:
          throw new Error(method);
      }
    },
    async onEvent() {
      return () => undefined;
    }
  };
  return { client, calls };
}

const renderPage = (client: EngineClient) =>
  render(
    <AppProviders>
      <MemoryRouter>
        <AssessmentsPage client={client} project={project} />
      </MemoryRouter>
    </AppProviders>
  );

describe('Qualidade · Relatório', () => {
  it('mostra o relatório gravado pelo motor, de qual execução é e o plano dela', async () => {
    const user = userEvent.setup();
    const { client, calls } = clientFor();
    renderPage(client);

    await user.click(await screen.findByRole('tab', { name: 'Relatório' }));
    const panel = await screen.findByRole('tabpanel');

    expect(await within(panel).findByText('Relatório da última execução')).toBeVisible();
    expect(within(panel).getByText('Terminou')).toBeVisible();
    expect(within(panel).getByText(`Plano ${reportFixture.report.planHash.slice(0, 12)}`)).toBeVisible();
    const text = within(panel).getByLabelText('Texto do relatório');
    expect(text).toHaveTextContent('# Relatório da avaliação do sistema');
    expect(text).toHaveTextContent('Ela não está neste relatório nem em nenhum arquivo da avaliação.');
    expect(calls.map((call) => call.method)).toContain('quality.assessment.report');
    // Ler o relatório não executa nada nem pede credencial.
    expect(calls.map((call) => call.method)).not.toContain('quality.assessment.run');
    await expectNoA11yViolations(document.body);
  });

  it('copia o Markdown do relatório do jeito que o motor o gravou', async () => {
    const user = userEvent.setup();
    const writeText = vi.fn().mockResolvedValue(undefined);
    Object.defineProperty(navigator, 'clipboard', { value: { writeText }, configurable: true });
    const { client } = clientFor();
    renderPage(client);

    await user.click(await screen.findByRole('tab', { name: 'Relatório' }));
    await user.click(await screen.findByRole('button', { name: 'Copiar como Markdown' }));

    expect(writeText).toHaveBeenCalledWith(reportFixture.report.markdown);
    expect(await screen.findByText('Relatório copiado.')).toBeVisible();
  });

  it('sem relatório, diz quando ele nasce e não inventa um', async () => {
    const user = userEvent.setup();
    const { client } = clientFor({ report: null });
    renderPage(client);

    await user.click(await screen.findByRole('tab', { name: 'Relatório' }));

    expect(await screen.findByText(/Ainda não há relatório/)).toBeVisible();
    expect(screen.queryByRole('button', { name: 'Copiar como Markdown' })).not.toBeInTheDocument();
  });
});

describe('Qualidade · Painel e histórico', () => {
  it('mostra as contagens e o resultado da última execução de cada avaliação', async () => {
    const user = userEvent.setup();
    const { client, calls } = clientFor();
    renderPage(client);

    await user.click(await screen.findByRole('button', { name: /Painel e histórico/ }));

    expect(screen.getByText('Como funciona')).toBeInTheDocument();
    const glance = await screen.findByRole('list', { name: 'Resumo do painel' });
    expect(within(glance).getByText('Avaliações').nextSibling).toHaveTextContent('1');
    expect(within(glance).getByText('Abertas').nextSibling).toHaveTextContent('1');
    expect(within(glance).getByText('Cenários que falharam').nextSibling).toHaveTextContent('0');
    expect(screen.getByText(/1 avaliação aberta/)).toBeInTheDocument();
    expect(screen.getByText('Como ler os números deste painel')).toBeInTheDocument();

    const assessments = screen.getByRole('list', { name: 'Avaliações' });
    expect(within(assessments).getByText('Avaliações').nextSibling).toHaveTextContent('1');
    expect(within(assessments).getByText('Abertas').nextSibling).toHaveTextContent('1');
    expect(within(assessments).getByText('Executadas').nextSibling).toHaveTextContent('1');
    const scenarios = screen.getByRole('list', { name: 'Cenários da última execução de cada avaliação' });
    expect(within(scenarios).getByText('Passaram').nextSibling).toHaveTextContent('1');
    expect(within(scenarios).getByText('Falharam').nextSibling).toHaveTextContent('0');
    const row = screen.getByRole('row', { name: /localhost:3000/ });
    expect(within(row).getByText('Terminou')).toBeVisible();
    expect(within(row).getByText('1 de 1 passaram')).toBeVisible();
    expect(calls.map((call) => call.method)).toContain('quality.assessment.history');
    await expectNoA11yViolations(document.body);
  });

  it('mostra o veredito e a taxa da última execução com a fórmula escrita', async () => {
    const user = userEvent.setup();
    const { client } = clientFor({ history: coverageFixture.history });
    renderPage(client);

    await user.click(await screen.findByRole('button', { name: /Painel e histórico/ }));

    const row = await screen.findByRole('row', { name: /localhost:3000/ });
    expect(within(row).getByText('Reprovado')).toBeVisible();
    expect(within(row).getByText('67%')).toBeVisible();
    expect(
      screen.getAllByText(/taxa de aprovação = passaram ÷ \(passaram \+ falharam \+ sem conclusão\)/).length
    ).toBeGreaterThan(0);
  });

  it('mostra a cobertura do mapa com a data dele e os três sinais de risco lado a lado, sem nota', async () => {
    const user = userEvent.setup();
    const { client } = clientFor({ history: coverageFixture.history });
    renderPage(client);

    await user.click(await screen.findByRole('button', { name: /Painel e histórico/ }));

    const group = await screen.findByRole('list', { name: 'Cobertura do mapa' });
    expect(within(group).getByText('Cobertura').nextSibling).toHaveTextContent('40%');
    expect(within(group).getByText('Telas').nextSibling).toHaveTextContent('2');
    expect(within(group).getByText('Endpoints').nextSibling).toHaveTextContent('0');
    expect(screen.getByText(/Calculado sobre o mapa lido em/)).toBeVisible();
    await user.click(screen.getByText('Fórmula e limites desta cobertura'));
    expect(screen.getByRole('list', { name: 'Limites desta cobertura' })).toBeVisible();

    const table = screen.getByRole('table', { name: 'Telas e endpoints do mapa com os três sinais de risco.' });
    for (const header of ['Mudanças no git', 'Cenário', 'Último resultado']) {
      expect(within(table).getByRole('columnheader', { name: header })).toBeVisible();
    }
    const failed = within(table).getByRole('row', { name: /^Tela\s*\/pedidos/ });
    expect(within(failed).getByText('Falhou')).toBeVisible();
    expect(within(failed).getByText('Tem')).toBeVisible();
    const uncovered = within(table).getByRole('row', { name: /\/relatorios/ });
    expect(within(uncovered).getByText('Nenhum cenário')).toBeVisible();
    expect(within(uncovered).getByText('Não tem')).toBeVisible();
    expect(screen.queryByText(/pontuação|score|nota de risco/i)).not.toBeInTheDocument();
    await expectNoA11yViolations(document.body);
  });

  it('diz que o git não foi lido em vez de mostrar zero mudanças', async () => {
    const user = userEvent.setup();
    const history = {
      ...coverageFixture.history,
      coverage: {
        ...coverageFixture.history.coverage,
        items: coverageFixture.history.coverage.items.map((entry) => ({ ...entry, changes: null }))
      }
    };
    const { client } = clientFor({ history });
    renderPage(client);

    await user.click(await screen.findByRole('button', { name: /Painel e histórico/ }));

    const table = await screen.findByRole('table', { name: /sinais de risco/ });
    expect(within(table).getAllByText('não lido')).toHaveLength(5);
  });

  it('sem o mapa lido, não inventa cobertura e diz onde ele é lido', async () => {
    const user = userEvent.setup();
    const { client } = clientFor();
    renderPage(client);

    await user.click(await screen.findByRole('button', { name: /Painel e histórico/ }));

    expect(await screen.findByText(/Nenhuma avaliação deste projeto tem o mapa de rotas lido ainda/)).toBeVisible();
    expect(screen.queryByRole('group', { name: 'Cobertura do mapa' })).not.toBeInTheDocument();
  });

  it('com menos de 10 execuções não desenha o gráfico, só a tabela, e diz por quê', async () => {
    const user = userEvent.setup();
    const { client } = clientFor({ history: coverageFixture.history });
    renderPage(client);

    await user.click(await screen.findByRole('button', { name: /Painel e histórico/ }));

    expect(await screen.findByText(/O gráfico aparece a partir de 10 execuções terminadas; há 1\./)).toBeVisible();
    expect(screen.queryByRole('figure')).not.toBeInTheDocument();
  });

  it('com 10 execuções ou mais, desenha o gráfico com resumo em texto e a mesma série em tabela', async () => {
    const user = userEvent.setup();
    const base = coverageFixture.history.trend[0]!;
    const trend = Array.from({ length: 10 }, (_, index) => ({
      ...base,
      assessmentId: `asm-${index}`,
      finishedAt: `2026-11-${String(index + 10).padStart(2, '0')}T12:00:00+00:00`
    }));
    const { client } = clientFor({ history: { ...coverageFixture.history, trend } });
    renderPage(client);

    await user.click(await screen.findByRole('button', { name: /Painel e histórico/ }));

    const figure = await screen.findByRole('figure');
    expect(figure).toHaveAccessibleName(/Taxa de aprovação em 10 execuções terminadas.*de 67% para 67%/);
    expect(screen.queryByText(/O gráfico aparece a partir de/)).not.toBeInTheDocument();
    await expectNoA11yViolations(document.body);
  });

  it('abre a avaliação escolhida no histórico', async () => {
    const user = userEvent.setup();
    const { client, calls } = clientFor();
    renderPage(client);

    await user.click(await screen.findByRole('button', { name: /Painel e histórico/ }));
    await user.click(await screen.findByRole('button', { name: /Abrir a avaliação de/ }));

    expect(await screen.findByRole('tab', { name: 'Relatório' })).toBeVisible();
    await waitFor(() => expect(calls.some((call) => call.method === 'quality.assessment.detail')).toBe(true));
  });

  it('sem nenhuma avaliação, diz que não há o que contar', async () => {
    const user = userEvent.setup();
    const empty = {
      counts: {
        assessments: 0,
        open: 0,
        cancelled: 0,
        executed: 0,
        scenarios: { passed: 0, failed: 0, blocked: 0, inconclusive: 0, notRun: 0 }
      },
      items: []
    };
    const { client } = clientFor({ history: empty });
    renderPage(client);

    await user.click(await screen.findByRole('button', { name: /Painel e histórico/ }));

    expect(await screen.findByText(/Nenhuma avaliação neste projeto ainda/)).toBeVisible();
  });
});
