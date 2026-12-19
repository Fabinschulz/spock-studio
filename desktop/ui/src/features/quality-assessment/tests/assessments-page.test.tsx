import assessmentFixture from '@contracts/fixtures/golden/quality-assessment.json';
import listFixture from '@contracts/fixtures/golden/quality-assessment-list.json';
import mapFixture from '@contracts/fixtures/golden/quality-assessment-map.json';
import { render, screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { MemoryRouter } from 'react-router';
import { describe, expect, it } from 'vitest';

import { ProjectSelectionProvider } from '@/features/project-selection';
import { EngineError, type EngineClient } from '@/shared/api';
import { AppProviders } from '@/shared/components';
import { expectNoA11yViolations } from '@/test/a11y';

import { AssessmentsPage } from '../assessments-page';

const project = { projectId: 'p-000000000001', displayName: 'Svc', displayPath: '~\\Svc' };
const ID = assessmentFixture.assessment.id;
const PASSWORD = 'senha-de-teste-que-nao-pode-voltar';

type Call = { method: string; params: Record<string, unknown> };

interface Fake {
  /** Avaliações que já existem. */
  existing?: boolean;
  credentials?: boolean;
  map?: unknown;
  failOn?: { method: string; code: string; message: string };
}

/** Um motor de mentira só no transporte: as respostas são as que o motor de verdade devolveu no teste de contrato. */
function clientFor({ existing = true, credentials = false, map = null, failOn }: Fake = {}) {
  const calls: Call[] = [];
  const state = { exists: existing, credentials, map };
  const view = () => ({
    assessment: assessmentFixture.assessment,
    credentials: state.credentials ? assessmentFixture.credentials : { provided: false, expiresAt: null }
  });
  const client: EngineClient = {
    async request(method, params, schema) {
      calls.push({ method, params });
      if (failOn?.method === method) throw new EngineError(failOn.code, failOn.message);
      switch (method) {
        case 'quality.assessment.list':
          return schema.parse({ assessments: state.exists ? listFixture.assessments : [] });
        case 'quality.assessment.create':
          state.exists = true;
          return schema.parse(view());
        case 'quality.assessment.detail':
        case 'quality.assessment.check':
          return schema.parse(view());
        case 'quality.assessment.credentials.set':
          state.credentials = true;
          return schema.parse(view());
        case 'quality.assessment.credentials.discard':
          state.credentials = false;
          return schema.parse(view());
        case 'quality.assessment.remove':
          state.exists = false;
          return schema.parse({ removed: true });
        case 'quality.assessment.map.get':
          return schema.parse({ map: state.map });
        case 'quality.assessment.map.scan':
        case 'quality.assessment.map.observe':
          state.map = (map ?? mapFixture.map) as typeof state.map;
          return schema.parse({ map: state.map });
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

const renderPage = (client: EngineClient, selected: typeof project | null = project) =>
  render(
    <AppProviders>
      <MemoryRouter>
        <ProjectSelectionProvider picker={{ pick: async () => null }}>
          <AssessmentsPage client={client} project={selected} />
        </ProjectSelectionProvider>
      </MemoryRouter>
    </AppProviders>
  );

const methods = (calls: Call[]) => calls.map((call) => call.method);

describe('Qualidade · Avaliações do sistema', () => {
  it('sem projeto aberto, mostra o domínio Qualidade e pede um projeto', () => {
    renderPage(clientFor().client, null);

    expect(screen.getByRole('heading', { name: 'Avaliações do sistema' })).toBeInTheDocument();
    expect(screen.getByText('Qualidade')).toBeVisible();
    expect(screen.getByText(/Nenhum projeto aberto/)).toBeInTheDocument();
  });

  it('sem avaliação nenhuma abre o formulário, que recusa o endereço vazio antes de falar com o motor', async () => {
    const user = userEvent.setup();
    const { client, calls } = clientFor({ existing: false });
    renderPage(client);

    expect(screen.getByText('Qualidade (Svc)')).toBeVisible();
    const form = await screen.findByRole('form', { name: 'Nova avaliação' });
    expect(within(form).getByText(/Produção não é um ambiente aceito/)).toBeVisible();
    await user.click(within(form).getByRole('button', { name: 'Criar avaliação' }));

    expect(await within(form).findByText('Informe o endereço, como http://localhost:3000.')).toBeVisible();
    expect(methods(calls)).not.toContain('quality.assessment.create');
    await expectNoA11yViolations(document.body);
  });

  it('cria a avaliação com as origens, uma por linha e sem repetir, e passa a mostrar o resumo dela', async () => {
    const user = userEvent.setup();
    const { client, calls } = clientFor({ existing: false });
    renderPage(client);

    await user.type(await screen.findByLabelText('Endereço da aplicação'), 'http://localhost:3000');
    await user.type(
      screen.getByLabelText('Outras origens que a aplicação pode usar'),
      'http://localhost:5000{Enter}{Enter}http://localhost:5000{Enter}http://localhost:5001'
    );
    await user.type(screen.getByLabelText('Origens só de leitura'), 'http://localhost:9000');
    await user.click(screen.getByRole('checkbox', { name: 'Autorizo acessar a rede interna' }));
    await user.click(screen.getByRole('button', { name: 'Criar avaliação' }));

    expect(await screen.findByRole('tab', { name: 'Resumo' })).toHaveAttribute('aria-selected', 'true');
    expect(calls.find((call) => call.method === 'quality.assessment.create')?.params).toEqual({
      projectId: project.projectId,
      environment: {
        kind: 'local',
        baseUrl: 'http://localhost:3000',
        allowedOrigins: ['http://localhost:5000', 'http://localhost:5001'],
        readOnlyOrigins: ['http://localhost:9000'],
        allowPrivateNetwork: true
      }
    });
  });

  it('mostra o motivo da recusa do motor, sem criar nada', async () => {
    const user = userEvent.setup();
    const { client } = clientFor({
      existing: false,
      failOn: {
        method: 'quality.assessment.create',
        code: 'ASSESSMENT_PRODUCTION_NOT_SUPPORTED',
        message: 'O Spock não avalia produção.'
      }
    });
    renderPage(client);

    await user.type(await screen.findByLabelText('Endereço da aplicação'), 'https://app.exemplo.test');
    await user.click(screen.getByRole('button', { name: 'Criar avaliação' }));

    expect(await screen.findByText('O Spock não avalia produção.')).toBeVisible();
    expect(screen.getByRole('form', { name: 'Nova avaliação' })).toBeVisible();
  });

  it('abre a avaliação mais recente com o ambiente, o indício de login, as etapas e o que ela não garante', async () => {
    const { client } = clientFor();
    renderPage(client);

    const summary = await screen.findByRole('tabpanel');
    const environment = await within(summary).findByRole('region', { name: 'Ambiente' });
    expect(within(environment).getByText('http://localhost:3000/')).toBeVisible();
    expect(within(environment).getByText('Respondeu (200)')).toBeVisible();
    expect(within(environment).getByText(/provavelmente pede login/)).toBeVisible();
    const stages = within(summary).getByRole('region', { name: 'Etapas' });
    expect(within(stages).getAllByRole('listitem')).toHaveLength(8);
    expect(within(stages).getByText('Planejar')).toBeVisible();
    expect(within(summary).getByRole('region', { name: 'O que esta avaliação não garante' })).toHaveTextContent(
      'não foi identificada'
    );
    await expectNoA11yViolations(document.body);
  });

  it('mostra o andamento no alto, com o estado em texto e o próximo passo, e o botão leva à aba certa', async () => {
    const user = userEvent.setup();
    const { client } = clientFor();
    renderPage(client);

    const rail = await screen.findByRole('navigation', { name: 'Andamento da avaliação' });
    const steps = within(rail).getAllByRole('listitem');
    expect(steps).toHaveLength(8);
    expect(within(steps[0]!).getByText('Concluída')).toBeVisible();
    // Só o ambiente está conferido: o próximo passo é o plano, e a etapa dele é a marcada como atual.
    expect(within(rail).getByText(/Gravar ou escolher o plano de testes/)).toBeVisible();
    expect(steps.filter((step) => step.getAttribute('aria-current') === 'step')).toEqual([steps[2]]);

    await user.click(within(rail).getByRole('button', { name: 'Ir para a etapa' }));

    expect(await screen.findByRole('tab', { name: 'Plano', selected: true })).toBeVisible();
    expect(screen.getByRole('navigation', { name: 'Andamento da avaliação' })).toBeVisible();
    await expectNoA11yViolations(rail);
  });

  it('manda as credenciais, limpa os campos e só mostra o estado: o usuário e a senha nunca voltam', async () => {
    const user = userEvent.setup();
    const { client, calls } = clientFor();
    const { container } = renderPage(client);

    const card = await screen.findByRole('region', { name: 'Credenciais de teste' });
    expect(within(card).getByText('Não informadas')).toBeVisible();
    await user.type(within(card).getByLabelText('Usuário de teste'), 'teste@exemplo.test');
    await user.type(within(card).getByLabelText('Senha de teste'), PASSWORD);
    await user.click(within(card).getByRole('button', { name: 'Guardar credenciais' }));

    expect(await within(card).findByText(/Informadas até/)).toBeVisible();
    expect(calls.find((call) => call.method === 'quality.assessment.credentials.set')?.params).toEqual({
      projectId: project.projectId,
      assessmentId: ID,
      username: 'teste@exemplo.test',
      password: PASSWORD
    });
    expect(within(card).getByLabelText('Usuário de teste')).toHaveValue('');
    expect(within(card).getByLabelText('Senha de teste')).toHaveValue('');
    expect(container.textContent).not.toContain(PASSWORD);

    await user.click(within(card).getByRole('button', { name: 'Descartar' }));
    expect(await within(card).findByText('Não informadas')).toBeVisible();
  });

  it('o botão de guardar fica parado até haver usuário e senha', async () => {
    const user = userEvent.setup();
    const { client } = clientFor();
    renderPage(client);

    const card = await screen.findByRole('region', { name: 'Credenciais de teste' });
    const send = within(card).getByRole('button', { name: 'Guardar credenciais' });
    expect(send).toBeDisabled();
    await user.type(within(card).getByLabelText('Usuário de teste'), 'teste@exemplo.test');
    expect(send).toBeDisabled();
  });

  it('confere o endereço de novo pelo motor', async () => {
    const user = userEvent.setup();
    const { client, calls } = clientFor();
    renderPage(client);

    await user.click(await screen.findByRole('button', { name: 'Conferir de novo' }));

    expect(await screen.findByText('Endereço conferido de novo.')).toBeVisible();
    expect(methods(calls)).toContain('quality.assessment.check');
  });

  it('o mapa começa vazio, lê o código e depois a aplicação aberta, e mostra as duas origens e o cruzamento', async () => {
    const user = userEvent.setup();
    const { client, calls } = clientFor();
    renderPage(client);

    await user.click(await screen.findByRole('tab', { name: 'Mapa do sistema' }));
    expect(await screen.findByText('O mapa ainda não foi lido.')).toBeVisible();
    await user.click(screen.getByRole('button', { name: 'Ler o código' }));
    await waitFor(() => expect(methods(calls)).toContain('quality.assessment.map.scan'));
    await user.click(await screen.findByRole('button', { name: 'Ler a aplicação aberta' }));

    const comparison = await screen.findByRole('region', { name: 'Código contra aplicação aberta' });
    const confirmed = within(comparison).getByRole('region', { name: 'Declaradas no código e vistas na aplicação' });
    expect(within(confirmed).getByText('/pedidos')).toBeVisible();
    const missing = within(comparison).getByRole('region', { name: 'Declaradas no código e não vistas na aplicação' });
    expect(within(missing).getByText('/clientes')).toBeVisible();
    expect(within(comparison).getByText(/Não ver uma rota não prova/)).toBeVisible();

    const items = within(screen.getByRole('region', { name: 'Itens do mapa' }));
    expect(items.getByText('GET /api/pedidos')).toBeVisible();
    expect(items.getAllByText('Código').length).toBeGreaterThan(0);
    expect(items.getAllByText('Aplicação aberta').length).toBeGreaterThan(0);
    expect(items.getByText('Link que não abre')).toBeVisible();
    expect(items.getAllByText('em /').length).toBeGreaterThan(0);
    expect(screen.getAllByText(/Aplicação aberta lida/).length).toBeGreaterThan(0);
    await expectNoA11yViolations(document.body);
  });

  it('avisa quando a leitura da aplicação parou no teto e o que o motor diz quando não há navegador', async () => {
    const user = userEvent.setup();
    const truncated = {
      ...mapFixture.map,
      observation: { ...mapFixture.map.observation, truncated: true }
    };
    const { client } = clientFor({ map: truncated });
    renderPage(client);

    await user.click(await screen.findByRole('tab', { name: 'Mapa do sistema' }));
    await user.click(await screen.findByRole('button', { name: 'Ler a aplicação aberta' }));

    expect(await screen.findByText(/parou no teto de páginas ou de tempo/)).toBeVisible();
  });

  it('sem navegador instalado a leitura da aplicação mostra o motivo e o mapa do código continua', async () => {
    const user = userEvent.setup();
    const { client } = clientFor({
      failOn: {
        method: 'quality.assessment.map.observe',
        code: 'BROWSER_UNAVAILABLE',
        message: 'Nenhum navegador instalado.'
      }
    });
    renderPage(client);

    await user.click(await screen.findByRole('tab', { name: 'Mapa do sistema' }));
    await user.click(await screen.findByRole('button', { name: 'Ler a aplicação aberta' }));

    expect(await screen.findByText('Nenhum navegador instalado.')).toBeVisible();
    expect(screen.getByRole('button', { name: 'Ler o código' })).toBeEnabled();
  });

  it('apagar pede confirmação, apaga pelo motor e volta ao formulário', async () => {
    const user = userEvent.setup();
    const { client, calls } = clientFor();
    renderPage(client);

    await user.click(await screen.findByRole('button', { name: 'Apagar avaliação' }));
    const confirm = screen.getByRole('group', { name: 'Apagar a avaliação' });
    expect(confirm).toHaveTextContent('Não dá para desfazer');
    expect(methods(calls)).not.toContain('quality.assessment.remove');
    await user.click(within(confirm).getByRole('button', { name: 'Apagar' }));

    expect(await screen.findByRole('form', { name: 'Nova avaliação' })).toBeVisible();
    expect(calls.find((call) => call.method === 'quality.assessment.remove')?.params).toEqual({
      projectId: project.projectId,
      assessmentId: ID
    });
  });

  it('desistir de apagar não chama o motor', async () => {
    const user = userEvent.setup();
    const { client, calls } = clientFor();
    renderPage(client);

    await user.click(await screen.findByRole('button', { name: 'Apagar avaliação' }));
    await user.click(
      within(screen.getByRole('group', { name: 'Apagar a avaliação' })).getByRole('button', { name: 'Manter' })
    );

    expect(methods(calls)).not.toContain('quality.assessment.remove');
    expect(screen.getByRole('button', { name: 'Apagar avaliação' })).toBeVisible();
  });
});
