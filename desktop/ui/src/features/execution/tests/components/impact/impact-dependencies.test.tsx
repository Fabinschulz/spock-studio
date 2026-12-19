import { render, screen, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { describe, expect, it, vi } from 'vitest';

import type { EngineClient } from '@/shared/api';
import { AppProviders } from '@/shared/components';
import { expectNoA11yViolations } from '@/test/a11y';

import { ImpactDependencies } from '../../../components/impact/impact-dependencies';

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

function setup(paths: string[], answers: Record<string, unknown> = {}) {
  const request = vi.fn(
    async (_method: string, params: { module?: string }, schema: { parse(value: unknown): unknown }) =>
      schema.parse(params.module ? (answers[params.module] ?? lojaDetail) : (answers['.'] ?? overview))
  );
  const client = { request, onEvent: vi.fn() } as unknown as EngineClient;
  const view = render(
    <AppProviders>
      <ImpactDependencies client={client} projectId="p-aaaaaaaaaaaa" paths={paths} />
    </AppProviders>
  );
  return { request, ...view };
}

const open = async () =>
  userEvent.click(screen.getByRole('button', { name: 'Ver as dependências dos arquivos citados' }));

describe('Dependências dos arquivos citados no impacto', () => {
  it('sem arquivo citado não mostra nada', () => {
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
});
