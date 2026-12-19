import aiToolsFixture from '@contracts/fixtures/aitools/list.json';
import connectedFixture from '@contracts/fixtures/models/connection.json';
import multiFixture from '@contracts/fixtures/models/connection-multi.json';
import { render, screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { MemoryRouter } from 'react-router';
import { describe, expect, it } from 'vitest';

import { EngineError, type EngineClient } from '@/shared/api';
import { AppProviders } from '@/shared/components';
import { modelConnectionSchema, type ModelConnection } from '@/shared/schema';
import { expectNoA11yViolations } from '@/test/a11y';
import { chooseOption, optionsOf } from '@/test/choose-option';

import { ModelSettingsPage } from '../model-settings-page';

const testKey = 'sk-test-chave-fase-i1-7c2d41';
const checkedAt = '2026-11-10T12:00:00+00:00';

const connected = modelConnectionSchema.parse(connectedFixture);
const multi = modelConnectionSchema.parse(multiFixture);
const none: ModelConnection = {
  configured: false,
  provider: '',
  providers: connected.providers.map((provider) => ({
    ...provider,
    configured: false,
    isDefault: false,
    status: 'none',
    protection: null,
    checkedAt: null,
    lastError: null,
    health: {
      state: 'disconnected',
      reason: 'not_connected',
      label: 'Sem chave',
      message: 'Este provedor não tem chave de API.',
      fix: 'Cole a chave do provedor em Conexões › Modelos de IA.'
    }
  })),
  purposes: [],
  budgets: connected.budgets
};
const purposeTemplate = connected.purposes.map((purpose) => ({ ...purpose, isDefault: true }));

type Provider = ModelConnection['providers'][number];

// O estado explicado acompanha o status, como o motor faz em `ConnectionHealth.Of`; só os casos que estes testes usam.
function healthOf(provider: Provider): Provider['health'] {
  if (!provider.configured)
    return {
      state: 'disconnected',
      reason: 'not_connected',
      label: 'Sem chave',
      message: 'Este provedor não tem chave de API.',
      fix: 'Cole a chave do provedor em Conexões › Modelos de IA.'
    };
  if (provider.status === 'connected')
    return { state: 'ok', reason: null, label: 'Conectada', message: null, fix: null };
  if (provider.status === 'untested')
    return {
      state: 'attention',
      reason: 'untested',
      label: 'Não testada',
      message: 'A chave está guardada, mas ainda não foi testada com o provedor.',
      fix: 'Use «Testar» no provedor, em Conexões › Modelos de IA.'
    };
  return {
    state: 'attention',
    reason: 'credential_rejected',
    label: 'Chave recusada',
    message: 'O provedor recusou a chave de API: ela foi apagada, venceu ou foi copiada pela metade.',
    fix: 'Crie outra chave no site do provedor e salve em Conexões › Modelos de IA.'
  };
}

function patch(state: ModelConnection, id: string, changes: Partial<Provider>): ModelConnection {
  return {
    ...state,
    providers: state.providers.map((provider) => {
      if (provider.id !== id) return provider;
      const changed = { ...provider, ...changes };
      return { ...changed, health: healthOf(changed) };
    })
  };
}

// O que o motor faz depois de cada ação: o padrão é o escolhido se ainda tem chave, senão o primeiro; finalidade sem
// escolha, ou com escolha de provedor sem chave, segue o padrão.
function settle(state: ModelConnection): ModelConnection {
  const withKey = state.providers.filter((provider) => provider.configured);
  const fallback = withKey.find((provider) => provider.id === state.provider) ?? withKey[0];
  if (!fallback) return { ...state, configured: false, provider: '', purposes: [] };

  const source = state.purposes.length > 0 ? state.purposes : purposeTemplate;
  return {
    ...state,
    configured: true,
    provider: fallback.id,
    providers: state.providers.map((provider) => ({ ...provider, isDefault: provider.id === fallback.id })),
    purposes: source.map((purpose) =>
      purpose.isDefault || !withKey.some((provider) => provider.id === purpose.provider)
        ? { ...purpose, provider: fallback.id, model: fallback.model, isDefault: true }
        : purpose
    )
  };
}

type Behavior = { refuseSave?: boolean; refuseTest?: boolean; refusePurpose?: boolean; refuseBudget?: boolean };

type Fake = EngineClient & { requests: { method: string; params: Record<string, unknown> }[] };

function client(initial: ModelConnection, behavior: Behavior = {}): Fake {
  let state = initial;
  const requests: Fake['requests'] = [];
  return {
    requests,
    async request(method, params, schema) {
      requests.push({ method, params });
      const provider = String(params.provider ?? '');
      switch (method) {
        case 'model.connection':
          return schema.parse(state);
        case 'model.save':
          if (behavior.refuseSave) throw new EngineError('MODEL_AUTH_FAILED', 'O provedor recusou a chave.');
          state = settle(
            patch({ ...state, provider: state.provider || provider }, provider, {
              configured: true,
              status: 'connected',
              protection: 'vault',
              checkedAt,
              lastError: null
            })
          );
          return schema.parse({ configured: true, provider: state.provider });
        case 'model.test':
          state = patch(
            state,
            provider,
            behavior.refuseTest
              ? {
                  status: 'error',
                  checkedAt,
                  lastError: { code: 'MODEL_AUTH_FAILED', message: 'O provedor recusou a chave.', at: checkedAt }
                }
              : { status: 'connected', checkedAt, lastError: null }
          );
          return schema.parse(state);
        case 'model.remove':
          state = settle(
            patch(state, provider, {
              configured: false,
              status: 'none',
              protection: null,
              checkedAt: null,
              lastError: null
            })
          );
          return schema.parse(state);
        case 'model.default':
          state = settle({ ...state, provider });
          return schema.parse(state);
        case 'model.purpose': {
          if (behavior.refusePurpose)
            throw new EngineError(
              'MODEL_CHOICE_DENIED',
              'Esse modelo não está disponível: o provedor dele não tem chave.'
            );
          const model = typeof params.model === 'string' ? params.model : null;
          const owner = state.providers.find((entry) => entry.models.some((option) => option.id === model));
          const fallback = state.providers.find((entry) => entry.isDefault);
          state = {
            ...state,
            purposes: state.purposes.map((purpose) =>
              purpose.id !== params.purpose
                ? purpose
                : model === null || !owner || model === fallback?.model
                  ? { ...purpose, provider: fallback!.id, model: fallback!.model, isDefault: true }
                  : { ...purpose, provider: owner.id, model, isDefault: false }
            )
          };
          return schema.parse(state);
        }
        case 'model.budget': {
          if (behavior.refuseBudget)
            throw new EngineError(
              'MODEL_BUDGET_OUT_OF_RANGE',
              'O teto de Fluxos de engenharia vai de 2.000 a 64.000 tokens.'
            );
          const tokens = typeof params.tokens === 'number' ? params.tokens : null;
          state = {
            ...state,
            budgets: state.budgets.map((budget) =>
              budget.purpose !== params.purpose
                ? budget
                : { ...budget, tokens: tokens ?? budget.defaultTokens, isDefault: tokens === null }
            )
          };
          return schema.parse(state);
        }
        case 'aitool.list':
          return schema.parse(aiToolsFixture);
        default:
          throw new Error(`${method} ${JSON.stringify(params)}`);
      }
    },
    async onEvent() {
      return () => undefined;
    }
  };
}

const renderPage = (api: EngineClient) =>
  render(
    <AppProviders>
      <MemoryRouter>
        <ModelSettingsPage client={api} />
      </MemoryRouter>
    </AppProviders>
  );

// Os provedores são cartões de escolha única; o do cartão escolhido abre num painel logo abaixo.
const providerGroup = () => screen.findByRole('group', { name: 'Qual provedor você usa?' });
const nameOf = (name: string) => new RegExp(`^${name}(?!-)`);
const cardOf = (name: string) => screen.getByRole('radio', { name: nameOf(name) }).closest('label')!;
const panelOf = (name: string) => screen.findByRole('region', { name: `Conexão com ${name}` });
const chooseProvider = async (name: string) => {
  await providerGroup();
  await userEvent.click(screen.getByRole('radio', { name: nameOf(name) }));
  return panelOf(name);
};

async function connectWith(name: string, key = testKey) {
  const panel = await chooseProvider(name);
  await userEvent.type(within(panel).getByLabelText(`Chave de API (${name})`), key);
  await userEvent.click(within(panel).getByRole('button', { name: `Conferir e guardar a chave de ${name}` }));
  return panel;
}

const providerNames = (group: HTMLElement) =>
  within(group)
    .getAllByRole('radio')
    .map(
      (radio) =>
        /^(OpenAI-compatible|OpenAI|Anthropic|Google Gemini)/.exec(radio.closest('label')?.textContent ?? '')?.[1]
    );
const modelCalls = (api: Fake) =>
  api.requests.map((request) => request.method).filter((method) => method.startsWith('model.'));

describe('Modelos de IA · provedores', () => {
  it('a tela se chama Modelos de IA, o mesmo nome nos dois menus que a abrem', async () => {
    renderPage(client(none));
    expect(await screen.findByRole('heading', { level: 1, name: 'Modelos de IA' })).toBeInTheDocument();
  });

  it('mostra no topo as duas maneiras de usar IA, com o estado de cada uma', async () => {
    renderPage(client(none));

    const card = await screen.findByRole('region', { name: 'Duas maneiras de usar IA no Spock' });
    expect(within(card).getByText('Chave de um provedor')).toBeInTheDocument();
    expect(within(card).getByText('Sem chave')).toBeInTheDocument();
    // Só entram os agentes que o Spock liga ao projeto: o Gemini CLI está instalado, mas sem suporte do Harness.
    expect(await within(card).findByText('Claude Code, Codex CLI')).toBeInTheDocument();
    expect(within(card).getByRole('link', { name: 'Ligar o agente ao projeto' })).toHaveAttribute(
      'href',
      '/agentes/ide'
    );
    // A chave se cola logo abaixo, na própria tela: o cartão não repete o botão.
    expect(within(card).queryByRole('link', { name: 'Configurar a chave' })).not.toBeInTheDocument();
  });

  it('com a chave guardada, o cartão diz que está configurada e o agente continua disponível', async () => {
    renderPage(client(connected));

    const card = await screen.findByRole('region', { name: 'Duas maneiras de usar IA no Spock' });
    expect(await within(card).findByText('Chave configurada')).toBeInTheDocument();
    expect(await within(card).findByText('Claude Code, Codex CLI')).toBeInTheDocument();
  });

  it('no primeiro uso, diz que nada depende de IA e pede um provedor só, não três chaves', async () => {
    const { container } = renderPage(client(none));

    expect(await screen.findByText('Nenhum modelo conectado')).toBeInTheDocument();
    expect(screen.getByText(/Leituras e verificações locais seguem funcionando/)).toBeInTheDocument();
    const group = await providerGroup();
    expect(providerNames(group)).toEqual(['OpenAI', 'Anthropic', 'Google Gemini', 'OpenAI-compatible']);
    expect(within(group).getAllByText('Sem chave')).toHaveLength(4);
    expect(screen.getAllByLabelText(/^Chave de API/)).toHaveLength(1);
    const openai = await panelOf('OpenAI');
    expect(within(openai).getByText(/platform\.openai\.com/)).toBeInTheDocument();

    const anthropic = await chooseProvider('Anthropic');
    expect(within(anthropic).getByLabelText('Chave de API (Anthropic)')).toBeInTheDocument();
    expect(within(anthropic).getByText(/console\.anthropic\.com/)).toBeInTheDocument();
    expect(within(anthropic).getByText('Cole a chave para continuar.')).toBeInTheDocument();

    await expectNoA11yViolations(container);
  });

  it('a chave nasce oculta e se mostra só a pedido, e trocar de provedor não leva o que foi digitado junto', async () => {
    renderPage(client(none));

    const openai = await panelOf('OpenAI');
    const field = within(openai).getByLabelText('Chave de API (OpenAI)');
    expect(field).toHaveAttribute('type', 'password');
    await userEvent.type(field, testKey);

    await userEvent.click(within(openai).getByRole('button', { name: 'Mostrar Chave de API (OpenAI)' }));
    expect(field).toHaveAttribute('type', 'text');
    await userEvent.click(within(openai).getByRole('button', { name: 'Ocultar Chave de API (OpenAI)' }));
    expect(field).toHaveAttribute('type', 'password');

    const anthropic = await chooseProvider('Anthropic');
    expect(within(anthropic).getByLabelText('Chave de API (Anthropic)')).toHaveValue('');
    expect(document.body.textContent).not.toContain(testKey);
  });

  it('a seleção é um grupo de opções de verdade: as setas do teclado trocam de provedor', async () => {
    renderPage(client(none));

    const first = await screen.findByRole('radio', { name: nameOf('OpenAI') });
    expect(first).toBeChecked();
    first.focus();
    await userEvent.keyboard('{ArrowRight}');

    expect(screen.getByRole('radio', { name: nameOf('Anthropic') })).toBeChecked();
    expect(await panelOf('Anthropic')).toBeInTheDocument();
  });

  it('conecta um provedor, guarda a chave sem ecoá-la e leva o foco ao cartão dele', async () => {
    const api = client(none);
    const { container } = renderPage(api);

    await connectWith('OpenAI');

    const openai = await panelOf('OpenAI');
    expect(await within(openai).findByText('Chave de OpenAI guardada: o provedor a aceitou.')).toBeInTheDocument();
    expect(cardOf('OpenAI')).toHaveTextContent('Conectada');
    expect(cardOf('OpenAI')).toHaveTextContent('Padrão');
    await waitFor(() => expect(screen.getByRole('heading', { level: 3, name: 'OpenAI' })).toHaveFocus());
    expect(screen.queryByText('Nenhum modelo conectado')).not.toBeInTheDocument();
    expect(within(openai).getByRole('button', { name: 'Testar a conexão com OpenAI' })).toBeInTheDocument();
    expect(container.textContent).not.toContain(testKey);
    expect(modelCalls(api)).toEqual(['model.connection', 'model.save', 'model.connection']);
    expect(api.requests.find((request) => request.method === 'model.save')!.params).toEqual({
      provider: 'openai',
      key: testKey
    });

    await expectNoA11yViolations(container);
  });

  it('Enter no campo da chave faz o mesmo que o botão, e só quando a chave é aceitável', async () => {
    const api = client(none);
    renderPage(api);

    const panel = await chooseProvider('OpenAI');
    const field = within(panel).getByLabelText('Chave de API (OpenAI)');
    await userEvent.type(field, 'curta demais{Enter}');
    expect(modelCalls(api)).not.toContain('model.save');

    await userEvent.clear(field);
    await userEvent.type(field, `${testKey}{Enter}`);

    expect(
      await within(await panelOf('OpenAI')).findByText('Chave de OpenAI guardada: o provedor a aceitou.')
    ).toBeInTheDocument();
    expect(modelCalls(api)).toContain('model.save');
  });

  it('se o provedor recusa ao guardar, diz o motivo ali mesmo e nada fica conectado', async () => {
    renderPage(client(none, { refuseSave: true }));

    const panel = await connectWith('OpenAI');

    expect(await within(panel).findByRole('alert')).toHaveTextContent(
      'O provedor recusou a chave. Confira se copiou a chave inteira'
    );
    expect(screen.queryByText('Conectada')).not.toBeInTheDocument();
    expect(screen.getByText('Nenhum modelo conectado')).toBeInTheDocument();
    await waitFor(() => expect(within(panel).getByLabelText('Chave de API (OpenAI)')).toHaveFocus());
  });

  it('uma chave mal copiada aparece como erro no campo e explica a regra', async () => {
    renderPage(client(none));

    const panel = await panelOf('OpenAI');
    const field = within(panel).getByLabelText('Chave de API (OpenAI)');
    await userEvent.type(field, 'curta demais');

    expect(field).toHaveAttribute('aria-invalid', 'true');
    expect(within(panel).getByText(/^Confira se copiou a chave inteira\./)).toBeInTheDocument();
    expect(within(panel).getByRole('button', { name: 'Conferir e guardar a chave de OpenAI' })).toBeDisabled();
  });

  it('o OpenAI-compatible pede o destino da lista antes da chave', async () => {
    const api = client(none);
    renderPage(api);

    const panel = await chooseProvider('OpenAI-compatible');
    expect(within(panel).getByRole('group', { name: 'Qual destino da lista permitida?' })).toBeInTheDocument();
    await userEvent.type(within(panel).getByLabelText(/^Chave de API/), testKey);
    await userEvent.click(within(panel).getByRole('button', { name: /^Conferir e guardar a chave de/ }));

    await within(panel).findByText(/guardada: o provedor a aceitou/);
    const save = api.requests.find((request) => request.method === 'model.save')!;
    expect(save.params).toMatchObject({ provider: 'compatible', key: testKey });
    expect(save.params.gateway).toEqual(expect.any(String));
  });

  it('sem motor, diz o que fazer e deixa tentar de novo, sem ficar "lendo" junto do erro', async () => {
    const api = client(none);
    const request = api.request.bind(api);
    let down = true;
    api.request = async (method, params, schema) => {
      if (down && method === 'model.connection')
        throw new EngineError('ENGINE_NOT_RUNNING', 'O motor não está em execução.');
      return request(method, params, schema);
    };
    renderPage(api);

    const providers = await screen.findByRole('region', { name: 'Provedores' });
    expect(await within(providers).findByRole('alert')).toHaveTextContent(
      'O motor não está em execução. Tente de novo em instantes; se continuar, feche e abra o aplicativo.'
    );
    expect(within(providers).queryByText('Lendo a configuração…')).not.toBeInTheDocument();

    down = false;
    await userEvent.click(within(providers).getByRole('button', { name: 'Tentar de novo' }));
    expect(await providerGroup()).toBeInTheDocument();
  });

  it('diz que cada chave é de um provedor e que é conferida antes de ser guardada', async () => {
    renderPage(client(connected));

    expect(await screen.findByText(/não mexe nas dos outros/)).toBeInTheDocument();
    expect(screen.getByText(/conferida com o provedor antes de ser guardada/)).toBeInTheDocument();
    expect(screen.getByText(/O provedor padrão vale para tudo/)).toBeInTheDocument();
  });

  it('mostra o modelo padrão do provedor, quando foi conferida e que o provedor aceitou', async () => {
    renderPage(client(connected));

    const openai = await panelOf('OpenAI');

    expect(cardOf('OpenAI')).toHaveTextContent('Conectada');
    expect(within(openai).getByText('Modelo padrão').nextElementSibling).toHaveTextContent('gpt-4o-mini');
    expect(within(openai).getByText('Última conferência').nextElementSibling).not.toHaveTextContent(/nunca conferida/i);
  });

  it('uma chave que nunca foi conferida diz isso, sem fingir que funciona', async () => {
    renderPage(client(patch(connected, 'openai', { status: 'untested', checkedAt: null })));

    const openai = await panelOf('OpenAI');

    expect(cardOf('OpenAI')).toHaveTextContent('Não testada');
    expect(within(openai).getByText(/nunca conferida com o provedor/i)).toBeInTheDocument();
    expect(cardOf('OpenAI')).not.toHaveTextContent('Conectada');
  });

  it('diz onde cada chave está guardada, sem rodeio', async () => {
    const vault = renderPage(client(patch(connected, 'openai', { protection: 'vault' })));
    expect(await screen.findByText('Guardada com a proteção do sistema operacional.')).toBeInTheDocument();
    vault.unmount();

    renderPage(client(patch(connected, 'openai', { protection: 'file' })));
    expect(await screen.findByText(/sem a proteção do sistema: não há cofre disponível aqui/)).toBeInTheDocument();
  });

  it('conferir um provedor confirma quando ele aceita, e só mexe no estado dele', async () => {
    const api = client(patch(multi, 'openai', { status: 'untested', checkedAt: null }));
    renderPage(api);

    await userEvent.click(await screen.findByRole('button', { name: 'Testar a conexão com OpenAI' }));

    expect(await screen.findByText('OpenAI aceitou a chave.')).toBeInTheDocument();
    expect(cardOf('OpenAI')).toHaveTextContent('Conectada');
    expect(cardOf('Anthropic')).toHaveTextContent('Chave recusada');
    expect(api.requests.find((request) => request.method === 'model.test')!.params).toEqual({ provider: 'openai' });
  });

  it('testar não confirma nada quando o provedor recusa: a recusa aparece no estado, não como sucesso', async () => {
    renderPage(client(connected, { refuseTest: true }));

    await userEvent.click(await screen.findByRole('button', { name: 'Testar a conexão com OpenAI' }));

    expect(await screen.findByText('Chave recusada')).toBeInTheDocument();
    expect(
      screen.getByText(/^O provedor recusou a chave de API: .* Crie outra chave no site do provedor/)
    ).toBeInTheDocument();
    expect(screen.queryByText('OpenAI aceitou a chave.')).not.toBeInTheDocument();
    expect(screen.queryByRole('alert')).not.toBeInTheDocument();
  });

  it('só oferece testar, tornar padrão e remover onde faz sentido', async () => {
    renderPage(client(connected));

    const openai = await panelOf('OpenAI');

    expect(within(openai).getByRole('button', { name: 'Testar a conexão com OpenAI' })).toBeInTheDocument();
    expect(within(openai).getByRole('button', { name: 'Remover a chave de OpenAI' })).toBeInTheDocument();
    expect(within(openai).queryByRole('button', { name: 'Tornar OpenAI o provedor padrão' })).not.toBeInTheDocument();

    const anthropic = await chooseProvider('Anthropic');
    expect(within(anthropic).queryByRole('button', { name: /Testar a conexão/ })).not.toBeInTheDocument();
    expect(within(anthropic).queryByRole('button', { name: /Remover a chave/ })).not.toBeInTheDocument();
    expect(screen.queryByRole('region', { name: 'Conexão com OpenAI' })).not.toBeInTheDocument();
  });

  it('guardar a chave de um segundo provedor não troca o padrão e mantém o primeiro conectado', async () => {
    renderPage(client(connected));

    await connectWith('Anthropic');

    expect(await screen.findByText('Chave de Anthropic guardada: o provedor a aceitou.')).toBeInTheDocument();
    expect(cardOf('Anthropic')).toHaveTextContent('Conectada');
    expect(cardOf('OpenAI')).toHaveTextContent('Conectada');
    expect(screen.getAllByText('Padrão')).toHaveLength(1);
    expect(cardOf('OpenAI')).toHaveTextContent('Padrão');
  });

  it('com chave, trocar a chave fica recolhido e o botão diz Trocar chave', async () => {
    renderPage(client(connected));

    const openai = await panelOf('OpenAI');
    await userEvent.click(within(openai).getByText('Trocar a chave de OpenAI'));

    expect(within(openai).getByRole('button', { name: 'Trocar a chave de OpenAI' })).toHaveTextContent('Trocar chave');
    expect(screen.queryByRole('region', { name: 'Conexão com Anthropic' })).not.toBeInTheDocument();
  });

  it('tornar um provedor o padrão passa a marca para ele', async () => {
    const api = client(multi);
    renderPage(api);

    await chooseProvider('Anthropic');
    await userEvent.click(await screen.findByRole('button', { name: 'Tornar Anthropic o provedor padrão' }));

    expect(await screen.findByText('Anthropic é o provedor padrão.')).toBeInTheDocument();
    expect(cardOf('Anthropic')).toHaveTextContent('Padrão');
    expect(screen.getAllByText('Padrão')).toHaveLength(1);
    expect(api.requests.find((request) => request.method === 'model.default')!.params).toEqual({
      provider: 'anthropic'
    });
  });

  it('remover um provedor tira só a chave dele', async () => {
    const api = client(multi);
    renderPage(api);

    await chooseProvider('Anthropic');
    await userEvent.click(await screen.findByRole('button', { name: 'Remover a chave de Anthropic' }));
    const confirm = screen.getByRole('group', { name: 'Remover a chave de Anthropic' });
    expect(confirm).toHaveTextContent('para de funcionar até você salvar outra chave');
    expect(api.requests.some((request) => request.method === 'model.remove')).toBe(false);
    await userEvent.click(within(confirm).getByRole('button', { name: 'Remover chave' }));

    expect(await screen.findByText('Chave de Anthropic removida deste computador.')).toBeInTheDocument();
    expect(cardOf('Anthropic')).toHaveTextContent('Sem chave');
    expect(cardOf('OpenAI')).toHaveTextContent('Conectada');
    expect(api.requests.find((request) => request.method === 'model.remove')!.params).toEqual({
      provider: 'anthropic'
    });
  });

  it('remover o último provedor deixa a tela sem chave e some com as finalidades', async () => {
    renderPage(client(connected));

    await userEvent.click(await screen.findByRole('button', { name: 'Remover a chave de OpenAI' }));
    await userEvent.click(screen.getByRole('button', { name: 'Remover chave' }));

    expect(await screen.findByText('Nenhum modelo conectado')).toBeInTheDocument();
    expect(providerNames(await providerGroup())).toEqual(['OpenAI', 'Anthropic', 'Google Gemini', 'OpenAI-compatible']);
    expect(screen.queryByRole('combobox')).not.toBeInTheDocument();
  });

  it('o painel do provedor com chave não tem violações estruturais de acessibilidade', async () => {
    const { container } = renderPage(client(multi));

    await chooseProvider('Anthropic');
    await screen.findByRole('button', { name: 'Testar a conexão com Anthropic' });

    await expectNoA11yViolations(container);
  });
});

const openPanel = async (name: 'Provedores' | 'Finalidades' | 'Tetos') =>
  userEvent.click(await screen.findByRole('button', { name }));

describe('Modelos de IA · modelo por finalidade', () => {
  const selectOf = async (label: string) => await screen.findByRole('combobox', { name: label });

  it('mostra uma linha por finalidade, com modelos de todo provedor com chave e o padrão marcado', async () => {
    renderPage(client(multi));
    await openPanel('Finalidades');

    const judge = await selectOf('Juiz');

    expect(screen.getByText('Modelo por finalidade')).toBeInTheDocument();
    expect(await optionsOf(judge)).toEqual([
      'GPT-4o mini (OpenAI, padrão)',
      'GPT-4o (OpenAI)',
      'Claude Haiku 5.5 (Anthropic)',
      'Claude Sonnet 5.5 (Anthropic)',
      'Claude Opus 5.5 (Anthropic)'
    ]);
    expect(judge).toHaveTextContent('Claude Opus 5.5 (Anthropic)');
    expect(await selectOf('Assistente gerencial')).toHaveTextContent('GPT-4o mini (OpenAI, padrão)');
    expect(screen.getByText(/Dá uma segunda opinião sobre o resultado de uma execução/)).toBeInTheDocument();
  });

  it('escolher o modelo de outro provedor manda a finalidade e o modelo, avisa e mostra a escolha', async () => {
    const api = client(multi);
    renderPage(api);
    await openPanel('Finalidades');

    await chooseOption(await selectOf('Assistente gerencial'), /^Claude Sonnet 5.5 \(Anthropic\)$/);

    expect(await screen.findByText('Modelo de assistente gerencial atualizado.')).toBeInTheDocument();
    expect(api.requests.find((request) => request.method === 'model.purpose')!.params).toEqual({
      purpose: 'assistant',
      model: 'claude-sonnet-5-5'
    });
    expect(await selectOf('Assistente gerencial')).toHaveTextContent(/^Claude Sonnet 5.5 \(Anthropic\)$/);
    expect(await selectOf('Fluxos de engenharia')).toHaveTextContent('GPT-4o mini (OpenAI, padrão)');
  });

  it('escolher o padrão volta a finalidade ao padrão sem mandar modelo', async () => {
    const api = client(multi);
    renderPage(api);
    await openPanel('Finalidades');

    await chooseOption(await selectOf('Juiz'), 'GPT-4o mini (OpenAI, padrão)');

    await waitFor(() => expect(api.requests.some((request) => request.method === 'model.purpose')).toBe(true));
    expect(api.requests.find((request) => request.method === 'model.purpose')!.params).toEqual({ purpose: 'judge' });
    expect(await selectOf('Juiz')).toHaveTextContent('GPT-4o mini (OpenAI, padrão)');
  });

  it('diz que cada tarefa pode usar um modelo e onde fica o teto de tokens', async () => {
    renderPage(client(connected));
    await openPanel('Finalidades');

    expect(
      await screen.findByText(/Cada tarefa pode usar um modelo de qualquer provedor com chave/)
    ).toBeInTheDocument();
    expect(screen.getByText(/O limite de gasto fica na seção seguinte/)).toBeInTheDocument();
  });

  it('sem chave, a seção diz que a escolha aparece ali depois de conectar', async () => {
    renderPage(client(none));
    await openPanel('Finalidades');

    const section = await screen.findByRole('region', { name: 'Modelo por finalidade' });

    expect(
      within(section).getByText('Depois de conectar um provedor, você escolhe aqui o modelo de cada tarefa.')
    ).toBeInTheDocument();
    expect(within(section).queryByRole('combobox')).not.toBeInTheDocument();
  });

  it('se o motor recusa a escolha, mostra o motivo e mantém o modelo de antes', async () => {
    renderPage(client(multi, { refusePurpose: true }));
    await openPanel('Finalidades');

    await chooseOption(await selectOf('Assistente gerencial'), /^GPT-4o \(OpenAI\)$/);

    expect(await screen.findByRole('alert')).toHaveTextContent('Esse modelo não está disponível');
    expect(await selectOf('Assistente gerencial')).toHaveTextContent('GPT-4o mini (OpenAI, padrão)');
  });

  it('conectar outro provedor acrescenta os modelos dele às opções', async () => {
    renderPage(client(connected));
    await openPanel('Finalidades');
    expect(await optionsOf(await selectOf('Juiz'))).toEqual(['GPT-4o mini (OpenAI, padrão)', 'GPT-4o (OpenAI)']);

    await openPanel('Provedores');
    await connectWith('Anthropic');
    await screen.findByText('Chave de Anthropic guardada: o provedor a aceitou.');
    await openPanel('Finalidades');

    expect(await optionsOf(await selectOf('Juiz'))).toContain('Claude Opus 5.5 (Anthropic)');
  });

  it('remover o provedor de um modelo escolhido faz a finalidade voltar ao padrão', async () => {
    renderPage(client(multi));
    await openPanel('Finalidades');
    expect(await selectOf('Juiz')).toHaveTextContent('Claude Opus 5.5 (Anthropic)');

    await openPanel('Provedores');
    await chooseProvider('Anthropic');
    await userEvent.click(await screen.findByRole('button', { name: 'Remover a chave de Anthropic' }));
    await userEvent.click(screen.getByRole('button', { name: 'Remover chave' }));

    await screen.findByText('Chave de Anthropic removida deste computador.');
    await openPanel('Finalidades');
    expect(await selectOf('Juiz')).toHaveTextContent('GPT-4o mini (OpenAI, padrão)');
    expect(await optionsOf(await selectOf('Juiz'))).not.toContain('Claude Opus 5.5 (Anthropic)');
  });

  it('não tem violações estruturais de acessibilidade com vários provedores', async () => {
    const { container } = renderPage(client(multi));
    await openPanel('Finalidades');
    await selectOf('Juiz');

    await expectNoA11yViolations(container);
  });
});

describe('Modelos de IA · teto de tokens por finalidade', () => {
  const fieldOf = async (label: string) => screen.findByLabelText(`${label} (tokens por execução)`);

  it('aparece mesmo sem chave, com o teto de hoje, a faixa e o padrão', async () => {
    renderPage(client(none));
    await openPanel('Tetos');

    expect(await screen.findByRole('heading', { name: 'Limite de gasto por execução' })).toBeInTheDocument();
    expect(await fieldOf('Fluxos de engenharia')).toHaveValue('20000');
    expect(await fieldOf('Investigação do assistente')).toHaveValue('30000');

    const workflow = screen.getByRole('article', { name: 'Fluxos de engenharia' });
    expect(within(workflow).getByText('Configurado').nextElementSibling).toHaveTextContent('20.000');
    expect(within(workflow).getByText('Padrão', { selector: 'dt' }).nextElementSibling).toHaveTextContent('20.000');
    expect(within(workflow).getByText('Faixa permitida').nextElementSibling).toHaveTextContent('2.000 a 64.000');
    // "Padrão" aparece como valor de referência e, de novo, como o estado do teto (sem alteração, sem personalização).
    expect(within(workflow).getAllByText('Padrão')).toHaveLength(2);
    expect(
      within(workflow).getByRole('meter', { name: /Posição do teto de Fluxos de engenharia/ })
    ).toBeInTheDocument();
    expect(screen.getByText(/segunda opinião do juiz/)).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: /Voltar o teto/ })).not.toBeInTheDocument();
    expect(screen.queryByText('Alteração não salva')).not.toBeInTheDocument();
  });

  it('os botões de passo e o campo mexem num rascunho: avisa que há alteração não salva e só vale ao salvar', async () => {
    const api = client(connected);
    renderPage(api);
    await openPanel('Tetos');

    const field = await fieldOf('Fluxos de engenharia');
    const card = screen.getByRole('article', { name: 'Fluxos de engenharia' });
    expect(within(card).getByRole('button', { name: 'Salvar o teto de Fluxos de engenharia' })).toBeDisabled();

    await userEvent.click(within(card).getByRole('button', { name: 'Aumentar o teto de Fluxos de engenharia' }));
    expect(field).toHaveValue('21000');
    expect(within(card).getByText('Alteração não salva')).toBeInTheDocument();
    expect(within(card).getByRole('button', { name: 'Salvar o teto de Fluxos de engenharia' })).toBeEnabled();
    expect(modelCalls(api)).not.toContain('model.budget');

    await userEvent.click(within(card).getByRole('button', { name: 'Diminuir o teto de Fluxos de engenharia' }));
    await userEvent.click(within(card).getByRole('button', { name: 'Diminuir o teto de Fluxos de engenharia' }));
    expect(field).toHaveValue('19000');

    await userEvent.click(within(card).getByRole('button', { name: 'Salvar o teto de Fluxos de engenharia' }));
    expect(
      await within(card).findByText('Teto de fluxos de engenharia: 19.000 tokens por execução.')
    ).toBeInTheDocument();
    expect(within(card).queryByText('Alteração não salva')).not.toBeInTheDocument();
    expect(within(card).getByText('Personalizado')).toBeInTheDocument();
  });

  it('Enter no campo do teto salva o valor digitado, e não salva um valor fora da faixa', async () => {
    const api = client(connected);
    renderPage(api);
    await openPanel('Tetos');

    const field = await fieldOf('Fluxos de engenharia');
    await userEvent.clear(field);
    await userEvent.type(field, '999999{Enter}');
    expect(modelCalls(api)).not.toContain('model.budget');

    await userEvent.clear(field);
    await userEvent.type(field, '17000{Enter}');

    expect(
      await within(field.closest('li')!).findByText('Teto de fluxos de engenharia: 17.000 tokens por execução.')
    ).toBeInTheDocument();
    expect(modelCalls(api)).toContain('model.budget');
  });

  it('os passos não saem da faixa permitida', async () => {
    renderPage(client(connected));
    await openPanel('Tetos');

    const field = await fieldOf('Fluxos de engenharia');
    await userEvent.clear(field);
    await userEvent.type(field, '2500');
    await userEvent.click(screen.getByRole('button', { name: 'Diminuir o teto de Fluxos de engenharia' }));

    expect(field).toHaveValue('2000');
  });

  it('a explicação do que entra no limite fica recolhida, ao alcance de quem quer ler', async () => {
    renderPage(client(connected));
    await openPanel('Tetos');

    const card = await screen.findByRole('article', { name: 'Fluxos de engenharia' });
    await userEvent.click(within(card).getByText('O que entra neste limite'));

    expect(within(card).getByText(/classificação, plano, arquitetura/)).toBeVisible();
  });

  it('salvar manda a finalidade e o número, avisa e oferece voltar ao padrão', async () => {
    const api = client(connected);
    renderPage(api);
    await openPanel('Tetos');

    const field = await fieldOf('Fluxos de engenharia');
    await userEvent.clear(field);
    await userEvent.type(field, '16000');
    await userEvent.click(screen.getByRole('button', { name: 'Salvar o teto de Fluxos de engenharia' }));

    const row = field.closest('li')!;
    expect(
      await within(row).findByText('Teto de fluxos de engenharia: 16.000 tokens por execução.')
    ).toBeInTheDocument();
    expect(api.requests.at(-1)).toEqual({ method: 'model.budget', params: { purpose: 'workflow', tokens: 16000 } });
    expect(await fieldOf('Fluxos de engenharia')).toHaveValue('16000');
    await waitFor(() => expect(field).toHaveFocus());

    await userEvent.click(screen.getByRole('button', { name: 'Voltar o teto de Fluxos de engenharia ao padrão' }));

    expect(await screen.findByText('Teto de fluxos de engenharia: 20.000 tokens por execução.')).toBeInTheDocument();
    expect(api.requests.at(-1)).toEqual({ method: 'model.budget', params: { purpose: 'workflow', tokens: null } });
    expect(field).toHaveValue('20000');
    await waitFor(() => expect(field).toHaveFocus());
  });

  it('fora da faixa ou sem ser número, explica e não deixa salvar', async () => {
    const api = client(connected);
    renderPage(api);
    await openPanel('Tetos');

    const field = await fieldOf('Investigação do assistente');
    for (const value of ['4999', '120001', '20.000', 'muito']) {
      await userEvent.clear(field);
      await userEvent.type(field, value);
      expect(screen.getByText('Use um número inteiro. De 5.000 a 120.000 tokens. Padrão: 30.000.')).toBeInTheDocument();
      expect(screen.getByRole('button', { name: 'Salvar o teto de Investigação do assistente' })).toBeDisabled();
    }
    expect(modelCalls(api)).not.toContain('model.budget');
  });

  it('se o motor recusa, mostra o motivo e o teto continua o de antes', async () => {
    renderPage(client(connected, { refuseBudget: true }));
    await openPanel('Tetos');

    const field = await fieldOf('Fluxos de engenharia');
    await userEvent.clear(field);
    await userEvent.type(field, '9000');
    await userEvent.click(screen.getByRole('button', { name: 'Salvar o teto de Fluxos de engenharia' }));

    expect(await screen.findByRole('alert')).toHaveTextContent('vai de 2.000 a 64.000 tokens');
    expect(screen.queryByRole('button', { name: /Voltar o teto/ })).not.toBeInTheDocument();
  });

  it('não tem violações estruturais de acessibilidade', async () => {
    const { container } = renderPage(client(connected));
    await openPanel('Tetos');
    await fieldOf('Fluxos de engenharia');

    await expectNoA11yViolations(container);
  });
});
