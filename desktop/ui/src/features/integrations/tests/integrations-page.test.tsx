import reachFixture from '@contracts/fixtures/integrations/reach.json';
import { render, screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { MemoryRouter } from 'react-router';
import { describe, expect, it, vi } from 'vitest';

const { openExternalLink } = vi.hoisted(() => ({ openExternalLink: vi.fn() }));
vi.mock('@/shared/api/external-link', () => ({ openExternalLink }));

import type { SelectedProject } from '@/features/project-selection';
import type { EngineClient } from '@/shared/api';
import { AppProviders } from '@/shared/components';
import { connectionReachListSchema, type ConnectionReach } from '@/shared/schema';
import { expectNoA11yViolations } from '@/test/a11y';
import {
  CREDENTIAL_REJECTED,
  fakeIntegrationEngine,
  githubConnection,
  NO_CREDENTIAL,
  syncedIntegration
} from '@/test/fake-integration-engine';

import { IntegrationsPage } from '../integrations-page';

const loja: SelectedProject = { projectId: 'p-aaaaaaaaaaaa', displayName: 'Loja', displayPath: '~\\Loja' };
const portal: SelectedProject = { projectId: 'p-bbbbbbbbbbbb', displayName: 'Portal', displayPath: '~\\Portal' };
const token = 'ghp_token-digitado-na-tela-0001';
const reachFromEngine = connectionReachListSchema.parse(reachFixture).connections;

// O resumo de cada conexão também cita o repositório. Estas buscas ficam na seção do projeto, onde mora o vínculo.
const projectRegion = async () =>
  within(await screen.findByRole('region', { name: /^(Neste projeto|Vincule uma ferramenta)/ }));
const linkedRow = async () => (await (await projectRegion()).findByText('acme/app')).closest('li')!;

const page = (client: EngineClient, project: SelectedProject | null) => (
  <AppProviders>
    <MemoryRouter>
      <IntegrationsPage client={client} project={project} />
    </MemoryRouter>
  </AppProviders>
);

describe('Integrações · conexões', () => {
  it('chegar de «Conectar» na Visão geral abre direto o formulário do serviço, e cancelar volta à lista', async () => {
    render(
      <AppProviders>
        <MemoryRouter initialEntries={['/integracoes?conectar=github']}>
          <IntegrationsPage client={fakeIntegrationEngine().client} project={null} />
        </MemoryRouter>
      </AppProviders>
    );

    expect(await screen.findByRole('form', { name: 'Nova conexão com GitHub' })).toBeInTheDocument();

    await userEvent.click(screen.getByRole('button', { name: 'Cancelar' }));
    expect(screen.queryByRole('form', { name: 'Nova conexão com GitHub' })).not.toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Conectar GitHub' })).toBeInTheDocument();
  });

  it('o título é o nome que o menu dá à tela', async () => {
    render(page(fakeIntegrationEngine().client, null));

    expect(await screen.findByRole('heading', { level: 1, name: 'Serviços' })).toBeInTheDocument();
  });

  it('conecta, mostra a conta que o provedor reconheceu e não deixa a credencial na tela', async () => {
    const engine = fakeIntegrationEngine();
    const { container } = render(page(engine.client, null));

    await userEvent.click(await screen.findByRole('button', { name: 'Conectar GitHub' }));

    const form = screen.getByRole('form', { name: 'Nova conexão com GitHub' });
    expect(within(form).getByRole('button', { name: 'Salvar conexão' })).toBeDisabled();
    await userEvent.clear(within(form).getByLabelText('Nome da conexão'));
    await userEvent.type(within(form).getByLabelText('Nome da conexão'), 'GitHub da equipe');
    await userEvent.type(within(form).getByLabelText('Token de acesso pessoal'), token);
    await userEvent.click(within(form).getByRole('button', { name: 'Salvar conexão' }));

    const row = (await screen.findByText('GitHub da equipe')).closest('li')!;
    expect(within(row).getByText(/GitHub · octo/)).toBeInTheDocument();
    expect(within(row).getByText('Conectada')).toBeInTheDocument();
    expect(within(row).getByText(/Escopos: repo, read:org/)).toBeInTheDocument();
    expect(screen.queryByRole('form', { name: 'Nova conexão com GitHub' })).not.toBeInTheDocument();
    expect(container.innerHTML).not.toContain(token);
    expect(screen.getByText('GitHub da equipe conectada como octo.')).toBeInTheDocument();
    expect(engine.calls.find((call) => call.method === 'connection.create')?.params).toMatchObject({
      provider: 'github',
      secret: token
    });

    await expectNoA11yViolations(container);
  });

  it('explica como criar a credencial, abre a página certa e avisa do que está errado no campo', async () => {
    const engine = fakeIntegrationEngine();
    render(page(engine.client, null));

    expect(await screen.findByText(/Deixa o Spock Studio ler os pull requests/)).toBeInTheDocument();
    await userEvent.click(screen.getByRole('button', { name: 'Conectar Jira Cloud' }));

    const form = screen.getByRole('form', { name: 'Nova conexão com Jira Cloud' });
    const guide = within(form).getByRole('region', { name: /Como criar o token do Jira/ });
    expect(within(guide).getAllByRole('listitem').length).toBeGreaterThanOrEqual(4);
    await userEvent.click(within(guide).getByRole('button', { name: 'Abrir a página de tokens da Atlassian' }));
    expect(openExternalLink).toHaveBeenCalledWith('https://id.atlassian.com/manage-profile/security/api-tokens');

    await userEvent.type(within(form).getByLabelText('Endereço do site'), 'https://sistema.exemplo.com');
    await userEvent.type(within(form).getByLabelText('E-mail da conta'), 'sem-arroba');
    await userEvent.tab();
    expect(within(form).getByText(/Use o endereço do seu Jira/)).toBeInTheDocument();
    expect(within(form).getByText(/Informe o e-mail completo da conta/)).toBeInTheDocument();
    expect(within(form).getByRole('button', { name: 'Salvar conexão' })).toBeDisabled();
  });

  it('aceita o endereço do Jira sem https e com caminho, e envia só o endereço do site', async () => {
    const engine = fakeIntegrationEngine();
    render(page(engine.client, null));

    await userEvent.click(await screen.findByRole('button', { name: 'Conectar Jira Cloud' }));
    const form = screen.getByRole('form', { name: 'Nova conexão com Jira Cloud' });
    await userEvent.type(
      within(form).getByLabelText('Endereço do site'),
      'Portal-Easymart.atlassian.net/jira/projects'
    );
    await userEvent.type(within(form).getByLabelText('E-mail da conta'), 'ana@empresa.com.br');
    await userEvent.type(within(form).getByLabelText('Token de API'), 'token-de-teste-1234');
    await userEvent.click(within(form).getByRole('button', { name: 'Salvar conexão' }));

    await waitFor(() =>
      expect(engine.calls.find((call) => call.method === 'connection.create')?.params).toMatchObject({
        provider: 'jira',
        settings: { site: 'https://portal-easymart.atlassian.net', email: 'ana@empresa.com.br' }
      })
    );
  });

  it('abrir o formulário leva o foco ao primeiro campo, e cancelar o devolve ao botão que o abriu', async () => {
    render(page(fakeIntegrationEngine().client, null));

    await userEvent.click(await screen.findByRole('button', { name: 'Conectar GitHub' }));
    expect(screen.getByLabelText('Nome da conexão')).toHaveFocus();

    await userEvent.click(screen.getByRole('button', { name: 'Cancelar' }));
    expect(screen.getByRole('button', { name: 'Conectar GitHub' })).toHaveFocus();
  });

  it('diz o motivo quando o provedor recusa e mantém o formulário', async () => {
    const engine = fakeIntegrationEngine();
    render(page(engine.client, null));

    await userEvent.click(await screen.findByRole('button', { name: 'Conectar GitHub' }));
    await userEvent.type(screen.getByLabelText('Token de acesso pessoal'), 'token-recusado');
    await userEvent.click(screen.getByRole('button', { name: 'Salvar conexão' }));

    expect(await screen.findByRole('alert')).toHaveTextContent('O provedor recusou a credencial.');
    expect(screen.getByRole('form', { name: 'Nova conexão com GitHub' })).toBeInTheDocument();
  });

  it('sem armazenamento protegido não oferece conectar e explica por quê', async () => {
    const engine = fakeIntegrationEngine({ vaultAvailable: false });
    render(page(engine.client, null));

    expect(await screen.findByText('Armazenamento protegido indisponível')).toBeInTheDocument();
    // O GitHub segue disponível pelo login do gh, que não grava nada; o Jira só se conecta com token.
    expect(screen.getByRole('button', { name: 'Conectar GitHub' })).toBeEnabled();
    expect(screen.getByRole('button', { name: 'Conectar Jira Cloud' })).toBeDisabled();
  });

  it('quem já está conectado sai dos serviços disponíveis e aparece nas integrações conectadas', async () => {
    render(page(fakeIntegrationEngine({ connections: [githubConnection] }).client, null));

    const available = within(await screen.findByRole('list', { name: 'Ferramentas que você pode conectar' }));
    expect(available.queryByRole('button', { name: 'Conectar GitHub' })).not.toBeInTheDocument();
    expect(available.getByRole('button', { name: 'Conectar Jira Cloud' })).toBeInTheDocument();
    const connected = within(screen.getByRole('list', { name: 'Integrações conectadas' }));
    expect(connected.getByText('Conectada')).toBeInTheDocument();
    expect(connected.getByText(/GitHub · octo/)).toBeInTheDocument();
  });

  it('desconectada, a ferramenta volta a oferecer conectar', async () => {
    const off = { ...githubConnection, status: 'disconnected' as const, health: NO_CREDENTIAL };
    render(page(fakeIntegrationEngine({ connections: [off] }).client, null));

    expect(await screen.findByRole('button', { name: 'Conectar GitHub' })).toBeInTheDocument();
  });

  it('a busca e os filtros separam o que está conectado do que está disponível', async () => {
    const jira = {
      ...githubConnection,
      id: 'conn-jira',
      name: 'Jira da equipe',
      provider: 'jira',
      status: 'error' as const,
      health: CREDENTIAL_REJECTED
    };
    render(page(fakeIntegrationEngine({ connections: [githubConnection, jira] }).client, null));
    const connected = () => screen.queryByRole('list', { name: 'Integrações conectadas' });
    await screen.findByText('GitHub da equipe');

    await userEvent.type(screen.getByRole('searchbox', { name: 'Buscar integração' }), 'jira');
    expect(screen.queryByText('GitHub da equipe')).not.toBeInTheDocument();
    expect(screen.getByText('Jira da equipe')).toBeInTheDocument();
    await userEvent.clear(screen.getByRole('searchbox', { name: 'Buscar integração' }));

    await userEvent.click(screen.getByRole('button', { name: /^Requer atenção \(1\)/ }));
    expect(screen.queryByText('GitHub da equipe')).not.toBeInTheDocument();
    expect(screen.getByText('Jira da equipe')).toBeInTheDocument();
    expect(screen.queryByRole('heading', { name: 'Serviços disponíveis' })).not.toBeInTheDocument();

    await userEvent.click(screen.getByRole('button', { name: /^Disponíveis \(0\)/ }));
    expect(connected()).not.toBeInTheDocument();
    expect(screen.getByText(/Todos os serviços que o Spock conhece já estão conectados/)).toBeInTheDocument();
  });

  it('os indicadores contam o que o motor devolve: ativas, disponíveis, com problema e pendências', async () => {
    const jira = {
      ...githubConnection,
      id: 'conn-jira',
      name: 'Jira da equipe',
      provider: 'jira',
      status: 'error' as const,
      health: CREDENTIAL_REJECTED
    };
    const unlinked = { ...githubConnection, projects: 0 };
    render(page(fakeIntegrationEngine({ connections: [unlinked, jira] }).client, null));

    const summary = within(await screen.findByRole('list', { name: 'Resumo das integrações' }));
    const item = (label: string) => summary.getByText(label).closest('li')!;
    expect(within(item('Conexões ativas')).getByText('1/2')).toBeInTheDocument();
    expect(within(item('Serviços disponíveis')).getByText('0')).toBeInTheDocument();
    expect(within(item('Com problemas')).getByText('1')).toBeInTheDocument();
    expect(within(item('Pendências')).getByText(/sem vínculo com projeto/)).toBeInTheDocument();
  });

  it('«Adicionar integração» no cabeçalho limpa a busca e leva o foco aos serviços disponíveis', async () => {
    render(page(fakeIntegrationEngine({ connections: [githubConnection] }).client, null));
    await screen.findByText('GitHub da equipe');

    await userEvent.type(screen.getByRole('searchbox', { name: 'Buscar integração' }), 'github');
    await userEvent.click(screen.getByRole('button', { name: 'Adicionar integração' }));

    expect(screen.getByRole('searchbox', { name: 'Buscar integração' })).toHaveValue('');
    const available = screen.getByRole('heading', { name: 'Serviços disponíveis' }).closest('[tabindex="-1"]');
    expect(available).toHaveFocus();
    expect(screen.getByRole('button', { name: 'Conectar Jira Cloud' })).toBeInTheDocument();
  });

  it('filtra por categoria, anuncia o total e oferece limpar quando nada sobra', async () => {
    render(page(fakeIntegrationEngine({ connections: [githubConnection] }).client, null));
    await screen.findByText('GitHub da equipe');

    await userEvent.click(screen.getByRole('button', { name: 'Gestão de tarefas' }));
    expect(screen.queryByText('GitHub da equipe')).not.toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Conectar Jira Cloud' })).toBeInTheDocument();
    expect(screen.getByRole('status')).toHaveTextContent('1 resultado');

    await userEvent.type(screen.getByRole('searchbox', { name: 'Buscar integração' }), 'zzz');
    expect(screen.getByRole('status')).toHaveTextContent('Nenhum resultado');
    await userEvent.click(screen.getAllByRole('button', { name: 'Limpar busca e filtros' })[0]!);

    expect(screen.getByText('GitHub da equipe')).toBeInTheDocument();
    expect(screen.getByRole('searchbox', { name: 'Buscar integração' })).toHaveValue('');
  });

  it('o serviço que perdeu a credencial volta como «Sem credencial» e diz que é reconectar', async () => {
    const off = { ...githubConnection, status: 'disconnected' as const, health: NO_CREDENTIAL };
    render(page(fakeIntegrationEngine({ connections: [off] }).client, null));

    expect(await screen.findByText(/perdeu a credencial: conecte de novo/)).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Conectar GitHub' })).toBeEnabled();
  });

  it('o resumo do projeto mostra pasta, identificador, fontes e a situação lida dos vínculos', async () => {
    const engine = fakeIntegrationEngine({ connections: [githubConnection] });
    render(page(engine.client, loja));

    const summary = within(await screen.findByRole('article', { name: 'Resumo do projeto' }));
    expect(summary.getByText('~\\Loja')).toBeInTheDocument();
    expect(summary.getByText(loja.projectId)).toBeInTheDocument();
    expect(summary.getByText('Sem vínculos')).toBeInTheDocument();
    expect(summary.getByText('Ainda não sincronizado')).toBeInTheDocument();
  });

  it('mostra o repositório vinculado e marca o que é do projeto aberto', async () => {
    const reach: ConnectionReach[] = [
      {
        connectionId: githubConnection.id,
        impact: 'read',
        projects: [
          {
            projectId: loja.projectId,
            projectName: 'Loja',
            resource: 'acme/app',
            resourceName: 'acme/app',
            dataKinds: [{ id: 'issues', label: 'Issues' }],
            feedsKnowledge: false,
            ide: 'none',
            linkedAt: '2026-11-12T12:00:00+00:00'
          }
        ]
      }
    ];
    render(page(fakeIntegrationEngine({ connections: [githubConnection], reach }).client, loja));

    const links = within(await screen.findByRole('region', { name: 'Vínculos' }));
    expect(links.getByText('app')).toBeInTheDocument();
    expect(links.getByText('acme/')).toBeInTheDocument();
    expect(links.getByText(/Issues · Neste projeto/)).toBeInTheDocument();
  });

  it('o token pode ser mostrado e ocultado, e começa oculto', async () => {
    render(page(fakeIntegrationEngine().client, null));

    await userEvent.click(await screen.findByRole('button', { name: 'Conectar GitHub' }));
    const field = screen.getByLabelText('Token de acesso pessoal');
    expect(field).toHaveAttribute('type', 'password');
    await userEvent.click(screen.getByRole('button', { name: 'Mostrar Token de acesso pessoal' }));
    expect(field).toHaveAttribute('type', 'text');
    await userEvent.click(screen.getByRole('button', { name: 'Ocultar Token de acesso pessoal' }));
    expect(field).toHaveAttribute('type', 'password');
  });

  it('cancelar com algo preenchido pede confirmação, e continuar editando mantém o que foi digitado', async () => {
    render(page(fakeIntegrationEngine().client, null));

    await userEvent.click(await screen.findByRole('button', { name: 'Conectar GitHub' }));
    await userEvent.type(screen.getByLabelText('Token de acesso pessoal'), token);
    await userEvent.click(screen.getByRole('button', { name: 'Cancelar' }));

    const confirm = screen.getByRole('group', { name: 'Descartar a conexão com GitHub' });
    await userEvent.click(within(confirm).getByRole('button', { name: 'Continuar editando' }));
    expect(screen.getByLabelText('Token de acesso pessoal')).toHaveValue(token);

    await userEvent.click(screen.getByRole('button', { name: 'Cancelar' }));
    await userEvent.click(screen.getByRole('button', { name: 'Descartar' }));
    expect(screen.queryByRole('form', { name: 'Nova conexão com GitHub' })).not.toBeInTheDocument();
  });

  it('o guia fica ao lado do formulário, com o tempo, os passos e o aviso de segurança', async () => {
    render(page(fakeIntegrationEngine().client, null));

    await userEvent.click(await screen.findByRole('button', { name: 'Conectar GitHub' }));
    const help = within(screen.getByRole('complementary', { name: 'Ajuda para conectar' }));
    expect(help.getByText('Como obter suas credenciais?')).toBeInTheDocument();
    expect(help.getByText('Leva cerca de 1 minuto.')).toBeInTheDocument();
    expect(help.getByText('Segurança')).toBeInTheDocument();
  });

  it('o Jira oferece o token com escopos como padrão, com os passos e os escopos a marcar', async () => {
    const engine = fakeIntegrationEngine();
    render(page(engine.client, null));

    await userEvent.click(await screen.findByRole('button', { name: 'Conectar Jira Cloud' }));
    const form = screen.getByRole('form', { name: 'Nova conexão com Jira Cloud' });
    const kinds = within(form).getByRole('group', { name: 'Tipo de token' });
    expect(within(kinds).getByRole('radio', { name: 'Token com escopos (recomendado)' })).toBeChecked();
    expect(within(kinds).getByRole('radio', { name: 'Token clássico' })).not.toBeChecked();

    const guide = within(form).getByRole('region', { name: 'Como criar o token do Jira com escopos' });
    expect(within(guide).getByText(/read:jira-work e read:jira-user/)).toBeInTheDocument();
    expect(within(guide).getByText(/revoga tokens pessoais sem uso por 90 dias/)).toBeInTheDocument();

    await userEvent.type(within(form).getByLabelText('Endereço do site'), 'acme.atlassian.net');
    await userEvent.type(within(form).getByLabelText('E-mail da conta'), 'ana@empresa.com.br');
    await userEvent.type(within(form).getByLabelText('Token de API'), 'token-com-escopos-1234');
    await userEvent.click(within(form).getByRole('button', { name: 'Salvar conexão' }));

    await waitFor(() =>
      expect(engine.calls.find((call) => call.method === 'connection.create')?.params).toEqual({
        provider: 'jira',
        name: 'Jira Cloud',
        settings: { site: 'https://acme.atlassian.net', email: 'ana@empresa.com.br', accessMode: 'scoped' },
        secret: 'token-com-escopos-1234'
      })
    );
  });

  it('escolher o token clássico do Jira troca o guia e envia o modo clássico', async () => {
    const engine = fakeIntegrationEngine();
    render(page(engine.client, null));

    await userEvent.click(await screen.findByRole('button', { name: 'Conectar Jira Cloud' }));
    const form = screen.getByRole('form', { name: 'Nova conexão com Jira Cloud' });
    await userEvent.click(within(form).getByRole('radio', { name: 'Token clássico' }));

    expect(within(form).getByRole('region', { name: 'Como criar o token do Jira' })).toBeInTheDocument();
    expect(within(form).getByText(/O token de API não informa escopos/)).toBeInTheDocument();
    await userEvent.type(within(form).getByLabelText('Endereço do site'), 'acme.atlassian.net');
    await userEvent.type(within(form).getByLabelText('E-mail da conta'), 'ana@empresa.com.br');
    await userEvent.type(within(form).getByLabelText('Token de API'), 'token-classico-1234');
    await userEvent.click(within(form).getByRole('button', { name: 'Salvar conexão' }));

    await waitFor(() =>
      expect(engine.calls.find((call) => call.method === 'connection.create')?.params).toMatchObject({
        settings: { accessMode: 'classic' }
      })
    );
  });

  it('o cartão de uma conexão do Jira com escopos diz os escopos, e o GitHub não oferece tipo de token', async () => {
    const jira = {
      ...githubConnection,
      id: 'conn-jira',
      name: 'Jira da equipe',
      provider: 'jira',
      scopes: [],
      settings: { site: 'https://acme.atlassian.net', email: 'ana@empresa.com.br', accessMode: 'scoped' }
    };
    render(page(fakeIntegrationEngine({ connections: [jira] }).client, null));

    const row = (await screen.findByText('Jira da equipe')).closest('li')!;
    expect(
      within(row).getByText(
        'Token com escopos: read:jira-work, read:jira-user. Para publicar resultados de avaliação: write:jira-work.'
      )
    ).toBeInTheDocument();
    await userEvent.click(screen.getByRole('button', { name: 'Conectar GitHub' }));
    expect(screen.queryByRole('group', { name: 'Tipo de token' })).not.toBeInTheDocument();
  });

  it('o GitHub oferece o login do gh como segunda forma de conectar, e o Jira oferece a conta Atlassian, não o gh', async () => {
    render(page(fakeIntegrationEngine().client, null));

    await userEvent.click(await screen.findByRole('button', { name: 'Conectar Jira Cloud' }));
    const jiraChoices = screen.getByRole('group', { name: 'Como conectar' });
    expect(within(jiraChoices).getByRole('radio', { name: 'Entrar com a conta Atlassian' })).toBeInTheDocument();
    expect(within(jiraChoices).queryByRole('radio', { name: 'Login do GitHub CLI (gh)' })).not.toBeInTheDocument();
    await userEvent.click(screen.getByRole('button', { name: 'Cancelar' }));

    await userEvent.click(screen.getByRole('button', { name: 'Conectar GitHub' }));
    const choices = screen.getByRole('group', { name: 'Como conectar' });
    expect(within(choices).getByRole('radio', { name: 'Token de acesso' })).toBeChecked();
    expect(within(choices).getByRole('radio', { name: 'Login do GitHub CLI (gh)' })).not.toBeChecked();
    expect(screen.getByLabelText('Token de acesso pessoal')).toBeInTheDocument();
  });

  it('conecta pelo login do gh sem pedir token e sem enviar credencial', async () => {
    const engine = fakeIntegrationEngine();
    const { container } = render(page(engine.client, null));

    await userEvent.click(await screen.findByRole('button', { name: 'Conectar GitHub' }));
    await userEvent.click(screen.getByRole('radio', { name: 'Login do GitHub CLI (gh)' }));

    const form = screen.getByRole('form', { name: 'Nova conexão com GitHub' });
    expect(within(form).queryByLabelText('Token de acesso pessoal')).not.toBeInTheDocument();
    expect(within(form).getByText(/gh auth login/)).toBeInTheDocument();
    expect(within(form).getByText(/o login do gh costuma ter mais permissões/)).toBeInTheDocument();
    await userEvent.clear(within(form).getByLabelText('Nome da conexão'));
    await userEvent.type(within(form).getByLabelText('Nome da conexão'), 'GitHub pelo gh');
    await userEvent.click(within(form).getByRole('button', { name: 'Salvar conexão' }));

    const row = (await screen.findByText('GitHub pelo gh')).closest('li')!;
    expect(within(row).getByText(/GitHub CLI \(gh\) deste computador, lida a cada uso/)).toBeInTheDocument();
    expect(within(row).queryByText(/Atualizar credencial de/)).not.toBeInTheDocument();
    const create = engine.calls.find((call) => call.method === 'connection.create')!;
    expect(create.params).toEqual({ provider: 'github', name: 'GitHub pelo gh', credentialSource: 'cli' });

    await expectNoA11yViolations(container);
  });

  it('diz o que fazer quando o gh não está instalado ou logado e mantém o formulário', async () => {
    const engine = fakeIntegrationEngine({
      cliFailure: { code: 'INTEGRATION_CLI_NOT_SIGNED_IN', message: 'O gh não está logado no github.com.' }
    });
    render(page(engine.client, null));

    await userEvent.click(await screen.findByRole('button', { name: 'Conectar GitHub' }));
    await userEvent.click(screen.getByRole('radio', { name: 'Login do GitHub CLI (gh)' }));
    await userEvent.click(screen.getByRole('button', { name: 'Salvar conexão' }));

    expect(await screen.findByRole('alert')).toHaveTextContent('O gh não está logado no github.com.');
    expect(screen.getByRole('form', { name: 'Nova conexão com GitHub' })).toBeInTheDocument();
  });

  it('numa conexão pelo gh, reconectar lê o login de novo e desconectar não fala em apagar credencial', async () => {
    const viaCli = { ...githubConnection, credentialSource: 'cli' as const, name: 'GitHub pelo gh' };
    const engine = fakeIntegrationEngine({ connections: [viaCli] });
    render(page(engine.client, null));
    const row = (await screen.findByText('GitHub pelo gh')).closest('li')!;

    await userEvent.click(within(row).getByRole('button', { name: 'Ler o login do gh de novo' }));
    expect(await within(row).findByText(/o login do gh foi lido de novo/)).toBeInTheDocument();
    expect(engine.calls.find((call) => call.method === 'connection.rotate')?.params).toEqual({
      connectionId: viaCli.id,
      secret: ''
    });

    await userEvent.click(within(row).getByRole('button', { name: 'Desconectar' }));
    const confirm = within(row).getByRole('group', { name: 'Desconectar GitHub pelo gh' });
    expect(confirm).toHaveTextContent('O login do gh não é alterado');
    expect(confirm).not.toHaveTextContent('apagada');
  });

  it('sem cofre, mostra o que falta neste sistema, como o motor diz', async () => {
    const hint =
      'Instale o pacote libsecret-tools (o comando secret-tool) e um serviço de chaves, como o GNOME Keyring ou o KWallet, e reinicie o Spock Studio.';
    const engine = fakeIntegrationEngine({ vaultAvailable: false, vaultHint: hint });
    render(page(engine.client, null));

    const notice = (await screen.findByText('Armazenamento protegido indisponível')).closest('div')!.parentElement!;

    expect(notice).toHaveTextContent('não encontrou um cofre do sistema');
    expect(notice).toHaveTextContent(hint);
    expect(screen.queryByText(/Cofre das credenciais:/)).not.toBeInTheDocument();
  });

  it('com cofre, diz qual é, sem aviso de falta', async () => {
    const engine = fakeIntegrationEngine();
    render(page(engine.client, null));

    expect(await screen.findByText('Cofre: cofre do sistema')).toBeInTheDocument();
    expect(screen.queryByText('Armazenamento protegido indisponível')).not.toBeInTheDocument();
  });

  it('remover pede confirmação, diz o que acontece e só apaga depois de confirmada', async () => {
    const engine = fakeIntegrationEngine({ connections: [{ ...githubConnection, projects: 0 }] });
    const { container } = render(page(engine.client, null));
    const row = (await screen.findByText('GitHub da equipe')).closest('li')!;
    const removed = () => engine.calls.filter((call) => call.method === 'connection.remove');

    await userEvent.click(within(row).getByRole('button', { name: 'Remover' }));

    const confirm = within(row).getByRole('group', { name: 'Remover GitHub da equipe' });
    expect(confirm).toHaveTextContent(/a credencial é apagada deste computador/);
    expect(confirm).toHaveTextContent(/conectar outra vez, com uma credencial nova/);
    expect(removed()).toHaveLength(0);
    await expectNoA11yViolations(container);

    await userEvent.click(within(confirm).getByRole('button', { name: 'Manter' }));
    expect(within(row).queryByRole('group', { name: 'Remover GitHub da equipe' })).not.toBeInTheDocument();
    expect(removed()).toHaveLength(0);

    await userEvent.click(within(row).getByRole('button', { name: 'Remover' }));
    await userEvent.click(within(row).getByRole('button', { name: 'Remover conexão' }));

    await waitFor(() => expect(screen.queryByText('GitHub da equipe')).not.toBeInTheDocument());
    expect(removed().map((call) => call.params)).toEqual([{ connectionId: githubConnection.id }]);
    // A linha já não existe: a mensagem fica na seção, em vez de sumir com ela.
    expect(
      screen.getByText('GitHub da equipe removida: a credencial foi apagada deste computador.')
    ).toBeInTheDocument();
    expect(row).not.toBeInTheDocument();
  });

  it('desconectar pede confirmação e só apaga a credencial depois de confirmada', async () => {
    const engine = fakeIntegrationEngine({ connections: [githubConnection] });
    render(page(engine.client, null));
    const row = (await screen.findByText('GitHub da equipe')).closest('li')!;
    const disconnected = () => engine.calls.filter((call) => call.method === 'connection.disconnect');

    await userEvent.click(within(row).getByRole('button', { name: 'Desconectar' }));

    expect(within(row).getByRole('group', { name: 'Desconectar GitHub da equipe' })).toBeInTheDocument();
    expect(disconnected()).toHaveLength(0);

    await userEvent.click(within(row).getByRole('button', { name: 'Apagar credencial' }));

    expect(await within(row).findByText('Sem credencial')).toBeInTheDocument();
    expect(disconnected().map((call) => call.params)).toEqual([{ connectionId: githubConnection.id }]);
    expect(
      within(row).getByText('GitHub da equipe desconectada: a credencial foi apagada deste computador.')
    ).toBeInTheDocument();
  });

  it('a confirmação leva o foco à opção segura e o Esc desiste sem apagar nada', async () => {
    const engine = fakeIntegrationEngine({ connections: [{ ...githubConnection, projects: 0 }] });
    render(page(engine.client, null));
    const row = (await screen.findByText('GitHub da equipe')).closest('li')!;

    await userEvent.click(within(row).getByRole('button', { name: 'Remover' }));

    // O botão "Remover" saiu da tela: sem isto o foco cairia no vazio.
    expect(within(row).getByRole('button', { name: 'Manter' })).toHaveFocus();
    await userEvent.keyboard('{Escape}');

    expect(within(row).queryByRole('group', { name: 'Remover GitHub da equipe' })).not.toBeInTheDocument();
    expect(engine.calls.some((call) => call.method === 'connection.remove')).toBe(false);
  });

  it('a mensagem de uma ação de conexão fica na linha que agiu, não na de outra', async () => {
    const jira = { ...githubConnection, id: 'conn-jira', name: 'Jira da equipe', provider: 'jira' };
    const engine = fakeIntegrationEngine({ connections: [githubConnection, jira] });
    render(page(engine.client, null));
    const github = (await screen.findByText('GitHub da equipe')).closest('li')!;
    const other = screen.getByText('Jira da equipe').closest('li')!;

    await userEvent.click(within(github).getByRole('button', { name: 'Testar conexão' }));

    expect(await within(github).findByText(/o provedor aceitou a credencial/)).toBeInTheDocument();
    expect(within(other).queryByText(/o provedor aceitou a credencial/)).not.toBeInTheDocument();
  });

  it('conectar não é de uma linha: a mensagem fica na seção', async () => {
    const engine = fakeIntegrationEngine();
    render(page(engine.client, null));

    await userEvent.click(await screen.findByRole('button', { name: 'Conectar GitHub' }));
    await userEvent.type(screen.getByLabelText('Token de acesso pessoal'), token);
    await userEvent.click(screen.getByRole('button', { name: 'Salvar conexão' }));

    const notice = await screen.findByText('GitHub conectada como octo.');
    expect(notice.closest('li')).toBeNull();
  });

  it('testar só confirma quando o provedor aceitou a credencial', async () => {
    const engine = fakeIntegrationEngine({ connections: [githubConnection] });
    render(page(engine.client, null));
    const row = (await screen.findByText('GitHub da equipe')).closest('li')!;

    await userEvent.click(within(row).getByRole('button', { name: 'Testar conexão' }));

    expect(await within(row).findByText('GitHub da equipe: o provedor aceitou a credencial.')).toBeInTheDocument();
  });

  it('testar não confirma nada quando o provedor recusa: a recusa aparece na conexão, não como sucesso', async () => {
    const engine = fakeIntegrationEngine({ connections: [githubConnection], testRefused: true });
    render(page(engine.client, null));
    const row = (await screen.findByText('GitHub da equipe')).closest('li')!;

    await userEvent.click(within(row).getByRole('button', { name: 'Testar conexão' }));

    expect(
      await within(row).findByText(/O provedor recusou a credencial: .*Atualize a credencial da conexão em Serviços\./)
    ).toBeInTheDocument();
    expect(within(row).getByText('Credencial recusada')).toBeInTheDocument();
    expect(engine.calls.some((call) => call.method === 'connection.test')).toBe(true);
    expect(screen.queryByText(/aceitou a credencial/)).not.toBeInTheDocument();
  });

  it('a mensagem de sucesso anterior some quando a próxima ação começa', async () => {
    const engine = fakeIntegrationEngine({ connections: [githubConnection] });
    render(page(engine.client, null));
    const row = (await screen.findByText('GitHub da equipe')).closest('li')!;
    await userEvent.click(within(row).getByRole('button', { name: 'Testar conexão' }));
    expect(await screen.findByText(/o provedor aceitou a credencial/)).toBeInTheDocument();

    await userEvent.click(within(row).getByRole('button', { name: 'Desconectar' }));
    await userEvent.click(within(row).getByRole('button', { name: 'Apagar credencial' }));

    expect(await screen.findByText(/desconectada: a credencial foi apagada/)).toBeInTheDocument();
    expect(screen.queryByText(/o provedor aceitou a credencial/)).not.toBeInTheDocument();
  });
});

describe('Integrações · vínculo com o projeto', () => {
  it('sem projeto aberto, só as conexões são gerenciadas', async () => {
    const engine = fakeIntegrationEngine({ connections: [githubConnection] });
    render(page(engine.client, null));

    expect(await screen.findByText(/Nenhum projeto aberto/)).toBeInTheDocument();
    expect(screen.getByRole('link', { name: 'Abrir a Home' })).toHaveAttribute('href', '/');
    expect(screen.queryByRole('button', { name: /Vincular/ })).not.toBeInTheDocument();
    expect(engine.calls.some((call) => call.method === 'integration.list')).toBe(false);
  });

  it('vincula um recurso, sincroniza em segundo plano e mostra o que chegou', async () => {
    const engine = fakeIntegrationEngine({ connections: [githubConnection] });
    const { container } = render(page(engine.client, loja));

    expect(await screen.findByRole('heading', { name: 'Vincule uma ferramenta a este projeto' })).toBeInTheDocument();
    await userEvent.click(screen.getByRole('button', { name: 'Vincular GitHub da equipe' }));
    const form = screen.getByRole('form', { name: 'Vincular GitHub da equipe a este projeto' });
    await userEvent.type(within(form).getByLabelText('Repositório'), 'acme/app');
    await userEvent.click(within(form).getByLabelText('Pull requests'));
    await userEvent.click(within(form).getByRole('button', { name: 'Vincular' }));

    const row = await linkedRow();
    expect(within(row).getByText(/Ainda não sincronizada/)).toBeInTheDocument();
    expect(screen.getByText('acme/app vinculado a este projeto. Sincronize para trazer os dados.')).toBeInTheDocument();
    expect(engine.calls.find((call) => call.method === 'integration.link')?.params).toEqual({
      projectId: loja.projectId,
      connectionId: githubConnection.id,
      resource: 'acme/app',
      dataKinds: ['issues']
    });

    await userEvent.click(within(row).getByRole('button', { name: 'Sincronizar' }));
    expect(await within(row).findByText('Sincronizando')).toBeInTheDocument();
    expect(within(row).getByRole('button', { name: 'Sincronizando…' })).toBeDisabled();

    // O motor avisa quando a sincronização termina e a lista é relida na hora, sem esperar a leitura de segurança.
    await waitFor(() => expect(within(row).getByText('Concluída')).toBeInTheDocument(), { timeout: 5000 });
    expect(engine.calls.filter((call) => call.method === 'integration.list').length).toBeLessThan(6);
    expect(
      within(row).getByText(/Issues: 1 · Pull requests: 1 · lido .* · última sincronização: 2 novos/)
    ).toBeInTheDocument();

    await userEvent.click(within(row).getByRole('button', { name: 'Histórico' }));
    expect(await within(row).findByText(/completa · 2 novos/)).toBeInTheDocument();

    await expectNoA11yViolations(container);
  });

  it('desmarcar um tipo de dado pede confirmação, diz quanto será apagado e só então muda o recorte', async () => {
    const engine = fakeIntegrationEngine({ connections: [githubConnection] });
    engine.seed(loja.projectId);
    render(page(engine.client, loja));
    const row = await linkedRow();
    await userEvent.click(within(row).getByRole('button', { name: 'Ajustar recorte' }));
    const pullRequests = within(row).getByRole('checkbox', { name: 'Pull requests' });

    await userEvent.click(pullRequests);
    const confirm = within(row).getByRole('group', { name: 'Parar de ler Pull requests' });
    expect(confirm).toHaveTextContent('1 item já sincronizado será apagado deste computador');
    expect(engine.calls.some((call) => call.method === 'integration.configure')).toBe(false);

    await userEvent.click(within(confirm).getByRole('button', { name: 'Manter' }));
    expect(pullRequests).toHaveFocus();
    expect(pullRequests).toBeChecked();

    await userEvent.click(pullRequests);
    await userEvent.click(within(row).getByRole('button', { name: 'Parar de ler e apagar' }));
    await waitFor(() =>
      expect(engine.calls.find((call) => call.method === 'integration.configure')?.params).toMatchObject({
        dataKinds: ['issues']
      })
    );
  });

  it('o controle das IDEs muda o nível sem mexer no contexto dos agentes do Spock nem no recorte', async () => {
    const engine = fakeIntegrationEngine({ connections: [githubConnection] });
    engine.seed(loja.projectId);
    render(page(engine.client, loja));
    const row = await linkedRow();
    await userEvent.click(within(row).getByRole('button', { name: 'Ajustar recorte' }));
    const ide = within(row).getByRole('combobox', { name: 'O que as IDEs conectadas recebem desta fonte' });
    expect(ide).toHaveTextContent('Números e datas');

    await userEvent.click(ide);
    await userEvent.click(await screen.findByRole('option', { name: 'Números, dados e descrição de cada item' }));

    await waitFor(() =>
      expect(engine.calls.find((call) => call.method === 'integration.configure')?.params).toMatchObject({
        ide: 'full'
      })
    );
    const change = engine.calls.find((call) => call.method === 'integration.configure')?.params;
    expect(change).not.toHaveProperty('feedsKnowledge');
    expect(change).not.toHaveProperty('dataKinds');
    expect(within(row).getByText(/Nela costumam estar os critérios de aceite/)).toBeInTheDocument();
  });

  it('a chave de atualizar o card nasce desligada, só aparece onde o conector escreve e muda só ela', async () => {
    const jiraLink = { ...syncedIntegration, id: 'pint-jira', provider: 'jira', connectionId: 'conn-jira' };
    const engine = fakeIntegrationEngine({
      connections: [
        githubConnection,
        { ...githubConnection, id: 'conn-jira', name: 'Jira da equipe', provider: 'jira' }
      ]
    });
    engine.seed(loja.projectId, jiraLink);
    render(page(engine.client, loja));
    const row = await linkedRow();
    await userEvent.click(within(row).getByRole('button', { name: 'Ajustar recorte' }));
    const track = within(row).getByRole('checkbox', {
      name: 'Atualizar o card quando o Spock iniciar a análise de uma tarefa'
    });
    expect(track).not.toBeChecked();

    await userEvent.click(track);

    await waitFor(() =>
      expect(engine.calls.find((call) => call.method === 'integration.configure')?.params).toMatchObject({
        trackProgress: true
      })
    );
    const change = engine.calls.find((call) => call.method === 'integration.configure')?.params;
    expect(change).not.toHaveProperty('feedsKnowledge');
    expect(change).not.toHaveProperty('ide');
    expect(change).not.toHaveProperty('dataKinds');
    await waitFor(() => expect(track).toBeChecked());
  });

  it('um conector que só lê não oferece a chave de atualizar o card', async () => {
    const engine = fakeIntegrationEngine({ connections: [githubConnection] });
    engine.seed(loja.projectId);
    render(page(engine.client, loja));
    const row = await linkedRow();
    await userEvent.click(within(row).getByRole('button', { name: 'Ajustar recorte' }));

    expect(
      within(row).getByRole('checkbox', { name: /Permitir que estes dados sirvam de contexto/ })
    ).toBeInTheDocument();
    expect(within(row).queryByRole('checkbox', { name: /Atualizar o card/ })).not.toBeInTheDocument();
  });

  it('o vínculo de um projeto não aparece quando outro projeto está aberto', async () => {
    const engine = fakeIntegrationEngine({ connections: [githubConnection] });
    engine.seed(loja.projectId);
    const { rerender } = render(page(engine.client, loja));
    expect(await linkedRow()).toBeInTheDocument();

    rerender(page(engine.client, portal));

    expect((await projectRegion()).queryByText('acme/app')).not.toBeInTheDocument();
    expect(await screen.findByRole('heading', { name: 'Vincule uma ferramenta a este projeto' })).toBeInTheDocument();
    expect(screen.queryByRole('heading', { name: 'Neste projeto: Loja' })).not.toBeInTheDocument();
    expect(
      engine.calls.filter((call) => call.method === 'integration.list').map((call) => call.params.projectId)
    ).toEqual([loja.projectId, portal.projectId]);
  });

  it('desvincular diz o que será apagado e só age depois da confirmação', async () => {
    const engine = fakeIntegrationEngine({ connections: [githubConnection] });
    engine.seed(loja.projectId);
    render(page(engine.client, loja));
    const row = await linkedRow();

    await userEvent.click(within(row).getByRole('button', { name: 'Desvincular' }));

    const confirm = within(row).getByRole('group', { name: 'Desvincular acme/app' });
    expect(confirm).toHaveTextContent('os 2 itens sincronizados por ele serão apagados deste computador');
    expect(engine.calls.some((call) => call.method === 'integration.unlink')).toBe(false);

    await userEvent.click(within(confirm).getByRole('button', { name: 'Desvincular e apagar' }));

    expect(await screen.findByRole('heading', { name: 'Vincule uma ferramenta a este projeto' })).toBeInTheDocument();
  });
});

describe('Integrações · o que destrava o projeto fica no topo', () => {
  const precedes = (first: HTMLElement, second: HTMLElement) =>
    Boolean(first.compareDocumentPosition(second) & Node.DOCUMENT_POSITION_FOLLOWING);
  const connectedHeading = () => screen.findByRole('heading', { name: 'Integrações conectadas' });

  it('projeto sem vínculo e com conexão ativa mostra o convite e o botão antes das conexões', async () => {
    render(page(fakeIntegrationEngine({ connections: [githubConnection] }).client, loja));

    const invite = await screen.findByRole('heading', { name: 'Vincule uma ferramenta a este projeto' });
    const panel = within(screen.getByRole('region', { name: 'Vincule uma ferramenta a este projeto' }));
    expect(panel.getByRole('button', { name: 'Vincular GitHub da equipe' })).toBeInTheDocument();
    expect(precedes(invite, await connectedHeading())).toBe(true);
    // O termo técnico é explicado ali mesmo, sem mandar a pessoa a outra tela.
    expect(panel.getByRole('button', { name: 'vínculo' })).toBeInTheDocument();
  });

  it('o formulário de vínculo abre no topo, acima das conexões, e vincula de lá', async () => {
    const engine = fakeIntegrationEngine({ connections: [githubConnection] });
    render(page(engine.client, loja));

    await userEvent.click(await screen.findByRole('button', { name: 'Vincular GitHub da equipe' }));
    const form = screen.getByRole('form', { name: 'Vincular GitHub da equipe a este projeto' });
    expect(precedes(form, await connectedHeading())).toBe(true);
    await userEvent.type(within(form).getByLabelText('Repositório'), 'acme/app');
    await userEvent.click(within(form).getByRole('button', { name: 'Vincular' }));

    expect(
      await screen.findByText('acme/app vinculado a este projeto. Sincronize para trazer os dados.')
    ).toBeInTheDocument();
    expect(engine.calls.some((call) => call.method === 'integration.link')).toBe(true);
  });

  it('com vínculo, o estado e o Sincronizar do projeto também ficam acima das conexões', async () => {
    const engine = fakeIntegrationEngine({ connections: [githubConnection] });
    engine.seed(loja.projectId);
    render(page(engine.client, loja));

    const row = await linkedRow();
    expect(screen.queryByRole('heading', { name: 'Vincule uma ferramenta a este projeto' })).not.toBeInTheDocument();
    expect(screen.getByRole('heading', { name: 'Neste projeto: Loja' })).toBeInTheDocument();
    expect(within(row).getByRole('button', { name: 'Sincronizar' })).toBeInTheDocument();
    expect(precedes(row, await connectedHeading())).toBe(true);
  });

  it('sem conexão ativa, não convida a vincular: manda conectar um serviço', async () => {
    render(page(fakeIntegrationEngine().client, loja));

    expect(await screen.findByText(/conecte um serviço logo abaixo/)).toBeInTheDocument();
    expect(screen.queryByRole('heading', { name: 'Vincule uma ferramenta a este projeto' })).not.toBeInTheDocument();
    expect(screen.queryByRole('button', { name: /^Vincular/ })).not.toBeInTheDocument();
  });

  it('sem projeto aberto, o aviso fica depois das conexões', async () => {
    render(page(fakeIntegrationEngine({ connections: [githubConnection] }).client, null));

    const notice = await screen.findByText(/Nenhum projeto aberto/);
    expect(precedes(await connectedHeading(), notice)).toBe(true);
  });

  it('o cartão da conexão guarda conta, credencial e vínculos numa seção fechada por padrão', async () => {
    render(page(fakeIntegrationEngine({ connections: [githubConnection] }).client, null));

    const row = (await screen.findByText('GitHub da equipe')).closest('li')!;
    const details = within(row).getByText('Detalhes da conexão').closest('details')!;
    expect(details).not.toHaveAttribute('open');
    // Nada sumiu: o que estava no cartão segue dentro da seção.
    expect(within(details).getByText(/Escopos: repo, read:org/)).toBeInTheDocument();
    expect(within(details).getByText(/Atualizar credencial de GitHub da equipe/)).toBeInTheDocument();
    expect(within(details).getByText('O que esta conexão alcança')).toBeInTheDocument();
    // O que se faz com a conexão continua à mostra.
    expect(within(row).getByRole('button', { name: 'Testar conexão' })).toBeVisible();
  });

  it('conexão com problema abre os detalhes para a pessoa ver a conta e trocar a credencial', async () => {
    const broken = { ...githubConnection, status: 'error' as const, health: CREDENTIAL_REJECTED };
    render(page(fakeIntegrationEngine({ connections: [broken] }).client, null));

    const row = (await screen.findByText('GitHub da equipe')).closest('li')!;
    expect(within(row).getByText('Detalhes da conexão').closest('details')).toHaveAttribute('open');
  });
});

describe('Integrações · «Gerenciar vínculo» sempre responde', () => {
  const card = async () => within((await screen.findByText(/GitHub · octo/)).closest('li')!);

  it('sem vínculo no projeto, abre o formulário dessa conexão com o foco no recurso e diz o que informar', async () => {
    render(page(fakeIntegrationEngine({ connections: [githubConnection] }).client, loja));

    await userEvent.click((await card()).getByRole('button', { name: 'Gerenciar vínculo' }));

    const form = screen.getByRole('form', { name: 'Vincular GitHub da equipe a este projeto' });
    expect(within(form).getByLabelText('Repositório')).toHaveFocus();
    expect(screen.getByRole('status')).toHaveTextContent(/Vincular GitHub da equipe a este projeto.*Informe o recurso/);
  });

  it('com vínculo no projeto, aponta os vínculos e leva o foco à área deles', async () => {
    const engine = fakeIntegrationEngine({ connections: [githubConnection] });
    engine.seed(loja.projectId);
    render(page(engine.client, loja));
    await linkedRow();

    await userEvent.click((await card()).getByRole('button', { name: 'Gerenciar vínculo' }));

    const guide = screen.getByRole('status');
    expect(guide).toHaveTextContent('Vínculos de GitHub da equipe neste projeto');
    expect(guide).toHaveTextContent('Há 1 vínculo abaixo');
    expect(guide.closest('[tabindex="-1"]')).toHaveFocus();
  });

  it('cancelar o formulário aberto por ali tira a orientação da frente', async () => {
    render(page(fakeIntegrationEngine({ connections: [githubConnection] }).client, loja));
    await userEvent.click((await card()).getByRole('button', { name: 'Gerenciar vínculo' }));

    await userEvent.click(screen.getByRole('button', { name: 'Cancelar' }));

    expect(screen.queryByRole('status')).not.toBeInTheDocument();
    expect(screen.queryByRole('form', { name: /Vincular GitHub/ })).not.toBeInTheDocument();
  });

  it('sem projeto aberto, o cartão explica que o vínculo é com um projeto e leva à Home', async () => {
    const engine = fakeIntegrationEngine({ connections: [githubConnection] });
    render(page(engine.client, null));

    await userEvent.click((await card()).getByRole('button', { name: 'Gerenciar vínculo' }));

    const notice = screen.getByRole('status');
    expect(notice).toHaveTextContent('nenhum projeto está aberto');
    expect(within(notice).getByRole('link', { name: 'Abrir a Home' })).toHaveAttribute('href', '/');
    expect(engine.calls.some((call) => call.method === 'integration.list')).toBe(false);
  });

  it('conexão que não está ativa diz como reativá-la antes de vincular', async () => {
    const broken = { ...githubConnection, status: 'error' as const, health: CREDENTIAL_REJECTED };
    render(page(fakeIntegrationEngine({ connections: [broken] }).client, loja));

    await userEvent.click((await card()).getByRole('button', { name: 'Gerenciar vínculo' }));

    expect(screen.getByRole('status')).toHaveTextContent(/não está ativa.*Testar conexão/);
    expect(screen.queryByRole('form', { name: /Vincular GitHub/ })).not.toBeInTheDocument();
  });
});

describe('Integrações · avisos de sincronização', () => {
  const syncData = (projectId: string) => ({
    projectId,
    integrationId: 'int-000000000001',
    status: 'running',
    incremental: false,
    pages: 1,
    fetched: 2,
    created: 2,
    updated: 0,
    unchanged: 0,
    error: null
  });

  const openWithLink = async () => {
    const engine = fakeIntegrationEngine({ connections: [githubConnection] });
    engine.seed(loja.projectId);
    render(page(engine.client, loja));
    await linkedRow();
    const listCalls = () => engine.calls.filter((call) => call.method === 'integration.list').length;
    return { engine, listCalls };
  };

  it('um aviso de sincronização deste projeto faz a lista ser relida na hora', async () => {
    const { engine, listCalls } = await openWithLink();
    const before = listCalls();

    engine.emit('sync.progress', 'sync-000000000001', syncData(loja.projectId));

    await waitFor(() => expect(listCalls()).toBe(before + 1));
  });

  it('um aviso de outro projeto não relê nada', async () => {
    const { engine, listCalls } = await openWithLink();
    const before = listCalls();

    engine.emit('sync.progress', 'sync-000000000002', syncData(portal.projectId));
    await new Promise((resolve) => setTimeout(resolve, 50));

    expect(listCalls()).toBe(before);
  });

  it('um aviso fora do formato é ignorado, sem derrubar a tela', async () => {
    const { engine, listCalls } = await openWithLink();
    const before = listCalls();

    engine.emit('sync.progress', 'sync-000000000003', { projectId: loja.projectId });
    await new Promise((resolve) => setTimeout(resolve, 50));

    expect(listCalls()).toBe(before);
    expect(await linkedRow()).toBeInTheDocument();
  });

  it('avisos de outros assuntos não relêem a lista', async () => {
    const { engine, listCalls } = await openWithLink();
    const before = listCalls();

    engine.emit('run.progress', 'run-1', syncData(loja.projectId));
    await new Promise((resolve) => setTimeout(resolve, 50));

    expect(listCalls()).toBe(before);
  });

  it('para de ouvir quando a tela sai', async () => {
    const engine = fakeIntegrationEngine({ connections: [githubConnection] });
    engine.seed(loja.projectId);
    const { unmount } = render(page(engine.client, loja));
    await linkedRow();
    const before = engine.calls.filter((call) => call.method === 'integration.list').length;

    unmount();
    engine.emit('sync.progress', 'sync-000000000004', syncData(loja.projectId));
    await new Promise((resolve) => setTimeout(resolve, 50));

    expect(engine.calls.filter((call) => call.method === 'integration.list').length).toBe(before);
  });
});

describe('Integrações · o que a conexão alcança', () => {
  const rowOf = async () => (await screen.findByText('GitHub da equipe')).closest('li')!;
  const answerTo = (row: HTMLElement, question: string) => within(row).getByText(question).nextElementSibling!;
  const withProject = (change: Partial<ConnectionReach['projects'][number]>): ConnectionReach[] => [
    { ...reachFromEngine[0]!, projects: [{ ...reachFromEngine[0]!.projects[0]!, ...change }] }
  ];
  const ACCOUNT = 'Com qual conta o Spock Studio entra, e ela está funcionando?';
  const PROJECTS = 'Em quais projetos esta conexão é usada, e com qual recurso?';
  const READS = 'O que o Spock Studio lê de lá, e o que pode fazer?';
  const CONTEXT = 'Os agentes de IA podem usar esses dados como contexto?';

  it('responde as quatro perguntas com o que o motor disse', async () => {
    const engine = fakeIntegrationEngine({ connections: [githubConnection], reach: reachFromEngine });
    render(page(engine.client, null));

    const row = await rowOf();
    expect(answerTo(row, ACCOUNT)).toHaveTextContent('octo · Conectada');
    expect(answerTo(row, PROJECTS)).toHaveTextContent('loja: acme/app');
    expect(answerTo(row, READS)).toHaveTextContent('acme/app: Issues, Pull requests');
    expect(answerTo(row, READS)).toHaveTextContent(
      'Altera dados: o Spock Studio pode alterar dados no GitHub, só quando você confirma cada ação na tela.'
    );
    expect(answerTo(row, CONTEXT)).toHaveTextContent(
      'acme/app: Não. Nenhum item entra no índice dos agentes de engenharia, e ao assistente gerencial vão só números, datas e identificadores de itens, nunca os títulos.'
    );
    expect(engine.calls.some((call) => call.method === 'connection.reach')).toBe(true);
  });

  it.each([
    ['none', 'Às IDEs conectadas não chega nada desta fonte.'],
    ['summary', 'Às IDEs conectadas chegam só números, estados e datas, nunca os títulos dos itens.'],
    ['items', 'sem a descrição.'],
    ['full', 'que vai marcada como texto de terceiros.']
  ] as const)('diz o que as IDEs conectadas recebem de uma fonte no nível %s', async (ide, sentence) => {
    const engine = fakeIntegrationEngine({ connections: [githubConnection], reach: withProject({ ide }) });
    render(page(engine.client, null));

    expect(answerTo(await rowOf(), CONTEXT)).toHaveTextContent(sentence);
  });

  it('quando o projeto autorizou, diz o que passa a ser enviado ao provedor de IA', async () => {
    const engine = fakeIntegrationEngine({
      connections: [githubConnection],
      reach: withProject({ feedsKnowledge: true })
    });
    render(page(engine.client, null));

    const answer = answerTo(await rowOf(), CONTEXT);

    expect(answer).toHaveTextContent('acme/app: Sim.');
    expect(answer).toHaveTextContent('Os itens entram no índice dos agentes de engenharia');
    expect(answer).toHaveTextContent('sem responsáveis');
    expect(answer).toHaveTextContent('marcados como fonte externa');
    expect(answer).toHaveTextContent(
      'Títulos de itens citados em riscos também entram no que o assistente gerencial envia'
    );
    expect(answer).toHaveTextContent('só quando todas as fontes do projeto autorizam');
  });

  it('diz que a decisão é de cada projeto, começa em "Não" e vale para o assistente e para o índice dos agentes', async () => {
    const engine = fakeIntegrationEngine({ connections: [githubConnection], reach: reachFromEngine });
    render(page(engine.client, null));

    const answer = answerTo(await rowOf(), CONTEXT);

    expect(answer).toHaveTextContent(
      'Vale para o assistente gerencial e para o índice de conhecimento dos agentes de engenharia'
    );
    expect(answer).not.toHaveTextContent('ainda não usa dado sincronizado');
    expect(answer).toHaveTextContent('começa em "Não"');
  });

  it('conexão sem projeto diz que não há dado dela em projeto nenhum', async () => {
    const engine = fakeIntegrationEngine({ connections: [{ ...githubConnection, projects: 0 }] });
    render(page(engine.client, null));

    const row = await rowOf();

    expect(answerTo(row, PROJECTS)).toHaveTextContent('Em nenhum projeto ainda.');
    expect(answerTo(row, CONTEXT)).toHaveTextContent('Não há dado desta conexão em nenhum projeto.');
  });

  it('projeto que não está aberto neste computador aparece sem nome inventado', async () => {
    const engine = fakeIntegrationEngine({
      connections: [githubConnection],
      reach: withProject({ projectName: null })
    });
    render(page(engine.client, null));

    expect(answerTo(await rowOf(), PROJECTS)).toHaveTextContent(
      'Projeto que não está aberto neste computador: acme/app'
    );
  });

  it('impacto que a tela não conhece não vira "só lê"', async () => {
    const engine = fakeIntegrationEngine({
      connections: [githubConnection],
      reach: [{ ...reachFromEngine[0]!, impact: 'unknown' }]
    });
    render(page(engine.client, null));

    const text = answerTo(await rowOf(), READS);

    expect(text).toHaveTextContent('não reconhece o conector desta conexão');
    expect(text).not.toHaveTextContent('Leitura');
  });

  it('se só o resumo falha, a central continua inteira e a conexão diz que não conseguiu mostrá-lo', async () => {
    const engine = fakeIntegrationEngine({ connections: [githubConnection], reach: 'fails' });
    render(page(engine.client, null));

    const row = await rowOf();

    expect(within(row).getByText('O resumo do que esta conexão alcança não pôde ser lido agora.')).toBeInTheDocument();
    expect(within(row).getByRole('button', { name: 'Testar conexão' })).toBeInTheDocument();
    expect(screen.queryByRole('alert')).not.toBeInTheDocument();
  });

  it('vincular um recurso aparece no resumo da conexão depois de reler', async () => {
    const engine = fakeIntegrationEngine({ connections: [githubConnection] });
    render(page(engine.client, loja));

    await userEvent.click(await screen.findByRole('button', { name: 'Vincular GitHub da equipe' }));
    const form = screen.getByRole('form', { name: 'Vincular GitHub da equipe a este projeto' });
    await userEvent.type(within(form).getByLabelText('Repositório'), 'acme/app');
    await userEvent.click(within(form).getByRole('button', { name: 'Vincular' }));

    await waitFor(() =>
      expect(answerTo(screen.getByText('GitHub da equipe').closest('li')!, PROJECTS)).toHaveTextContent(
        'Loja: acme/app'
      )
    );
  });

  it('não tem violações de acessibilidade', async () => {
    const engine = fakeIntegrationEngine({ connections: [githubConnection], reach: reachFromEngine });
    const { container } = render(page(engine.client, null));
    await rowOf();

    await expectNoA11yViolations(container);
  });
});
