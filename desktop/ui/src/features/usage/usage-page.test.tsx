import { render, screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { MemoryRouter } from 'react-router';
import { describe, expect, it } from 'vitest';

import { EngineError, type EngineClient } from '@/shared/api';
import { AppProviders } from '@/shared/components';
import { expectNoA11yViolations } from '@/test/a11y';
import { emptyUsage, fakeUsageEngine } from '@/test/fake-usage-engine';

import { UsagePage } from './usage-page';

const project = { projectId: 'p-000000000001', displayName: 'Loja', displayPath: '~\\Loja' };

const clickChip = async (group: string, name: string | RegExp) => {
  await userEvent.click(within(screen.getByRole('group', { name: group })).getByRole('button', { name }));
};

const renderPage = (client: EngineClient, selected: typeof project | null = project) =>
  render(
    <AppProviders>
      <MemoryRouter>
        <UsagePage client={client} project={selected} />
      </MemoryRouter>
    </AppProviders>
  );

const projectTable = () => screen.findByRole('table', { name: /por projeto/ });
const modelTable = () => screen.findByRole('table', { name: /por modelo/ });

describe('Uso de modelos', () => {
  it('mostra os totais, o uso por projeto e o uso por modelo, em tokens', async () => {
    const { client } = fakeUsageEngine();
    const { container } = renderPage(client);

    expect(await screen.findByRole('heading', { level: 1, name: 'Uso de modelos' })).toBeInTheDocument();
    const totals = await screen.findByRole('region', { name: 'Totais' });
    expect(within(totals).getByText('Execuções').nextSibling).toHaveTextContent('3');
    expect(within(totals).getByText('Chamadas ao modelo').nextSibling).toHaveTextContent('8');
    expect(within(totals).getByText('Tokens de entrada').nextSibling).toHaveTextContent('7.000');
    expect(within(totals).getByText('Tokens de saída').nextSibling).toHaveTextContent('1.350');
    expect(within(totals).getByText('Custo estimado (USD)').nextSibling).toHaveTextContent(/US\$\s*0,0021/);
    expect(within(totals).getByText('Latência total').nextSibling).toBeTruthy();
    expect(within(totals).getByText('Execuções com erro').nextSibling).toHaveTextContent('0');

    const byProject = within(await projectTable())
      .getAllByRole('row')
      .slice(1);
    expect(byProject).toHaveLength(2);
    expect(byProject[0]).toHaveTextContent('Modelo não registrado: 5.900 tokens');
    expect(byProject[0]).toHaveTextContent('74%');

    const byModel = within(await modelTable())
      .getAllByRole('row')
      .slice(1);
    expect(byModel.map((row) => within(row).getAllByRole('cell')[0]!.textContent)).toEqual([
      'Não registrada',
      'Assistente gerencial, Fluxos de engenharia',
      'Juiz'
    ]);
    expect(byModel[1]).toHaveTextContent('gpt-4o-mini');
    expect(byModel[1]).toHaveTextContent('OpenAI');
  });

  it('pede o período dos últimos 30 dias de todos os projetos, e a lista de períodos tem os quatro', async () => {
    const { client, calls } = fakeUsageEngine();
    renderPage(client);
    await projectTable();

    expect(calls).toHaveLength(1);
    expect(Object.keys(calls[0]!.params).sort()).toEqual(['from', 'to']);
    expect(screen.getByRole('button', { name: 'Últimos 30 dias' })).toHaveAttribute('aria-pressed', 'true');
    expect(within(screen.getByRole('group', { name: 'Filtrar por período' })).getAllByRole('button')).toHaveLength(4);
  });

  it('trocar o período lê de novo com as novas datas, e "Tudo" não manda data', async () => {
    const { client, calls } = fakeUsageEngine();
    renderPage(client);
    await projectTable();

    await clickChip('Filtrar por período', 'Últimos 7 dias');
    await projectTable();
    const from = new Date(String(calls[1]!.params.from)).getTime();
    const to = new Date(String(calls[1]!.params.to)).getTime();
    expect(Math.round((to - from) / 86_400_000)).toBe(7);

    await clickChip('Filtrar por período', 'Tudo');
    await projectTable();
    expect(calls[2]!.params).toEqual({});
    expect(screen.getByText(/em todo o histórico/)).toBeInTheDocument();
  });

  it('o filtro de projeto reaproveita o projeto aberto: "Todos" por padrão e, escolhido, pede só aquele', async () => {
    const { client, calls } = fakeUsageEngine();
    renderPage(client);
    await projectTable();
    expect(calls[0]!.params).not.toHaveProperty('projectId');

    await clickChip('Filtrar por projeto', 'Só Loja');
    await projectTable();

    expect(calls[1]!.params).toMatchObject({ projectId: project.projectId });
    expect(screen.getByText(/^Loja · tokens consumidos/)).toBeInTheDocument();

    await clickChip('Filtrar por projeto', 'Todos os projetos');
    await projectTable();
    expect(calls[2]!.params).not.toHaveProperty('projectId');
  });

  it('sem projeto aberto, não oferece o filtro de projeto', async () => {
    renderPage(fakeUsageEngine().client, null);
    await projectTable();

    expect(screen.queryByRole('group', { name: 'Filtrar por projeto' })).not.toBeInTheDocument();
  });

  it('avisa das execuções antigas sem modelo e explica por que a soma dos projetos pode passar do total', async () => {
    renderPage(fakeUsageEngine().client);

    expect(await screen.findByText(/1 execução antiga não registrou o modelo/)).toBeInTheDocument();
    expect(screen.getByText(/a soma dos projetos pode passar do total/)).toBeInTheDocument();
  });

  it('sem execução antiga nem pergunta ao portfólio, os dois avisos somem', async () => {
    const { client } = fakeUsageEngine({
      'run.usage': () => ({
        totals: { runs: 1, calls: 1, inputTokens: 10, outputTokens: 5, runsWithoutBreakdown: 0 },
        byProject: [
          {
            projectId: 'p-1',
            projectName: 'Loja',
            runs: 1,
            sharedRuns: 0,
            calls: 1,
            inputTokens: 10,
            outputTokens: 5,
            byModel: [
              {
                provider: 'openai',
                model: 'gpt-4o-mini',
                purposes: ['workflow'],
                calls: 1,
                inputTokens: 10,
                outputTokens: 5
              }
            ]
          }
        ],
        byModel: [
          {
            provider: 'openai',
            model: 'gpt-4o-mini',
            purposes: ['workflow'],
            calls: 1,
            inputTokens: 10,
            outputTokens: 5
          }
        ],
        costUsd: 0
      })
    });
    renderPage(client);
    await projectTable();

    expect(screen.queryByText(/execução antiga/)).not.toBeInTheDocument();
    expect(screen.queryByText(/soma dos projetos/)).not.toBeInTheDocument();
  });

  it('sem uso no período, diz isso em vez de mostrar tabelas vazias', async () => {
    renderPage(fakeUsageEngine({ 'run.usage': () => emptyUsage }).client);

    expect(await screen.findByText('Nenhum uso de modelo no período.')).toBeInTheDocument();
    expect(screen.queryByRole('table')).not.toBeInTheDocument();
    expect(screen.queryByRole('region', { name: 'Totais' })).not.toBeInTheDocument();
  });

  it('diz o que não entra na conta, que a estimativa de dinheiro é local e leva ao limite por execução', async () => {
    renderPage(fakeUsageEngine().client);
    await projectTable();

    expect(screen.getByText(/Não entram o entendimento do pedido/)).toBeInTheDocument();
    expect(screen.getByText(/estimativa local/)).toBeInTheDocument();
    expect(screen.getByRole('link', { name: 'Conexões › Modelos de IA' })).toHaveAttribute('href', '/conexoes/modelos');
  });

  it('enquanto lê, diz que está lendo', async () => {
    renderPage(fakeUsageEngine().client);

    expect(screen.getByText('Lendo o uso de modelos…')).toBeInTheDocument();
    await projectTable();
  });

  it('uma leitura que falha mostra o motivo do motor, e tentar de novo a refaz', async () => {
    let fail = true;
    const { client, calls } = fakeUsageEngine({
      'run.usage': () => {
        if (fail) throw new EngineError('USAGE_UNREADABLE', 'O diário está ilegível.');
        return emptyUsage;
      }
    });
    renderPage(client);

    const alert = await screen.findByRole('alert');
    expect(alert).toHaveTextContent('O diário está ilegível.');

    fail = false;
    await userEvent.click(within(alert).getByRole('button', { name: 'Tentar de novo' }));

    expect(await screen.findByText('Nenhum uso de modelo no período.')).toBeInTheDocument();
    await waitFor(() => expect(screen.queryByRole('alert')).not.toBeInTheDocument());
    expect(calls).toHaveLength(2);
  });

  it('não tem violações estruturais de acessibilidade, com dados, vazio e com erro', async () => {
    const full = renderPage(fakeUsageEngine().client);
    await projectTable();
    await expectNoA11yViolations(full.container);
    full.unmount();

    const empty = renderPage(fakeUsageEngine({ 'run.usage': () => emptyUsage }).client);
    await screen.findByText('Nenhum uso de modelo no período.');
    await expectNoA11yViolations(empty.container);
    empty.unmount();

    const failed = renderPage(
      fakeUsageEngine({
        'run.usage': () => {
          throw new Error('rede');
        }
      }).client
    );
    await screen.findByRole('alert');
    await expectNoA11yViolations(failed.container);
  });
});
