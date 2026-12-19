import { render, screen, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { describe, expect, it, vi } from 'vitest';

import type { EngineClient } from '@/shared/api';
import { AppProviders } from '@/shared/components';
import { knowledgeSearchSchema } from '@/shared/schema';
import { expectNoA11yViolations } from '@/test/a11y';

import { KnowledgeFindPanel } from '../../../components/find/knowledge-find-panel';

const ready = {
  projectId: 'p-aaaaaaaaaaaa',
  state: 'read',
  found: 3,
  withheld: 1,
  languageNote: null,
  hits: [
    { path: 'src/Loja/Pedidos/Fechamento.cs', startLine: 5, heading: 'Fechamento', stale: true, kind: 'file' },
    {
      path: '@decision/dec-000000000001.md',
      startLine: 1,
      heading: 'Decisão registrada: Fechar o romaneio',
      stale: false,
      kind: 'decision'
    },
    { path: '@knowledge/sk-1.md', startLine: 1, heading: 'Cache do frete', stale: false, kind: 'knowledge' }
  ]
};

function setup(answer: unknown = ready) {
  const request = vi.fn(async (_method: string, _params: unknown, schema: { parse(value: unknown): unknown }) =>
    schema.parse(answer)
  );
  const onOpenArea = vi.fn();
  const client = { request, onEvent: vi.fn() } as unknown as EngineClient;
  const view = render(
    <AppProviders>
      <KnowledgeFindPanel client={client} projectId="p-aaaaaaaaaaaa" onOpenArea={onOpenArea} />
    </AppProviders>
  );
  return { request, onOpenArea, ...view };
}

const type = async (text: string) =>
  userEvent.type(screen.getByRole('searchbox', { name: /Buscar no conhecimento/ }), text);

describe('Buscar no conhecimento', () => {
  it('antes de três letras não pergunta nada ao motor e diz o mínimo', async () => {
    const { request } = setup();

    expect(screen.getByText('Digite pelo menos 3 letras para buscar.')).toBeVisible();
    await type('fe');

    await new Promise((resolve) => setTimeout(resolve, 600));
    expect(request).not.toHaveBeenCalled();
  });

  it('pede ao motor todas as áreas, mostra de onde veio cada trecho e filtra por área', async () => {
    const user = userEvent.setup();
    const { request } = setup();
    await type('romaneio');

    const results = await screen.findByRole('list', { name: 'Resultados da busca' });
    expect(request).toHaveBeenCalledWith(
      'engineering.knowledge.search',
      expect.objectContaining({
        query: 'romaneio',
        areas: ['file', 'decision', 'knowledge', 'shared', 'reference', 'analysis', 'activity', 'work']
      }),
      knowledgeSearchSchema
    );
    expect(within(results).getAllByRole('listitem')).toHaveLength(3);
    expect(within(results).getByText('src/Loja/Pedidos/Fechamento.cs')).toBeVisible();
    expect(within(results).getByText('mudou depois de indexado')).toBeVisible();
    expect(within(results).getByText('Decisão registrada: Fechar o romaneio')).toBeVisible();
    expect(screen.getByText(/3 trechos com esse texto\. 1 trecho ficou de fora/)).toBeVisible();

    await user.click(
      within(screen.getByRole('group', { name: 'Filtrar resultados por área' })).getByRole('button', {
        name: /Decisões/
      })
    );
    expect(within(results).getAllByRole('listitem')).toHaveLength(1);
  });

  it('um resultado de decisão ou de conhecimento aprovado leva à tela da área; um arquivo não tem tela própria', async () => {
    const user = userEvent.setup();
    const { onOpenArea } = setup();
    await type('romaneio');
    const results = await screen.findByRole('list', { name: 'Resultados da busca' });

    expect(within(results).getAllByRole('button', { name: /^Abrir em/ })).toHaveLength(2);
    await user.click(within(results).getByRole('button', { name: 'Abrir em Decisões' }));
    expect(onOpenArea).toHaveBeenCalledWith('decisions');
    await user.click(within(results).getByRole('button', { name: 'Abrir em Conhecimento aprovado' }));
    expect(onOpenArea).toHaveBeenCalledWith('approved');
  });

  it.each([
    ['unavailable', /A inteligência local não está ligada/],
    ['notIndexed', /ainda não tem índice/]
  ])('com o estado %s, diz o motivo e não finge que buscou', async (state, message) => {
    setup({ ...ready, state, found: 0, withheld: 0, hits: [] });
    await type('romaneio');

    expect(await screen.findByText(message)).toBeVisible();
    expect(screen.queryByRole('list', { name: 'Resultados da busca' })).toBeNull();
  });

  it('sem trecho que case, diz que nada no índice tem o texto', async () => {
    setup({ ...ready, found: 0, withheld: 0, hits: [] });
    await type('inexistente');

    expect(await screen.findByText('Nada no índice tem esse texto.')).toBeVisible();
  });

  it('no teto de dez, avisa que pode haver mais', async () => {
    const hits = Array.from({ length: 10 }, (_, index) => ({
      path: `src/a${index}.cs`,
      startLine: 1,
      heading: '',
      stale: false,
      kind: 'file'
    }));
    setup({ ...ready, found: 10, withheld: 0, hits });
    await type('romaneio');

    expect(await screen.findByText(/Mostrando os 10 melhores trechos de todas as áreas/)).toBeVisible();
  });

  it('não tem violações de acessibilidade com resultados na tela', async () => {
    const { container } = setup();
    await type('romaneio');
    await screen.findByRole('list', { name: 'Resultados da busca' });

    await expectNoA11yViolations(container);
  });
});
