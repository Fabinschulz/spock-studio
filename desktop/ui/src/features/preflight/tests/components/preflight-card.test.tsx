import fixture from '@contracts/fixtures/golden/integration-preflight.json';
import { cleanup, render, screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { afterEach, describe, expect, it, vi } from 'vitest';

import type { EngineClient } from '@/shared/api';
import { AppProviders } from '@/shared/components';
import { expectNoA11yViolations } from '@/test/a11y';

import { PreflightCard } from '../../components/preflight-card';

// O motor respondeu esta fixture de verdade (gerada pelo teste do contrato), então a tela lê o formato real, não um inventado.
const blockedReport = fixture.preflight;

function readyReport() {
  const capabilities = blockedReport.capabilities.map((item) => ({
    ...item,
    status: item.status === 'not_verified' ? item.status : 'ok',
    reason: item.status === 'not_verified' ? item.reason : null,
    fix: item.status === 'not_verified' ? item.fix : null,
    target: item.status === 'not_verified' ? item.target : null
  }));
  return {
    preflight: {
      ...blockedReport,
      canProceed: true,
      blocking: [],
      summary: {
        ok: capabilities.filter((c) => c.status === 'ok').length,
        missing: 0,
        notVerified: 3,
        notApplicable: 0
      },
      capabilities
    }
  };
}

function fakeEngine(respond: () => unknown) {
  const calls: { method: string; params: Record<string, unknown> }[] = [];
  const client = {
    async request(method: string, params: Record<string, unknown>, schema: { parse: (value: unknown) => unknown }) {
      calls.push({ method, params });
      return schema.parse(respond());
    },
    async onEvent() {
      return () => undefined;
    }
  } as unknown as EngineClient;
  return { client, calls };
}

function setup(respond: () => unknown, embedded = false) {
  const engine = fakeEngine(respond);
  const onProceedChange = vi.fn();
  const onRechecked = vi.fn();
  const onFix = vi.fn();
  const view = render(
    <AppProviders>
      <PreflightCard
        client={engine.client}
        projectId="p-000000000000"
        purposes={['implement', 'deliver_pr']}
        taskKey="APP-123"
        onProceedChange={onProceedChange}
        onRechecked={onRechecked}
        onFix={onFix}
        embedded={embedded}
      />
    </AppProviders>
  );
  return { ...engine, view, onProceedChange, onRechecked, onFix, user: userEvent.setup() };
}

afterEach(cleanup);

// A região existe já durante a leitura; o resumo só aparece quando o resultado chegou.
async function loaded() {
  await screen.findByText(/que o Spock não consegue provar sem escrever/);
  return screen.getByRole('region', { name: 'Antes de começar' });
}

describe('PreflightCard', () => {
  it('confere pelo propósito e pela chave da tarefa e mostra o que falta, o motivo, o conserto e o aviso de limite', async () => {
    const { calls, onProceedChange } = setup(() => ({ preflight: blockedReport }));
    const card = await loaded();

    expect(calls[0]).toEqual({
      method: 'integration.preflight',
      params: { projectId: 'p-000000000000', purposes: ['implement', 'deliver_pr'], key: 'APP-123' }
    });
    const attention = within(card).getByRole('list', { name: 'O que precisa de atenção' });
    for (const item of blockedReport.capabilities.filter(
      (c) => c.status === 'missing' || c.status === 'not_verified'
    )) {
      expect(within(attention).getByText(item.label)).toBeInTheDocument();
      if (item.reason) expect(within(attention).getAllByText(item.reason.message).length).toBeGreaterThan(0);
    }
    expect(within(card).getByText('Falta algo essencial para esta tarefa')).toBeInTheDocument();
    expect(within(card).getAllByText('Falta').length).toBeGreaterThan(0);
    expect(within(card).getAllByText('Não deu para conferir').length).toBeGreaterThan(0);
    expect(onProceedChange).toHaveBeenLastCalledWith(false);
  });

  it('só avisa, sem bloquear, quando o que ficou sem prova não é falta', async () => {
    const { onProceedChange } = setup(readyReport);
    const card = await loaded();

    expect(within(card).queryByText('Falta algo essencial para esta tarefa')).not.toBeInTheDocument();
    expect(within(card).queryByRole('button', { name: 'Continuar mesmo assim' })).not.toBeInTheDocument();
    expect(within(card).getAllByText('Não deu para conferir').length).toBeGreaterThan(0);
    // O efeito que libera o pedido roda depois do paint do resumo.
    await waitFor(() => expect(onProceedChange).toHaveBeenLastCalledWith(true));
  });

  it('libera o pedido só quando a pessoa escolhe continuar mesmo assim', async () => {
    const { onProceedChange, user } = setup(() => ({ preflight: blockedReport }));
    await loaded();
    expect(onProceedChange).toHaveBeenLastCalledWith(false);

    await user.click(screen.getByRole('button', { name: 'Continuar mesmo assim' }));

    expect(onProceedChange).toHaveBeenLastCalledWith(true);
    expect(screen.getByText(/Você escolheu continuar assim/)).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Continuar mesmo assim' })).not.toBeInTheDocument();
  });

  it('leva a pessoa à tela onde se resolve a falta', async () => {
    const { onFix, user } = setup(() => ({ preflight: blockedReport }));
    const card = await loaded();

    await user.click(within(card).getAllByRole('button', { name: 'Abrir Serviços' })[0]!);

    expect(onFix).toHaveBeenCalledWith('connections');
  });

  it('"Conferir de novo" refaz a conferência e avisa quem mostra outra leitura do projeto', async () => {
    const { calls, onRechecked, user } = setup(() => ({ preflight: blockedReport }));
    const region = await loaded();

    await user.click(within(region).getByRole('button', { name: 'Conferir de novo' }));

    await waitFor(() => expect(calls).toHaveLength(2));
    expect(onRechecked).toHaveBeenCalledTimes(1);
  });

  it('não prende a pessoa quando a conferência em si falha, e confere de novo a pedido', async () => {
    let fail = true;
    const { onProceedChange, user, calls } = setup(() => {
      if (fail) throw new Error('motor ocupado');
      return { preflight: blockedReport };
    });

    expect(await screen.findByRole('alert')).toBeInTheDocument();
    // O efeito que libera o pedido roda depois do paint do alerta.
    await waitFor(() => expect(onProceedChange).toHaveBeenLastCalledWith(true));

    fail = false;
    await user.click(screen.getByRole('button', { name: 'Tentar de novo' }));
    await screen.findByText('Falta algo essencial para esta tarefa');
    expect(calls).toHaveLength(2);
    await waitFor(() => expect(onProceedChange).toHaveBeenLastCalledWith(false));
  });

  it('embutido em outro cartão, mostra a mesma conferência como seção com título de nível 3, sem cartão próprio', async () => {
    const { view, onProceedChange } = setup(() => ({ preflight: blockedReport }), true);
    const section = await loaded();

    expect(within(section).getByRole('heading', { level: 3, name: 'Antes de começar' })).toBeInTheDocument();
    expect(view.container.querySelector('h2')).toBeNull();
    expect(within(section).getByRole('button', { name: 'Continuar mesmo assim' })).toBeInTheDocument();
    expect(within(section).getByRole('button', { name: 'Conferir de novo' })).toBeInTheDocument();
    expect(onProceedChange).toHaveBeenLastCalledWith(false);
  });

  it('não tem violações de acessibilidade e não expõe segredo nem endereço do provedor', async () => {
    const { view } = setup(() => ({ preflight: blockedReport }));
    await loaded();

    await expectNoA11yViolations(view.container);
    expect(view.container.textContent).not.toMatch(/Bearer|Basic |token-de-teste|https?:\/\//);
  });
});
