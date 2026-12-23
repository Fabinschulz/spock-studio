import decisionList from '@contracts/fixtures/management/decision-list.json';
import catalogFixture from '@contracts/fixtures/engineering/catalog.json';
import harnessFixture from '@contracts/fixtures/engineering/harness.json';
import revisionsFixture from '@contracts/fixtures/engineering/revisions.json';
import focusFixture from '@contracts/fixtures/golden/context-focus.json';
import deliveriesFixture from '@contracts/fixtures/engineering/context-deliveries-list.json';
import knowledgeFixture from '@contracts/fixtures/engineering/knowledge.json';
import graphModule from '@contracts/fixtures/engineering/knowledge-graph-module.json';
import graphOverview from '@contracts/fixtures/engineering/knowledge-graph-overview.json';
import knowledgeMapFixture from '@contracts/fixtures/engineering/knowledge-map.json';
import reachFixture from '@contracts/fixtures/engineering/knowledge-reach.json';
import searchFixture from '@contracts/fixtures/engineering/knowledge-search.json';
import seriesFixture from '@contracts/fixtures/engineering/knowledge-series.json';
import registryList from '@contracts/fixtures/engineering/knowledge-registry-list.json';
import repositoryStatus from '@contracts/fixtures/engineering/knowledge-registry-repository.json';
import sharedConsumption from '@contracts/fixtures/engineering/knowledge-shared-consumption.json';
import sharedList from '@contracts/fixtures/engineering/knowledge-shared-list.json';
import { act, render, screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { MemoryRouter, useLocation } from 'react-router';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';

import { ProjectSelectionProvider } from '@/features/project-selection';
import type { EngineClient } from '@/shared/api';
import { AppProviders } from '@/shared/components';
import { expectNoA11yViolations } from '@/test/a11y';

import { resetCanvasSupport } from '../../../components/brain/render/canvas-support';
import { KnowledgePage } from '../../../knowledge-page';

// O desenho de verdade não roda em jsdom: o teste do movimento só precisa que a tela ache que há canvas e tenha um renderizador.
vi.mock('../../../components/brain/render/canvas-renderer', () => ({
  createCanvasRenderer: () => ({
    setScene: vi.fn(),
    resetCamera: vi.fn(),
    zoom: vi.fn(),
    turn: vi.fn(),
    pan: vi.fn(),
    setAppearance: vi.fn(),
    setAutoRotate: vi.fn(),
    setLabels: vi.fn(),
    focus: vi.fn(),
    dispose: vi.fn()
  })
}));

const project = { projectId: 'p-aaaaaaaaaaaa', displayName: 'Loja', displayPath: '~\\Loja' };

/** O nome de um item da árvore traz o apoio visível depois do rótulo (WCAG 2.5.3): o rótulo abre o nome. */
const named = (label: string) => new RegExp(`^${label.replace(/[.*+?^${}()|[\]\\]/g, '\\$&')}( |$)`);

/** A fixture é o impacto de Tabela.cs; qualquer outro arquivo responde o mesmo mapa sem dependentes. */
const reachOf = (target?: string) =>
  target === reachFixture.report.definitions[0]?.path
    ? reachFixture
    : {
        ...reachFixture,
        report: {
          ...reachFixture.report,
          dependents: [],
          total: 0,
          reach: { ...reachFixture.report.reach, tests: [], testsTotal: 0 }
        }
      };

/** O texto é do motor: o motor falso só o marca com a região pedida, para o teste conferir que a tela leva o que recebeu. */
const focusOf = (kind?: string, target?: string, patch: Record<string, unknown> = {}) => {
  const text = `Sobre ${kind} \`${target}\`.\n\nMinha pergunta: `;
  return { ...focusFixture, projectId: project.projectId, text, characters: text.length, ...patch };
};

function fakeEngine({
  failing = [] as string[],
  search = searchFixture as unknown,
  series = seriesFixture as unknown,
  focus = {} as Record<string, unknown>
} = {}) {
  const request = vi.fn(
    async (
      method: string,
      params: { module?: string; target?: string; kind?: string },
      schema: { parse(value: unknown): unknown }
    ) => {
      if (failing.includes(method)) throw new Error('falhou');
      switch (method) {
        case 'engineering.knowledge.search':
          return schema.parse(search);
        case 'engineering.knowledge.series':
          return schema.parse(series);
        case 'engineering.knowledge.reach':
          return schema.parse(reachOf(params.target));
        case 'context.focus':
          return schema.parse(focusOf(params.kind, params.target, focus));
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
        case 'engineering.harness':
          return schema.parse(harnessFixture);
        case 'engineering.catalog':
          return schema.parse(catalogFixture);
        case 'engineering.revisions':
          return schema.parse(revisionsFixture);
        case 'context.deliveries.list':
          return schema.parse(deliveriesFixture);
        default:
          throw new Error(`método inesperado: ${method}`);
      }
    }
  );
  return { client: { request, onEvent: vi.fn() } as unknown as EngineClient, request };
}

/** Mostra para onde a navegação foi e o texto que levou, sem depender das telas de destino. */
function LocationProbe() {
  const { pathname, state } = useLocation();
  const text = (state as { requestText?: string } | null)?.requestText ?? '';
  return <p data-testid="location" data-path={pathname} data-text={text} />;
}

async function openMap(
  failing: string[] = [],
  search: unknown = searchFixture,
  series: unknown = seriesFixture,
  firstView: 'tree' | 'map' = 'tree',
  focus: Record<string, unknown> = {}
) {
  const user = userEvent.setup();
  const engine = fakeEngine({ failing, search, series, focus });
  const view = render(
    <AppProviders>
      <ProjectSelectionProvider picker={{ pick: vi.fn() }}>
        <MemoryRouter>
          <KnowledgePage client={engine.client} project={project} />
          <LocationProbe />
        </MemoryRouter>
      </ProjectSelectionProvider>
    </AppProviders>
  );
  await user.click(
    await within(await screen.findByRole('navigation', { name: 'Áreas do conhecimento' })).findByRole('button', {
      name: /^Mapa do projeto/
    })
  );
  if (firstView === 'tree') await screen.findByRole('tree', { name: 'Mapa do projeto, como lista' });
  else await screen.findByRole('img', { name: /^Mapa do projeto:/ });
  return { user, ...engine, ...view };
}

const reads = (request: ReturnType<typeof fakeEngine>['request'], module?: string) =>
  request.mock.calls.filter(
    ([method, params]) => method === 'engineering.knowledge.graph' && (params as { module?: string }).module === module
  ).length;

/** O seletor do kit é uma lista própria, não um `<select>`: abre e escolhe a opção pelo nome. */
async function choose(user: ReturnType<typeof userEvent.setup>, field: string, option: string) {
  await user.click(screen.getByRole('combobox', { name: field }));
  await user.click(await screen.findByRole('option', { name: option }));
}

async function openLoja(user: ReturnType<typeof userEvent.setup>) {
  await user.click(await screen.findByRole('treeitem', { name: named('src/Loja') }));
  return screen.findByRole('treeitem', { name: named('Fechamento.cs') });
}

beforeEach(() => window.localStorage.clear());

describe('Mapa do projeto · exploração', () => {
  it('mostra os indicadores com o que o motor contou, a definição e as lacunas declaradas', async () => {
    const { user } = await openMap();

    const indicators = screen.getByRole('list', { name: 'Indicadores do conhecimento' });
    expect(within(indicators).getByText('Cobertura do índice')).toBeVisible();
    expect(within(indicators).getByText('1 de 3')).toBeVisible();
    expect(within(indicators).getByText('Relações mapeadas')).toBeVisible();
    expect(within(indicators).queryByText('Domínios identificados')).toBeNull();
    expect(within(indicators).queryByText('Última leitura')).toBeNull();
    expect(screen.getByText(/domínio|domínios/i)).toBeVisible();
    expect(screen.getByText(/Última leitura:/)).toBeVisible();
    expect(screen.getByText(/^Lacunas declaradas/)).toBeVisible();
    await user.click(screen.getByText(/^Lacunas declaradas/));
    expect(screen.getByText(/nenhum extrator liga arquivos dessa linguagem/)).toBeVisible();
    // Dito uma vez só: o resumo do mapa não repete relações nem o que o mapa não liga.
    expect(screen.getAllByText('Relações mapeadas')).toHaveLength(1);
    expect(screen.queryByText('Relações entre arquivos')).toBeNull();
    expect(screen.queryByText(/O mapa não liga arquivos de/)).toBeNull();
    expect(screen.getByText('Commits lidos')).toBeVisible();
  });

  it('lista os módulos do mapa sem pedir os arquivos de nenhum', async () => {
    const { request } = await openMap();

    for (const module of ['src/Loja', 'web/src', 'legado', 'tests']) {
      expect(screen.getByRole('treeitem', { name: named(module) })).toBeVisible();
    }
    expect(reads(request, undefined)).toBe(1);
    expect(reads(request, 'src/Loja')).toBe(0);
  });

  it('abrir um módulo lê os arquivos dele uma vez e mostra o que o mapa trouxe', async () => {
    const { user, request } = await openMap();

    await openLoja(user);
    expect(screen.getByRole('treeitem', { name: named('Tabela.cs') })).toBeVisible();
    expect(reads(request, 'src/Loja')).toBe(1);
  });

  it('o painel do arquivo diz as relações, as evidências, o impacto e a ressalva do mapa', async () => {
    const { user } = await openMap();
    await user.click(await openLoja(user));

    const panel = await screen.findByRole('region', { name: 'Detalhe de Fechamento.cs' });
    expect(within(panel).getByText('src/Loja/Pedidos/Fechamento.cs')).toBeVisible();
    expect(within(panel).getByRole('button', { name: 'Tabela.cs' })).toBeVisible();
    // O módulo de testes é uma relação (é testado por); o impacto do arquivo é o que o motor responde.
    expect(within(panel).getByRole('button', { name: 'tests' })).toBeVisible();
    expect(within(panel).getByText(/2 commits tocaram aqui/)).toBeVisible();
    expect(await within(panel).findByText(/Nenhum arquivo do mapa depende deste/)).toBeVisible();
  });

  it('o impacto do arquivo vem do motor, com a força em palavras e o que o mapa não vê', async () => {
    const { user, request } = await openMap();
    await openLoja(user);
    await user.click(screen.getByRole('treeitem', { name: named('Tabela.cs') }));
    const panel = await screen.findByRole('region', { name: 'Detalhe de Tabela.cs' });

    expect(
      await within(panel).findByText(/Só o que o mapa enxerga: 1 arquivo depende deste até 3 saltos/)
    ).toBeVisible();

    expect(request).toHaveBeenCalledWith(
      'engineering.knowledge.reach',
      { projectId: project.projectId, target: 'src/Loja/Frete/Tabela.cs', depth: 3 },
      expect.anything()
    );
    expect(within(panel).getByRole('button', { name: 'src/Loja/Pedidos/Fechamento.cs' })).toBeVisible();
    expect(within(panel).getAllByText('Caminho provável').length).toBeGreaterThan(0);
    expect(within(panel).getByRole('heading', { name: 'O que o mapa não vê' })).toBeVisible();
  });

  it('com o motor sem resposta, o painel diz que o mapa não respondeu e deixa tentar de novo', async () => {
    const { user } = await openMap(['engineering.knowledge.reach']);
    await user.click(await openLoja(user));
    const panel = await screen.findByRole('region', { name: 'Detalhe de Fechamento.cs' });

    expect(await within(panel).findByRole('alert')).toHaveTextContent(
      'O mapa não respondeu: O impacto não pôde ser lido.'
    );
    expect(within(panel).getByRole('button', { name: 'Tentar de novo' })).toBeVisible();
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

    expect(screen.getByRole('treeitem', { name: named('Fechamento.cs') })).toBeVisible();
    expect(screen.queryByRole('treeitem', { name: named('Tabela.cs') })).toBeNull();
    expect(screen.getByText(/^1 de \d+ itens$/)).toBeVisible();

    await user.click(screen.getByRole('button', { name: 'Limpar busca e filtros' }));
    expect(screen.getByRole('treeitem', { name: named('Tabela.cs') })).toBeVisible();
  });

  it('quando o filtro zera o resultado, mostra o estado vazio e limpar devolve o mapa', async () => {
    const { user } = await openMap();
    await openLoja(user);

    await user.type(screen.getByRole('searchbox', { name: 'Buscar no mapa do projeto' }), 'zzzz-inexistente');

    expect(screen.getByText('Nenhum item com este filtro')).toBeVisible();
    expect(screen.queryByRole('tree', { name: 'Mapa do projeto, como lista' })).toBeNull();

    await user.click(screen.getByRole('button', { name: 'Limpar filtros' }));
    expect(await screen.findByRole('tree', { name: 'Mapa do projeto, como lista' })).toBeVisible();
    expect(screen.getByRole('treeitem', { name: named('src/Loja') })).toBeVisible();
    expect(screen.queryByText('Nenhum item com este filtro')).toBeNull();
  });

  it('a busca no conteúdo só vai ao motor ligada e com texto suficiente, e escolher o trecho seleciona o arquivo', async () => {
    const { user, request } = await openMap();
    await openLoja(user);
    const search = screen.getByRole('searchbox', { name: 'Buscar no mapa do projeto' });
    const searches = () => request.mock.calls.filter(([method]) => method === 'engineering.knowledge.search');

    await user.type(search, 'romaneio');
    expect(searches()).toHaveLength(0);

    await user.click(screen.getByRole('button', { name: 'No conteúdo' }));
    const hit = await screen.findByRole('button', { name: /src\/Loja\/Pedidos\/Fechamento\.cs/ });
    expect(searches()).toHaveLength(1);
    expect(searches()[0]?.[1]).toEqual({ projectId: project.projectId, query: 'romaneio' });
    expect(hit).toHaveTextContent('linha 5');
    expect(hit).toHaveTextContent('no mapa');

    await user.click(hit);
    expect(await screen.findByRole('region', { name: 'Detalhe de Fechamento.cs' })).toBeVisible();
  });

  it('com o trecho num módulo fechado, o contador diz que não há item desenhado e que o trecho está fora', async () => {
    const { user } = await openMap();
    await user.type(screen.getByRole('searchbox', { name: 'Buscar no mapa do projeto' }), 'romaneio');
    await user.click(screen.getByRole('button', { name: 'No conteúdo' }));
    const hit = await screen.findByRole('button', { name: /src\/Loja\/Pedidos\/Fechamento\.cs/ });
    expect(hit).toHaveTextContent('abre o módulo para ver');

    const counter = screen.getByText(/^0 de \d+ itens$/);
    expect(counter).toHaveAttribute(
      'title',
      expect.stringContaining(
        'a busca no conteúdo achou 1 trecho em arquivos que ainda não são itens do mapa (módulo fechado ou fora do recorte)'
      )
    );
  });

  it('com o trecho já no mapa, o contador não fala de conteúdo fora dele', async () => {
    const { user } = await openMap();
    await openLoja(user);
    await user.type(screen.getByRole('searchbox', { name: 'Buscar no mapa do projeto' }), 'romaneio');
    await user.click(screen.getByRole('button', { name: 'No conteúdo' }));
    await screen.findByRole('button', { name: /src\/Loja\/Pedidos\/Fechamento\.cs/ });
    expect(screen.queryByText(/a busca no conteúdo achou/)).toBeNull();
    expect(screen.getByText('1 trecho de arquivo com esse texto.')).toBeVisible();
  });

  it('com dez trechos, a lista diz que são os melhores e que um texto mais específico mostra outros', async () => {
    const hits = Array.from({ length: 10 }, (_, line) => ({
      path: 'src/Loja/Pedidos/Fechamento.cs',
      startLine: line + 1,
      heading: `Trecho ${line + 1}`,
      stale: false,
      kind: 'file'
    }));
    const { user } = await openMap([], { ...searchFixture, found: 10, hits });
    await user.type(screen.getByRole('searchbox', { name: 'Buscar no mapa do projeto' }), 'romaneio');
    await user.click(screen.getByRole('button', { name: 'No conteúdo' }));

    expect(
      await screen.findByText(/Mostrando os 10 melhores trechos.*Um texto mais específico mostra outros/)
    ).toBeVisible();
  });

  it('avisa, sem bloquear a busca, que a pergunta parece estar em outro idioma que o do código', async () => {
    const languageNote =
      'A pergunta parece estar em português, e o código deste projeto está em inglês: pergunte em inglês, com os termos dos arquivos, que a busca casa palavras e não traduz.';
    const { user, request, container } = await openMap([], { ...searchFixture, languageNote });
    await user.type(screen.getByRole('searchbox', { name: 'Buscar no mapa do projeto' }), 'cálculo do desconto');
    await user.click(screen.getByRole('button', { name: 'No conteúdo' }));

    const hit = await screen.findByRole('button', { name: /src\/Loja\/Pedidos\/Fechamento\.cs/ });
    const region = screen.getByRole('region', { name: 'Busca no conteúdo dos arquivos' });
    // O aviso é texto anunciado como estado, dentro da região da busca, e os trechos continuam ali, utilizáveis.
    expect(within(region).getByText(languageNote)).toBeVisible();
    expect(within(region).getAllByRole('status')).toHaveLength(2);
    expect(hit).toBeEnabled();
    expect(request.mock.calls.filter(([method]) => method === 'engineering.knowledge.search')).toHaveLength(1);
    await expectNoA11yViolations(container);
  });

  it('sem aviso do motor (código no idioma da pergunta, ou idioma desconhecido), a região traz só o contador', async () => {
    const { user } = await openMap();
    await user.type(screen.getByRole('searchbox', { name: 'Buscar no mapa do projeto' }), 'romaneio');
    await user.click(screen.getByRole('button', { name: 'No conteúdo' }));

    await screen.findByRole('button', { name: /src\/Loja\/Pedidos\/Fechamento\.cs/ });
    const region = screen.getByRole('region', { name: 'Busca no conteúdo dos arquivos' });
    expect(within(region).getAllByRole('status')).toHaveLength(1);
    expect(screen.queryByText(/A pergunta parece estar em/)).toBeNull();
  });

  it('o aviso de idioma não aparece sem resultado de busca (sem índice, sem inteligência local)', async () => {
    const { user } = await openMap([], {
      ...searchFixture,
      state: 'notIndexed',
      found: 0,
      hits: [],
      languageNote: 'texto que não deve aparecer'
    });
    await user.type(screen.getByRole('searchbox', { name: 'Buscar no mapa do projeto' }), 'romaneio');
    await user.click(screen.getByRole('button', { name: 'No conteúdo' }));

    expect(await screen.findByText(/O projeto ainda não tem índice/)).toBeVisible();
    expect(screen.queryByText('texto que não deve aparecer')).toBeNull();
  });

  it('com menos de três letras a busca no conteúdo espera, e sem inteligência local ela avisa e mantém a busca por nome', async () => {
    const { user, request } = await openMap([], { ...searchFixture, state: 'unavailable', found: 0, hits: [] });
    await openLoja(user);
    const search = screen.getByRole('searchbox', { name: 'Buscar no mapa do projeto' });
    await user.click(screen.getByRole('button', { name: 'No conteúdo' }));

    await user.type(search, 'fe');
    expect(screen.queryByRole('region', { name: 'Busca no conteúdo dos arquivos' })).toBeNull();

    await user.type(search, 'ch');
    expect(
      await screen.findByText(/A inteligência local não está ligada, então a busca no conteúdo não rodou/)
    ).toBeVisible();
    expect(screen.getByRole('treeitem', { name: named('Fechamento.cs') })).toBeVisible();
    expect(request.mock.calls.filter(([method]) => method === 'engineering.knowledge.search')).toHaveLength(1);
  });

  it('"só com lacuna" deixa o módulo sem extrator e esconde os arquivos sem lacuna', async () => {
    const { user } = await openMap();
    await openLoja(user);

    await user.click(screen.getByRole('button', { name: /^Filtros/ }));
    await user.click(screen.getByRole('checkbox', { name: 'Só com lacuna' }));

    expect(screen.getByRole('treeitem', { name: named('legado') })).toBeVisible();
    expect(screen.queryByRole('treeitem', { name: named('Tabela.cs') })).toBeNull();
    expect(screen.getByRole('list', { name: 'Filtros em vigor' })).toHaveTextContent('Só com lacuna');
  });

  it('um recorte é só uma combinação de filtros, e o chip do filtro se remove sozinho', async () => {
    const { user } = await openMap();
    await openLoja(user);

    await choose(user, 'Recorte', 'Módulos');

    expect(screen.getByRole('treeitem', { name: named('legado') })).toBeVisible();
    expect(screen.queryByRole('treeitem', { name: named('Tabela.cs') })).toBeNull();

    await choose(user, 'Recorte', 'Rede completa');
    expect(screen.getByRole('treeitem', { name: named('Tabela.cs') })).toBeVisible();

    await user.click(screen.getByRole('button', { name: /^Filtros/ }));
    await user.click(screen.getByRole('checkbox', { name: 'Só desatualizados' }));
    await user.click(screen.getByRole('button', { name: 'Remover filtro: Só desatualizados' }));
    expect(screen.queryByRole('list', { name: 'Filtros em vigor' })).toBeNull();
    expect(screen.getByRole('treeitem', { name: named('Tabela.cs') })).toBeVisible();
  });

  it('o alerta de desatualizados filtra o mapa', async () => {
    const { user } = await openMap();
    await openLoja(user);

    await user.click(screen.getByRole('button', { name: 'Ver só desatualizados' }));

    expect(screen.getByRole('list', { name: 'Filtros em vigor' })).toHaveTextContent('Só desatualizados');
    expect(screen.queryByRole('treeitem', { name: named('Tabela.cs') })).toBeNull();
  });

  it('a tabela mantém a busca e a escolha, ordena por coluna e leva ao painel', async () => {
    const { user } = await openMap();
    await openLoja(user);
    await user.type(screen.getByRole('searchbox', { name: 'Buscar no mapa do projeto' }), 'fechamento');

    await user.click(screen.getByRole('radio', { name: 'Tabela' }));

    const table = await screen.findByRole('table', { name: 'Itens do mapa do projeto, como tabela' });
    expect(within(table).getByRole('button', { name: 'Fechamento.cs' })).toBeVisible();
    expect(within(table).queryByRole('button', { name: 'Tabela.cs' })).toBeNull();

    await user.clear(screen.getByRole('searchbox', { name: 'Buscar no mapa do projeto' }));
    await user.click(within(table).getByRole('button', { name: /^Relações/ }));
    expect(within(table).getByRole('columnheader', { name: /Relações/ })).toHaveAttribute('aria-sort', 'ascending');
    await user.click(within(table).getByRole('button', { name: 'Fechamento.cs' }));

    expect(await screen.findByRole('region', { name: 'Detalhe de Fechamento.cs' })).toBeVisible();
    await user.click(screen.getByRole('radio', { name: 'Lista' }));
    expect(screen.getByRole('region', { name: 'Detalhe de Fechamento.cs' })).toBeVisible();
  });

  it('a vista Evolução mostra commits por mês, os marcos e a tabela dos mesmos números', async () => {
    const { user } = await openMap();

    await user.click(screen.getByRole('radio', { name: 'Evolução' }));

    const section = await screen.findByRole('region', { name: 'Evolução do projeto' });
    expect(within(section).getByText('A série vai de 2026-01 a 2026-03.')).toBeVisible();
    expect(within(section).getByText(/Cada marco usa a única data que o registro guarda/)).toBeVisible();
    const table = within(section).getByRole('table', { name: 'Commits e marcos por mês' });
    // Fevereiro não teve commit: aparece com zero, não some do eixo.
    const feb = within(table).getByRole('row', { name: /fev\/2026/ });
    expect(within(feb).getAllByRole('cell')[0]).toHaveTextContent('0');
    const jan = within(table).getByRole('row', { name: /jan\/2026/ });
    expect(within(jan).getAllByRole('cell')[0]).toHaveTextContent('2');
    const total = within(table).getByRole('row', { name: /^Total/ });
    expect(within(total).getAllByRole('cell')[0]).toHaveTextContent('6');
    expect(within(section).getByRole('button', { name: 'src/Loja' })).toBeVisible();
    expect(within(section).getByRole('img', { name: /^Commits por mês, 6 commits/ })).toBeVisible();
  });

  it('escolher um módulo na Evolução o seleciona no mapa, e a escolha vale ao voltar para a lista', async () => {
    const { user } = await openMap();
    await user.click(screen.getByRole('radio', { name: 'Evolução' }));

    await user.click(await screen.findByRole('button', { name: 'src/Loja' }));

    expect(await screen.findByRole('region', { name: 'Detalhe de src/Loja' })).toBeVisible();
    expect(screen.getByRole('button', { name: 'src/Loja' })).toHaveAttribute('aria-current', 'true');
    await user.click(screen.getByRole('radio', { name: 'Lista' }));
    expect(screen.getByRole('region', { name: 'Detalhe de src/Loja' })).toBeVisible();
  });

  it('o período recorta o eixo, a tabela e os módulos, e "Mostrar tudo" devolve a série inteira', async () => {
    const { user } = await openMap();
    await user.click(screen.getByRole('radio', { name: 'Evolução' }));
    const section = await screen.findByRole('region', { name: 'Evolução do projeto' });

    await user.selectOptions(within(section).getByRole('combobox', { name: 'De' }), 'mar/2026');

    const table = within(section).getByRole('table', { name: 'Commits e marcos por mês' });
    expect(within(table).queryByRole('row', { name: /jan\/2026/ })).toBeNull();
    expect(within(within(table).getByRole('row', { name: /^Total/ })).getAllByRole('cell')[0]).toHaveTextContent('4');
    expect(within(section).queryByRole('button', { name: 'src/Loja' })).toBeNull();

    await user.click(within(section).getByRole('button', { name: 'Mostrar tudo' }));
    expect(within(table).getByRole('row', { name: /jan\/2026/ })).toBeVisible();
    expect(within(section).getByRole('button', { name: 'src/Loja' })).toBeVisible();
  });

  it('a busca do mapa vale na Evolução: só os módulos que ela deixa passar entram', async () => {
    const { user } = await openMap();
    await user.click(screen.getByRole('radio', { name: 'Evolução' }));
    const section = await screen.findByRole('region', { name: 'Evolução do projeto' });

    await user.type(screen.getByRole('searchbox', { name: 'Buscar no mapa do projeto' }), 'legado');

    expect(within(section).getByRole('button', { name: 'legado' })).toBeVisible();
    expect(within(section).queryByRole('button', { name: 'web/src' })).toBeNull();
  });

  it('sem a série de commits só os marcos aparecem, com o motivo dito', async () => {
    const { user } = await openMap([], searchFixture, {
      ...seriesFixture,
      state: 'unavailable',
      from: null,
      to: null,
      commits: 0,
      project: [],
      modules: []
    });
    await user.click(screen.getByRole('radio', { name: 'Evolução' }));

    const section = await screen.findByRole('region', { name: 'Evolução do projeto' });
    expect(
      within(section).getByText(/A inteligência local não está ligada, então os commits não foram lidos/)
    ).toBeVisible();
    const table = within(section).getByRole('table', { name: 'Commits e marcos por mês' });
    expect(within(table).getByRole('row', { name: /nov\/2026/ })).toBeVisible();
    expect(within(section).queryByRole('img', { name: /^Commits por mês/ })).toBeNull();
  });

  it('se a leitura da série falha, a vista diz isso e os marcos seguem', async () => {
    const { user } = await openMap(['engineering.knowledge.series']);
    await user.click(screen.getByRole('radio', { name: 'Evolução' }));

    const section = await screen.findByRole('region', { name: 'Evolução do projeto' });
    expect(within(section).getByText(/Não foi possível ler os commits do índice/)).toBeVisible();
    expect(within(section).getByRole('table', { name: 'Commits e marcos por mês' })).toBeVisible();
  });

  it('com o teto de 1.000 commits no índice, a vista avisa que pode haver commits mais antigos', async () => {
    const { user } = await openMap([], searchFixture, { ...seriesFixture, atCeiling: true });
    await user.click(screen.getByRole('radio', { name: 'Evolução' }));

    expect(await screen.findByText(/O índice guarda os 1\.000 commits mais recentes/)).toBeVisible();
  });

  it('a vista Evolução se alcança pelo teclado e não tem violações de acessibilidade', async () => {
    const { user, container } = await openMap();
    await user.click(screen.getByRole('radio', { name: 'Evolução' }));
    const section = await screen.findByRole('region', { name: 'Evolução do projeto' });

    within(section).getByRole('button', { name: 'web/src' }).focus();
    await user.keyboard('{Enter}');

    expect(await screen.findByRole('region', { name: 'Detalhe de web/src' })).toBeVisible();
    await expectNoA11yViolations(container);
  });

  it('o período do mapa esmaece os módulos sem commit, conta quantos passam e deixa tudo escolhível', async () => {
    const { user } = await openMap();
    await user.click(screen.getByRole('button', { name: /^Filtros/ }));
    await user.click(screen.getByRole('checkbox', { name: 'Só módulos com commit no período' }));

    await choose(user, 'De', 'mar/2026');

    expect(screen.getByRole('list', { name: 'Filtros em vigor' })).toHaveTextContent('Com commit desde mar/2026');
    // Em março só legado e web/src tiveram commit: dois de quatro módulos.
    expect(screen.getByText(/\d+ itens no mapa/)).toHaveAttribute(
      'title',
      expect.stringContaining('2 de 4 módulos tiveram commit desde mar/2026')
    );
    // Esmaecido não é escondido: o módulo segue na lista, dito como tal, e se escolhe.
    const loja = screen.getByRole('treeitem', { name: /src\/Loja/ });
    expect(loja).toHaveTextContent('sem commit no período');
    expect(screen.getByRole('treeitem', { name: /^legado/ })).not.toHaveTextContent('sem commit no período');
    await user.click(loja);
    expect(await screen.findByRole('region', { name: 'Detalhe de src/Loja' })).toBeVisible();
  });

  it('o período do mapa não muda o contador dos filtros nem some com a escolha, e sai com "Limpar"', async () => {
    const { user } = await openMap();
    await user.click(screen.getByRole('button', { name: /^Filtros/ }));
    await user.click(screen.getByRole('checkbox', { name: 'Só módulos com commit no período' }));
    await choose(user, 'De', 'fev/2026');
    await choose(user, 'Até', 'fev/2026');

    // Um mês sem commit esmaece todos os módulos, e nenhum item deixa de passar nos filtros.
    expect(screen.getByText(/\d+ itens no mapa/)).toHaveAttribute(
      'title',
      expect.stringContaining('0 de 4 módulos tiveram commit em fev/2026')
    );
    expect(screen.getByRole('treeitem', { name: /legado/ })).toBeVisible();

    await user.click(screen.getByRole('button', { name: 'Limpar busca e filtros' }));
    expect(screen.queryByRole('list', { name: 'Filtros em vigor' })).toBeNull();
    expect(screen.getByRole('treeitem', { name: /src\/Loja/ })).not.toHaveTextContent('sem commit no período');
  });

  it('sem série lida, o período do mapa não é oferecido', async () => {
    const { user } = await openMap(['engineering.knowledge.series']);
    await user.click(screen.getByRole('button', { name: /^Filtros/ }));

    expect(screen.queryByRole('checkbox', { name: 'Só módulos com commit no período' })).toBeNull();
  });

  it('o painel recolhe sem perder a escolha, e "/" leva à busca', async () => {
    const { user } = await openMap();
    await user.click(await openLoja(user));
    await screen.findByRole('region', { name: 'Detalhe de Fechamento.cs' });

    await user.click(screen.getByRole('button', { name: 'Recolher o painel' }));
    expect(screen.queryByRole('region', { name: 'Detalhe de Fechamento.cs' })).toBeNull();
    await user.click(screen.getByRole('button', { name: /Mostrar o painel de Fechamento.cs/ }));
    expect(screen.getByRole('region', { name: 'Detalhe de Fechamento.cs' })).toBeVisible();
    // A aba que tinha o foco some ao abrir: o foco vai para o painel, não para o início da página.
    expect(screen.getByRole('complementary', { name: 'Painel do item escolhido' })).toHaveFocus();

    await user.keyboard('/');
    expect(screen.getByRole('searchbox', { name: 'Buscar no mapa do projeto' })).toHaveFocus();
  });

  it('"Isolar a vizinhança" mostra só o item e quem se liga a ele', async () => {
    const { user } = await openMap();
    await user.click(await openLoja(user));
    const panel = await screen.findByRole('region', { name: 'Detalhe de Fechamento.cs' });

    await user.click(within(panel).getByRole('button', { name: 'Isolar a vizinhança' }));

    expect(screen.getByRole('list', { name: 'Filtros em vigor' })).toHaveTextContent('Até 1 salto');
    expect(screen.getByRole('treeitem', { name: named('Tabela.cs') })).toBeVisible();
    expect(screen.queryByRole('treeitem', { name: named('legado') })).toBeNull();
  });

  it('o conhecimento aprovado leva à área dele', async () => {
    const { user } = await openMap();
    await user.click(await screen.findByRole('treeitem', { name: named('Conhecimento aprovado') }));
    await user.click(await screen.findByRole('treeitem', { name: named('Arquivo de apoio') }));

    await user.click(await screen.findByRole('button', { name: 'Abrir em Conhecimento aprovado' }));

    expect(await screen.findByRole('heading', { level: 2, name: 'Conhecimento aprovado' })).toBeVisible();
  });

  it('se uma leitura extra falha, só aquele domínio fica de fora e o resto segue', async () => {
    const { user } = await openMap(['knowledge.shared.list']);

    expect(await screen.findByText(/^Notas de leitura/)).toBeVisible();
    await user.click(screen.getByText(/^Notas de leitura/));
    expect(screen.getByText(/Não foi possível ler a biblioteca compartilhada/)).toBeVisible();
    expect(screen.getByRole('treeitem', { name: named('src/Loja') })).toBeVisible();
    expect(screen.queryByRole('treeitem', { name: named('Biblioteca compartilhada') })).toBeNull();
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

  const focusCalls = (request: ReturnType<typeof fakeEngine>['request']) =>
    request.mock.calls.filter(([method]) => method === 'context.focus').map(([, params]) => params);

  const openFocus = async (failing: string[] = [], focus: Record<string, unknown> = {}) => {
    const opened = await openMap(failing, searchFixture, seriesFixture, 'tree', focus);
    await opened.user.click(await screen.findByRole('treeitem', { name: named('src/Loja') }));
    await opened.user.click(await screen.findByRole('button', { name: 'Perguntar ao Spock' }));
    return { ...opened, group: screen.getByRole('group', { name: 'Levar a pergunta para' }) };
  };

  it('perguntar ao Spock leva o texto do motor à tela escolhida, sem enviar nada', async () => {
    const { user, request } = await openMap();
    await user.click(await screen.findByRole('treeitem', { name: named('src/Loja') }));
    await screen.findByRole('region', { name: /Detalhe de/ });
    // Escolher o nó não pede o texto: ele só é montado quando a pessoa abre a pergunta.
    expect(focusCalls(request)).toEqual([]);

    const toggle = screen.getByRole('button', { name: 'Perguntar ao Spock' });
    expect(toggle).toHaveAttribute('aria-expanded', 'false');
    await user.click(toggle);
    expect(toggle).toHaveAttribute('aria-expanded', 'true');
    const group = screen.getByRole('group', { name: 'Levar a pergunta para' });
    expect(await within(group).findByRole('button', { name: 'Pergunta sobre o código' })).toBeVisible();
    expect(focusCalls(request)).toEqual([{ projectId: project.projectId, kind: 'module', target: 'src/Loja' }]);
    expect(within(group).getByText(/nenhum conteúdo de arquivo/)).toBeVisible();
    expect(within(group).queryByText(/Parte do mapa não respondeu/)).toBeNull();

    await user.click(within(group).getByRole('button', { name: 'Pedido de engenharia' }));

    const where = screen.getByTestId('location');
    expect(where).toHaveAttribute('data-path', '/pedido');
    expect(where).toHaveAttribute('data-text', 'Sobre module `src/Loja`.\n\nMinha pergunta:');
    const sent = request.mock.calls.map(([method]) => method as string);
    expect(sent.filter((method) => /^(agent\.run|boot\.start|workflow\.start)$/.test(method))).toEqual([]);
  });

  it('a pergunta sobre o código vai para a tela do agente, com o caminho do arquivo pedido', async () => {
    const { user, request } = await openMap();
    await user.click(await openLoja(user));
    await user.click(await screen.findByRole('button', { name: 'Perguntar ao Spock' }));
    await user.click(await screen.findByRole('button', { name: 'Pergunta sobre o código' }));

    expect(focusCalls(request)).toEqual([
      { projectId: project.projectId, kind: 'file', target: 'src/Loja/Pedidos/Fechamento.cs' }
    ]);
    expect(screen.getByTestId('location')).toHaveAttribute('data-path', '/agentes');
  });

  it('mostra o tamanho, o corte e os pontos cegos do texto, sem violações de acessibilidade', async () => {
    const { user, group, container } = await openFocus([], {
      omitted: 4,
      tokens: 380,
      blindSpots: ['Reflexão não liga o tipo usado.', 'O índice leu só parte do arquivo.']
    });

    expect(
      await within(group).findByText(/^Texto de \d+ caracteres \(teto de 3\.200\), cerca de 380 tokens\.$/)
    ).toBeVisible();
    expect(within(group).getByText(/4 arquivos ligados ao foco não couberam/)).toBeVisible();
    await user.click(within(group).getByText('O que o mapa não vê (2 pontos)'));
    expect(within(group).getByText('Reflexão não liga o tipo usado.')).toBeVisible();
    await expectNoA11yViolations(container);
  });

  it('com parte do mapa sem responder, avisa junto dos destinos e deixa tentar de novo', async () => {
    const { user, group, request } = await openFocus([], { complete: false, blindSpots: [] });

    expect(await within(group).findByText(/Parte do mapa não respondeu a tempo/)).toBeVisible();
    expect(within(group).getByRole('button', { name: 'Pedido de engenharia' })).toBeVisible();

    await user.click(within(group).getByRole('button', { name: 'Tentar de novo' }));
    await waitFor(() => expect(focusCalls(request)).toHaveLength(2));
  });

  it('sem resposta do motor não há texto de reserva: diz a falha e deixa tentar de novo', async () => {
    const { user, group, request } = await openFocus(['context.focus']);

    expect(await within(group).findByText('O texto não pôde ser montado.')).toBeVisible();
    expect(within(group).queryByRole('button', { name: 'Pedido de engenharia' })).toBeNull();

    await user.click(within(group).getByRole('button', { name: 'Tentar de novo' }));
    await waitFor(() => expect(focusCalls(request)).toHaveLength(2));
  });

  it.each([
    ['unavailable', /A inteligência local está desligada ou não respondeu/],
    ['notIndexed', /O índice do projeto ainda não foi montado/]
  ])('com o estado %s diz o motivo e não oferece destino', async (state, why) => {
    const { group } = await openFocus([], { state, text: null, characters: 0, blindSpots: [] });

    expect(await within(group).findByText(why)).toBeVisible();
    expect(within(group).queryByRole('button', { name: 'Pergunta sobre o código' })).toBeNull();
    expect(within(group).queryByRole('button', { name: 'Pedido de engenharia' })).toBeNull();
  });

  it('o que não tem região não oferece a pergunta', async () => {
    const { user } = await openMap();
    await user.click(await screen.findByRole('treeitem', { name: named('Decisões') }));
    await user.click(await screen.findByRole('treeitem', { name: named('Adiar a release') }));
    await screen.findByRole('region', { name: /Detalhe de/ });
    expect(screen.queryByRole('button', { name: 'Perguntar ao Spock' })).toBeNull();
  });

  it('o Harness aparece como grupo próprio, com um item por componente aplicado', async () => {
    await openMap();
    const group = await screen.findByRole('treeitem', { name: /^Harness/ });
    expect(group).toBeVisible();
    expect(screen.queryByRole('treeitem', { name: named('Agente verificador') })).toBeNull();
  });

  it('o painel do componente traz a ficha, o estado de cada arquivo e as revisões, e leva ao Harness', async () => {
    const { user } = await openMap();
    await user.click(await screen.findByRole('treeitem', { name: /^Harness/ }));
    await user.click(await screen.findByRole('treeitem', { name: named('Agente revisor de código') }));

    const panel = await screen.findByRole('region', { name: 'Detalhe de Agente revisor de código' });
    expect(within(panel).getByText('Quando você pede uma revisão antes de integrar uma mudança.')).toBeVisible();
    expect(within(panel).getByText('Read: ler arquivos')).toBeVisible();
    expect(within(panel).getByText('.claude/agents/spock-code-reviewer.md')).toBeVisible();
    expect(within(panel).getByText('Modificado à mão')).toBeVisible();
    expect(within(panel).getByText(/3 revisões mexeram neste componente/)).toBeVisible();
    expect(within(panel).getByText('Um arquivo deste componente foi alterado à mão ou está ausente.')).toBeVisible();
    expect(within(panel).queryByRole('button', { name: 'Perguntar ao Spock' })).toBeNull();

    await user.click(within(panel).getByRole('button', { name: 'Abrir no Harness' }));
    expect(screen.getByTestId('location')).toHaveAttribute('data-path', '/projeto/harness');
  });

  it('as lacunas do Harness entram nas lacunas declaradas, com a contagem', async () => {
    const { user } = await openMap();
    await user.click(await screen.findByText(/^Lacunas declaradas/));
    expect(screen.getByText(/arquivos do Harness ficam fora dos módulos que o índice conhece/)).toBeVisible();
  });

  it('se o lock do Harness não pode ser lido, o mapa segue sem ele e diz isso', async () => {
    const { user } = await openMap(['engineering.harness']);
    await user.click(await screen.findByText(/^Notas de leitura/));
    expect(screen.getByText('Não foi possível ler o Harness: ele não aparece no mapa.')).toBeVisible();
    expect(screen.queryByRole('treeitem', { name: /^Harness/ })).toBeNull();
    expect(screen.getByRole('treeitem', { name: named('src/Loja') })).toBeVisible();
  });

  it('sem o catálogo os componentes aparecem sem a ficha, e o aviso diz isso', async () => {
    const { user } = await openMap(['engineering.catalog']);
    await user.click(await screen.findByText(/^Notas de leitura/));
    expect(screen.getByText(/Não foi possível ler o catálogo do Harness/)).toBeVisible();
    await user.click(await screen.findByRole('treeitem', { name: /^Harness/ }));
    await user.click(await screen.findByRole('treeitem', { name: named('Agente revisor de código') }));
    const panel = await screen.findByRole('region', { name: 'Detalhe de Agente revisor de código' });
    expect(within(panel).queryByText('Quando age')).toBeNull();
    expect(within(panel).getByText('.claude/agents/spock-code-reviewer.md')).toBeVisible();
  });

  it('não tem violações de acessibilidade', async () => {
    const { user, container } = await openMap();
    await user.click(await openLoja(user));
    await screen.findByRole('region', { name: /Detalhe de/ });
    await user.click(screen.getByRole('button', { name: 'Perguntar ao Spock' }));

    await expectNoA11yViolations(container);
  });

  it('o painel de um componente do Harness não tem violações de acessibilidade', async () => {
    const { user, container } = await openMap();
    await user.click(await screen.findByRole('treeitem', { name: /^Harness/ }));
    await user.click(await screen.findByRole('treeitem', { name: named('Agente revisor de código') }));
    await screen.findByRole('region', { name: 'Detalhe de Agente revisor de código' });

    await expectNoA11yViolations(container);
  });

  it('tudo o que o desenho faz tem equivalente na lista, e se faz só com o teclado', async () => {
    const { user } = await openMap();

    // Escolher e abrir o módulo: Enter no item da lista, depois seta para baixo e Enter no arquivo.
    const module = await screen.findByRole('treeitem', { name: named('src/Loja') });
    module.focus();
    await user.keyboard('{Enter}');
    await screen.findByRole('treeitem', { name: named('Fechamento.cs') });
    await user.keyboard('{ArrowDown}{Enter}');

    const panel = await screen.findByRole('region', { name: /Detalhe de/ });
    // Isolar a vizinhança, perguntar ao Spock, impacto e relações: as ações do painel estão na lista, não só no desenho.
    expect(within(panel).getByRole('button', { name: /Isolar a vizinhança/ })).toBeVisible();
    expect(within(panel).getByRole('button', { name: 'Perguntar ao Spock' })).toBeVisible();
    expect(within(panel).getByRole('heading', { name: 'Relações' })).toBeVisible();
    expect(within(panel).getByRole('heading', { name: 'Impacto' })).toBeVisible();
  });
});

describe('Mapa do projeto · preferências do sistema em tempo de execução', () => {
  const listeners = new Set<() => void>();
  let reduced = false;

  beforeEach(() => {
    listeners.clear();
    reduced = false;
    resetCanvasSupport();
    vi.spyOn(HTMLCanvasElement.prototype, 'getContext').mockImplementation(() => ({}) as never);
    vi.stubGlobal('matchMedia', (query: string) => ({
      get matches() {
        return query.includes('prefers-reduced-motion') && reduced;
      },
      addEventListener: (_type: string, listener: () => void) => listeners.add(listener),
      removeEventListener: (_type: string, listener: () => void) => listeners.delete(listener)
    }));
  });

  afterEach(() => {
    vi.restoreAllMocks();
    vi.unstubAllGlobals();
    resetCanvasSupport();
  });

  it('quem passa a pedir menos movimento com o mapa aberto cai na lista, como se tivesse aberto assim', async () => {
    await openMap([], searchFixture, seriesFixture, 'map');
    expect(screen.getByRole('radio', { name: 'Mapa' })).toBeChecked();

    reduced = true;
    act(() => listeners.forEach((listener) => listener()));

    expect(await screen.findByRole('tree', { name: 'Mapa do projeto, como lista' })).toBeVisible();
    expect(screen.getByRole('radio', { name: 'Lista' })).toBeChecked();
    expect(screen.queryByRole('img', { name: /^Mapa do projeto:/ })).toBeNull();
  });

  it('a pessoa pode voltar ao mapa depois, e voltar a aceitar movimento não a tira da vista em que está', async () => {
    const { user } = await openMap([], searchFixture, seriesFixture, 'map');
    reduced = true;
    act(() => listeners.forEach((listener) => listener()));
    await screen.findByRole('tree', { name: 'Mapa do projeto, como lista' });

    await user.click(screen.getByRole('radio', { name: 'Mapa' }));
    await screen.findByRole('img', { name: /^Mapa do projeto:/ });
    reduced = false;
    act(() => listeners.forEach((listener) => listener()));

    await waitFor(() => expect(screen.getByRole('radio', { name: 'Mapa' })).toBeChecked());
  });

  it('o mapa aberto, com a legenda e os controles, não tem violações de acessibilidade', async () => {
    const { container } = await openMap([], searchFixture, seriesFixture, 'map');

    await expectNoA11yViolations(container);
  });
});
