import registryList from '@contracts/fixtures/engineering/knowledge-registry-list.json';
import sharedCheck from '@contracts/fixtures/engineering/knowledge-shared-check.json';
import sharedConsumptionClosed from '@contracts/fixtures/engineering/knowledge-shared-consumption-closed.json';
import sharedConsumption from '@contracts/fixtures/engineering/knowledge-shared-consumption.json';
import sharedEntry from '@contracts/fixtures/engineering/knowledge-shared-entry.json';
import sharedList from '@contracts/fixtures/engineering/knowledge-shared-list.json';
import { render, screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { describe, expect, it } from 'vitest';

import { EngineError, type EngineClient } from '@/shared/api';
import { AppProviders } from '@/shared/components';
import { expectNoA11yViolations } from '@/test/a11y';

import { KnowledgeRegistrySection } from '../../../components/knowledge/knowledge-registry-section';
import { SharedLibrarySection } from '../../../components/shared-library/shared-library-section';

const PROJECT = 'p-000000000001';
const OTHER = 'p-000000000002';
const SOURCE_ENTRY = 'kn-000000000007';

type Calls = { method: string; params: Record<string, unknown> }[];

interface Options {
  entries?: unknown[];
  consumption?: unknown;
  findings?: unknown[];
  promoteError?: Error;
  registry?: unknown[];
}

/** O consumo só muda quando o motor aceitaria: ligar devolve o consumo ligado. */
function clientFor(options: Options = {}) {
  const calls: Calls = [];
  const client: EngineClient = {
    async request(method, params, schema) {
      calls.push({ method, params });
      switch (method) {
        case 'knowledge.shared.list':
          return schema.parse({ entries: options.entries ?? sharedList.entries });
        case 'knowledge.shared.consumption':
          return schema.parse(options.consumption ?? sharedConsumptionClosed);
        case 'knowledge.shared.consume':
          return schema.parse(sharedConsumption);
        case 'knowledge.shared.check':
          return schema.parse({ findings: options.findings ?? [] });
        case 'knowledge.shared.promote':
          if (options.promoteError) throw options.promoteError;
          return schema.parse(sharedEntry);
        case 'knowledge.shared.demote':
          return schema.parse({ entry: { ...sharedEntry.entry, state: 'demoted' } });
        case 'knowledge.registry.list':
          return schema.parse({ entries: options.registry ?? registryList.entries });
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

const stacksFixture = { consumption: { enabled: false, stacks: ['dotnet', 'react'], available: 0 } };

const renderLibrary = (client: EngineClient, projectId = PROJECT) =>
  render(
    <AppProviders>
      <SharedLibrarySection client={client} projectId={projectId} />
    </AppProviders>
  );

describe('Projeto · biblioteca compartilhada', () => {
  it('mostra o consumo fechado por padrão e o conhecimento promovido com o projeto de origem, e passa no axe', async () => {
    const { client } = clientFor();
    const { container } = renderLibrary(client, OTHER);

    expect(
      await screen.findByText(/Consumo fechado: nada da biblioteca chega ao contexto deste projeto/)
    ).toBeInTheDocument();
    expect(
      screen.getByRole('checkbox', { name: 'Receber conhecimento da minha biblioteca neste projeto' })
    ).not.toBeChecked();
    const entry = await screen.findByRole('listitem', { name: 'Biblioteca Fila para absorver picos' });
    expect(entry).toHaveTextContent('Promovido de Projeto de exemplo');
    expect(within(entry).getByText('dotnet')).toBeInTheDocument();
    expect(entry).not.toHaveTextContent('Considere despromover');
    await expectNoA11yViolations(container);
  });

  it('o projeto de origem aparece como "este projeto" e um conhecimento de origem invalidado pede para despromover', async () => {
    const { client } = clientFor({ entries: [{ ...sharedList.entries[0], sourceState: 'invalidated' }] });
    renderLibrary(client, PROJECT);

    const entry = await screen.findByRole('listitem', { name: 'Biblioteca Fila para absorver picos' });
    expect(entry).toHaveTextContent('Promovido de este projeto');
    expect(entry).toHaveTextContent('O conhecimento de origem agora está invalidado. Considere despromover.');
  });

  it('ligar o consumo manda o pedido e diz que vale na próxima atualização do índice', async () => {
    const user = userEvent.setup();
    const { client, calls } = clientFor();
    renderLibrary(client, OTHER);

    await user.click(
      await screen.findByRole('checkbox', { name: 'Receber conhecimento da minha biblioteca neste projeto' })
    );

    await waitFor(() => expect(calls.some((call) => call.method === 'knowledge.shared.consume')).toBe(true));
    expect(calls.find((call) => call.method === 'knowledge.shared.consume')?.params).toEqual({
      projectId: OTHER,
      enabled: true
    });
    expect(
      await screen.findByText(/passa a receber conhecimento da biblioteca na próxima atualização do índice/)
    ).toBeInTheDocument();
  });

  it('sem tecnologias no perfil diz que o projeto não recebe nada e como liberar', async () => {
    const { client } = clientFor({ consumption: { consumption: { enabled: true, stacks: [], available: 0 } } });
    renderLibrary(client);

    expect(await screen.findByText(/sem perfil, o projeto não recebe nada/)).toBeInTheDocument();
  });

  it('despromover manda a nota e avisa que os projetos perdem o conhecimento na próxima atualização', async () => {
    const user = userEvent.setup();
    const { client, calls } = clientFor();
    renderLibrary(client);

    const entry = await screen.findByRole('listitem', { name: 'Biblioteca Fila para absorver picos' });
    await user.type(within(entry).getByLabelText(/Nota para despromover/), 'Não vale mais');
    await user.click(within(entry).getByRole('button', { name: 'Despromover Fila para absorver picos' }));

    await waitFor(() => expect(calls.some((call) => call.method === 'knowledge.shared.demote')).toBe(true));
    expect(calls.find((call) => call.method === 'knowledge.shared.demote')?.params).toEqual({
      entryId: 'sk-000000000001',
      note: 'Não vale mais'
    });
    expect(
      await screen.findByText(/saiu da biblioteca\. Os projetos o perdem na próxima atualização do índice/)
    ).toBeInTheDocument();
  });

  it('biblioteca vazia explica de onde vem o conhecimento e que regra de negócio não é promovida', async () => {
    const { client } = clientFor({ entries: [] });
    renderLibrary(client);

    expect(await screen.findByText(/A biblioteca está vazia/)).toBeInTheDocument();
    expect(screen.getByText(/Regra de negócio é do projeto e não é promovida/)).toBeInTheDocument();
  });

  it('mostra o erro de leitura da biblioteca com nova tentativa', async () => {
    const client: EngineClient = {
      async request(method, _params, schema) {
        if (method === 'knowledge.shared.consumption') return schema.parse(sharedConsumptionClosed);
        throw new EngineError('INTERNAL', 'A biblioteca não abriu.');
      },
      async onEvent() {
        return () => undefined;
      }
    };
    renderLibrary(client);

    expect(await screen.findByText('A biblioteca não abriu.')).toBeInTheDocument();
  });
});

describe('Projeto · promover para a biblioteca', () => {
  const renderRegistry = (client: EngineClient) =>
    render(
      <AppProviders>
        <KnowledgeRegistrySection client={client} projectId={PROJECT} />
      </AppProviders>
    );

  async function openForm(user: ReturnType<typeof userEvent.setup>) {
    const valid = await screen.findByRole('listitem', { name: 'Válido Fila de pedidos' });
    await user.click(within(valid).getByRole('button', { name: 'Promover Fila de pedidos para a biblioteca' }));
    return screen.findByRole('form', { name: 'Promover Fila de pedidos' });
  }

  async function fill(form: HTMLElement, user: ReturnType<typeof userEvent.setup>) {
    await user.type(within(form).getByLabelText('O que é'), 'Uma fila que absorve picos.');
    await user.type(within(form).getByLabelText('Problema que resolve'), 'Chegada irregular.');
    await user.type(within(form).getByLabelText('Quando usar'), 'Quando a chegada varia.');
    await user.type(within(form).getByLabelText('Quando evitar'), 'Quando a resposta é imediata.');
  }

  it('só oferece as tecnologias do perfil do projeto', async () => {
    const user = userEvent.setup();
    const { client } = clientFor({ consumption: stacksFixture });
    renderRegistry(client);

    const form = await openForm(user);
    expect(await within(form).findByRole('checkbox', { name: 'dotnet' })).toBeInTheDocument();
    expect(within(form).getByRole('checkbox', { name: 'react' })).toBeInTheDocument();
    expect(within(form).getByText(/Texto do projeto, para você generalizar/)).toBeInTheDocument();
  });

  it('não oferece promover regra de negócio, que é do projeto', async () => {
    const rule = { ...registryList.entries[6], kind: 'business-rule' };
    const { client } = clientFor({ registry: [rule] });
    renderRegistry(client);

    const valid = await screen.findByRole('listitem', { name: 'Válido Fila de pedidos' });
    expect(within(valid).queryByRole('button', { name: /Promover/ })).not.toBeInTheDocument();
  });

  it('a conferência que barra mostra todos os achados, com o trecho, e não promove nada', async () => {
    const user = userEvent.setup();
    const { client, calls } = clientFor({ consumption: stacksFixture, findings: sharedCheck.findings });
    renderRegistry(client);

    const form = await openForm(user);
    await fill(form, user);
    await user.click(await within(form).findByRole('checkbox', { name: 'dotnet' }));
    await user.click(within(form).getByRole('button', { name: 'Promover' }));

    const findings = await screen.findByRole('list', { name: 'Achados da conferência' });
    expect(within(findings).getAllByRole('listitem')).toHaveLength(3);
    expect(within(findings).getByText(/acme-orders/)).toBeInTheDocument();
    expect(within(findings).getByText(/O texto cita um arquivo do projeto de origem/)).toBeInTheDocument();
    expect(calls.some((call) => call.method === 'knowledge.shared.promote')).toBe(false);
    expect(screen.getByRole('form', { name: 'Promover Fila de pedidos' })).toBeInTheDocument();
  });

  it('com a conferência limpa promove o texto escrito e as tecnologias marcadas e fecha o formulário', async () => {
    const user = userEvent.setup();
    const { client, calls } = clientFor({ consumption: stacksFixture });
    renderRegistry(client);

    const form = await openForm(user);
    await fill(form, user);
    await user.click(await within(form).findByRole('checkbox', { name: 'dotnet' }));
    await user.click(within(form).getByRole('button', { name: 'Promover' }));

    await waitFor(() => expect(calls.some((call) => call.method === 'knowledge.shared.promote')).toBe(true));
    expect(calls.find((call) => call.method === 'knowledge.shared.promote')?.params).toEqual({
      projectId: PROJECT,
      entryId: SOURCE_ENTRY,
      title: 'Fila de pedidos',
      whatIs: 'Uma fila que absorve picos.',
      problem: 'Chegada irregular.',
      whenToUse: 'Quando a chegada varia.',
      whenToAvoid: 'Quando a resposta é imediata.',
      technologies: ['dotnet']
    });
    await waitFor(() =>
      expect(screen.queryByRole('form', { name: 'Promover Fila de pedidos' })).not.toBeInTheDocument()
    );
  });

  it('um erro do motor na promoção aparece e o formulário continua aberto', async () => {
    const user = userEvent.setup();
    const { client } = clientFor({
      consumption: stacksFixture,
      promoteError: new EngineError('SHARED_DUPLICATE', 'Este texto já está na biblioteca.')
    });
    renderRegistry(client);

    const form = await openForm(user);
    await fill(form, user);
    await user.click(within(form).getByRole('button', { name: 'Promover' }));

    expect(await screen.findByText('Este texto já está na biblioteca.')).toBeInTheDocument();
    expect(screen.getByRole('form', { name: 'Promover Fila de pedidos' })).toBeInTheDocument();
  });

  it('sem tecnologias no perfil explica como declarar a stack', async () => {
    const user = userEvent.setup();
    const { client } = clientFor({ consumption: { consumption: { enabled: false, stacks: [], available: 0 } } });
    renderRegistry(client);

    const form = await openForm(user);
    expect(await within(form).findByText(/ainda não lista tecnologias/)).toBeInTheDocument();
  });
});
