import { render, screen, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { describe, expect, it, vi } from 'vitest';

import type { EngineClient } from '@/shared/api';
import { AppProviders } from '@/shared/components';
import { expectNoA11yViolations } from '@/test/a11y';

import { ImpactDependencies } from '../../../components/impact/impact-dependencies';
import type { RecordedDependencies } from '../../../domain/impact-dependencies';

const mapFile = (path: string, unmapped = false) => ({
  path,
  language: 'csharp',
  indexedAt: null,
  degree: 1,
  test: false,
  unmapped,
  commits: 0,
  violations: 0,
  anchored: 0,
  pullRequests: 0
});

const evidenceShape = { commits: 0, violations: 0, anchored: 0, pullRequests: 0 };

const overview = {
  projectId: 'p-aaaaaaaaaaaa',
  state: 'read',
  overview: {
    modules: [{ id: 'src/Loja', files: 4, unmapped: 0, internal: 2, indexedAt: null, ...evidenceShape }],
    links: [],
    linksCut: 0
  },
  module: null
};

const lojaDetail = {
  projectId: 'p-aaaaaaaaaaaa',
  state: 'read',
  overview: null,
  module: {
    module: 'src/Loja',
    members: 3,
    truncated: true,
    files: [mapFile('src/Loja/Pedido.cs'), mapFile('src/Loja/Legado.pl', true)],
    links: [{ source: 'src/Loja/Fechamento.cs', target: 'src/Loja/Pedido.cs', kind: 'imports' }],
    external: [{ file: 'src/Loja/Pedido.cs', module: 'src/Frete', kind: 'imports', direction: 'out', count: 1 }]
  }
};

function setup(paths: string[], answers: Record<string, unknown> = {}, recorded: RecordedDependencies | null = null) {
  const request = vi.fn(
    async (_method: string, params: { module?: string }, schema: { parse(value: unknown): unknown }) =>
      schema.parse(params.module ? (answers[params.module] ?? lojaDetail) : (answers['.'] ?? overview))
  );
  const client = { request, onEvent: vi.fn() } as unknown as EngineClient;
  const view = render(
    <AppProviders>
      <ImpactDependencies client={client} projectId="p-aaaaaaaaaaaa" paths={paths} recorded={recorded} />
    </AppProviders>
  );
  return { request, ...view };
}

const open = async () =>
  userEvent.click(screen.getByRole('button', { name: 'Ver as dependências dos arquivos citados' }));

describe('Dependências dos arquivos citados no impacto', () => {
  it('sem arquivo citado nem dependências gravadas não mostra nada', () => {
    const { container, request } = setup([]);

    expect(container.querySelector('button')).toBeNull();
    expect(request).not.toHaveBeenCalled();
  });

  it('só lê o mapa quando a pessoa pede e mostra quem depende e do que depende', async () => {
    const { request, container } = setup(['src/Loja/Pedido.cs']);
    expect(request).not.toHaveBeenCalled();

    await open();

    const list = await screen.findByRole('list', { name: 'Dependências dos arquivos citados no impacto' });
    expect(within(list).getByText('src/Loja/Pedido.cs')).toBeVisible();
    expect(within(list).getByText('src/Loja/Fechamento.cs')).toBeVisible();
    expect(within(list).getByText('Módulo src/Frete')).toBeVisible();
    expect(request).toHaveBeenCalledTimes(2);
    expect(request).toHaveBeenLastCalledWith(
      'engineering.knowledge.graph',
      { projectId: 'p-aaaaaaaaaaaa', module: 'src/Loja' },
      expect.anything()
    );
    await expectNoA11yViolations(container);
  });

  it('diz o que o mapa não sabe de cada arquivo em vez de inventar a ausência de dependências', async () => {
    setup(['src/Loja/Escondido.cs', 'src/Loja/Legado.pl', 'docs/guia.md']);

    await open();

    expect(await screen.findByText(/este ficou de fora: as relações dele não foram lidas/)).toBeVisible();
    expect(screen.getByText(/não tem extrator/)).toBeVisible();
    expect(screen.getByText('Este arquivo não está em nenhum módulo do mapa do projeto.')).toBeVisible();
    expect(screen.getAllByText('Sem dado')).toHaveLength(6);
  });

  it('com a inteligência desligada diz isso e não lê módulo nenhum', async () => {
    const { request } = setup(['src/Loja/Pedido.cs'], { '.': { ...overview, state: 'unavailable', overview: null } });

    await open();

    expect(await screen.findByText(/inteligência local não está ligada/)).toBeVisible();
    expect(request).toHaveBeenCalledTimes(1);
  });

  it('sem índice diz que não há mapa', async () => {
    setup(['src/Loja/Pedido.cs'], { '.': { ...overview, state: 'notIndexed', overview: null } });

    await open();

    expect(await screen.findByText(/ainda não tem índice/)).toBeVisible();
  });

  it('execução de antes da gravação diz isso e continua lendo o mapa de agora, com o aviso de que ele é de agora', async () => {
    setup(['src/Loja/Pedido.cs']);

    expect(screen.getByText(/feita antes de o motor gravar as dependências/)).toBeVisible();
    await open();

    expect(await screen.findByText(/não do momento da execução/)).toBeVisible();
  });
});

const side = (
  neighbors: { label: string; relation: 'imports' | 'uses' | 'tests' }[],
  total = neighbors.length,
  atLeast = false
) => ({
  neighbors: neighbors.map((item) => ({ ...item, scope: 'file' as const })),
  total,
  atLeast
});

const recorded = (overrides: Partial<RecordedDependencies> = {}): RecordedDependencies => ({
  readAt: '2026-11-02T19:00:00.000+00:00',
  indexComplete: true,
  files: [
    {
      path: 'src/Loja/Pedido.cs',
      state: 'read',
      indexedAt: '2026-11-02T18:59:00.000+00:00',
      dependents: side([{ label: 'tests/PedidoTests.cs', relation: 'tests' }]),
      dependencies: side([{ label: 'src/Frete/Tabela.cs', relation: 'uses' }])
    },
    {
      path: 'src/Loja/Vazio.cs',
      state: 'read',
      indexedAt: '2026-11-02T18:59:00.000+00:00',
      dependents: side([]),
      dependencies: side([])
    },
    {
      path: 'legado/relatorio.go',
      state: 'unmapped',
      indexedAt: '2026-11-02T18:59:00.000+00:00',
      dependents: side([]),
      dependencies: side([])
    },
    {
      path: 'docs/guia.md',
      state: 'noExtractor',
      indexedAt: '2026-11-02T18:59:00.000+00:00',
      dependents: side([]),
      dependencies: side([])
    },
    { path: 'src/Loja/Sumiu.cs', state: 'notIndexed', indexedAt: null, dependents: side([]), dependencies: side([]) },
    { path: 'src/Loja/Lento.cs', state: 'notRead', indexedAt: null, dependents: side([]), dependencies: side([]) }
  ],
  ...overrides
});

describe('Dependências gravadas na execução', () => {
  it('mostra o que valia quando a execução rodou sem consultar o motor', async () => {
    const { request, container } = setup(['src/Loja/Pedido.cs'], {}, recorded());

    const list = screen.getByRole('list', { name: 'Dependências gravadas na execução' });
    expect(screen.getByText(/Lido do mapa do projeto quando a execução rodou/)).toBeVisible();
    expect(screen.getByText(/é o que valia naquela hora, não o que vale hoje/)).toBeVisible();
    expect(within(list).getByText('tests/PedidoTests.cs')).toBeVisible();
    expect(within(list).getByText('src/Frete/Tabela.cs')).toBeVisible();
    expect(request).not.toHaveBeenCalled();
    expect(screen.queryByText(/feita antes de o motor gravar/)).not.toBeInTheDocument();
    await expectNoA11yViolations(container);
  });

  it('diz o estado honesto de cada arquivo e nunca escreve que não há dependências', () => {
    setup([], {}, recorded());

    expect(screen.getByText(/não tem extrator: o mapa não vê as relações dele/)).toBeVisible();
    expect(screen.getByText(/não é código que o mapa leia/)).toBeVisible();
    expect(screen.getByText(/não estava mais no índice/)).toBeVisible();
    expect(screen.getByText(/não foram lidas \(o tempo acabou ou o índice falhou\)/)).toBeVisible();
    expect(screen.getAllByText('Nenhuma relação registrada.')).toHaveLength(2);
    // Quatro arquivos sem leitura têm duas colunas sem dado cada.
    expect(screen.getAllByText('Sem dado')).toHaveLength(8);
    expect(screen.getByText(/não prova que o arquivo não tem dependências/)).toBeVisible();
    expect(document.body.textContent).not.toMatch(/sem dependências/i);
  });

  it('avisa quando o índice da execução estava incompleto', () => {
    setup([], {}, recorded({ indexComplete: false }));

    expect(screen.getByRole('status')).toHaveTextContent('O índice dessa execução estava incompleto');
  });

  it('diz "pelo menos" quando o índice cortou os dependentes e conta o que ficou de fora quando só os primeiros foram gravados', () => {
    const many = Array.from({ length: 8 }, (_, n) => ({ label: `src/N${n}.cs`, relation: 'uses' as const }));
    setup(
      [],
      {},
      recorded({
        files: [
          {
            path: 'src/Cortado.cs',
            state: 'read',
            indexedAt: null,
            dependents: side(many, 200, true),
            dependencies: side([])
          },
          { path: 'src/Longo.cs', state: 'read', indexedAt: null, dependents: side([]), dependencies: side(many, 30) }
        ]
      })
    );

    expect(screen.getByText('Pelo menos 200 dependentes; o índice mostra só os primeiros.')).toBeVisible();
    expect(screen.getByText('24 outros não mostrados')).toBeVisible();
  });

  it('o mapa de agora fica à parte e só é lido quando a pessoa pede', async () => {
    const { request } = setup(['src/Loja/Pedido.cs'], {}, recorded());

    await userEvent.click(screen.getByRole('button', { name: 'Ver também o mapa de agora' }));

    expect(await screen.findByRole('list', { name: 'Dependências dos arquivos citados no impacto' })).toBeVisible();
    expect(screen.getByText(/a lista vem do índice de agora, não do momento da execução/)).toBeVisible();
    expect(request).toHaveBeenCalled();
  });
});
