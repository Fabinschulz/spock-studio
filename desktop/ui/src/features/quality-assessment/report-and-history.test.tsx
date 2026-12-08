import assessmentFixture from '@contracts/fixtures/golden/quality-assessment.json';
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

import { AssessmentsPage } from './assessments-page';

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

    const assessments = await screen.findByRole('group', { name: 'Avaliações' });
    expect(within(assessments).getByText('1 avaliação')).toBeVisible();
    expect(within(assessments).getByText('1 aberta')).toBeVisible();
    expect(within(assessments).getByText('1 executada')).toBeVisible();
    const scenarios = screen.getByRole('group', { name: 'Cenários da última execução de cada avaliação' });
    expect(within(scenarios).getByText('1 passou')).toBeVisible();
    expect(within(scenarios).getByText('0 falharam')).toBeVisible();
    const row = screen.getByRole('row', { name: /localhost:3000/ });
    expect(within(row).getByText('Terminou')).toBeVisible();
    expect(within(row).getByText('1 de 1 passaram')).toBeVisible();
    expect(calls.map((call) => call.method)).toContain('quality.assessment.history');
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
