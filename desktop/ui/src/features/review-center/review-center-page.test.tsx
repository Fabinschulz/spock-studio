import { render, screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { MemoryRouter } from 'react-router';
import { describe, expect, it } from 'vitest';

import { EngineError, type EngineClient } from '@/shared/api';
import { AppProviders } from '@/shared/components';
import { expectNoA11yViolations } from '@/test/a11y';
import { fakeReviewEngine } from '@/test/fake-review-engine';

import { ReviewCenterPage } from './review-center-page';

const project = { projectId: 'p-000000000001', displayName: 'Loja', displayPath: '~\\Loja' };

const renderPage = (client: EngineClient, selected: typeof project | null = project) =>
  render(
    <AppProviders>
      <MemoryRouter>
        <ReviewCenterPage client={client} project={selected} />
      </MemoryRouter>
    </AppProviders>
  );

const nothing = {
  'run.list': () => ({
    runs: [],
    nextCursor: null,
    summary: { total: 0, running: 0, awaitingApproval: 0, completed: 0, failed: 0 }
  }),
  'modernization.plan': () => ({
    modernization: { assessment: null, plan: null, planPath: '.spock/modernization-plan.json', steps: [], versions: [] }
  }),
  'iac.operations': () => ({ operations: [] })
};

const methods = (calls: { method: string }[]) => calls.map((call) => call.method);

describe('Para revisar', () => {
  it('reúne o que espera a pessoa em três grupos, com o projeto, o motivo e há quanto tempo', async () => {
    const { client } = fakeReviewEngine();
    renderPage(client);

    expect(await screen.findByRole('heading', { level: 1, name: 'Para revisar' })).toBeInTheDocument();
    const runs = await screen.findByRole('list', { name: 'Execuções esperando você' });
    const modernization = await screen.findByRole('list', { name: 'Plano de modernização' });
    const infrastructure = await screen.findByRole('list', { name: 'Aplicação de infraestrutura' });

    expect(within(runs).getByText('Pedido de engenharia')).toBeInTheDocument();
    expect(within(runs).getByText(/app · Espera a sua aprovação · há \d+ dias?/)).toBeInTheDocument();
    expect(within(modernization).getByText('S2 · Interface do repositório')).toBeInTheDocument();
    expect(within(modernization).getByText('Loja · Espera a sua decisão')).toBeInTheDocument();
    expect(
      within(infrastructure).getByText('Plano de infraestrutura · pasta infra · ambiente default')
    ).toBeInTheDocument();
    expect(
      await screen.findByRole('list', { name: 'Resumo do que espera você: 3 coisas esperam você.' })
    ).toBeInTheDocument();
    expect(screen.getByText('Como funciona')).toBeInTheDocument();
    expect(screen.getByText('Como ler este resumo')).toBeInTheDocument();
  });

  it('cada linha leva à tela que decide, sem decidir nada aqui', async () => {
    const { client } = fakeReviewEngine();
    renderPage(client);

    const run = await screen.findByRole('link', { name: 'Abrir Pedido de engenharia' });
    const step = await screen.findByRole('link', { name: 'Abrir S2 · Interface do repositório' });
    const plan = await screen.findByRole('link', {
      name: 'Abrir Plano de infraestrutura · pasta infra · ambiente default'
    });

    expect(run).toHaveAttribute('href', '/execucao/run-3');
    expect(step).toHaveAttribute('href', '/projeto/arquitetura');
    expect(plan).toHaveAttribute('href', '/infraestrutura');
    expect(screen.queryByRole('button', { name: /aprovar|recusar|aplicar/i })).not.toBeInTheDocument();
  });

  it('o texto do plano fica recolhido e diz que ele é lido ao abrir a tela', async () => {
    const { client } = fakeReviewEngine();
    renderPage(client);

    expect(await screen.findByText('Como esta leitura funciona')).toBeInTheDocument();
    expect(screen.getByText(/lê o plano ao abrir esta tela/)).toBeInTheDocument();
  });

  it('sem nada esperando, diz que está em dia, o que conferiu e o próximo passo', async () => {
    const { client } = fakeReviewEngine(nothing);
    renderPage(client);

    expect(await screen.findByText(/Nada esperando você/)).toBeInTheDocument();
    expect(screen.getByText(/em Loja, o plano de modernização e a infraestrutura/)).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Fazer um pedido' })).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Ir ao Centro' })).toBeInTheDocument();
    expect(screen.queryByRole('list')).not.toBeInTheDocument();
  });

  it('enquanto lê, mostra que está lendo e não diz que está em dia', async () => {
    const { client } = fakeReviewEngine();
    renderPage(client);

    expect(screen.getByText(/Lendo execuções esperando você/)).toBeInTheDocument();
    expect(screen.queryByText(/Nada esperando você/)).not.toBeInTheDocument();
    await screen.findByRole('list', { name: 'Execuções esperando você' });
  });

  it('uma leitura que falha mostra o erro no grupo, sem esconder os outros, e tentar de novo a refaz', async () => {
    let fail = true;
    const { client, calls } = fakeReviewEngine({
      'modernization.plan': () => {
        if (fail) throw new EngineError('PLAN_UNREADABLE', 'O plano está ilegível.');
        return nothing['modernization.plan']();
      }
    });
    renderPage(client);

    const alert = await screen.findByRole('alert');
    expect(alert).toHaveTextContent('O plano está ilegível.');
    expect(await screen.findByRole('list', { name: 'Execuções esperando você' })).toBeInTheDocument();
    expect(screen.queryByText(/Nada esperando você/)).not.toBeInTheDocument();

    fail = false;
    await userEvent.click(within(alert).getByRole('button', { name: 'Tentar de novo' }));

    await waitFor(() => expect(screen.queryByRole('alert')).not.toBeInTheDocument());
    // Grupo vazio some: o caminho principal fica no que ainda espera decisão.
    expect(screen.queryByText('Plano de modernização')).not.toBeInTheDocument();
    expect(screen.queryByText('Nada esperando aqui.')).not.toBeInTheDocument();
    expect(methods(calls).filter((method) => method === 'run.list')).toHaveLength(1);
  });

  it('sem projeto aberto, mostra só as execuções e convida a abrir um projeto', async () => {
    const { client, calls } = fakeReviewEngine();
    renderPage(client, null);

    await screen.findByRole('list', { name: 'Execuções esperando você' });

    expect(screen.queryByText('Plano de modernização')).not.toBeInTheDocument();
    expect(screen.queryByText('Aplicação de infraestrutura')).not.toBeInTheDocument();
    expect(screen.getByText(/Abra um projeto para ver também/)).toBeInTheDocument();
    expect(methods(calls)).toEqual(['run.list']);
  });

  it('Ler de novo refaz as leituras do projeto e das execuções', async () => {
    const { client, calls } = fakeReviewEngine();
    renderPage(client);
    await screen.findByRole('list', { name: 'Aplicação de infraestrutura' });

    await userEvent.click(screen.getByRole('button', { name: 'Ler de novo' }));

    await waitFor(() => expect(methods(calls).filter((method) => method === 'modernization.plan')).toHaveLength(2));
    expect(methods(calls).filter((method) => method === 'run.list')).toHaveLength(2);
    expect(methods(calls).filter((method) => method === 'iac.operations')).toHaveLength(2);
    await screen.findByRole('list', { name: 'Aplicação de infraestrutura' });
  });

  it('não tem violações estruturais de acessibilidade, com itens e sem eles', async () => {
    const full = renderPage(fakeReviewEngine().client);
    await screen.findByRole('list', { name: 'Aplicação de infraestrutura' });
    await expectNoA11yViolations(full.container);
    full.unmount();

    const empty = renderPage(fakeReviewEngine(nothing).client);
    await screen.findByText(/Nada esperando você/);
    await expectNoA11yViolations(empty.container);
  });
});
