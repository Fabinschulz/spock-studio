import decisionList from '@contracts/fixtures/management/decision-list.json';
import deliveriesFixture from '@contracts/fixtures/engineering/context-deliveries-list.json';
import knowledgeFixture from '@contracts/fixtures/engineering/knowledge.json';
import graphModule from '@contracts/fixtures/engineering/knowledge-graph-module.json';
import graphOverview from '@contracts/fixtures/engineering/knowledge-graph-overview.json';
import knowledgeMapFixture from '@contracts/fixtures/engineering/knowledge-map.json';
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

import { KnowledgePage } from './knowledge-page';

const project = { projectId: 'p-aaaaaaaaaaaa', displayName: 'Loja', displayPath: '~\\Loja' };

function fakeEngine({ failing = [] as string[] } = {}) {
  const request = vi.fn(
    async (method: string, params: { module?: string }, schema: { parse(value: unknown): unknown }) => {
      if (failing.includes(method)) throw new Error('falhou');
      switch (method) {
        case 'engineering.knowledge':
          return schema.parse(knowledgeFixture);
        case 'engineering.knowledge.map':
          return schema.parse(knowledgeMapFixture);
        case 'engineering.knowledge.graph':
          return schema.parse(params.module === undefined ? graphOverview : graphModule);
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
        case 'decision.list':
          return schema.parse(decisionList);
        case 'context.deliveries.list':
          return schema.parse(deliveriesFixture);
        default:
          throw new Error(`método inesperado: ${method}`);
      }
    }
  );
  return { client: { request, onEvent: vi.fn() } as unknown as EngineClient, request };
}

async function openMap(failing: string[] = []) {
  const user = userEvent.setup();
  const engine = fakeEngine({ failing });
  const view = render(
    <AppProviders>
      <ProjectSelectionProvider picker={{ pick: vi.fn() }}>
        <MemoryRouter>
          <KnowledgePage client={engine.client} project={project} />
        </MemoryRouter>
      </ProjectSelectionProvider>
    </AppProviders>
  );
  await user.click(
    await within(await screen.findByRole('navigation', { name: 'Áreas do conhecimento' })).findByRole('button', {
      name: /^Mapa do projeto/
    })
  );
  await screen.findByRole('tree', { name: 'Mapa do projeto, como lista' });
  return { user, ...engine, ...view };
}

const reads = (request: ReturnType<typeof fakeEngine>['request'], module?: string) =>
  request.mock.calls.filter(
    ([method, params]) => method === 'engineering.knowledge.graph' && (params as { module?: string }).module === module
  ).length;

async function openLoja(user: ReturnType<typeof userEvent.setup>) {
  await user.click(await screen.findByRole('treeitem', { name: 'src/Loja' }));
  return screen.findByRole('treeitem', { name: 'Fechamento.cs' });
}

beforeEach(() => window.localStorage.clear());

