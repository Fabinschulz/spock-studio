import knowledgeFixture from '@contracts/fixtures/engineering/knowledge.json';
import decisionList from '@contracts/fixtures/management/decision-list.json';
import knowledgeMapFixture from '@contracts/fixtures/engineering/knowledge-map.json';
import registryList from '@contracts/fixtures/engineering/knowledge-registry-list.json';
import { render, screen, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { MemoryRouter } from 'react-router';
import { beforeEach, describe, expect, it, vi } from 'vitest';

import { ProjectSelectionProvider } from '@/features/project-selection';
import type { EngineClient } from '@/shared/api';
import { AppProviders } from '@/shared/components';
import { expectNoA11yViolations } from '@/test/a11y';

import { KnowledgePage } from '../../../knowledge-page';

const project = { projectId: 'p-aaaaaaaaaaaa', displayName: 'Loja', displayPath: '~\\Loja' };

interface EngineOptions {
  knowledge?: unknown;
  registry?: unknown;
  registryFails?: boolean;
  decisions?: unknown;
}

function fakeEngine({
  knowledge = knowledgeFixture,
  registry = registryList,
  registryFails = false,
  decisions = { decisions: [] }
}: EngineOptions = {}) {
  const request = vi.fn(async (method: string, _params: unknown, schema: { parse(value: unknown): unknown }) => {
    switch (method) {
      case 'engineering.knowledge':
        return schema.parse(knowledge);
      case 'engineering.knowledge.map':
        return schema.parse(knowledgeMapFixture);
      case 'engineering.knowledge.refresh.status':
        return schema.parse({ projectId: project.projectId, progress: null, last: knowledgeFixture.lastRefresh });
      case 'decision.list':
        return schema.parse(decisions);
      case 'knowledge.registry.list':
        if (registryFails) throw new Error('registro fora do ar');
        return schema.parse(registry);
      default:
        throw new Error(`método inesperado: ${method}`);
    }
  });
  return { client: { request, onEvent: vi.fn() } as unknown as EngineClient, request };
}

const renderPage = (client: EngineClient) =>
  render(
    <AppProviders>
      <ProjectSelectionProvider picker={{ pick: vi.fn() }}>
        <MemoryRouter>
          <KnowledgePage client={client} project={project} />
        </MemoryRouter>
      </ProjectSelectionProvider>
    </AppProviders>
  );

const block = async (name: string) => within(await screen.findByRole('region', { name }));
const areas = () => screen.getByRole('navigation', { name: 'Áreas do conhecimento' });

beforeEach(() => window.localStorage.clear());

describe('Conhecimento · Visão geral', () => {
  it('mostra a fila "Aguardando você" e os quatro blocos de estado com o que a tela já lê', async () => {
    const { client } = fakeEngine();
    const { container } = renderPage(client);

    const queue = await block('Aguardando você');
    expect(queue.getByText(/1 conhecimento proposto espera a sua decisão/)).toBeVisible();
    expect(queue.getByText('Cache do frete')).toBeVisible();
    expect(queue.getByRole('button', { name: 'Revisar em Conhecimento aprovado' })).toBeVisible();

    const approved = await block('Aprovado');
    expect(await approved.findByText('Válidos')).toBeVisible();
    expect(approved.getByText('4')).toBeVisible();
    expect(approved.getByText('Fora de uso').nextSibling).toHaveTextContent('2');

    const decisions = await block('Decisões');
    expect(decisions.getByText('Nenhuma decisão registrada neste projeto.')).toBeVisible();

    const sources = await block('Fontes');
    expect(sources.getByText('0 de 0')).toBeVisible();
    expect(sources.getByText(/Nenhuma ferramenta vinculada/)).toBeVisible();

    const index = await block('Índice');
    expect(index.getByText('1 de 3')).toBeVisible();
    expect(index.getByText('Avisos').nextSibling).toHaveTextContent('2');
    await expectNoA11yViolations(container);
  });

  it('cada bloco leva à área onde o assunto se resolve', async () => {
    const user = userEvent.setup();
    renderPage(fakeEngine().client);

    for (const [button, heading] of [
      ['Abrir Decisões registradas', 'Decisões registradas'],
      ['Abrir Fontes externas', 'Fontes externas'],
      ['Abrir Arquivos e índice', 'Arquivos e índice'],
      ['Abrir Conhecimento aprovado', 'Conhecimento aprovado']
    ] as const) {
      await user.click(await screen.findByRole('button', { name: button }));
      expect(await screen.findByRole('heading', { level: 2, name: heading })).toBeVisible();
      await user.click(within(areas()).getByRole('button', { name: 'Visão geral' }));
    }
  });

  it('a fila leva a "Conhecimento aprovado", onde a decisão é tomada', async () => {
    const user = userEvent.setup();
    renderPage(fakeEngine().client);

    await user.click(await screen.findByRole('button', { name: 'Revisar em Conhecimento aprovado' }));

    expect(await screen.findByRole('heading', { level: 2, name: 'Conhecimento aprovado' })).toBeVisible();
  });

  it('sem candidato esperando, não há fila', async () => {
    const entries = registryList.entries.filter((entry) => entry.state !== 'candidate');
    renderPage(fakeEngine({ registry: { entries } }).client);

    const approved = await block('Aprovado');
    await approved.findByText('Válidos');
    expect(screen.queryByRole('region', { name: 'Aguardando você' })).toBeNull();
  });

  it('com o registro vazio ou fora do ar, diz isso em vez de mostrar zeros', async () => {
    const empty = renderPage(fakeEngine({ registry: { entries: [] } }).client);
    expect(await (await block('Aprovado')).findByText('Nenhum conhecimento registrado ainda.')).toBeVisible();
    empty.unmount();

    renderPage(fakeEngine({ registryFails: true }).client);
    expect(await (await block('Aprovado')).findByText('Não foi possível ler o conhecimento aprovado.')).toBeVisible();
    expect(screen.queryByRole('region', { name: 'Aguardando você' })).toBeNull();
  });

  it('com o índice sem leitura, não inventa o número de indexados', async () => {
    renderPage(fakeEngine({ knowledge: { ...knowledgeFixture, indexState: 'runtimeStopped', indexed: 0 } }).client);

    const index = await block('Índice');
    expect(index.getByText('Sem leitura (3 permitidos)')).toBeVisible();
    expect(index.getByText(/não foi lido agora/)).toBeVisible();
  });

  it('"Ler de novo" lê também o conhecimento aprovado', async () => {
    const user = userEvent.setup();
    const { client, request } = fakeEngine();
    renderPage(client);
    await block('Aprovado');
    const reads = () => request.mock.calls.filter(([method]) => method === 'knowledge.registry.list').length;
    expect(reads()).toBe(1);

    await user.click(screen.getByRole('button', { name: 'Ler de novo' }));

    await vi.waitFor(() => expect(reads()).toBe(2));
  });
});

describe('Conhecimento · Decisões registradas', () => {
  const withDecisions = {
    ...knowledgeFixture,
    memory: { documents: 5, indexed: 3, pending: 1, outdated: 0 }
  };

  it('com decisões, mostra as contagens, a barra por estado, a tabela e a gaveta do que vai de cada uma', async () => {
    const user = userEvent.setup();
    renderPage(fakeEngine({ knowledge: withDecisions, decisions: decisionList }).client);
    await user.click(await within(areas()).findByRole('button', { name: /^Decisões registradas/ }));

    const legend = await screen.findByRole('list', { name: 'Decisões por estado no índice' });
    expect(
      within(legend)
        .getAllByRole('listitem')
        .map((item) => item.textContent)
    ).toEqual(['Indexadas: 3', 'Pendentes: 1', 'Sem leitura do índice: 1']);
    const table = await screen.findByRole('table', { name: /Decisões registradas/ });
    expect(within(table).getByRole('button', { name: 'Adiar a release' })).toBeVisible();
    expect(within(table).getByText('Registrada por uma pessoa')).toBeVisible();
    expect(screen.queryByText(/ainda não lê o texto de cada decisão/)).toBeNull();
    expect(screen.getByRole('button', { name: 'O que vai de cada decisão e o que não vai' })).toBeVisible();
  });

  it('sem decisões, fica o estado vazio e some a gaveta', async () => {
    const user = userEvent.setup();
    renderPage(fakeEngine().client);
    await user.click(await within(areas()).findByRole('button', { name: /^Decisões registradas/ }));

    expect(await screen.findByText(/Nenhuma decisão registrada neste projeto/)).toBeVisible();
    expect(screen.queryByRole('button', { name: /O que vai de cada decisão/ })).toBeNull();
    expect(screen.queryByRole('list', { name: 'Decisões por estado no índice' })).toBeNull();
  });
});
