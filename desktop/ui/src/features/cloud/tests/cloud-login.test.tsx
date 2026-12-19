import catalogFixture from '@contracts/fixtures/cloud/catalog.json';
import connectionsFixture from '@contracts/fixtures/cloud/connections.json';
import linksFixture from '@contracts/fixtures/cloud/links.json';
import { render, screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { MemoryRouter } from 'react-router';
import { afterEach, describe, expect, it, vi } from 'vitest';

import { EngineError, type EngineClient } from '@/shared/api';
import { AppProviders } from '@/shared/components';
import type { RunEvent } from '@/shared/schema';

import { CloudPage } from '../cloud-page';

const demo = { projectId: 'p-0123456789ab', displayName: 'demo', displayPath: '~\\demo' };
const [connected, notAuthenticated, expired] = connectionsFixture.connections as [
  (typeof connectionsFixture.connections)[number],
  (typeof connectionsFixture.connections)[number],
  (typeof connectionsFixture.connections)[number]
];
const AWS_PAGE = 'https://us-east-1.signin.aws/platform/authorize?request_uri=exemplo';
const COMMAND = 'aws sso login --profile padrao --use-device-code --no-browser';

/** O motor: roda o login em segundo plano e termina por aviso, como o real. `beginFailure` é a recusa do pedido. */
function fakeEngine(options: { beginFailure?: { code: string; message: string } } = {}) {
  const calls: { method: string; params: Record<string, unknown> }[] = [];
  const listeners = new Set<(event: RunEvent) => void>();
  let seq = 0;
  const publish = (type: string, data: Record<string, unknown>) => {
    const event: RunEvent = { v: 1, kind: 'event', runId: 'login-000000000001', type, seq: ++seq, data };
    for (const listener of listeners) listener(event);
  };
  const client: EngineClient = {
    async request(method, params, schema) {
      calls.push({ method, params: params as Record<string, unknown> });
      if (method === 'cloud.login.begin' && options.beginFailure)
        throw new EngineError(options.beginFailure.code, options.beginFailure.message);
      const reply: Record<string, unknown> = {
        'cloud.catalog': catalogFixture,
        'cloud.list': connectionsFixture,
        'cloud.links': linksFixture,
        'cloud.login.begin': {
          login: {
            loginId: 'login-000000000001',
            command: COMMAND,
            expiresAt: new Date(Date.now() + 600_000).toISOString()
          }
        },
        'cloud.login.cancel': { cancelled: true }
      };
      return schema.parse(reply[method]);
    },
    async onEvent(handler) {
      listeners.add(handler);
      return () => listeners.delete(handler);
    }
  };
  return {
    client,
    calls,
    prompt: (code = 'ABCD-EFGH') =>
      publish('cloud.login.prompt', { loginId: 'login-000000000001', url: AWS_PAGE, code }),
    completed: (status: 'connected' | 'cancelled' | 'failed', message: string | null = null) =>
      publish('cloud.login.completed', {
        loginId: 'login-000000000001',
        status,
        connectionId: expired.id,
        error: status === 'failed' ? 'CLOUD_LOGIN_UNAVAILABLE' : null,
        message
      }),
    listeners
  };
}

function renderPage(client: EngineClient) {
  return render(
    <AppProviders>
      <MemoryRouter>
        <CloudPage client={client} project={demo} />
      </MemoryRouter>
    </AppProviders>
  );
}

/** O cartão da conexão: o botão e o painel do login ficam dentro dele. */
async function card(name: string) {
  return (await screen.findByRole('heading', { name })).closest('li') as HTMLElement;
}

describe('Entrar na conta de nuvem pelo CLI', () => {
  afterEach(() => vi.restoreAllMocks());

  it('só oferece entrar quando não há credencial ou ela venceu', async () => {
    renderPage(fakeEngine().client);

    expect(within(await card(expired.name)).getByRole('button', { name: 'Entrar na conta' })).toBeInTheDocument();
    expect(
      within(await card(notAuthenticated.name)).getByRole('button', { name: 'Entrar na conta' })
    ).toBeInTheDocument();
    expect(
      within(await card(connected.name)).queryByRole('button', { name: 'Entrar na conta' })
    ).not.toBeInTheDocument();
  });

  it('pede o login da conexão certa e mostra o comando que o Spock roda', async () => {
    const engine = fakeEngine();
    renderPage(engine.client);

    await userEvent.click(within(await card(expired.name)).getByRole('button', { name: 'Entrar na conta' }));

    const panel = await screen.findByRole('status', { name: 'Login na nuvem' });
    expect(await within(panel).findByText(COMMAND)).toBeInTheDocument();
    expect(engine.calls.find((call) => call.method === 'cloud.login.begin')?.params).toEqual({
      connectionId: expired.id
    });
    // Um login por vez: o botão das outras conexões fica parado enquanto este espera.
    expect(within(await card(notAuthenticated.name)).getByRole('button', { name: 'Entrar na conta' })).toBeDisabled();
  });

  it('mostra o código, abre a página no navegador e deixa copiar o código', async () => {
    const open = vi.spyOn(window, 'open').mockReturnValue(null);
    const engine = fakeEngine();
    renderPage(engine.client);
    await userEvent.click(within(await card(expired.name)).getByRole('button', { name: 'Entrar na conta' }));
    await screen.findByText(COMMAND);

    engine.prompt('WXYZ-1234');

    expect(await screen.findByLabelText('Código do login: WXYZ-1234')).toHaveTextContent('WXYZ-1234');
    await waitFor(() => expect(open).toHaveBeenCalledWith(AWS_PAGE, '_blank', 'noopener,noreferrer'), {
      timeout: 3000
    });
    expect(screen.getByRole('button', { name: 'Abrir a página de login' })).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Copiar o código' })).toBeInTheDocument();
  });

  it('o login que termina bem relê a lista e avisa que a conexão foi validada', async () => {
    const engine = fakeEngine();
    renderPage(engine.client);
    await userEvent.click(within(await card(expired.name)).getByRole('button', { name: 'Entrar na conta' }));
    await screen.findByText(COMMAND);
    const listsBefore = engine.calls.filter((call) => call.method === 'cloud.list').length;

    engine.completed('connected');

    expect(await screen.findByText('Login concluído: a conexão foi validada.')).toBeInTheDocument();
    await waitFor(() => expect(screen.queryByRole('status', { name: 'Login na nuvem' })).not.toBeInTheDocument());
    expect(engine.calls.filter((call) => call.method === 'cloud.list').length).toBeGreaterThan(listsBefore);
    expect(engine.listeners.size).toBe(0);
  });

  it('o login que falha mostra o texto do Spock no cartão da conexão e deixa tentar de novo', async () => {
    const engine = fakeEngine();
    renderPage(engine.client);
    await userEvent.click(within(await card(expired.name)).getByRole('button', { name: 'Entrar na conta' }));
    await screen.findByText(COMMAND);

    engine.completed('failed', 'O AWS CLI não está instalado neste computador, ou não está no PATH.');

    const mine = await card(expired.name);
    expect(await within(mine).findByRole('alert')).toHaveTextContent('O AWS CLI não está instalado');
    expect(within(mine).getByRole('button', { name: 'Entrar na conta' })).toBeEnabled();
  });

  it('a recusa do pedido (perfil que não existe) aparece no cartão, sem painel de espera', async () => {
    const engine = fakeEngine({
      beginFailure: {
        code: 'CLOUD_LOGIN_UNAVAILABLE',
        message: "O perfil 'dev' não existe. Perfis neste computador: easymart-dev."
      }
    });
    renderPage(engine.client);

    await userEvent.click(within(await card(expired.name)).getByRole('button', { name: 'Entrar na conta' }));

    expect(await within(await card(expired.name)).findByRole('alert')).toHaveTextContent(
      'Perfis neste computador: easymart-dev.'
    );
    expect(screen.queryByRole('status', { name: 'Login na nuvem' })).not.toBeInTheDocument();
  });

  it('cancelar pede ao motor que encerre o CLI e fecha o painel', async () => {
    const engine = fakeEngine();
    renderPage(engine.client);
    await userEvent.click(within(await card(expired.name)).getByRole('button', { name: 'Entrar na conta' }));
    const panel = await screen.findByRole('status', { name: 'Login na nuvem' });
    await within(panel).findByText(COMMAND);

    await userEvent.click(within(panel).getByRole('button', { name: 'Cancelar' }));

    await waitFor(() => expect(screen.queryByRole('status', { name: 'Login na nuvem' })).not.toBeInTheDocument());
    expect(engine.calls.find((call) => call.method === 'cloud.login.cancel')?.params).toEqual({
      loginId: 'login-000000000001'
    });
  });

  it('sair da tela com o login pendente encerra o CLI no motor', async () => {
    const engine = fakeEngine();
    const view = renderPage(engine.client);
    await userEvent.click(within(await card(expired.name)).getByRole('button', { name: 'Entrar na conta' }));
    await screen.findByText(COMMAND);

    view.unmount();

    expect(engine.calls.some((call) => call.method === 'cloud.login.cancel')).toBe(true);
    expect(engine.listeners.size).toBe(0);
  });
});
