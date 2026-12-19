import { act, render, screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { MemoryRouter } from 'react-router';
import { beforeEach, describe, expect, it, vi } from 'vitest';

const { openAuthorizationPage, openExternalLink } = vi.hoisted(() => ({
  openAuthorizationPage: vi.fn<(url: string) => Promise<boolean>>(),
  openExternalLink: vi.fn()
}));
vi.mock('@/shared/api/external-link', () => ({ openAuthorizationPage, openExternalLink }));

import type { EngineClient } from '@/shared/api';
import { AppProviders } from '@/shared/components';
import { expectNoA11yViolations } from '@/test/a11y';
import { CREDENTIAL_REJECTED, fakeIntegrationEngine, oauthConnection } from '@/test/fake-integration-engine';

import { IntegrationsPage } from '../integrations-page';

const page = (client: EngineClient) => (
  <AppProviders>
    <MemoryRouter>
      <IntegrationsPage client={client} project={null} />
    </MemoryRouter>
  </AppProviders>
);

const lostLogin = {
  ...oauthConnection,
  status: 'error' as const,
  lastError: {
    code: 'INTEGRATION_REAUTH_REQUIRED',
    message: 'A autorização expirou ou foi revogada.',
    at: '2026-11-12T12:00:00+00:00'
  },
  health: {
    ...CREDENTIAL_REJECTED,
    fix: 'Use «Entrar de novo» na conexão, em Serviços, e autorize a conta outra vez.'
  }
};

async function fillSiteAndSignIn() {
  await userEvent.click(await screen.findByRole('button', { name: 'Conectar Jira Cloud' }));
  const form = screen.getByRole('form', { name: 'Nova conexão com Jira Cloud' });
  await userEvent.click(within(form).getByRole('radio', { name: 'Entrar com a conta Atlassian' }));
  await userEvent.type(within(form).getByLabelText('Endereço do site'), 'https://acme.atlassian.net');
  await userEvent.click(within(form).getByRole('button', { name: 'Entrar com a conta Atlassian' }));
  return form;
}

describe('Integrações · login com a conta do provedor', () => {
  beforeEach(() => {
    openAuthorizationPage.mockReset();
    openAuthorizationPage.mockResolvedValue(true);
  });

  it('o formulário do Jira oferece a conta, diz o que o acesso não traz e não pede token nem e-mail', async () => {
    render(page(fakeIntegrationEngine().client));

    await userEvent.click(await screen.findByRole('button', { name: 'Conectar Jira Cloud' }));
    const form = screen.getByRole('form', { name: 'Nova conexão com Jira Cloud' });
    expect(within(form).getByRole('radio', { name: 'Token de acesso colado aqui' })).toBeChecked();
    await userEvent.click(within(form).getByRole('radio', { name: 'Entrar com a conta Atlassian' }));

    expect(within(form).queryByLabelText('E-mail da conta')).not.toBeInTheDocument();
    expect(form.querySelector('input[type="password"]')).toBeNull();
    expect(within(form).getByLabelText('Endereço do site')).toBeInTheDocument();
    expect(within(form).getByText(/O prazo \(data de vencimento\) das tarefas não chega/)).toBeInTheDocument();
    expect(within(form).getByRole('button', { name: 'Entrar com a conta Atlassian' })).toBeDisabled();
  });

  it('o cartão de uma conexão pela conta não tem violações de acessibilidade, nem conectado nem pedindo para entrar de novo', async () => {
    const connected = render(page(fakeIntegrationEngine({ connections: [oauthConnection] }).client));
    await screen.findByText(oauthConnection.name);
    await expectNoA11yViolations(connected.container);
    connected.unmount();

    const lost = render(page(fakeIntegrationEngine({ connections: [lostLogin] }).client));
    await screen.findByRole('button', { name: 'Entrar de novo' });
    await expectNoA11yViolations(lost.container);
  });

  it('abre a página da Atlassian no navegador do sistema, espera, e a conexão aparece quando o motor avisa', async () => {
    const engine = fakeIntegrationEngine();
    render(page(engine.client));

    const form = await fillSiteAndSignIn();

    expect(await within(form).findByText(/Aguardando você no navegador…/)).toBeInTheDocument();
    expect(openAuthorizationPage).toHaveBeenCalledOnce();
    expect(new URL(openAuthorizationPage.mock.calls[0]![0]).host).toBe('auth.atlassian.com');
    expect(engine.calls.find((call) => call.method === 'connection.oauth.begin')?.params).toMatchObject({
      provider: 'jira',
      settings: { site: 'https://acme.atlassian.net' }
    });
    expect(engine.calls.some((call) => call.method === 'connection.create')).toBe(false);

    act(() => engine.finishOAuth('connected'));

    const row = (await screen.findAllByText(/Conta Atlassian em acme\.atlassian\.net/))[0]!.closest('li')!;
    expect(within(row).getByText('Conectada')).toBeInTheDocument();
    expect(within(row).queryByText('Atualizar credencial', { exact: false })).not.toBeInTheDocument();
    expect(within(row).getByText(/conectada como Conta Atlassian em acme\.atlassian\.net\./)).toBeInTheDocument();
    expect(screen.queryByRole('form', { name: 'Nova conexão com Jira Cloud' })).not.toBeInTheDocument();
  });

  it('o andamento do login fica no topo do formulário, acima das escolhas, com o botão de cancelar dentro dele', async () => {
    render(page(fakeIntegrationEngine().client));

    const form = await fillSiteAndSignIn();
    const waiting = (await within(form).findByText(/Aguardando você no navegador…/)).closest('[role="status"]')!;
    const choices = within(form).getByRole('group', { name: 'Como conectar' });

    expect(waiting.compareDocumentPosition(choices) & Node.DOCUMENT_POSITION_FOLLOWING).toBeTruthy();
    expect(within(waiting as HTMLElement).getByRole('button', { name: 'Cancelar o login' })).toBeInTheDocument();
    expect(within(form).getAllByRole('button', { name: 'Cancelar o login' })).toHaveLength(1);
  });

  it('a recusa do login também sobe para o topo do formulário', async () => {
    const engine = fakeIntegrationEngine({
      oauthBeginFailure: {
        code: 'INTEGRATION_OAUTH_REGISTRATION',
        message: 'A Atlassian não aceitou registrar o aplicativo.'
      }
    });
    render(page(engine.client));

    const form = await fillSiteAndSignIn();
    const alert = await within(form).findByRole('alert');

    expect(
      alert.compareDocumentPosition(within(form).getByRole('group', { name: 'Como conectar' })) &
        Node.DOCUMENT_POSITION_FOLLOWING
    ).toBeTruthy();
  });

  it('a mensagem de uma ação no cartão aparece no topo dele, antes dos blocos de conta e vínculos', async () => {
    const engine = fakeIntegrationEngine({ connections: [oauthConnection] });
    render(page(engine.client));

    const row = (await screen.findByText(oauthConnection.name)).closest('li')!;
    await userEvent.click(within(row).getByRole('button', { name: 'Testar conexão' }));
    const message = await within(row).findByText(/o provedor aceitou a credencial/);
    const account = within(row).getByRole('region', { name: 'Conta' });

    expect(message.compareDocumentPosition(account) & Node.DOCUMENT_POSITION_FOLLOWING).toBeTruthy();
  });

  it('Cancelar o login solta a espera no motor e não cria conexão', async () => {
    const engine = fakeIntegrationEngine();
    render(page(engine.client));

    const form = await fillSiteAndSignIn();
    await within(form).findByText(/Aguardando você no navegador…/);
    await userEvent.click(within(form).getByRole('button', { name: 'Cancelar o login' }));

    await waitFor(() => expect(engine.calls.some((call) => call.method === 'connection.oauth.cancel')).toBe(true));
    expect(within(form).getByRole('button', { name: 'Entrar com a conta Atlassian' })).toBeEnabled();
    expect(within(form).queryByText(/Aguardando você/)).not.toBeInTheDocument();
    expect(screen.queryByText('Conta Atlassian em acme.atlassian.net', { exact: false })).not.toBeInTheDocument();
  });

  it('se o navegador do sistema não abre, diz isso, desfaz o login no motor e deixa tentar de novo', async () => {
    openAuthorizationPage.mockResolvedValue(false);
    const engine = fakeIntegrationEngine();
    render(page(engine.client));

    const form = await fillSiteAndSignIn();

    expect(await within(form).findByRole('alert')).toHaveTextContent('Não foi possível abrir o navegador do sistema');
    await waitFor(() => expect(engine.calls.some((call) => call.method === 'connection.oauth.cancel')).toBe(true));
    expect(within(form).getByRole('button', { name: 'Entrar com a conta Atlassian' })).toBeEnabled();
  });

  it('a recusa do motor em abrir o login aparece no formulário, com a mensagem dele', async () => {
    const engine = fakeIntegrationEngine({
      oauthBeginFailure: {
        code: 'INTEGRATION_OAUTH_REGISTRATION',
        message: 'A Atlassian não aceitou registrar o aplicativo.'
      }
    });
    render(page(engine.client));

    const form = await fillSiteAndSignIn();

    expect(await within(form).findByRole('alert')).toHaveTextContent('A Atlassian não aceitou registrar o aplicativo.');
    expect(openAuthorizationPage).not.toHaveBeenCalled();
  });

  it('o login que falha no navegador (recusa, prazo) mostra o motivo e não deixa conexão pela metade', async () => {
    const engine = fakeIntegrationEngine();
    render(page(engine.client));

    const form = await fillSiteAndSignIn();
    await within(form).findByText(/Aguardando você no navegador…/);
    act(() =>
      engine.finishOAuth({ code: 'INTEGRATION_OAUTH_DENIED', message: 'Você recusou o acesso na página da Atlassian.' })
    );

    expect(await within(form).findByRole('alert')).toHaveTextContent('Você recusou o acesso na página da Atlassian.');
    expect(screen.queryByText('Conta Atlassian em acme.atlassian.net', { exact: false })).not.toBeInTheDocument();
  });

  it('uma conexão que perdeu a autorização oferece Entrar de novo e mantém o cartão, os vínculos e o histórico', async () => {
    const engine = fakeIntegrationEngine({ connections: [lostLogin] });
    render(page(engine.client));

    const row = (await screen.findByText(lostLogin.name)).closest('li')!;
    // O texto é o do motor: o que houve e, para quem entrou pela conta, entrar de novo (não colar token).
    expect(
      within(row).getByText(/O provedor recusou a credencial: .*Use «Entrar de novo» na conexão/)
    ).toBeInTheDocument();
    expect(
      within(row).getByText(/Os vínculos dos projetos e o que já foi sincronizado continuam aqui/)
    ).toBeInTheDocument();
    expect(within(row).queryByText('Atualizar credencial', { exact: false })).not.toBeInTheDocument();

    await userEvent.click(within(row).getByRole('button', { name: 'Entrar de novo' }));
    expect(await within(row).findByText(/Aguardando você no navegador…/)).toBeInTheDocument();
    expect(engine.calls.find((call) => call.method === 'connection.oauth.begin')?.params).toMatchObject({
      provider: 'jira',
      connectionId: lostLogin.id
    });

    act(() => engine.finishOAuth('connected'));

    await waitFor(() => expect(within(row).getByText('Conectada')).toBeInTheDocument());
    expect(within(row).getByText(/entrou de novo como Conta Atlassian em acme\.atlassian\.net\./)).toBeInTheDocument();
    expect(screen.getAllByText(lostLogin.name)).toHaveLength(1);
  });

  it('Entrar de novo que falha deixa o motivo no próprio cartão', async () => {
    const engine = fakeIntegrationEngine({ connections: [lostLogin] });
    render(page(engine.client));

    const row = (await screen.findByText(lostLogin.name)).closest('li')!;
    await userEvent.click(within(row).getByRole('button', { name: 'Entrar de novo' }));
    await within(row).findByText(/Aguardando você no navegador…/);
    act(() => engine.finishOAuth({ code: 'INTEGRATION_OAUTH_TIMEOUT', message: 'O navegador não voltou a tempo.' }));

    expect(await within(row).findByRole('alert')).toHaveTextContent('O navegador não voltou a tempo.');
    expect(within(row).getByRole('button', { name: 'Entrar de novo' })).toBeEnabled();
  });

  it('desconectar avisa que a autorização é revogada no provedor e, depois, oferece entrar de novo', async () => {
    const engine = fakeIntegrationEngine({ connections: [oauthConnection] });
    render(page(engine.client));

    const row = (await screen.findByText(oauthConnection.name)).closest('li')!;
    expect(within(row).getByText(/Autorização renovável da sua conta/)).toBeInTheDocument();
    await userEvent.click(within(row).getByRole('button', { name: 'Desconectar' }));
    expect(
      within(row).getByText(/A autorização será revogada no provedor e apagada deste computador/)
    ).toBeInTheDocument();
    await userEvent.click(within(row).getByRole('button', { name: 'Desconectar' }));

    expect(
      await within(row).findByText(/a autorização foi revogada no provedor e apagada deste computador\./)
    ).toBeInTheDocument();
    expect(within(row).getByRole('button', { name: 'Entrar de novo' })).toBeInTheDocument();
  });

  it('entrar de novo depois de desconectar troca a mensagem antiga pela nova, no mesmo cartão', async () => {
    const engine = fakeIntegrationEngine({ connections: [oauthConnection] });
    render(page(engine.client));

    const row = (await screen.findByText(oauthConnection.name)).closest('li')!;
    await userEvent.click(within(row).getByRole('button', { name: 'Desconectar' }));
    await userEvent.click(within(row).getByRole('button', { name: 'Desconectar' }));
    expect(await within(row).findByText(/foi revogada no provedor/)).toBeInTheDocument();

    await userEvent.click(within(row).getByRole('button', { name: 'Entrar de novo' }));
    await within(row).findByText(/Aguardando você no navegador…/);
    act(() => engine.finishOAuth('connected'));

    expect(await within(row).findByText(/entrou de novo como/)).toBeInTheDocument();
    expect(within(row).queryByText(/foi revogada no provedor/)).not.toBeInTheDocument();
  });

  it('remover uma conexão pela conta diz que a autorização é revogada', async () => {
    const engine = fakeIntegrationEngine({ connections: [oauthConnection] });
    render(page(engine.client));

    const row = (await screen.findByText(oauthConnection.name)).closest('li')!;
    await userEvent.click(within(row).getByRole('button', { name: 'Remover' }));
    expect(
      within(row).getByText(/a autorização é revogada no provedor e apagada deste computador/)
    ).toBeInTheDocument();
    await userEvent.click(within(row).getByRole('button', { name: 'Remover conexão' }));

    expect(await screen.findByText(/removida: a autorização foi revogada no provedor/)).toBeInTheDocument();
    expect(screen.queryByText(oauthConnection.name)).not.toBeInTheDocument();
  });

  it('sair da tela com o login esperando cancela no motor', async () => {
    const engine = fakeIntegrationEngine();
    const view = render(page(engine.client));

    const form = await fillSiteAndSignIn();
    await within(form).findByText(/Aguardando você no navegador…/);
    view.unmount();

    await waitFor(() => expect(engine.calls.some((call) => call.method === 'connection.oauth.cancel')).toBe(true));
  });
});
