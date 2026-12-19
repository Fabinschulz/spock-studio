import { render, screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import type { ComponentProps } from 'react';
import { beforeEach, describe, expect, it, vi } from 'vitest';

import applyResult from '@contracts/fixtures/golden/apply-result.json';
import discoveryFixture from '@contracts/fixtures/golden/discovery.json';
import planFixture from '@contracts/fixtures/golden/plan.json';
import { EngineError, type EngineClient } from '@/shared/api';
import { discoverySchema, planSchema, runResultSchema, type RunResult } from '@/shared/schema';

import { PrepareEnvironmentNotice } from '../../../components/prepare-environment/prepare-environment-notice';

const discovery = discoverySchema.parse(discoveryFixture);
const plan = planSchema.parse(planFixture);
const result = runResultSchema.parse(applyResult);

const api = vi.hoisted(() => ({
  discover: vi.fn(),
  plan: vi.fn(),
  apply: vi.fn()
}));
const waited = vi.hoisted(() => ({ result: null as unknown }));

vi.mock('@/features/configure-project', async (original) => ({
  ...(await original<Record<string, unknown>>()),
  createHarnessApi: () => api,
  waitForRun: vi.fn(async (_api: unknown, start: () => Promise<string>) => {
    await start();
    return waited.result;
  })
}));

const client = {} as EngineClient;

function setup(finish: RunResult = result, extra: Partial<ComponentProps<typeof PrepareEnvironmentNotice>> = {}) {
  waited.result = finish;
  const onPrepared = vi.fn();
  const onClose = vi.fn();
  const view = render(
    <PrepareEnvironmentNotice client={client} projectId="p-1" onPrepared={onPrepared} onClose={onClose} {...extra} />
  );
  return { onPrepared, onClose, rerender: view.rerender };
}

beforeEach(() => {
  api.discover.mockReset().mockResolvedValue(discovery);
  api.plan.mockReset().mockResolvedValue(plan);
  api.apply.mockReset().mockResolvedValue({ runId: 'run-1' });
});

describe('PrepareEnvironmentNotice', () => {
  it('começa com o aviso e duas saídas: preparar agora ou escolher o que muda em Configurar', () => {
    setup();

    expect(screen.getByText('As regras da IA deste projeto ainda não foram preparadas.')).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Preparar agora' })).toBeInTheDocument();
    expect(screen.getByRole('link', { name: 'Escolher o que muda' })).toBeInTheDocument();
  });

  it('lê e planeja sem gravar: mostra quantos arquivos entram e o que fica para Configurar', async () => {
    const user = userEvent.setup();
    setup();

    await user.click(screen.getByRole('button', { name: 'Preparar agora' }));

    expect(await screen.findByText(/vai gravar 15 arquivos para Claude Code/)).toBeInTheDocument();
    expect(screen.getByText(/Nada é gravado antes de você confirmar/)).toBeInTheDocument();
    expect(screen.getByText(/1 conflito com um arquivo seu, 1 comando a instalar/)).toBeInTheDocument();
    expect(api.plan).toHaveBeenCalledWith({ projectId: 'p-1', aiEnvironments: ['claude-code'] });
    expect(api.apply).not.toHaveBeenCalled();
  });

  it('grava só depois de confirmar, com o que o resumo mostrou, e avisa quem mostra o resumo do projeto', async () => {
    const user = userEvent.setup();
    const { onPrepared } = setup();

    await user.click(screen.getByRole('button', { name: 'Preparar agora' }));
    await user.click(await screen.findByRole('button', { name: 'Gravar 15 arquivos' }));

    expect(await screen.findByText(/Pronto: 15 arquivos gravados/)).toBeInTheDocument();
    const sent = api.apply.mock.calls[0]![0] as {
      planId: string;
      approvedChangeIds: string[];
      approvedCommandIds: string[];
    };
    expect(sent.planId).toBe(plan.planId);
    expect(sent.approvedChangeIds).toHaveLength(15);
    expect(sent.approvedCommandIds).toEqual([]);
    expect(onPrepared).toHaveBeenCalledTimes(1);
  });

  it('"Agora não" desiste sem gravar nada', async () => {
    const user = userEvent.setup();
    setup();

    await user.click(screen.getByRole('button', { name: 'Preparar agora' }));
    await user.click(await screen.findByRole('button', { name: 'Agora não' }));

    expect(screen.getByRole('button', { name: 'Preparar agora' })).toBeInTheDocument();
    expect(api.apply).not.toHaveBeenCalled();
  });

  it('gravação desfeita não conta como preparada', async () => {
    const user = userEvent.setup();
    const { onPrepared } = setup({ ...result, outcome: 'failed', changesApplied: false, rolledBack: true });

    await user.click(screen.getByRole('button', { name: 'Preparar agora' }));
    await user.click(await screen.findByRole('button', { name: 'Gravar 15 arquivos' }));

    expect(await screen.findByText(/nenhum arquivo do projeto ficou alterado/)).toBeInTheDocument();
    expect(onPrepared).not.toHaveBeenCalled();
  });

  it('resultado com ressalvas diz que gravou e que não confirmou tudo', async () => {
    const user = userEvent.setup();
    const { onPrepared } = setup({ ...result, outcome: 'completed_with_limitations' });

    await user.click(screen.getByRole('button', { name: 'Preparar agora' }));
    await user.click(await screen.findByRole('button', { name: 'Gravar 15 arquivos' }));

    expect(await screen.findByText(/com ressalvas/)).toBeInTheDocument();
    expect(onPrepared).toHaveBeenCalledTimes(1);
  });

  it('falha ao ler o projeto mostra o motivo e deixa tentar de novo', async () => {
    const user = userEvent.setup();
    api.discover.mockRejectedValueOnce(new EngineError('PROJECT_NOT_AUTHORIZED', 'O projeto não está autorizado.'));
    setup();

    await user.click(screen.getByRole('button', { name: 'Preparar agora' }));
    expect(await screen.findByText('O projeto não está autorizado.')).toBeInTheDocument();

    await user.click(screen.getByRole('button', { name: 'Tentar de novo' }));
    await waitFor(() => expect(screen.getByRole('button', { name: 'Gravar 15 arquivos' })).toBeInTheDocument());
  });

  it('plano sem nada a gravar por este caminho não oferece gravar', async () => {
    const user = userEvent.setup();
    api.plan.mockResolvedValueOnce({ ...plan, changes: plan.changes.filter((c) => c.action === 'conflict') });
    setup();

    await user.click(screen.getByRole('button', { name: 'Preparar agora' }));

    expect(await screen.findByText(/não há arquivo novo para gravar/)).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: /^Gravar/ })).not.toBeInTheDocument();
  });
});

