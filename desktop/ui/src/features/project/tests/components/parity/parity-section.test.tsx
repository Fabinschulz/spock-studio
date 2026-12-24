import pairCreateFixture from '@contracts/fixtures/engineering/modernization-pair-create.json';
import pairRemoveFixture from '@contracts/fixtures/engineering/modernization-pair-remove.json';
import pairsFixture from '@contracts/fixtures/engineering/modernization-pairs.json';
import parityDeclareFixture from '@contracts/fixtures/engineering/modernization-parity-declare.json';
import parityFixture from '@contracts/fixtures/engineering/modernization-parity.json';
import { render, screen, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { describe, expect, it, vi } from 'vitest';

import { EngineError, type EngineClient } from '@/shared/api';
import { AppProviders } from '@/shared/components';
import { expectNoA11yViolations } from '@/test/a11y';

import { ParitySection } from '../../../components/parity/parity-section';

const LEGACY = 'p-000000000001';
const PAIR = 'pair-000000000001';
const PEDIDOS = 'capability:entry_point:lib/app_router.dart#ep:page /pedidos';
const ENCOMENDAS = 'capability:entry_point:src/app/encomendas/page.tsx#ep:page /encomendas';
const AJUDA = 'capability:entry_point:src/app/ajuda/page.tsx#ep:page /ajuda';

const noPairs = { ...pairsFixture, pairs: [] };

/** O par existe, mas o casamento ainda não foi calculado: nada foi classificado. */
const notComputed = {
  parity: {
    ...parityFixture.parity,
    summary: null,
    items: [],
    modernOnly: [],
    matching: { ...parityFixture.parity.matching, state: 'absent', computedAt: null, valid: false },
    limitations: [
      {
        code: 'MATCH_ABSENT',
        message:
          'O casamento deste par ainda não foi calculado: nenhuma correspondência foi lida, e isso não quer dizer que nada foi migrado.',
        side: null
      }
    ]
  },
  declarations: []
};

const stale = {
  ...notComputed,
  parity: {
    ...notComputed.parity,
    matching: { ...notComputed.parity.matching, state: 'stale' },
    space: { ...parityFixture.parity.space, state: 'stale', valid: false, staleSides: ['legacy'] },
    limitations: [
      {
        code: 'MATCH_STALE',
        message:
          'O casamento guardado é de outra revisão do grafo ou de outra versão das regras: não vale mais e não foi listado. Calcular de novo o refaz.',
        side: null
      }
    ]
  }
};

const unanswered = {
  ...notComputed,
  parity: {
    ...notComputed.parity,
    answered: false,
    limitations: [{ code: 'PARITY_STATE_TIMEOUT', message: 'O runtime de IA não respondeu no prazo.', side: null }]
  }
};

/** Cada método tem a própria fila de respostas; a última se repete. */
function clientWith(queues: Record<string, unknown[]>) {
  const pending = Object.fromEntries(Object.entries(queues).map(([method, replies]) => [method, [...replies]]));
  const request = vi.fn(async (method: string, _params: unknown, schema: { parse(value: unknown): unknown }) => {
    const queue = pending[method];
    if (!queue) throw new Error(`método inesperado: ${method}`);
    const next = queue.length > 1 ? queue.shift() : queue[0];
    if (next instanceof Error) throw next;
    return schema.parse(next);
  });
  return { client: { request, onEvent: vi.fn() } as unknown as EngineClient, request };
}

const ready = (extra: Record<string, unknown[]> = {}) =>
  clientWith({
    'modernization.pair.list': [pairsFixture],
    'modernization.parity.get': [parityFixture],
    ...extra
  });

const renderSection = (client: EngineClient, projectId = LEGACY) =>
  render(
    <AppProviders>
      <ParitySection client={client} projectId={projectId} />
    </AppProviders>
  );

async function choose(user: ReturnType<typeof userEvent.setup>, field: string | RegExp, option: RegExp | string) {
  await user.click(screen.getByRole('combobox', { name: field }));
  await user.click(within(await screen.findByRole('listbox')).getByRole('option', { name: option }));
}

const calls = (request: ReturnType<typeof clientWith>['request'], method: string) =>
  request.mock.calls.filter(([called]) => called === method);

const items = () => screen.findByRole('table', { name: 'Funcionalidades do legado por estado de paridade' });

/** Abre a linha de uma funcionalidade e devolve o painel com a evidência dela. */
async function openItem(user: ReturnType<typeof userEvent.setup>, name: string) {
  await user.click(within(await items()).getByRole('button', { name: `${name}Tela` }));
  return within(screen.getByRole('group', { name: `Evidência de ${name}` }));
}

describe('Paridade · o par', () => {
  it('sem par, diz que isso não fala da migração e cria o par com o papel escolhido', async () => {
    const user = userEvent.setup();
    const { client, request } = clientWith({
      'modernization.pair.list': [noPairs, pairsFixture],
      'modernization.pair.create': [pairCreateFixture],
      'modernization.parity.get': [notComputed]
    });
    renderSection(client);

    expect(await screen.findByText('Este projeto não está em nenhum par de modernização')).toBeVisible();
    expect(screen.getByText(/isso não diz nada sobre a migração/)).toBeVisible();
    expect(calls(request, 'modernization.parity.get')).toHaveLength(0);
    const form = within(screen.getByRole('form', { name: 'Criar par de modernização' }));
    expect(form.getByRole('button', { name: 'Criar par' })).toBeDisabled();

    await choose(user, 'Projeto moderno', 'Loja Web');
    await user.click(form.getByRole('button', { name: 'Criar par' }));

    expect(request).toHaveBeenCalledWith(
      'modernization.pair.create',
      { legacyProjectId: LEGACY, modernProjectId: 'p-000000000002' },
      expect.anything()
    );
    expect(await screen.findByText(/^Par criado: Loja Legada \(legado\) e Loja Web \(moderno\)\./)).toBeVisible();
    expect(await screen.findByText('Ainda não calculada')).toBeVisible();
  });

  it('como moderno, o projeto aberto vai no outro lado do pedido, e ele mesmo não é oferecido como par', async () => {
    const user = userEvent.setup();
    const { client, request } = clientWith({
      'modernization.pair.list': [noPairs],
      'modernization.pair.create': [pairCreateFixture]
    });
    renderSection(client, 'p-000000000003');

    await screen.findByRole('form', { name: 'Criar par de modernização' });
    await choose(user, 'Este projeto é o', /^Moderno/);
    await user.click(screen.getByRole('combobox', { name: 'Projeto legado' }));
    const options = within(await screen.findByRole('listbox')).getAllByRole('option');
    expect(options.map((option) => option.textContent)).toEqual(['Loja Legada', 'Loja Web']);
    await user.click(options[0]!);
    await user.click(screen.getByRole('button', { name: 'Criar par' }));

    expect(request).toHaveBeenCalledWith(
      'modernization.pair.create',
      { legacyProjectId: LEGACY, modernProjectId: 'p-000000000003' },
      expect.anything()
    );
  });

  it('sem outro projeto autorizado, explica o que falta em vez de mostrar um formulário vazio', async () => {
    const { client } = clientWith({
      'modernization.pair.list': [{ pairs: [], projects: [pairsFixture.projects[0]] }]
    });
    renderSection(client);

    expect(await screen.findByText(/abra no Spock a pasta do outro projeto/)).toBeVisible();
    expect(screen.queryByRole('form', { name: 'Criar par de modernização' })).toBeNull();
  });

  it('com um lado fora das pastas autorizadas, avisa qual e não pede a paridade ao motor', async () => {
    const gone = structuredClone(pairsFixture);
    gone.pairs[0]!.modern.authorized = false;
    const { client, request } = clientWith({ 'modernization.pair.list': [gone] });
    renderSection(client);

    expect(await screen.findByText(/Loja Web \(moderno\) saiu das pastas autorizadas/)).toBeVisible();
    expect(calls(request, 'modernization.parity.get')).toHaveLength(0);
    expect(screen.queryByRole('region', { name: 'Situação da paridade' })).toBeNull();
  });

  it('remover o par pede confirmação dizendo que as declarações vão junto', async () => {
    const user = userEvent.setup();
    const { client, request } = ready({
      'modernization.pair.list': [pairsFixture, noPairs],
      'modernization.pair.remove': [pairRemoveFixture]
    });
    renderSection(client);

    await user.click(await screen.findByRole('button', { name: 'Remover o par' }));
    expect(calls(request, 'modernization.pair.remove')).toHaveLength(0);
    const confirm = within(screen.getByRole('group', { name: 'Remover o par de modernização' }));
    expect(confirm.getByText(/apaga o espaço de comparação e todas as declarações de paridade dele/)).toBeVisible();

    await user.click(confirm.getByRole('button', { name: 'Remover o par' }));

    expect(request).toHaveBeenCalledWith('modernization.pair.remove', { pairId: PAIR }, expect.anything());
    expect(await screen.findByText(/^Par removido, com o espaço de comparação e as declarações dele\./)).toBeVisible();
    expect(await screen.findByText('Este projeto não está em nenhum par de modernização')).toBeVisible();
  });
});

describe('Paridade · em que pé está o cálculo', () => {
  it('ainda não calculada: não lista nada, não diz "nada migrado" e calcular traz os estados', async () => {
    const user = userEvent.setup();
    const { client, request } = clientWith({
      'modernization.pair.list': [pairsFixture],
      'modernization.parity.get': [notComputed, parityFixture],
      'modernization.parity.compute': [parityFixture]
    });
    renderSection(client);

    const standing = within(await screen.findByRole('region', { name: 'Situação da paridade' }));
    expect(standing.getByText('Ainda não calculada')).toBeVisible();
    expect(standing.getAllByText(/ainda não foi calculado/)).toHaveLength(1);
    expect(
      within(standing.getByRole('list', { name: 'Limitações desta leitura' })).getByRole('listitem')
    ).toHaveTextContent('isso não quer dizer que nada foi migrado');
    expect(screen.queryByRole('region', { name: 'Relatório da paridade' })).toBeNull();
    expect(screen.queryByRole('region', { name: 'Funcionalidades do legado' })).toBeNull();
    expect(screen.getByText('Nenhuma declaração gravada para este par.')).toBeVisible();

    await user.click(standing.getByRole('button', { name: 'Calcular a paridade' }));

    expect(request).toHaveBeenCalledWith('modernization.parity.compute', { pairId: PAIR }, expect.anything());
    expect(await screen.findByText('Paridade calculada para a revisão atual dos dois índices.')).toBeVisible();
    expect(await screen.findByRole('region', { name: 'Relatório da paridade' })).toBeVisible();
    expect(screen.getByRole('button', { name: 'Calcular de novo' })).toBeEnabled();
  });

  it('resultado desatualizado: diz de que lado o índice mudou e não mostra o resultado velho', async () => {
    const { client } = clientWith({
      'modernization.pair.list': [pairsFixture],
      'modernization.parity.get': [stale]
    });
    renderSection(client);

    const standing = within(await screen.findByRole('region', { name: 'Situação da paridade' }));
    expect(standing.getByText('Resultado desatualizado')).toBeVisible();
    expect(standing.getByText('Mudou o índice do projeto legado.')).toBeVisible();
    expect(standing.getByText(/não vale mais e não foi listado/)).toBeVisible();
    expect(standing.getByRole('button', { name: 'Calcular a paridade' })).toBeEnabled();
    expect(screen.queryByRole('region', { name: 'Funcionalidades do legado' })).toBeNull();
  });

  it('sem resposta do runtime de IA, diz que os estados não foram lidos', async () => {
    const { client } = clientWith({
      'modernization.pair.list': [pairsFixture],
      'modernization.parity.get': [unanswered]
    });
    renderSection(client);

    const standing = within(await screen.findByRole('region', { name: 'Situação da paridade' }));
    expect(standing.getByText('Sem resposta')).toBeVisible();
    expect(standing.getByText('O runtime de IA não respondeu no prazo.')).toBeVisible();
    expect(screen.queryByRole('region', { name: 'Relatório da paridade' })).toBeNull();
  });

  it('a recusa do motor ao calcular aparece na tela', async () => {
    const user = userEvent.setup();
    const { client } = clientWith({
      'modernization.pair.list': [pairsFixture],
      'modernization.parity.get': [notComputed],
      'modernization.parity.compute': [
        new EngineError('PARITY_MATCH_FAILED', 'Os dois lados precisam de um índice lido.')
      ]
    });
    renderSection(client);

    await user.click(await screen.findByRole('button', { name: 'Calcular a paridade' }));

    expect(await screen.findByText('Os dois lados precisam de um índice lido.')).toBeVisible();
  });

  it('ler de novo refaz a leitura dos pares e a da paridade', async () => {
    const user = userEvent.setup();
    const { client, request } = ready();
    renderSection(client);
    await items();

    await user.click(screen.getByRole('button', { name: 'Ler de novo' }));

    await vi.waitFor(() => {
      expect(calls(request, 'modernization.pair.list')).toHaveLength(2);
      expect(calls(request, 'modernization.parity.get')).toHaveLength(2);
    });
  });
});

describe('Paridade · relatório', () => {
  it('conta por estado, por evidência e por menor classe, sem percentual nenhum na tela', async () => {
    const { client } = ready();
    const { container } = renderSection(client);

    const report = within(await screen.findByRole('region', { name: 'Relatório da paridade' }));
    const [total, review, contested, modernOnly] = within(
      report.getByRole('list', { name: 'Resumo da paridade' })
    ).getAllByRole('listitem');
    expect(total).toHaveTextContent('Funcionalidades do legado4');
    expect(review).toHaveTextContent('Necessitam validação humana2');
    expect(contested).toHaveTextContent('Contestadas0');
    expect(modernOnly).toHaveTextContent('Só no moderno1');

    const byState = within(report.getByRole('table', { name: 'Contagem por estado de paridade' }));
    expect(byState.getAllByRole('row')).toHaveLength(10);
    const implemented = within(byState.getByRole('row', { name: /^Implementado/ })).getAllByRole('cell');
    expect(implemented.map((cell) => cell.textContent)).toEqual([
      '2',
      '0',
      '2',
      'Há correspondente no moderno que sustenta a funcionalidade.'
    ]);
    const review2 = within(byState.getByRole('row', { name: /^Necessita validação humana/ })).getAllByRole('cell');
    expect(review2.slice(0, 3).map((cell) => cell.textContent)).toEqual(['2', 'Não se aplica', 'Não se aplica']);

    const byEvidence = within(report.getByRole('table', { name: 'Funcionalidades por classe de evidência' }));
    expect(byEvidence.getByRole('row', { name: /^Contrato/ })).toHaveTextContent('3');
    expect(byEvidence.getByRole('row', { name: /^Texto/ })).toHaveTextContent('1');
    const byClass = within(report.getByRole('table', { name: 'Funcionalidades por menor classe de confiança' }));
    expect(byClass.getByRole('row', { name: /^Inferida/ })).toHaveTextContent('3');
    expect(byClass.getByRole('row', { name: /^Ambígua/ })).toHaveTextContent('1');

    expect(container.textContent).not.toMatch(/\d\s?%/);
    expect(container.textContent).not.toMatch(/migrad[oa]s?:/i);
  });

  it('diz o que não afirma: o sentido de "não implementado" e os estados que esta leitura não tem como dar', async () => {
    const { client } = ready();
    renderSection(client);

    const report = within(await screen.findByRole('region', { name: 'Relatório da paridade' }));
    const limits = within(report.getByRole('list', { name: 'O que este relatório não afirma' }));
    expect(limits.getByText(/"Não implementado" quer dizer que o casamento não achou correspondente/)).toBeVisible();
    expect(limits.getByText(/Nenhum estado sai como validado/)).toBeVisible();
    expect(
      limits.getByText(
        /não tem como dar os estados Comportamento diferente, Dependência não migrada, Regra não identificada/
      )
    ).toBeVisible();

    const byState = within(report.getByRole('table', { name: 'Contagem por estado de paridade' }));
    for (const state of ['Comportamento diferente', 'Dependência não migrada', 'Regra não identificada']) {
      const row = byState.getByRole('row', { name: new RegExp(`^${state}`) });
      expect(row).toHaveTextContent('Não sai nesta leitura: o fato de que depende não foi lido.');
      expect(within(row).getAllByRole('cell')[0]).toHaveTextContent('Sem dado');
    }
  });

  it('quando o motor passa a ler o comportamento, a tela deixa de dizer que nada sai validado', async () => {
    const observed = structuredClone(parityFixture);
    observed.parity.blindSpots = observed.parity.blindSpots.filter((spot) => spot.kind !== 'behavior_not_observed');
    const { client } = ready({ 'modernization.parity.get': [observed] });
    renderSection(client);

    const report = within(await screen.findByRole('region', { name: 'Relatório da paridade' }));
    expect(report.queryByText(/Nenhum estado sai como validado/)).toBeNull();
    expect(
      report.getByText(/não tem como dar os estados Dependência não migrada, Regra não identificada/)
    ).toBeVisible();
  });

  it('os pontos cegos do motor aparecem todos, com o nome da tela, e o corte é dito', async () => {
    const cut = structuredClone(parityFixture);
    cut.parity.cut = { limit: 200, items: 7, modernOnly: 3 };
    const { client } = ready({ 'modernization.parity.get': [cut] });
    renderSection(client);

    const limits = within(await screen.findByRole('region', { name: 'Pontos cegos e cortes' }));
    const spots = within(limits.getByRole('list', { name: 'Pontos cegos desta leitura' })).getAllByRole('listitem');
    expect(spots).toHaveLength(parityFixture.parity.blindSpots.length);
    expect(spots.map((spot) => spot.textContent).join(' ')).not.toMatch(/capacidade/i);
    expect(limits.getByText(/Nenhuma funcionalidade sai como dependência não migrada/)).toBeVisible();
    expect(
      limits.getByText(/^No legado: No projeto legado, 3 chamada\(s\) externa\(s\) não têm caminho/)
    ).toBeVisible();
    expect(limits.getByText(/7 funcionalidades do legado e 3 só do moderno ficaram fora desta leitura/)).toBeVisible();
    expect(
      within(screen.getByRole('region', { name: 'Funcionalidades do legado' })).getByText(
        /Lista cortada em 200: 7 funcionalidades do legado ficaram fora/
      )
    ).toBeVisible();
  });
});

describe('Paridade · funcionalidades do legado', () => {
  it('lista por estado com o qualificador de validação, a evidência que sustenta e a menor classe', async () => {
    const { client } = ready();
    renderSection(client);

    const rows = within(await items())
      .getAllByRole('row')
      .slice(1);
    expect(
      rows.map((row) =>
        within(row)
          .getAllByRole('cell')
          .map((cell) => cell.textContent)
      )
    ).toEqual([
      ['Implementadonão validado', 'Contrato (rota e chamadas externas)', 'Inferida', '/entrar'],
      ['Implementadonão validado', 'Contrato (rota e chamadas externas)', 'Inferida', '/encomendas'],
      ['Necessita validação humana', 'Texto (nome parecido)', 'Ambígua', '/clientes/novo'],
      ['Necessita validação humana', 'Contrato (rota e chamadas externas)', 'Inferida', '/relatorios']
    ]);
    expect(rows.map((row) => within(row).getByRole('rowheader').textContent)).toEqual([
      '/entrarTela',
      '/pedidosTela',
      '/clientesTela',
      '/relatoriosTela'
    ]);
  });

  it('o filtro por estado recorta a lista e "Todas" devolve tudo', async () => {
    const user = userEvent.setup();
    const { client } = ready();
    renderSection(client);
    const table = within(await items());

    await user.click(screen.getByRole('button', { name: 'Necessita validação humana 2' }));
    expect(table.getAllByRole('rowheader').map((cell) => cell.textContent)).toEqual([
      '/clientesTela',
      '/relatoriosTela'
    ]);

    await user.click(screen.getByRole('button', { name: 'Todas 4' }));
    expect(table.getAllByRole('rowheader')).toHaveLength(4);
  });

  it('abrir a linha mostra a evidência a favor e a contrária de cada correspondente, com a classe', async () => {
    const user = userEvent.setup();
    const { client } = ready();
    renderSection(client);

    const detail = await openItem(user, '/pedidos');
    expect(detail.getByText('Um par no moderno sustenta a funcionalidade.')).toBeVisible();
    const counterpart = within(detail.getByRole('group', { name: 'Correspondente /encomendas' }));
    expect(counterpart.getByText('Sustenta')).toBeVisible();
    expect(counterpart.getByText('Casada pelo contrato · menor classe: Inferida')).toBeVisible();
    const favor = within(counterpart.getByRole('list', { name: 'Evidências a favor de /encomendas' }));
    expect(favor.getByText(/O mesmo conjunto de chamadas externas \(3\)/)).toBeVisible();
    expect(favor.getByText('DELETE /api/pedidos/{}')).toBeVisible();
    expect(favor.getByText('1 comparada(s) só pelo caminho: o verbo não foi conferido.')).toBeVisible();
    const against = within(counterpart.getByRole('list', { name: 'Evidências contra /encomendas' }));
    expect(against.getByText(/Rota diferente: \/pedidos no legado e \/encomendas no moderno/)).toBeVisible();
  });

  it('candidato só pelo nome diz o que não foi comparado; sem evidência contrária, diz que nenhuma foi lida', async () => {
    const user = userEvent.setup();
    const { client } = ready();
    renderSection(client);

    const candidate = await openItem(user, '/clientes');
    expect(candidate.getByText('Só há candidatos: nenhum par foi casado pelo contrato.')).toBeVisible();
    const counterpart = within(candidate.getByRole('group', { name: 'Correspondente /clientes/novo' }));
    expect(counterpart.getByText('Em aberto')).toBeVisible();
    expect(counterpart.getByText(/Nome parecido: cliente/)).toBeVisible();
    expect(
      within(counterpart.getByRole('list', { name: 'O que não foi comparado com /clientes/novo' })).getByRole(
        'listitem'
      )
    ).toHaveTextContent('a funcionalidade do moderno não tem chamada externa própria');

    const sustained = await openItem(user, '/entrar');
    expect(sustained.getByText('Nenhuma evidência contrária foi lida.')).toBeVisible();
  });

  it('"não implementado" sem correspondente diz que isso não prova a falta, e as só do moderno ficam listadas', async () => {
    const user = userEvent.setup();
    const missing = structuredClone(parityFixture);
    Object.assign(missing.parity.items[0]!, {
      state: 'not_implemented',
      validation: null,
      reason: 'no_counterpart',
      confidence: null,
      sustainedBy: 'none',
      counterparts: []
    });
    const { client } = ready({ 'modernization.parity.get': [missing] });
    renderSection(client);

    const row = within(await items()).getByRole('row', { name: /^\/entrar/ });
    expect(
      within(row)
        .getAllByRole('cell')
        .map((cell) => cell.textContent)
    ).toEqual(['Não implementado', 'Nenhuma (sem correspondente)', 'Nenhuma', 'Nenhum']);
    const detail = await openItem(user, '/entrar');
    expect(detail.getByText('O casamento não achou correspondente no moderno.')).toBeVisible();
    expect(detail.getByText(/Isso não prova que a funcionalidade falta no moderno/)).toBeVisible();

    await user.click(screen.getByText('Funcionalidades só no moderno (1)'));
    expect(
      within(screen.getByRole('table', { name: 'Funcionalidades só no moderno' })).getByRole('row', {
        name: /^\/ajuda/
      })
    ).toHaveTextContent('Tela');
  });
});

describe('Paridade · declaração da pessoa', () => {
  it('escolher o veredicto não grava: a confirmação diz o que será gravado e que não se edita', async () => {
    const user = userEvent.setup();
    const { client, request } = ready({
      'modernization.parity.get': [parityFixture, parityDeclareFixture],
      'modernization.parity.declare': [parityDeclareFixture]
    });
    renderSection(client);

    const detail = await openItem(user, '/pedidos');
    await user.click(detail.getByRole('button', { name: 'Confirmar o par com /encomendas' }));

    expect(calls(request, 'modernization.parity.declare')).toHaveLength(0);
    const form = within(detail.getByRole('form', { name: 'Confirmar a declaração' }));
    expect(form.getByText('Confirmar o par: /pedidos (legado) corresponde a /encomendas (moderno).')).toBeVisible();
    expect(form.getByText(/não pode ser editada nem apagada/)).toBeVisible();
    expect(form.getByRole('textbox', { name: 'Motivo (opcional)' })).toHaveValue('');

    await user.click(form.getByRole('button', { name: 'Gravar declaração' }));

    expect(request).toHaveBeenCalledWith(
      'modernization.parity.declare',
      {
        pairId: PAIR,
        verdict: 'confirm',
        legacyCapabilityId: PEDIDOS,
        modernCapabilityId: ENCOMENDAS,
        reason: null
      },
      expect.anything()
    );
    expect(await screen.findByText('Declaração pdc-000000000003 gravada.')).toBeVisible();
    expect(screen.queryByRole('form', { name: 'Confirmar a declaração' })).toBeNull();
    expect(calls(request, 'modernization.parity.get')).toHaveLength(2);
  });

  it('cancelar a confirmação não grava nada e devolve as ações', async () => {
    const user = userEvent.setup();
    const { client, request } = ready();
    renderSection(client);

    const detail = await openItem(user, '/pedidos');
    await user.click(detail.getByRole('button', { name: 'Recusar o par com /encomendas' }));
    expect(detail.getByText('Recusar o par: /pedidos (legado) não corresponde a /encomendas (moderno).')).toBeVisible();
    await user.click(detail.getByRole('button', { name: 'Cancelar' }));

    expect(calls(request, 'modernization.parity.declare')).toHaveLength(0);
    expect(detail.queryByRole('form', { name: 'Confirmar a declaração' })).toBeNull();
    expect(detail.getByRole('button', { name: 'Substituído por outra solução' })).toBeEnabled();
  });

  it('"substituído por outra solução" e "não aplicável" exigem o motivo e vão sem funcionalidade do moderno', async () => {
    const user = userEvent.setup();
    const { client, request } = ready({ 'modernization.parity.declare': [parityDeclareFixture] });
    renderSection(client);

    const detail = await openItem(user, '/relatorios');
    await user.click(detail.getByRole('button', { name: 'Substituído por outra solução' }));
    const form = within(detail.getByRole('form', { name: 'Confirmar a declaração' }));
    const save = form.getByRole('button', { name: 'Gravar declaração' });
    expect(form.getByText(/\/relatorios \(legado\) foi substituída por outra solução no destino\./)).toBeVisible();
    expect(save).toBeDisabled();

    await user.type(form.getByRole('textbox', { name: /^Motivo/ }), 'O relatório virou painel no produto novo.');
    await user.click(save);

    expect(calls(request, 'modernization.parity.declare')[0]![1]).toEqual({
      pairId: PAIR,
      verdict: 'replaced',
      legacyCapabilityId: 'capability:entry_point:lib/app_router.dart#ep:page /relatorios',
      modernCapabilityId: null,
      reason: 'O relatório virou painel no produto novo.'
    });

    const other = await openItem(user, '/clientes');
    await user.click(other.getByRole('button', { name: 'Não aplicável ao destino' }));
    expect(other.getByText(/\/clientes \(legado\) não se aplica ao destino\./)).toBeVisible();
    expect(within(other.getByRole('form')).getByRole('button', { name: 'Gravar declaração' })).toBeDisabled();
  });

  it('apontar o correspondente que o casamento não achou confirma o par com a funcionalidade escolhida', async () => {
    const user = userEvent.setup();
    const { client, request } = ready({ 'modernization.parity.declare': [parityDeclareFixture] });
    renderSection(client);

    const detail = await openItem(user, '/pedidos');
    const point = detail.getByRole('button', { name: 'Apontar este correspondente' });
    expect(point).toBeDisabled();
    await choose(user, 'Correspondente de /pedidos no moderno', '/ajuda (Tela)');
    await user.click(point);
    expect(detail.getByText('Confirmar o par: /pedidos (legado) corresponde a /ajuda (moderno).')).toBeVisible();
    await user.click(detail.getByRole('button', { name: 'Gravar declaração' }));

    expect(calls(request, 'modernization.parity.declare')[0]![1]).toMatchObject({
      verdict: 'confirm',
      legacyCapabilityId: PEDIDOS,
      modernCapabilityId: AJUDA
    });
  });

  it('a recusa do motor aparece com o nome da tela e a confirmação continua aberta', async () => {
    const user = userEvent.setup();
    const { client } = ready({
      'modernization.parity.declare': [
        new EngineError('PARITY_DECLARATION_INVALID', 'A capacidade declarada não existe na revisão atual do índice.')
      ]
    });
    renderSection(client);

    const detail = await openItem(user, '/pedidos');
    await user.click(detail.getByRole('button', { name: 'Confirmar o par com /encomendas' }));
    await user.click(detail.getByRole('button', { name: 'Gravar declaração' }));

    expect(await screen.findByText('A funcionalidade declarada não existe na revisão atual do índice.')).toBeVisible();
    expect(detail.getByRole('form', { name: 'Confirmar a declaração' })).toBeVisible();
  });

  it('as declarações gravadas aparecem com autor, data, motivo e situação, inclusive a substituída e a órfã', async () => {
    const withOrphan = structuredClone(parityDeclareFixture);
    withOrphan.parity.declarations = [
      { id: 'pdc-000000000002', effect: 'applied', missing: [] },
      { id: 'pdc-000000000003', effect: 'orphaned', missing: ['legacy'] as never[] }
    ];
    withOrphan.parity.summary.declarations = { received: 2, applied: 1, idle: 0, overridden: 0, orphaned: 1 };
    const { client } = ready({ 'modernization.parity.get': [withOrphan] });
    renderSection(client);

    const region = within(await screen.findByRole('region', { name: 'Declarações' }));
    expect(
      region.getByText(
        'Em vigor nesta leitura: 2. Aplicadas: 1. Sem efeito: 0. Vencidas por outra mais nova: 0. Órfãs: 1.'
      )
    ).toBeVisible();
    const rows = within(region.getByRole('table', { name: 'Declarações de paridade do par' })).getAllByRole('row');
    const cells = rows.slice(1).map((row) =>
      within(row)
        .getAllByRole('cell')
        .map((cell) => cell.textContent)
    );
    expect(rows.slice(1).map((row) => within(row).getByRole('rowheader').textContent)).toEqual([
      'Substituído por outra soluçãopdc-000000000003',
      'Par confirmadopdc-000000000002',
      'Par recusadopdc-000000000001'
    ]);
    expect(cells[0]).toEqual([
      '/relatorios',
      'Não se aplica',
      'O relatório virou painel no produto novo.',
      expect.stringMatching(/^Você, /),
      'Órfã: a funcionalidade do legado não existe mais no índice'
    ]);
    expect(cells[1]!.slice(0, 3)).toEqual(['/pedidos', '/ajuda', 'Sem dado']);
    expect(cells[1]![4]).toBe('Aplicada');
    expect(cells[2]![4]).toBe('Substituída por pdc-000000000002');
  });
});

describe('Paridade · acessibilidade', () => {
  it('não tem violações lendo, abrindo a evidência e confirmando uma declaração', async () => {
    const user = userEvent.setup();
    const { client } = ready();
    const { container } = renderSection(client);
    await items();
    await expectNoA11yViolations(container);

    const detail = await openItem(user, '/pedidos');
    await expectNoA11yViolations(container);

    await user.click(detail.getByRole('button', { name: 'Confirmar o par com /encomendas' }));
    await expectNoA11yViolations(container);
  });

  it('sem par, o formulário de criação não tem violações', async () => {
    const { client } = clientWith({ 'modernization.pair.list': [noPairs] });
    const { container } = renderSection(client);
    await screen.findByRole('form', { name: 'Criar par de modernização' });
    await expectNoA11yViolations(container);
  });
});
