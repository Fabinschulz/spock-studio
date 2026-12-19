import { render, screen, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { describe, expect, it, vi } from 'vitest';

import type { EngineClient } from '@/shared/api';
import { AppProviders } from '@/shared/components';
import { knowledgeSearchSchema } from '@/shared/schema';
import { expectNoA11yViolations } from '@/test/a11y';

import { KnowledgeFindPanel } from '../../../components/find/knowledge-find-panel';

const ALL_AREAS = ['file', 'decision', 'knowledge', 'shared', 'reference', 'analysis', 'activity', 'work'];

const counts = {
  window: 50,
  areas: [
    { area: 'file', count: 50, atLeast: true },
    { area: 'decision', count: 2, atLeast: false },
    { area: 'reference', count: 0, atLeast: false },
    { area: 'analysis', count: 0, atLeast: false },
    { area: 'activity', count: 0, atLeast: false },
    { area: 'knowledge', count: 1, atLeast: false },
    { area: 'shared', count: 0, atLeast: false },
    { area: 'work', count: 0, atLeast: false }
  ]
};

const decision = (n: number) => ({
  path: `@decision/dec-00000000000${n}.md`,
  startLine: 1,
  heading: `Decisão registrada: Fechar o romaneio ${n}`,
  stale: false,
  kind: 'decision'
});

const ready = {
  projectId: 'p-aaaaaaaaaaaa',
  state: 'read',
  found: 3,
  withheld: 1,
  languageNote: null,
  counts,
  hits: [
    { path: 'src/Loja/Pedidos/Fechamento.cs', startLine: 5, heading: 'Fechamento', stale: true, kind: 'file' },
    decision(1),
    { path: '@knowledge/sk-1.md', startLine: 1, heading: 'Cache do frete', stale: false, kind: 'knowledge' }
  ]
};

/** A busca só nas decisões: o motor filtrou antes do corte, então vêm as duas, mesmo com os arquivos dominando o topo geral. */
const onlyDecisions = { ...ready, found: 2, withheld: 0, hits: [decision(1), decision(2)] };

interface Setup {
  everything?: unknown;
  byArea?: Record<string, unknown>;
}

function setup({ everything = ready, byArea = { decision: onlyDecisions } }: Setup = {}) {
  const request = vi.fn(
    async (_method: string, params: { areas?: string[] }, schema: { parse(value: unknown): unknown }) => {
      const asked = params.areas ?? [];
      return schema.parse(asked.length === 1 ? (byArea[asked[0]!] ?? everything) : everything);
    }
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

const chips = () => screen.getByRole('group', { name: 'Filtrar resultados por área' });

describe('Buscar no conhecimento', () => {
  it('antes de três letras não pergunta nada ao motor e diz o mínimo', async () => {
    const { request } = setup();

    expect(screen.getByText('Digite pelo menos 3 letras para buscar.')).toBeVisible();
    await type('fe');

    await new Promise((resolve) => setTimeout(resolve, 600));
    expect(request).not.toHaveBeenCalled();
  });

  it('pede ao motor todas as áreas e mostra de onde veio cada trecho', async () => {
    const { request } = setup();
    await type('romaneio');

    const results = await screen.findByRole('list', { name: 'Resultados da busca' });
    expect(request).toHaveBeenCalledWith(
      'engineering.knowledge.search',
      expect.objectContaining({ query: 'romaneio', areas: ALL_AREAS }),
      knowledgeSearchSchema
    );
    expect(within(results).getAllByRole('listitem')).toHaveLength(3);
    expect(within(results).getByText('src/Loja/Pedidos/Fechamento.cs')).toBeVisible();
    expect(within(results).getByText('mudou depois de indexado')).toBeVisible();
    expect(within(results).getByText('Decisão registrada: Fechar o romaneio 1')).toBeVisible();
    expect(
      screen.getByText(/3 trechos com esse texto\. 1 trecho entre os melhores resultados não aparece na lista/)
    ).toBeVisible();
  });

  it('com um trecho retido, a nota lista os motivos possíveis no singular e avisa dos números das áreas', async () => {
    setup();
    await type('romaneio');
    await screen.findByRole('list', { name: 'Resultados da busca' });

    expect(screen.getByText(/1 trecho entre os melhores resultados/)).toHaveTextContent(
      '1 trecho entre os melhores resultados não aparece na lista por um destes motivos: o item saiu das regras do projeto, não existe mais, passou a ter um possível segredo ou vem de uma fonte externa que a busca não mostra. Os números das áreas podem incluí-lo.'
    );
  });

  it('com vários trechos retidos, a nota vai para o plural', async () => {
    setup({ everything: { ...ready, withheld: 3 } });
    await type('romaneio');
    await screen.findByRole('list', { name: 'Resultados da busca' });

    expect(screen.getByText(/3 trechos entre os melhores resultados não aparecem na lista/)).toBeVisible();
    expect(screen.getByText(/Os números das áreas podem incluí-los\./)).toBeVisible();
  });

  it('sem trecho retido, não há nota nenhuma sobre o que ficou de fora', async () => {
    setup({ everything: { ...ready, withheld: 0 } });
    await type('romaneio');
    await screen.findByRole('list', { name: 'Resultados da busca' });

    expect(screen.queryByText(/não aparece/)).toBeNull();
    expect(screen.queryByText(/não aparecem/)).toBeNull();
    expect(screen.queryByText(/de fora/)).toBeNull();
  });

  it('os chips mostram as contagens do índice, e não as dos trechos recebidos', async () => {
    setup();
    await type('romaneio');
    await screen.findByRole('list', { name: 'Resultados da busca' });

    // Só três trechos foram recebidos, mas o índice contou 50 ou mais em arquivos e 2 em decisões; área sem candidato não vira chip.
    expect(within(chips()).getByRole('button', { name: 'Arquivos 50+' })).toBeVisible();
    expect(within(chips()).getByRole('button', { name: /Decisões 2/ })).toBeVisible();
    expect(within(chips()).getByRole('button', { name: /Conhecimento aprovado 1/ })).toBeVisible();
    expect(within(chips()).getAllByRole('button')).toHaveLength(3);
    expect(
      screen.getByText(
        /Cada número conta os trechos da área que casam com o texto, até 50; onde aparece o sinal de mais/
      )
    ).toBeVisible();
  });

  it('escolher uma área refaz a busca só nela e mostra os melhores dela, com os chips onde estavam', async () => {
    const user = userEvent.setup();
    const { request } = setup();
    await type('romaneio');
    await screen.findByRole('list', { name: 'Resultados da busca' });

    await user.click(within(chips()).getByRole('button', { name: /Decisões 2/ }));

    expect(await screen.findByText('2 trechos em Decisões com esse texto.')).toBeVisible();
    expect(request).toHaveBeenLastCalledWith(
      'engineering.knowledge.search',
      expect.objectContaining({ query: 'romaneio', areas: ['decision'] }),
      knowledgeSearchSchema
    );
    const results = screen.getByRole('list', { name: 'Resultados da busca' });
    expect(within(results).getAllByRole('listitem')).toHaveLength(2);
    expect(within(results).queryByText('src/Loja/Pedidos/Fechamento.cs')).toBeNull();
    // Os números não mudam com a área: são os do índice, e a pessoa continua vendo as outras áreas.
    expect(within(chips()).getByRole('button', { name: 'Arquivos 50+' })).toBeVisible();
    expect(within(chips()).getByRole('button', { name: /Decisões 2/ })).toHaveAttribute('aria-pressed', 'true');
  });

  it('desmarcar a área volta à lista de todas sem perguntar de novo; trocar o texto descarta a escolha', async () => {
    const user = userEvent.setup();
    const { request } = setup();
    await type('romaneio');
    await screen.findByRole('list', { name: 'Resultados da busca' });
    await user.click(within(chips()).getByRole('button', { name: /Decisões 2/ }));
    await screen.findByText('2 trechos em Decisões com esse texto.');
    const asked = request.mock.calls.length;

    await user.click(within(chips()).getByRole('button', { name: /Decisões 2/ }));

    expect(await screen.findByText(/3 trechos com esse texto/)).toBeVisible();
    expect(request).toHaveBeenCalledTimes(asked);

    await user.click(within(chips()).getByRole('button', { name: /Decisões 2/ }));
    await screen.findByText('2 trechos em Decisões com esse texto.');
    await type('s');
    await screen.findByRole('group', { name: 'Filtrar resultados por área' });
    expect(within(chips()).getByRole('button', { name: /Decisões 2/ })).toHaveAttribute('aria-pressed', 'false');
    expect(screen.getByText(/3 trechos com esse texto/)).toBeVisible();
  });

  it('enquanto a área escolhida é buscada, diz que busca e mantém os chips', async () => {
    const user = userEvent.setup();
    let release: (value: unknown) => void = () => undefined;
    const pending = new Promise((resolve) => (release = resolve));
    const request = vi.fn(
      async (_method: string, params: { areas?: string[] }, schema: { parse(value: unknown): unknown }) =>
        params.areas?.length === 1 ? schema.parse(await pending) : schema.parse(ready)
    );
    const client = { request, onEvent: vi.fn() } as unknown as EngineClient;
    render(
      <AppProviders>
        <KnowledgeFindPanel client={client} projectId="p-aaaaaaaaaaaa" onOpenArea={vi.fn()} />
      </AppProviders>
    );
    await type('romaneio');
    await screen.findByRole('list', { name: 'Resultados da busca' });

    await user.click(within(chips()).getByRole('button', { name: /Decisões 2/ }));

    expect(await screen.findByText('Buscando nesta área…')).toBeVisible();
    expect(screen.queryByRole('list', { name: 'Resultados da busca' })).toBeNull();
    expect(within(chips()).getByRole('button', { name: 'Arquivos 50+' })).toBeVisible();
    release(onlyDecisions);
    expect(await screen.findByText('2 trechos em Decisões com esse texto.')).toBeVisible();
  });

  it('se a busca na área falha, mostra o erro sem perder os chips', async () => {
    const user = userEvent.setup();
    const request = vi.fn(
      async (_method: string, params: { areas?: string[] }, schema: { parse(value: unknown): unknown }) => {
        if (params.areas?.length === 1) throw new Error('x');
        return schema.parse(ready);
      }
    );
    const client = { request, onEvent: vi.fn() } as unknown as EngineClient;
    render(
      <AppProviders>
        <KnowledgeFindPanel client={client} projectId="p-aaaaaaaaaaaa" onOpenArea={vi.fn()} />
      </AppProviders>
    );
    await type('romaneio');
    await screen.findByRole('list', { name: 'Resultados da busca' });

    await user.click(within(chips()).getByRole('button', { name: /Decisões 2/ }));

    expect(await screen.findByRole('alert')).toHaveTextContent('A busca no conteúdo falhou.');
    expect(within(chips()).getByRole('button', { name: 'Arquivos 50+' })).toBeVisible();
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
    setup({ everything: { ...ready, state, found: 0, withheld: 0, hits: [], counts: undefined } });
    await type('romaneio');

    expect(await screen.findByText(message)).toBeVisible();
    expect(screen.queryByRole('list', { name: 'Resultados da busca' })).toBeNull();
    expect(screen.queryByRole('group', { name: 'Filtrar resultados por área' })).toBeNull();
  });

  it('sem trecho que case, diz que nada no índice tem o texto', async () => {
    setup({
      everything: {
        ...ready,
        found: 0,
        withheld: 0,
        hits: [],
        counts: { window: 50, areas: counts.areas.map((item) => ({ ...item, count: 0, atLeast: false })) }
      }
    });
    await type('inexistente');

    expect(await screen.findByText('Nada no índice tem esse texto.')).toBeVisible();
    expect(screen.queryByRole('group', { name: 'Filtrar resultados por área' })).toBeNull();
  });

  it('se só uma área fora da lista de todas tem o texto, diz isso em vez de afirmar que não há nada', async () => {
    setup({
      everything: {
        ...ready,
        found: 0,
        withheld: 0,
        hits: [],
        counts: { window: 50, areas: [{ area: 'activity', count: 3, atLeast: false }] }
      }
    });
    await type('romaneio');

    expect(await screen.findByText(/Nenhum trecho do topo tem esse texto\. Escolha uma área/)).toBeVisible();
    expect(within(chips()).getByRole('button', { name: /Histórico do git 3/ })).toBeVisible();
  });

  it('com a resposta sem contagem, lista os trechos e não inventa chips', async () => {
    setup({ everything: { ...ready, counts: undefined } });
    await type('romaneio');

    expect(await screen.findByRole('list', { name: 'Resultados da busca' })).toBeVisible();
    expect(screen.queryByRole('group', { name: 'Filtrar resultados por área' })).toBeNull();
  });

  it('no teto de dez, diz que são os dez melhores das áreas juntas e que cada área tem os dela', async () => {
    const hits = Array.from({ length: 10 }, (_, index) => ({
      path: `src/a${index}.cs`,
      startLine: 1,
      heading: '',
      stale: false,
      kind: 'file'
    }));
    setup({ everything: { ...ready, found: 10, withheld: 0, hits } });
    await type('romaneio');

    expect(
      await screen.findByText(
        'Mostrando os 10 melhores trechos de todas as áreas juntas. Escolha uma área para ver os 10 melhores só dela.'
      )
    ).toBeVisible();
    expect(screen.queryByText(/pode haver mais/)).toBeNull();
  });

  it('na área escolhida, no teto de dez, diz que são os dez melhores dela', async () => {
    const user = userEvent.setup();
    const hits = Array.from({ length: 10 }, (_, index) => ({
      path: `src/a${index}.cs`,
      startLine: index + 1,
      heading: '',
      stale: false,
      kind: 'file'
    }));
    setup({ byArea: { file: { ...ready, found: 10, withheld: 0, hits } } });
    await type('romaneio');
    await screen.findByRole('list', { name: 'Resultados da busca' });

    await user.click(within(chips()).getByRole('button', { name: 'Arquivos 50+' }));

    expect(
      await screen.findByText('Mostrando os 10 melhores trechos de Arquivos. Um texto mais específico mostra outros.')
    ).toBeVisible();
  });

  it('não tem violações de acessibilidade com resultados na tela', async () => {
    const { container } = setup();
    await type('romaneio');
    await screen.findByRole('list', { name: 'Resultados da busca' });

    await expectNoA11yViolations(container);
  });
});