describe('PrepareEnvironmentNotice · a pedido do cartão do Boot', () => {
  it('um aumento do sinal começa a ler sozinho; o valor com que nasceu não conta', async () => {
    const { rerender } = setup(result, { startSignal: 3 });
    expect(api.discover).not.toHaveBeenCalled();

    rerender(
      <PrepareEnvironmentNotice
        client={client}
        projectId="p-1"
        onPrepared={vi.fn()}
        onClose={vi.fn()}
        startSignal={4}
      />
    );

    expect(await screen.findByRole('button', { name: 'Gravar 15 arquivos' })).toBeInTheDocument();
    expect(api.discover).toHaveBeenCalledTimes(1);
    expect(api.apply).not.toHaveBeenCalled();
  });

  it('diz antes de gravar que o pedido continua depois, e só quando há pedido esperando', async () => {
    const user = userEvent.setup();
    setup(result, { resumesRequest: true });

    await user.click(screen.getByRole('button', { name: 'Preparar agora' }));

    expect(await screen.findByText(/Depois de gravar, o seu pedido continua de onde parou/)).toBeInTheDocument();
  });

  it('sem pedido esperando, não promete continuar', async () => {
    const user = userEvent.setup();
    setup();

    await user.click(screen.getByRole('button', { name: 'Preparar agora' }));

    await screen.findByRole('button', { name: 'Gravar 15 arquivos' });
    expect(screen.queryByText(/o seu pedido continua/)).not.toBeInTheDocument();
  });

  it('"Agora não" avisa quem esperava, para o pedido não ser retomado por engano', async () => {
    const user = userEvent.setup();
    const onDeclined = vi.fn();
    setup(result, { onDeclined });

    await user.click(screen.getByRole('button', { name: 'Preparar agora' }));
    await user.click(await screen.findByRole('button', { name: 'Agora não' }));

    expect(onDeclined).toHaveBeenCalledTimes(1);
  });
});
