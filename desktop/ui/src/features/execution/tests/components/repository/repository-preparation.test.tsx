import catalogFixture from '@contracts/fixtures/golden/repo-catalog.json';
import decisionFixture from '@contracts/fixtures/golden/repo-prepare-decision.json';
import readyFixture from '@contracts/fixtures/golden/repo-prepare-ready.json';
import resolveFixture from '@contracts/fixtures/golden/repo-resolve.json';
import { cleanup, render, screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import type { ReactNode } from 'react';
import { afterEach, describe, expect, it, vi } from 'vitest';

import type { EngineClient } from '@/shared/api';
import { AppProviders } from '@/shared/components';
import type { ProjectHarness } from '@/shared/schema';
import type { TaskEnvironmentState } from '../../../hooks/use-task-environment';
import { expectNoA11yViolations } from '@/test/a11y';

import { RepositoryPreparation } from '../../../components/repository/repository-preparation';

type Handler = (params: Record<string, unknown>) => unknown;
const BRANCH = 'spock/app-1-tarefa';

// Responde com o que o motor respondeu de verdade (fixtures geradas pelo motor), não com formatos inventados.
function fakeEngine(handlers: Record<string, Handler>) {
  const calls: { method: string; params: Record<string, unknown> }[] = [];
  const client = {
    async request(method: string, params: Record<string, unknown>, schema: { parse: (value: unknown) => unknown }) {
      calls.push({ method, params });
      const handler = handlers[method];
      if (!handler) throw new Error(`sem resposta para ${method}`);
      return schema.parse(handler(params));
    },
    async onEvent() {
      return () => undefined;
    }
  } as unknown as EngineClient;
  return { client, calls, of: (method: string) => calls.filter((call) => call.method === method) };
}

function setup(
  handlers: Record<string, Handler>,
  onReady = vi.fn(),
  harness: ProjectHarness | null = null,
  environment?: TaskEnvironmentState,
  onRecheckHarness?: () => void,
  gate: { enabled?: boolean; preflight?: ReactNode } = {}
) {
  const engine = fakeEngine({ 'repo.resolve': () => resolveFixture, ...handlers });
  const briefFor = vi.fn((path: string | null, _baseBranch: string | null) => `PEDIDO ${path ?? 'sem pasta'}`);
  const view = render(
    <AppProviders>
      <RepositoryPreparation
        client={engine.client}
        projectId="p-000000000000"
        hint="Atuar na tarefa APP-1: corrigir o frete"
        branch={BRANCH}
        briefFor={briefFor}
        harness={harness}
        environment={environment}
        onRecheckHarness={onRecheckHarness}
        onReady={onReady}
        enabled={gate.enabled}
        preflight={gate.preflight}
      />
    </AppProviders>
  );
  return { ...engine, briefFor, onReady, view, user: userEvent.setup() };
}

const card = async () => within(await screen.findByTestId('repository-preparation'));

// Criar é sempre em dois gestos: pedir e confirmar o que será criado.
async function createEnvironment(user: ReturnType<typeof userEvent.setup>, section: ReturnType<typeof within>) {
  await user.click(await section.findByRole('button', { name: 'Preparar o ambiente' }));
  await user.click(await section.findByRole('button', { name: 'Criar ambiente' }));
}

afterEach(cleanup);

describe('Ambiente da tarefa', () => {
  it('com a conferência prévia dentro do cartão, não lê o projeto até ela liberar e depois segue como sempre', async () => {
    const preflight = <section aria-label="Antes de começar">Conferência</section>;
    const view = setup({}, vi.fn(), null, undefined, undefined, { enabled: false, preflight });

    const section = await card();
    expect(section.getByRole('region', { name: 'Antes de começar' })).toBeInTheDocument();
    expect(section.getByText(/depois que a conferência acima liberar a tarefa/)).toBeInTheDocument();
    expect(section.queryByText('Lendo o projeto…')).not.toBeInTheDocument();
    expect(view.of('repo.resolve')).toHaveLength(0);

    view.view.rerender(
      <AppProviders>
        <RepositoryPreparation
          client={view.client}
          projectId="p-000000000000"
          hint="Atuar na tarefa APP-1: corrigir o frete"
          branch={BRANCH}
          briefFor={view.briefFor}
          enabled
          preflight={preflight}
        />
      </AppProviders>
    );

    expect(await section.findByText('Pronto para preparar')).toBeInTheDocument();
    expect(section.getByRole('region', { name: 'Antes de começar' })).toBeInTheDocument();
    expect(view.of('repo.resolve')).toHaveLength(1);
  });

  it('antes de qualquer gesto só lê: mostra o projeto e não cria nada', async () => {
    const { of } = setup({});

    const section = await card();
    expect(await section.findByText('Pronto para preparar')).toBeInTheDocument();
    expect(section.getByText('Ainda não preparado')).toBeInTheDocument();
    expect(section.getByText(BRANCH)).toBeInTheDocument();
    expect(of('repo.resolve')[0]?.params).toMatchObject({
      projectId: 'p-000000000000',
      hint: expect.stringContaining('APP-1')
    });
    expect(of('repo.prepare')).toHaveLength(0);
  });

  it('só cria depois de a pessoa ver o que será criado e confirmar; cancelar não cria nada', async () => {
    const { user, of } = setup({ 'repo.prepare': () => readyFixture });
    const section = await card();

    await user.click(await section.findByRole('button', { name: 'Preparar o ambiente' }));
    expect(section.getByText(new RegExp(`vai criar a branch ${BRANCH}`))).toBeInTheDocument();
    expect(section.getByText(/os hooks do projeto não rodam/)).toBeInTheDocument();
    expect(section.getByText(/Sua pasta, a branch aberta e as alterações em andamento não mudam/)).toBeInTheDocument();
    await user.click(section.getByRole('button', { name: 'Cancelar' }));

    expect(of('repo.prepare')).toHaveLength(0);
    expect(section.getByRole('button', { name: 'Preparar o ambiente' })).toBeInTheDocument();
  });

  it('um repositório que será baixado diz que a cópia fica na pasta de dados do Spock, não nas suas pastas', async () => {
    const toClone = {
      resolution: {
        ...resolveFixture.resolution,
        state: 'to_clone',
        local: null,
        remote: 'acme/loja',
        remoteUrl: 'https://github.com/acme/loja'
      }
    };
    const { user } = setup({ 'repo.resolve': () => toClone });
    const section = await card();

    await user.click(await section.findByRole('button', { name: 'Preparar o ambiente' }));

    expect(section.getByText(/vai baixar uma cópia do repositório para a pasta de dados dele/)).toBeInTheDocument();
    expect(section.getByText(/Nada é gravado nas suas pastas/)).toBeInTheDocument();
  });

  it('se só a segunda chamada (com o caminho) falha, o ambiente continua pronto e o cartão não mostra erro', async () => {
    let calls = 0;
    const onReady = vi.fn();
    const { user } = setup(
      {
        'repo.prepare': () => {
          calls += 1;
          if (calls > 1) throw new Error('disco cheio');
          return readyFixture;
        }
      },
      onReady
    );
    const section = await card();

    await createEnvironment(user, section);

    expect(await section.findByText('Ambiente pronto')).toBeInTheDocument();
    expect(section.queryByRole('alert')).not.toBeInTheDocument();
    expect(calls).toBe(2);
    expect(onReady).toHaveBeenCalledTimes(1);
  });

  it('preparar cria o ambiente e repete com o caminho para o pedido mandar trabalhar nele', async () => {
    const onReady = vi.fn();
    const { user, of, briefFor } = setup({ 'repo.prepare': () => readyFixture }, onReady);
    const section = await card();

    await createEnvironment(user, section);

    expect(await section.findByText('Ambiente pronto')).toBeInTheDocument();
    expect(section.getByText(/Criado em/)).toBeInTheDocument();
    expect(section.getByText(/não foi tocada/)).toBeInTheDocument();
    expect(of('repo.prepare')).toHaveLength(2);
    expect(of('repo.prepare')[0]?.params).toMatchObject({ branch: BRANCH, brief: 'PEDIDO sem pasta' });
    expect(briefFor).toHaveBeenNthCalledWith(1, null, null);
    expect(briefFor).toHaveBeenLastCalledWith(readyFixture.outcome.workspace.workingDirectory, 'develop');
    expect(of('repo.prepare')[1]?.params).toMatchObject({
      brief: `PEDIDO ${readyFixture.outcome.workspace.workingDirectory}`
    });
    expect(onReady).toHaveBeenCalledTimes(1);
    expect(onReady).toHaveBeenCalledWith(expect.objectContaining({ workBranch: BRANCH, baseBranch: 'develop' }));
    expect(section.queryByRole('button', { name: 'Preparar o ambiente' })).not.toBeInTheDocument();
  });

  it('na primeira criação a tela diz "Criado" e a base buscada, mesmo com a segunda chamada respondendo "retomado"', async () => {
    const workspace = readyFixture.outcome.workspace;
    const resumed = {
      outcome: {
        ...readyFixture.outcome,
        workspace: { ...workspace, created: false, baseFreshness: 'resumed' },
        steps: [{ id: 'resume', label: 'Retomar o ambiente', status: 'done', detail: 'já existia' }]
      }
    };
    const answers = [readyFixture, resumed];
    const { user } = setup({ 'repo.prepare': () => answers.shift() });
    const section = await card();

    await createEnvironment(user, section);

    expect(await section.findByText('Ambiente pronto')).toBeInTheDocument();
    expect(section.getByText(/^Criado em /)).toBeInTheDocument();
    expect(section.queryByText(/Retomado em/)).not.toBeInTheDocument();
    expect(section.getByText(/a partir da versão do servidor, buscada agora/)).toBeInTheDocument();
    expect(section.queryByText(/ambiente retomado/)).not.toBeInTheDocument();
    expect(section.queryByText(/a partir da a mesma/)).not.toBeInTheDocument();
  });

  describe('escolher a base da tarefa', () => {
    const PREVIOUS = 'spock/feat/APP-0-anterior';
    const withBases = {
      ...resolveFixture,
      bases: {
        default: 'develop',
        branches: [
          { name: 'develop', local: true, remote: true, task: false },
          { name: 'main', local: false, remote: true, task: false },
          { name: PREVIOUS, local: true, remote: true, task: true }
        ]
      }
    };

    it('a lista oferece a regra padrão e as branches, com a de outra tarefa marcada', async () => {
      const { user } = setup({ 'repo.resolve': () => withBases });
      const section = await card();
      await user.click(await section.findByRole('button', { name: 'Preparar o ambiente' }));

      await user.click(section.getByRole('combobox', { name: 'Base da tarefa' }));

      const options = within(await screen.findByRole('listbox')).getAllByRole('option');
      expect(options.map((option) => option.textContent)).toEqual([
        'Padrão: develop',
        'develop',
        'main',
        `${PREVIOUS} (outra tarefa do Spock)`
      ]);
    });

    it('sem mexer na lista, o preparo segue a regra padrão e não manda base', async () => {
      const { user, of } = setup({ 'repo.resolve': () => withBases, 'repo.prepare': () => readyFixture });
      const section = await card();

      await createEnvironment(user, section);

      await section.findByText('Ambiente pronto');
      expect(of('repo.prepare')[0]?.params).not.toHaveProperty('baseBranch');
    });

    it('a base escolhida vai ao motor, aparece no que será criado e no pedido ao agente', async () => {
      const { user, of, briefFor } = setup({ 'repo.resolve': () => withBases, 'repo.prepare': () => readyFixture });
      const section = await card();
      await user.click(await section.findByRole('button', { name: 'Preparar o ambiente' }));

      await user.click(section.getByRole('combobox', { name: 'Base da tarefa' }));
      await user.click(await screen.findByRole('option', { name: new RegExp(PREVIOUS) }));

      expect(section.getByText(new RegExp(`a partir da branch ${PREVIOUS}, que você escolheu`))).toBeInTheDocument();
      expect(section.getByText(/ainda pode mudar, e o PR dela é aberto contra ela/)).toBeInTheDocument();
      expect(section.getByText(`${PREVIOUS} (escolhida por você)`)).toBeInTheDocument();

      await user.click(section.getByRole('button', { name: 'Criar ambiente' }));
      await section.findByText('Ambiente pronto');

      expect(of('repo.prepare')[0]?.params).toMatchObject({ baseBranch: PREVIOUS, branch: BRANCH });
      expect(briefFor).toHaveBeenNthCalledWith(1, null, PREVIOUS);
    });

    it('o seletor da base tem rótulo e nenhuma violação de acessibilidade', async () => {
      const { user, view } = setup({ 'repo.resolve': () => withBases });
      const section = await card();
      await user.click(await section.findByRole('button', { name: 'Preparar o ambiente' }));
      await section.findByRole('combobox', { name: 'Base da tarefa' });

      await expectNoA11yViolations(view.container);
    });

    it('com o ambiente já criado não oferece trocar a base', async () => {
      const ready: TaskEnvironmentState = {
        status: 'ready',
        environment: {
          projectId: 'p-000000000000',
          branch: BRANCH,
          state: 'ready',
          base: 'main',
          worktreePath: '/dados/ambientes/app-1',
          briefPath: null,
          created: false,
          preparedAt: null
        }
      };
      const { user } = setup({ 'repo.resolve': () => withBases }, vi.fn(), null, ready);
      const section = await card();

      await user.click(await section.findByRole('button', { name: 'Preparar o ambiente' }));

      expect(section.queryByRole('combobox', { name: 'Base da tarefa' })).not.toBeInTheDocument();
    });

    it('um motor sem a lista de bases continua preparando pela regra padrão', async () => {
      const { user } = setup({
        'repo.resolve': () => ({ resolution: resolveFixture.resolution }),
        'repo.prepare': () => readyFixture
      });
      const section = await card();

      await user.click(await section.findByRole('button', { name: 'Preparar o ambiente' }));

      expect(section.queryByRole('combobox', { name: 'Base da tarefa' })).not.toBeInTheDocument();
      expect(section.getByRole('button', { name: 'Criar ambiente' })).toBeInTheDocument();
    });
  });

  it('sem base conhecida pergunta, e a escolha vai na chamada seguinte', async () => {
    const answers = [decisionFixture, readyFixture];
    const { user, of } = setup({ 'repo.prepare': () => answers.shift() });
    const section = await card();
    await createEnvironment(user, section);

    const question = await section.findByRole('group', { name: 'Qual branch deve ser a base da tarefa?' });
    expect(section.getByText('Falta uma decisão')).toBeInTheDocument();
    await user.click(within(question).getByRole('button', { name: 'trunk' }));

    expect(await section.findByText('Ambiente pronto')).toBeInTheDocument();
    expect(of('repo.prepare')[1]?.params).toMatchObject({ baseBranch: 'trunk', projectId: 'p-000000000000' });
  });

  it('bloqueado mostra o motivo como alerta e deixa tentar de novo', async () => {
    const blocked = {
      outcome: {
        ...decisionFixture.outcome,
        state: 'blocked',
        decision: null,
        code: 'REPO_NOT_GIT',
        message: 'A pasta do projeto não é um repositório git.'
      }
    };
    const { user } = setup({ 'repo.prepare': () => blocked });
    const section = await card();

    await createEnvironment(user, section);

    expect(await section.findByRole('alert')).toHaveTextContent('não é um repositório git');
    expect(section.getByRole('button', { name: 'Tentar de novo' })).toBeEnabled();
  });

  it('falha de comunicação com o motor aparece como alerta, sem ambiente', async () => {
    const { user } = setup({
      'repo.prepare': () => {
        throw new Error('motor indisponível');
      }
    });
    const section = await card();

    await createEnvironment(user, section);

    expect(await section.findByRole('alert')).toBeInTheDocument();
    expect(section.getByRole('button', { name: 'Tentar de novo' })).toBeEnabled();
  });

  describe('quando falta o repositório', () => {
    const missing = {
      resolution: {
        ...resolveFixture.resolution,
        state: 'unavailable',
        local: null,
        reason: 'A pasta do projeto não existe mais neste computador.'
      }
    };
    const toClone = {
      resolution: {
        ...resolveFixture.resolution,
        state: 'to_clone',
        source: 'url',
        projectId: null,
        displayName: null,
        remote: 'acme/loja',
        remoteUrl: 'https://github.com/acme/loja',
        local: null
      }
    };

    it('oferece o endereço e a lista do GitHub, e nenhum campo pede token', async () => {
      setup({ 'repo.resolve': () => missing });
      const section = await card();

      expect(await section.findByText(/não existe mais/)).toBeInTheDocument();
      expect(section.getByLabelText('Endereço do repositório')).toBeInTheDocument();
      expect(section.getByLabelText('Buscar na minha conta do GitHub')).toBeInTheDocument();
      expect(section.queryByLabelText(/token|senha|password/i)).not.toBeInTheDocument();
      expect(section.queryByRole('button', { name: 'Preparar o ambiente' })).not.toBeInTheDocument();
    });

    it('um endereço troca o alvo (sem o projeto antigo) e só então deixa preparar', async () => {
      const answers = [missing, toClone];
      const { user, of } = setup({
        'repo.resolve': () => answers.shift() ?? toClone,
        'repo.prepare': () => readyFixture
      });
      const section = await card();

      await user.type(await section.findByLabelText('Endereço do repositório'), 'https://github.com/acme/loja');
      await user.click(section.getByRole('button', { name: 'Usar este endereço' }));

      expect(await section.findByText('Será baixado')).toBeInTheDocument();
      expect(of('repo.resolve')[1]?.params).toMatchObject({ url: 'https://github.com/acme/loja' });
      expect(of('repo.resolve')[1]?.params).not.toHaveProperty('projectId');
      expect(of('repo.prepare')).toHaveLength(0);

      await createEnvironment(user, section);
      expect(await section.findByText('Ambiente pronto')).toBeInTheDocument();
      expect(of('repo.prepare')[0]?.params).toMatchObject({ url: 'https://github.com/acme/loja' });
      expect(of('repo.prepare')[0]?.params).not.toHaveProperty('projectId');
    });

    it('escolher um repositório da conta do GitHub usa o endereço dele', async () => {
      const answers = [missing, toClone];
      const { user, of } = setup({
        'repo.resolve': () => answers.shift() ?? toClone,
        'repo.catalog': () => catalogFixture
      });
      const section = await card();

      await user.type(await section.findByLabelText('Buscar na minha conta do GitHub'), 'loja');
      await user.click(section.getByRole('button', { name: 'Buscar' }));
      expect(of('repo.catalog')[0]?.params).toEqual({ query: 'loja' });
      const list = await section.findByRole('list', { name: 'Repositórios do GitHub' });
      expect(within(list).getByText('Privado')).toBeInTheDocument();
      await user.click(within(list).getByRole('button', { name: 'acme/loja' }));

      expect(await section.findByText('Será baixado')).toBeInTheDocument();
      expect(of('repo.resolve')[1]?.params).toMatchObject({ url: 'https://github.com/acme/loja' });
    });

    it('GitHub não conectado diz o que fazer em vez de mostrar uma lista vazia', async () => {
      const notConnected = {
        catalog: {
          state: 'not_connected',
          source: 'none',
          repositories: [],
          truncated: false,
          reason: 'O GitHub não está conectado. Informe o endereço do repositório.'
        }
      };
      const { user } = setup({ 'repo.resolve': () => missing, 'repo.catalog': () => notConnected });
      const section = await card();

      await user.click(await section.findByRole('button', { name: 'Buscar' }));

      expect(await section.findByText(/não está conectado/)).toBeInTheDocument();
      expect(section.queryByRole('list', { name: 'Repositórios do GitHub' })).not.toBeInTheDocument();
    });
  });

  describe('baixar submódulos e arquivos LFS', () => {
    const SUBMODULES = 'Baixar os submódulos';
    const LFS = 'Baixar os arquivos grandes (Git LFS)';
    const downloadSteps = [
      { id: 'submodules', label: 'Baixar os submódulos', status: 'done', detail: '2 submódulos baixados' },
      { id: 'lfs', label: 'Baixar os arquivos do LFS', status: 'warning', detail: 'O git-lfs não está instalado.' }
    ];
    const withSteps = {
      outcome: { ...readyFixture.outcome, steps: [...readyFixture.outcome.steps, ...downloadSteps] }
    };

    async function openConfirmation(user: ReturnType<typeof userEvent.setup>, section: ReturnType<typeof within>) {
      await user.click(await section.findByRole('button', { name: 'Preparar o ambiente' }));
    }

    it('as duas caixas começam desmarcadas e a chamada vai sem as chaves', async () => {
      const { user, of } = setup({ 'repo.prepare': () => readyFixture });
      const section = await card();

      await openConfirmation(user, section);
      expect(section.getByRole('checkbox', { name: SUBMODULES })).not.toBeChecked();
      expect(section.getByRole('checkbox', { name: LFS })).not.toBeChecked();
      await user.click(section.getByRole('button', { name: 'Criar ambiente' }));

      expect(await section.findByText('Ambiente pronto')).toBeInTheDocument();
      for (const call of of('repo.prepare')) {
        expect(call.params).not.toHaveProperty('submodules');
        expect(call.params).not.toHaveProperty('lfs');
      }
    });

    it('marcar só os submódulos manda só submodules, e só na chamada que cria', async () => {
      const { user, of } = setup({ 'repo.prepare': () => withSteps });
      const section = await card();

      await openConfirmation(user, section);
      await user.click(section.getByRole('checkbox', { name: SUBMODULES }));
      await user.click(section.getByRole('button', { name: 'Criar ambiente' }));

      expect(await section.findByText('Ambiente pronto')).toBeInTheDocument();
      expect(of('repo.prepare')[0]?.params).toMatchObject({ submodules: true });
      expect(of('repo.prepare')[0]?.params).not.toHaveProperty('lfs');
      // A segunda chamada só retoma o ambiente com o caminho no pedido: não baixa nada.
      expect(of('repo.prepare')[1]?.params).not.toHaveProperty('submodules');
    });

    it('marcar só o LFS manda só lfs', async () => {
      const { user, of } = setup({ 'repo.prepare': () => readyFixture });
      const section = await card();

      await openConfirmation(user, section);
      await user.click(section.getByRole('checkbox', { name: LFS }));
      await user.click(section.getByRole('button', { name: 'Criar ambiente' }));

      expect(await section.findByText('Ambiente pronto')).toBeInTheDocument();
      expect(of('repo.prepare')[0]?.params).toMatchObject({ lfs: true });
      expect(of('repo.prepare')[0]?.params).not.toHaveProperty('submodules');
    });

    it('marcar as duas manda exatamente os dois parâmetros', async () => {
      const { user, of } = setup({ 'repo.prepare': () => readyFixture });
      const section = await card();

      await openConfirmation(user, section);
      await user.click(section.getByRole('checkbox', { name: SUBMODULES }));
      await user.click(section.getByRole('checkbox', { name: LFS }));
      await user.click(section.getByRole('button', { name: 'Criar ambiente' }));

      expect(await section.findByText('Ambiente pronto')).toBeInTheDocument();
      expect(of('repo.prepare')[0]?.params).toEqual({
        projectId: 'p-000000000000',
        hint: expect.stringContaining('APP-1'),
        branch: BRANCH,
        brief: 'PEDIDO sem pasta',
        submodules: true,
        lfs: true
      });
    });

    it('o resultado mostra os passos de submódulos e LFS que o motor devolveu, com o detalhe, mesmo depois de retomar', async () => {
      const resumed = readyFixture;
      const answers = [withSteps, resumed];
      const { user } = setup({ 'repo.prepare': () => answers.shift() ?? resumed });
      const section = await card();

      await openConfirmation(user, section);
      await user.click(section.getByRole('checkbox', { name: SUBMODULES }));
      await user.click(section.getByRole('checkbox', { name: LFS }));
      await user.click(section.getByRole('button', { name: 'Criar ambiente' }));

      expect(await section.findByText('Ambiente pronto')).toBeInTheDocument();
      await user.click(section.getByText('Ver o que o Spock fez'));
      expect(section.getByText(/Baixar os submódulos: 2 submódulos baixados/)).toBeInTheDocument();
      expect(section.getByText(/Atenção:/)).toBeInTheDocument();
      expect(section.getByText(/Baixar os arquivos do LFS: O git-lfs não está instalado\./)).toBeInTheDocument();
    });

    it('a escolha vale também quando o motor pede uma decisão antes de criar', async () => {
      const answers = [decisionFixture, readyFixture];
      const { user, of } = setup({ 'repo.prepare': () => answers.shift() ?? readyFixture });
      const section = await card();

      await openConfirmation(user, section);
      await user.click(section.getByRole('checkbox', { name: LFS }));
      await user.click(section.getByRole('button', { name: 'Criar ambiente' }));
      const question = await section.findByRole('group', { name: 'Qual branch deve ser a base da tarefa?' });
      await user.click(within(question).getByRole('button', { name: 'trunk' }));

      expect(await section.findByText('Ambiente pronto')).toBeInTheDocument();
      expect(of('repo.prepare')[1]?.params).toMatchObject({ baseBranch: 'trunk', lfs: true });
      expect(of('repo.prepare')[1]?.params).not.toHaveProperty('submodules');
    });

    it('marcar e cancelar não chama o motor nem grava a escolha no navegador', async () => {
      const { user, of } = setup({ 'repo.prepare': () => readyFixture });
      const section = await card();

      await openConfirmation(user, section);
      await user.click(section.getByRole('checkbox', { name: LFS }));
      await user.click(section.getByRole('button', { name: 'Cancelar' }));

      expect(of('repo.prepare')).toHaveLength(0);
      expect(window.localStorage.length).toBe(0);
    });

    it('com o ambiente já existente, as caixas não aparecem', async () => {
      const engine = fakeEngine({ 'repo.resolve': () => resolveFixture });
      const user = userEvent.setup();
      render(
        <AppProviders>
          <RepositoryPreparation
            client={engine.client}
            projectId="p-000000000000"
            hint="Atuar na tarefa APP-1"
            branch={BRANCH}
            briefFor={() => 'PEDIDO'}
            environment={{
              status: 'ready',
              environment: {
                projectId: 'p-000000000000',
                branch: BRANCH,
                state: 'ready',
                base: 'main',
                worktreePath: '/dados/ambientes/app-1',
                briefPath: null,
                created: false,
                preparedAt: null
              }
            }}
          />
        </AppProviders>
      );
      const section = await card();

      await user.click(await section.findByRole('button', { name: 'Preparar o ambiente' }));

      expect(section.getByRole('button', { name: 'Criar ambiente' })).toBeInTheDocument();
      expect(section.queryByRole('checkbox')).not.toBeInTheDocument();
    });

    it('as caixas têm rótulo, a dica ligada por aria-describedby e nenhuma violação de acessibilidade', async () => {
      const { user, view } = setup({ 'repo.prepare': () => readyFixture });
      const section = await card();
      await openConfirmation(user, section);

      const submodules = section.getByRole('checkbox', { name: SUBMODULES });
      const lfs = section.getByRole('checkbox', { name: LFS });
      expect(submodules).toHaveAccessibleDescription(
        /Só github\.com\. Outros servidores ficam de fora; os arquivos vão para a pasta da tarefa\./
      );
      expect(lfs).toHaveAccessibleDescription(/Exige git-lfs neste computador\. O Spock recusa acima de 500 MB\./);
      expect(submodules.getAttribute('aria-describedby')).toBeTruthy();
      expect(lfs.getAttribute('aria-describedby')).toBeTruthy();

      await expectNoA11yViolations(view.container);
    });
  });

  describe('harness do Spock fora da base', () => {
    const harnessWith = (versioning: ProjectHarness['versioning']): ProjectHarness => ({
      ...readyFixture.outcome.workspace.harness,
      state: 'configured',
      instructions: ['CLAUDE.md'],
      versioning
    });
    const MESSAGE =
      'O Harness do Spock ainda não está versionado em develop: spock.yaml, .mcp.json. Commite o Harness em develop antes de preparar o ambiente.';
    const missing = harnessWith({ state: 'missing', missingFiles: ['spock.yaml', '.mcp.json'], message: MESSAGE });

    it('avisa antes de criar o ambiente, com o que fazer, e não impede de preparar', async () => {
      const { user, of } = setup({ 'repo.prepare': () => readyFixture }, vi.fn(), missing);
      const section = await card();

      const notice = await section.findByTestId('attention-harness-not-versioned');
      expect(notice).toHaveTextContent('O harness do Spock ainda não está na base.');
      expect(notice).toHaveTextContent('Commite o Harness em develop antes de preparar o ambiente');
      expect(of('repo.prepare')).toHaveLength(0);

      await createEnvironment(user, section);
      // O aviso não bloqueia: o preparo roda (e, ao criar, repete uma vez para pôr o caminho no pedido).
      await section.findByText('Ambiente pronto');
      expect(of('repo.prepare').length).toBeGreaterThan(0);
    });

    it('"Conferir de novo" pede ao pai a leitura do harness, e o aviso some quando a leitura nova diz que está na base', async () => {
      const onRecheckHarness = vi.fn();
      const { user, view, client } = setup({}, vi.fn(), missing, undefined, onRecheckHarness);
      const section = await card();
      await section.findByTestId('attention-harness-not-versioned');

      await user.click(section.getByRole('button', { name: 'Conferir de novo' }));
      expect(onRecheckHarness).toHaveBeenCalledTimes(1);

      // O pai relê, e o harness novo chega com o commit já feito.
      view.rerender(
        <AppProviders>
          <RepositoryPreparation
            client={client}
            projectId="p-000000000000"
            hint="Atuar na tarefa APP-1: corrigir o frete"
            branch={BRANCH}
            briefFor={() => 'PEDIDO'}
            harness={harnessWith({ state: 'versioned', missingFiles: [], message: 'ok' })}
          />
        </AppProviders>
      );
      await waitFor(() => expect(screen.queryByTestId('attention-harness-not-versioned')).not.toBeInTheDocument());
    });

    it('com o Harness versionado, sem Harness aplicado ou sem saber, não diz nada', async () => {
      for (const versioning of [
        { state: 'versioned' as const, missingFiles: [], message: 'ok' },
        { state: 'not_applied' as const, missingFiles: [], message: 'sem harness' },
        { state: 'unknown' as const, missingFiles: [], message: 'não deu' },
        null,
        undefined
      ]) {
        const { view } = setup({}, vi.fn(), harnessWith(versioning));
        const section = await card();
        await section.findByText('Pronto para preparar');
        expect(section.queryByTestId('attention-harness-not-versioned')).not.toBeInTheDocument();
        view.unmount();
      }
    });

    it('depois do preparo o aviso vem do resultado do motor, uma vez só', async () => {
      const prepared = {
        outcome: {
          ...readyFixture.outcome,
          workspace: { ...readyFixture.outcome.workspace, warnings: [MESSAGE], harness: missing }
        }
      };
      const { user } = setup({ 'repo.prepare': () => prepared }, vi.fn(), missing);
      const section = await card();

      await createEnvironment(user, section);

      await section.findByText('Ambiente pronto');
      expect(section.queryByTestId('attention-harness-not-versioned')).not.toBeInTheDocument();
      expect(section.getAllByText(MESSAGE)).toHaveLength(1);
    });

    it('não tem violações de acessibilidade com o aviso na tela', async () => {
      const { view } = setup({}, vi.fn(), missing);
      const section = await card();
      await section.findByTestId('attention-harness-not-versioned');

      await expectNoA11yViolations(view.container);
    });
  });

  describe('inteligência criada na tarefa', () => {
    const ready: TaskEnvironmentState = {
      status: 'ready',
      environment: {
        projectId: 'p-000000000000',
        branch: BRANCH,
        state: 'ready',
        base: 'origin/develop',
        worktreePath: '/tarefas/worktree',
        briefPath: '/tarefas/pedido-ao-agente.md',
        created: false,
        preparedAt: '2026-12-17T10:00:00Z'
      }
    };
    const created = {
      intelligence: {
        items: [
          {
            path: '.spock/knowledge/pagamentos.md',
            category: 'knowledge',
            kind: 'knowledge',
            change: 'created',
            origin: 'agent',
            committed: false,
            reason: null
          }
        ],
        counts: { created: 1, modified: 0, removed: 0, attention: 0, inPullRequest: 0, uncommitted: 1 },
        truncated: false
      }
    };

    it('com o ambiente pronto lê o que o agente criou e mostra, sem pedir nada ao motor antes disso', async () => {
      const { of } = setup({ 'taskenv.intelligence': () => created }, vi.fn(), null, ready);
      const section = await card();

      expect(await section.findByText('Criados na tarefa: 1')).toBeInTheDocument();
      expect(of('taskenv.intelligence')[0]?.params).toEqual({ projectId: 'p-000000000000', branch: BRANCH });
    });

    it('sem ambiente não pergunta nada sobre a inteligência criada', async () => {
      const { of } = setup({ 'taskenv.intelligence': () => created }, vi.fn(), null, { status: 'absent' });
      const section = await card();
      await section.findByText('Pronto para preparar');

      expect(of('taskenv.intelligence')).toHaveLength(0);
    });
  });

  it('não tem violações de acessibilidade, nem com a pergunta aberta', async () => {
    const { user, view } = setup({ 'repo.prepare': () => decisionFixture });
    const section = await card();
    await createEnvironment(user, section);
    await section.findByRole('group', { name: 'Qual branch deve ser a base da tarefa?' });

    await expectNoA11yViolations(view.container);
  });
});