describe('Mapa do projeto · exploração', () => {
  it('mostra os indicadores com o que o motor contou, a definição e as lacunas declaradas', async () => {
    await openMap();

    const indicators = screen.getByRole('list', { name: 'Indicadores do conhecimento' });
    expect(within(indicators).getByText('Cobertura do índice')).toBeVisible();
    expect(within(indicators).getByText('1 de 3')).toBeVisible();
    expect(within(indicators).getByText('Relações mapeadas')).toBeVisible();
    expect(screen.getByText(/lacunas? declaradas?/)).toBeVisible();
    expect(screen.getByText(/nenhum extrator liga arquivos dessa linguagem/)).toBeVisible();
  });

  it('lista os módulos do mapa sem pedir os arquivos de nenhum', async () => {
    const { request } = await openMap();

    for (const module of ['src/Loja', 'web/src', 'legado', 'tests']) {
      expect(screen.getByRole('treeitem', { name: module })).toBeVisible();
    }
    expect(reads(request, undefined)).toBe(1);
    expect(reads(request, 'src/Loja')).toBe(0);
  });

  it('abrir um módulo lê os arquivos dele uma vez e mostra o que o mapa trouxe', async () => {
    const { user, request } = await openMap();

    await openLoja(user);
    expect(screen.getByRole('treeitem', { name: 'Tabela.cs' })).toBeVisible();
    expect(reads(request, 'src/Loja')).toBe(1);
  });

  it('o painel do arquivo diz as relações, as evidências, o impacto e a ressalva do mapa', async () => {
    const { user } = await openMap();
    await user.click(await openLoja(user));

    const panel = await screen.findByRole('region', { name: 'Detalhe de Fechamento.cs' });
    expect(within(panel).getByText('src/Loja/Pedidos/Fechamento.cs')).toBeVisible();
    expect(within(panel).getByRole('button', { name: 'Tabela.cs' })).toBeVisible();
    // O módulo de testes aparece como relação (é testado por) e de novo como dependente no impacto.
    expect(within(panel).getAllByRole('button', { name: 'tests' })).toHaveLength(2);
    expect(within(panel).getByText(/2 commits tocaram aqui/)).toBeVisible();
    expect(within(panel).getByText(/Só o que o mapa enxerga: 1 dependente direto/)).toBeVisible();
  });

  it('seguir uma relação do painel muda a seleção para o outro nó', async () => {
    const { user } = await openMap();
    await user.click(await openLoja(user));
    const panel = await screen.findByRole('region', { name: 'Detalhe de Fechamento.cs' });

    await user.click(within(panel).getByRole('button', { name: 'Tabela.cs' }));

    expect(await screen.findByRole('region', { name: 'Detalhe de Tabela.cs' })).toBeVisible();
  });

  it('a busca esconde o que não casa, o contador diz quantos passam e limpar devolve tudo', async () => {
    const { user } = await openMap();
    await openLoja(user);

    await user.type(screen.getByRole('searchbox', { name: 'Buscar no mapa do projeto' }), 'fechamento');

    expect(screen.getByRole('treeitem', { name: 'Fechamento.cs' })).toBeVisible();
    expect(screen.queryByRole('treeitem', { name: 'Tabela.cs' })).toBeNull();
    expect(screen.getByText(/1 item passa de \d+/)).toBeVisible();

    await user.click(screen.getByRole('button', { name: 'Limpar busca e filtros' }));
    expect(screen.getByRole('treeitem', { name: 'Tabela.cs' })).toBeVisible();
  });

  it('"só com lacuna" deixa o módulo sem extrator e esconde os arquivos sem lacuna', async () => {
    const { user } = await openMap();
    await openLoja(user);

    await user.click(screen.getByRole('checkbox', { name: 'Só com lacuna' }));

    expect(screen.getByRole('treeitem', { name: 'legado' })).toBeVisible();
    expect(screen.queryByRole('treeitem', { name: 'Tabela.cs' })).toBeNull();
  });

  it('o conhecimento aprovado leva à área dele', async () => {
    const { user } = await openMap();
    await user.click(await screen.findByRole('treeitem', { name: 'Conhecimento aprovado' }));
    await user.click(await screen.findByRole('treeitem', { name: 'Arquivo de apoio' }));

    await user.click(await screen.findByRole('button', { name: 'Abrir em Conhecimento aprovado' }));

    expect(await screen.findByRole('heading', { level: 2, name: 'Conhecimento aprovado' })).toBeVisible();
  });

  it('se uma leitura extra falha, só aquele domínio fica de fora e o resto segue', async () => {
    await openMap(['knowledge.shared.list']);

    expect(await screen.findByText(/Não foi possível ler a biblioteca compartilhada/)).toBeVisible();
    expect(screen.getByRole('treeitem', { name: 'src/Loja' })).toBeVisible();
    expect(screen.queryByRole('treeitem', { name: 'Biblioteca compartilhada' })).toBeNull();
  });

  it('se o mapa não pode ser lido, a área diz isso em vez de mostrar uma lista vazia', async () => {
    const user = userEvent.setup();
    const engine = fakeEngine({ failing: ['engineering.knowledge.graph'] });
    render(
      <AppProviders>
        <ProjectSelectionProvider picker={{ pick: vi.fn() }}>
          <MemoryRouter>
            <KnowledgePage client={engine.client} project={project} />
          </MemoryRouter>
        </ProjectSelectionProvider>
      </AppProviders>
    );
    await user.click(await screen.findByRole('button', { name: /^Mapa do projeto/ }));

    expect(await screen.findByText('Não foi possível ler os módulos do projeto.')).toBeVisible();
  });

  it('não tem violações de acessibilidade', async () => {
    const { user, container } = await openMap();
    await user.click(await openLoja(user));
    await screen.findByRole('region', { name: /Detalhe de/ });

    await expectNoA11yViolations(container);
  });
});
