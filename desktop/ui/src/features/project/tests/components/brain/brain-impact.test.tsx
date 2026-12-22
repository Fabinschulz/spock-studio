import reachFixture from '@contracts/fixtures/engineering/knowledge-reach.json';
import { render, screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { describe, expect, it, vi } from 'vitest';

import type { EngineClient } from '@/shared/api';
import { AppProviders } from '@/shared/components';
import { knowledgeReachSchema, type KnowledgeReach } from '@/shared/schema';
import { expectNoA11yViolations } from '@/test/a11y';

import { BrainImpact } from '../../../components/brain/brain-impact';
import type { LocatedHit } from '../../../domain/brain/brain-content';

const PATH = 'src/Loja/Frete/Tabela.cs';

const fixture = (): KnowledgeReach => structuredClone(knowledgeReachSchema.parse(reachFixture));

/** O relatório da fixture com o que o teste quer mudar, já validado pelo mesmo schema da tela. */
function withReport(change: (report: NonNullable<KnowledgeReach['report']>) => void): KnowledgeReach {
  const result = fixture();
  change(result.report!);
  return result;
}

const here = (path: string): LocatedHit => ({
  path,
  startLine: 1,
  heading: '',
  stale: false,
  place: 'inMap',
  nodeId: `file:${path}`,
  moduleId: null
});

function setup(
  answer: () => Promise<unknown>,
  locate: (path: string) => LocatedHit = here,
  onChoose: (hit: LocatedHit) => void = vi.fn()
) {
  const request = vi.fn(async (_method: string, _params: unknown, schema: { parse(value: unknown): unknown }) =>
    schema.parse(await answer())
  );
  const client = { request, onEvent: vi.fn() } as unknown as EngineClient;
  const view = render(
    <AppProviders>
      <BrainImpact
        client={client}
        projectId="p-aaaaaaaaaaaa"
        path={PATH}
        indexToken="t1"
        locate={locate}
        onChoose={onChoose}
      />
    </AppProviders>
  );
  return { request, onChoose, user: userEvent.setup(), ...view };
}

const section = () => screen.getByRole('heading', { name: 'Impacto' }).parentElement!;

describe('Impacto do arquivo · o que o motor responde', () => {
  it('pergunta pelo arquivo e pela profundidade padrão e mostra "calculando" até a resposta chegar', async () => {
    let finish: (value: unknown) => void = () => {};
    const { request } = setup(() => new Promise((resolve) => (finish = resolve)));

    expect(await screen.findByRole('status')).toHaveTextContent('Calculando o impacto no mapa');
    expect(request).toHaveBeenCalledWith(
      'engineering.knowledge.reach',
      { projectId: 'p-aaaaaaaaaaaa', target: PATH, depth: 3 },
      expect.anything()
    );

    finish(reachFixture);
    expect(await screen.findByText(/1 arquivo depende deste até 3 saltos/)).toBeVisible();
  });

  it('diz por dependente a distância, a força em palavras, a relação, a rota e onde o mapa viu', async () => {
    setup(async () => reachFixture);
    await screen.findByText(/Só o que o mapa enxerga/);
    const scope = within(section());

    const direct = scope.getByRole('button', { name: 'src/Loja/Pedidos/Fechamento.cs' }).closest('li')!;
    expect(within(direct).getByText('Caminho provável')).toBeVisible();
    expect(direct).toHaveTextContent('dependente direto');
    expect(direct).toHaveTextContent('usa');
    expect(direct).toHaveTextContent('Visto em src/Loja/Pedidos/Fechamento.cs, linha 7');
    expect(direct).toHaveTextContent('L7: public int Total() => new Tabela().Padrao;');

    const test = scope.getByRole('button', { name: 'tests/Loja.Tests/FechamentoTests.cs' }).closest('li')!;
    expect(test).toHaveTextContent('2 saltos de distância');
    expect(test).toHaveTextContent('testa');
    expect(test).toHaveTextContent('via src/Loja/Pedidos/Fechamento.cs');
    expect(scope.getByText(/Testes alcançados: 1/)).toBeVisible();
  });

  it('explica a faixa como faixa e nenhum número parece probabilidade', async () => {
    setup(async () => reachFixture);
    await screen.findByText(/Só o que o mapa enxerga/);

    expect(
      screen.getByText(
        /A força é uma faixa, não uma probabilidade: caminho provável \(alguma relação do caminho foi inferida\)/
      )
    ).toBeVisible();
    expect(section().textContent).not.toMatch(/%/);
  });

  it('mostra sempre os pontos cegos e as limitações, sem repetir a frase de aproximação', async () => {
    setup(async () => reachFixture);
    await screen.findByText(/Só o que o mapa enxerga/);
    const blind = within(section().querySelector('h5')!.nextElementSibling as HTMLElement);

    expect(screen.getByRole('heading', { name: 'O que o mapa não vê' })).toBeVisible();
    expect(blind.getByText(/Não vê chamada por reflexão/)).toBeVisible();
    expect(blind.getByText(/Reflexão \(Type\.GetType, Activator\.CreateInstance\).* \(csharp\)/)).toBeVisible();
    expect(blind.getByText(/não é probabilidade/)).toBeVisible();
    expect(blind.getAllByText(/é uma aproximação, não análise de chamadas/)).toHaveLength(1);
  });

  it('avisa o corte dos tetos, o que mudou depois da indexação e os arquivos que ficaram de fora', async () => {
    setup(async () =>
      withReport((report) => {
        report.reach.cut = { byDepth: [{ depth: 2, omitted: 4 }], byTotal: 1, omitted: 5 };
        report.reach.stale = { checked: true, files: ['src/Loja/Pedidos/Fechamento.cs'] };
        report.withheld = 2;
        report.total = 40;
      })
    );
    await screen.findByText(/Só o que o mapa enxerga/);
    const scope = within(section());

    expect(
      scope.getByText(/A travessia viu 5 arquivos a mais e não os mostrou \(salto 2: 4; teto total: 1\)/)
    ).toBeVisible();
    expect(
      scope.getByText(/1 arquivo do caminho mudou depois da indexação: src\/Loja\/Pedidos\/Fechamento\.cs/)
    ).toBeVisible();
    expect(scope.getByText(/2 arquivos ligados pelo mapa ficaram de fora/)).toBeVisible();
    expect(scope.getByText(/40 arquivos dependem deste até 3 saltos, e a lista mostra 1/)).toBeVisible();
  });

  it('com o disco não conferido, diz isso em vez de "nada mudou"', async () => {
    setup(async () =>
      withReport((report) => {
        report.reach.stale = { checked: false, files: [] };
      })
    );

    expect(await screen.findByText(/O disco não foi conferido/)).toBeVisible();
  });

  it('um arquivo que ninguém usa não vira "ninguém usa": diz que não prova e mostra os pontos cegos', async () => {
    setup(async () =>
      withReport((report) => {
        report.dependents = [];
        report.total = 0;
        report.reach.tests = [];
        report.reach.testsTotal = 0;
      })
    );

    expect(
      await screen.findByText(/Nenhum arquivo do mapa depende deste. Isso não prova que ninguém o usa/)
    ).toBeVisible();
    expect(screen.getByRole('heading', { name: 'O que o mapa não vê' })).toBeVisible();
  });

  it('quando o mapa não conhece o arquivo, diz que não há o que calcular', async () => {
    setup(async () =>
      withReport((report) => {
        report.mode = 'none';
        report.dependents = [];
        report.total = 0;
        report.reach.tests = [];
        report.reach.testsTotal = 0;
      })
    );

    expect(await screen.findByText(/O mapa não tem este arquivo, então não há o que calcular/)).toBeVisible();
  });

  it('a chave ambígua mostra os candidatos e não um caminho certo', async () => {
    setup(async () =>
      withReport((report) => {
        const item = report.dependents[0]!;
        item.way = {
          ...item.way,
          strength: 'possible',
          pathConfidence: 'ambiguous',
          candidates: ['src/Loja/Frete/Tabela.Cache.cs', 'src/Loja/Frete/Tabela.Regras.cs'],
          candidatesTotal: 3
        };
      })
    );

    const item = (await screen.findByRole('button', { name: 'src/Loja/Pedidos/Fechamento.cs' })).closest('li')!;
    expect(within(item).getByText('Caminho possível')).toBeVisible();
    expect(item).toHaveTextContent('Pode ser Tabela.Cache.cs, Tabela.Regras.cs e mais 1.');
  });

  it('escolher o arquivo do impacto leva o painel até ele; o que o mapa não desenha não é botão', async () => {
    const outside = 'tests/Loja.Tests/FechamentoTests.cs';
    const locate = (path: string): LocatedHit =>
      path === outside ? { ...here(path), place: 'outsideCut', nodeId: null } : here(path);
    const { user, onChoose } = setup(async () => reachFixture, locate);

    await user.click(await screen.findByRole('button', { name: 'src/Loja/Pedidos/Fechamento.cs' }));

    expect(onChoose).toHaveBeenCalledWith(
      expect.objectContaining({ path: 'src/Loja/Pedidos/Fechamento.cs', place: 'inMap' })
    );
    expect(screen.queryByRole('button', { name: outside })).toBeNull();
    expect(screen.getByText(outside)).toBeVisible();
    expect(screen.getByText(/fora do recorte do mapa/)).toBeVisible();
  });

  it('um arquivo de módulo fechado é um botão que avisa que abre o módulo', async () => {
    const { user, onChoose } = setup(
      async () => reachFixture,
      (path) => ({ ...here(path), place: 'closedModule', nodeId: null })
    );

    await user.click(await screen.findByRole('button', { name: 'src/Loja/Pedidos/Fechamento.cs' }));

    expect(onChoose).toHaveBeenCalledWith(expect.objectContaining({ place: 'closedModule' }));
    expect(screen.getAllByText(/abre o módulo para escolher/).length).toBeGreaterThan(0);
  });

  it('mudar a profundidade pergunta de novo e descarta a resposta de antes', async () => {
    const { request, user } = setup(async () => reachFixture);
    await screen.findByText(/Só o que o mapa enxerga/);

    await user.click(screen.getByRole('combobox', { name: 'Seguir até' }));
    await user.click(await screen.findByRole('option', { name: '1 salto (dependentes diretos)' }));

    await waitFor(() =>
      expect(request).toHaveBeenLastCalledWith(
        'engineering.knowledge.reach',
        { projectId: 'p-aaaaaaaaaaaa', target: PATH, depth: 1 },
        expect.anything()
      )
    );
  });
});

describe('Impacto do arquivo · quando o mapa não responde', () => {
  it('com a inteligência local desligada, diz que o mapa não respondeu', async () => {
    setup(async () => ({ projectId: 'p-aaaaaaaaaaaa', state: 'unavailable', report: null }));

    const notice = await screen.findByText(/O mapa não respondeu: a inteligência local não está ligada/);
    expect(notice).toHaveAttribute('role', 'status');
    expect(screen.queryByText(/Só o que o mapa enxerga/)).toBeNull();
  });

  it('sem índice, diz que o mapa não respondeu e para onde ir', async () => {
    setup(async () => ({ projectId: 'p-aaaaaaaaaaaa', state: 'notIndexed', report: null }));

    const notice = await screen.findByText(
      /O mapa não respondeu: o projeto ainda não tem índice\. Atualize o índice em Conhecimento/
    );
    expect(notice).toHaveAttribute('role', 'status');
  });

  it('com erro, avisa e deixa tentar de novo', async () => {
    let calls = 0;
    const { user, request } = setup(async () => {
      calls += 1;
      if (calls === 1) throw new Error('O motor caiu');
      return reachFixture;
    });

    expect(await screen.findByRole('alert')).toHaveTextContent('O mapa não respondeu: O impacto não pôde ser lido.');

    await user.click(screen.getByRole('button', { name: 'Tentar de novo' }));

    expect(await screen.findByText(/Só o que o mapa enxerga/)).toBeVisible();
    expect(request).toHaveBeenCalledTimes(2);
    expect(screen.queryByRole('alert')).toBeNull();
  });

  it('uma resposta fora do contrato (sem pontos cegos) é erro, não uma lista sem ressalva', async () => {
    setup(async () =>
      withReport((report) => {
        report.reach.blindSpots = [];
      })
    );

    expect(await screen.findByRole('alert')).toHaveTextContent('O mapa não respondeu');
    expect(screen.queryByText(/Só o que o mapa enxerga/)).toBeNull();
  });
});

describe('Impacto do arquivo · acessibilidade', () => {
  it('a seção pronta não tem violações e o texto diz a força além da cor', async () => {
    const { container } = setup(async () => reachFixture);
    await screen.findByText(/Só o que o mapa enxerga/);

    expect(within(section()).getAllByText(/^Caminho (forte|provável|possível)$/).length).toBeGreaterThan(0);
    await expectNoA11yViolations(container);
  });

  it('o estado de erro e o de carregando não têm violações', async () => {
    const { container } = setup(async () => {
      throw new Error('falhou');
    });
    await screen.findByRole('alert');

    await expectNoA11yViolations(container);
  });
});
