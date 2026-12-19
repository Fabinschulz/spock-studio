import deliveriesFixture from '@contracts/fixtures/engineering/context-deliveries-list.json';
import knowledgeFixture from '@contracts/fixtures/engineering/knowledge.json';
import searchList from '@contracts/fixtures/engineering/search-executions-list.json';
import searchSummary from '@contracts/fixtures/engineering/search-executions-summary.json';
import searchPreferences from '@contracts/fixtures/engineering/search-preferences.json';
import knowledgeMapFixture from '@contracts/fixtures/engineering/knowledge-map.json';
import searchAreas from '@contracts/fixtures/engineering/knowledge-search-areas.json';
import registryList from '@contracts/fixtures/engineering/knowledge-registry-list.json';
import repositoryStatus from '@contracts/fixtures/engineering/knowledge-registry-repository.json';
import sharedConsumption from '@contracts/fixtures/engineering/knowledge-shared-consumption.json';
import sharedList from '@contracts/fixtures/engineering/knowledge-shared-list.json';
import { render, screen, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { MemoryRouter } from 'react-router';
import { beforeEach, describe, expect, it, vi } from 'vitest';

import { ProjectSelectionProvider } from '@/features/project-selection';
import type { EngineClient } from '@/shared/api';
import { AppProviders } from '@/shared/components';
import { expectNoA11yViolations } from '@/test/a11y';

// A área Busca é carregada sob demanda. Importada aqui, já está pronta quando o teste a abre, sem depender do tempo de carga.
import '../../../components/search/search-intelligence-section';
import { KnowledgePage } from '../../../knowledge-page';

const project = { projectId: 'p-aaaaaaaaaaaa', displayName: 'Loja', displayPath: '~\\Loja' };

function fakeEngine(knowledge: unknown = knowledgeFixture) {
  const request = vi.fn(async (method: string, params: unknown, schema: { parse(value: unknown): unknown }) => {
    switch (method) {
      case 'engineering.knowledge.search': {
        // A fixture do motor é a busca só nas decisões; a de todas as áreas traz o topo do índice inteiro, que é de arquivo.
        const asked = (params as { areas?: string[] }).areas ?? [];
        const file = {
          path: 'src/Loja/Pedidos/Fechamento.cs',
          startLine: 5,
          heading: 'Fechamento',
          stale: false,
          kind: 'file'
        };
        return schema.parse(asked.length === 1 ? searchAreas : { ...searchAreas, found: 1, hits: [file] });
      }
      case 'engineering.knowledge':
        return schema.parse(knowledge);
      case 'engineering.knowledge.map':
        return schema.parse(knowledgeMapFixture);
      case 'engineering.knowledge.refresh.status':
        return schema.parse({ projectId: project.projectId, progress: null, last: knowledgeFixture.lastRefresh });
      case 'knowledge.registry.list':
        return schema.parse(registryList);
      case 'knowledge.registry.repository':
        return schema.parse(repositoryStatus);
      case 'knowledge.shared.consumption':
        return schema.parse(sharedConsumption);
      case 'knowledge.shared.list':
        return schema.parse(sharedList);
      case 'context.deliveries.list':
        return schema.parse(deliveriesFixture);
      case 'search.executions.summary':
        return schema.parse(searchSummary);
      case 'search.executions.list':
        return schema.parse(searchList);
      case 'search.preferences.get':
        return schema.parse(searchPreferences);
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

const areas = () => screen.getByRole('navigation', { name: 'Áreas do conhecimento' });

beforeEach(() => window.localStorage.clear());

describe('Conhecimento · área de trabalho', () => {
  it('lista as áreas pela pergunta que a pessoa faz e abre a Visão geral, com o nome do projeto no cabeçalho', async () => {
    renderPage(fakeEngine().client);

    expect(screen.getByRole('heading', { level: 1, name: 'Conhecimento' })).toBeVisible();
    expect(screen.getByText('Visão geral · Loja')).toBeVisible();
    expect(screen.getByText('Conferindo…')).toBeVisible();
    expect(await screen.findByText(/arquivos? no índice/)).toBeVisible();
    const header = screen.getByRole('heading', { level: 1, name: 'Conhecimento' }).closest('header')!;
    expect(await within(header).findByRole('button', { name: 'Atualizar agora' })).toBeVisible();
    const groups: Record<string, string[]> = {
      'O que o Spock sabe': ['Visão geral', 'Buscar no conhecimento', 'Arquivos e índice', 'Mapa do projeto'],
      'Fontes e decisões': ['Fontes externas', 'Decisões registradas'],
      Curadoria: ['Conhecimento aprovado', 'Biblioteca compartilhada'],
      'Uso e rastreio': ['Contexto entregue', 'Histórico de buscas']
    };
    for (const [group, items] of Object.entries(groups)) {
      const region = within(areas()).getByRole('region', { name: group });
      expect(region).toBeVisible();
      expect(
        within(region)
          .getAllByRole('button')
          .map((button) => button.textContent)
      ).toEqual(items.map((item) => expect.stringContaining(item)));
    }
    expect(within(areas()).queryByRole('region', { name: 'Auditoria' })).toBeNull();
    expect(within(areas()).getByRole('button', { name: 'Visão geral' })).toHaveAttribute('aria-current', 'true');
    expect(await screen.findByRole('heading', { level: 2, name: 'Visão geral do conhecimento' })).toBeVisible();
  });

  it('a lista traz as contagens que o motor leu, e só elas', async () => {
    renderPage(fakeEngine().client);

    expect(
      await within(areas()).findByRole('button', { name: /^Arquivos e índice.*3 arquivos · 1 no índice/ })
    ).toBeVisible();
    expect(within(areas()).getByRole('button', { name: /^Fontes externas.*0 vinculadas/ })).toBeVisible();
    expect(within(areas()).getByRole('button', { name: /^Decisões registradas.*0 decisões/ })).toBeVisible();
    // Estas áreas leem os próprios dados: o item não finge uma contagem.
    expect(within(areas()).getByRole('button', { name: 'Conhecimento aprovado' })).toBeVisible();
    expect(within(areas()).getByRole('button', { name: 'Biblioteca compartilhada' })).toBeVisible();
    expect(within(areas()).getByRole('button', { name: 'Contexto entregue' })).toBeVisible();
    expect(within(areas()).getByRole('button', { name: 'Histórico de buscas' })).toBeVisible();
  });

  it('cada item da lista abre o painel dele e marca o item como o atual', async () => {
    const user = userEvent.setup();
    renderPage(fakeEngine().client);
    await screen.findByRole('heading', { level: 2, name: 'Visão geral do conhecimento' });

    for (const [button, heading] of [
      [/^Arquivos e índice/, 'Arquivos e índice'],
      [/^Mapa do projeto/, 'Mapa do projeto'],
      [/^Fontes externas/, 'Fontes externas'],
      [/^Decisões registradas/, 'Decisões registradas'],
      [/^Conhecimento aprovado/, 'Conhecimento aprovado'],
      [/^Biblioteca compartilhada/, 'Biblioteca compartilhada'],
      [/^Contexto entregue/, 'Contexto entregue'],
      [/^Histórico de buscas/, 'Histórico de buscas']
    ] as const) {
      await user.click(within(areas()).getByRole('button', { name: button }));

      expect(await screen.findByRole('heading', { level: 2, name: heading })).toBeVisible();
      expect(within(areas()).getByRole('button', { name: button })).toHaveAttribute('aria-current', 'true');
      expect(within(areas()).getByRole('button', { name: 'Visão geral' })).not.toHaveAttribute('aria-current');
    }
  });

  it('o índice é lido uma vez e dividido entre as áreas dele', async () => {
    const user = userEvent.setup();
    const { client, request } = fakeEngine();
    renderPage(client);
    await screen.findByRole('heading', { level: 2, name: 'Visão geral do conhecimento' });

    await user.click(within(areas()).getByRole('button', { name: /^Fontes externas/ }));
    await user.click(within(areas()).getByRole('button', { name: /^Decisões registradas/ }));
    await user.click(within(areas()).getByRole('button', { name: /^Mapa do projeto/ }));

    const reads = (name: string) => request.mock.calls.filter(([method]) => method === name).length;
    expect(reads('engineering.knowledge')).toBe(1);
    expect(reads('engineering.knowledge.map')).toBe(1);
  });

  it('"Atualizar agora" continua à mão nas áreas do índice, não nas de curadoria', async () => {
    const user = userEvent.setup();
    renderPage(fakeEngine().client);
    await screen.findByRole('button', { name: 'Atualizar agora' });

    await user.click(within(areas()).getByRole('button', { name: /^Decisões registradas/ }));
    expect(await screen.findByRole('button', { name: 'Atualizar agora' })).toBeVisible();

    await user.click(within(areas()).getByRole('button', { name: /^Biblioteca compartilhada/ }));
    await screen.findByRole('heading', { level: 2, name: 'Biblioteca compartilhada' });
    expect(screen.queryByRole('button', { name: 'Atualizar agora' })).toBeNull();
  });

  it('a busca no conhecimento mostra as contagens do índice e escolher uma área busca só nela', async () => {
    const user = userEvent.setup();
    const { client, request } = fakeEngine();
    renderPage(client);
    await screen.findByRole('heading', { level: 2, name: 'Visão geral do conhecimento' });

    await user.click(within(areas()).getByRole('button', { name: /^Buscar no conhecimento/ }));
    await user.type(await screen.findByRole('searchbox', { name: /Buscar no conhecimento/ }), 'romaneio');

    const chips = await screen.findByRole('group', { name: 'Filtrar resultados por área' });
    // O topo recebido é um arquivo só; o índice contou 43 em arquivos e 1 em decisões (a decisão não cabia nos dez melhores do índice inteiro).
    expect(within(chips).getByRole('button', { name: /Arquivos 43/ })).toBeVisible();
    expect(within(chips).getByRole('button', { name: /Decisões 1/ })).toBeVisible();
    expect(screen.queryByText('Decisão registrada: Prazo de entrega')).toBeNull();

    await user.click(within(chips).getByRole('button', { name: /Decisões 1/ }));

    expect(await screen.findByText('Decisão registrada: Prazo de entrega')).toBeVisible();
    const searches = request.mock.calls.filter(([method]) => method === 'engineering.knowledge.search');
    expect(searches.map(([, params]) => (params as { areas: string[] }).areas.length)).toEqual([8, 1]);
  });

  it('não tem violações de acessibilidade', async () => {
    const { container } = renderPage(fakeEngine().client);
    await screen.findByRole('heading', { level: 3, name: 'Índice' });

    await expectNoA11yViolations(container);
  });
});
