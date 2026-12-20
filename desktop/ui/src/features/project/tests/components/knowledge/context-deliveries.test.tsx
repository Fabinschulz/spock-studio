import deliveriesEffect from '@contracts/fixtures/engineering/context-deliveries-effect.json';
import deliveriesEffectBreakdown from '@contracts/fixtures/engineering/context-deliveries-effect-breakdown.json';
import deliveriesList from '@contracts/fixtures/engineering/context-deliveries-list.json';
import { render, screen, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { MemoryRouter, useLocation } from 'react-router';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';

import { type EngineClient } from '@/shared/api';
import { AppProviders } from '@/shared/components';
import { expectNoA11yViolations } from '@/test/a11y';

import { ContextDeliveriesSection } from '../../../components/knowledge/context-deliveries-section';
import { NOW } from '../../support/delivery-data';

const PROJECT = 'p-000000000001';

function clientFor(deliveries: unknown[] = deliveriesList.deliveries, effect: unknown = deliveriesEffect) {
  const calls: { method: string; params: Record<string, unknown> }[] = [];
  const client: EngineClient = {
    async request(method, params, schema) {
      calls.push({ method, params });
      if (method === 'context.deliveries.list') return schema.parse({ deliveries });
      if (method === 'context.deliveries.effect') {
        if (effect instanceof Error) throw effect;
        return schema.parse(effect);
      }
      throw new Error(method);
    },
    async onEvent() {
      return () => undefined;
    }
  };
  return { client, calls };
}

function Where() {
  return <p data-testid="where">{useLocation().pathname}</p>;
}

const renderSection = (client: EngineClient) =>
  render(
    <AppProviders>
      <MemoryRouter>
        <ContextDeliveriesSection client={client} projectId={PROJECT} />
        <Where />
      </MemoryRouter>
    </AppProviders>
  );

// Só o relógio é falso: os esperadores do teste continuam com o tempo real.
beforeEach(() => {
  vi.useFakeTimers({ toFake: ['Date'] });
  vi.setSystemTime(NOW);
});
afterEach(() => vi.useRealTimers());

const row = async (name: RegExp) => screen.findByRole('button', { name });
const CURSOR_ROW = /Cursor · MCP/;
const detail = () => screen.getByRole('complementary', { name: /^Entrega das .* · Cursor · MCP$/ });

describe('Projeto · contexto entregue · lista', () => {
  it('resume cada entrega em uma linha curta, agrupada por dia, com a intenção em português', async () => {
    const { client, calls } = clientFor();
    const { container } = renderSection(client);

    const today = await screen.findByRole('region', { name: 'Entregas de Hoje' });
    const cursor = within(today).getByRole('button', { name: CURSOR_ROW });
    expect(cursor).toHaveTextContent('Desenvolvimento');
    expect(cursor).not.toHaveTextContent('development');
    expect(cursor).toHaveTextContent('1840 de 6000 tokens');
    expect(cursor).toHaveTextContent('3 de 4 peças usadas');
    expect(cursor).toHaveTextContent('1 item fora');
    expect(within(today).getByRole('button', { name: /Fluxo interno/ })).toHaveTextContent('Reaproveitado');
    expect(within(today).getByRole('button', { name: /Claude Code · Hook de sessão/ })).toHaveTextContent(
      'Abertura de sessão'
    );
    // Peças, itens e hashes ficam no painel de detalhe: a linha não vira uma coluna de texto.
    expect(screen.queryByText('Referência de outro projeto')).not.toBeInTheDocument();
    expect(screen.queryByRole('complementary')).not.toBeInTheDocument();
    expect(calls).toEqual([
      { method: 'context.deliveries.list', params: { projectId: PROJECT, limit: 20 } },
      { method: 'context.deliveries.effect', params: { projectId: PROJECT } }
    ]);
    await expectNoA11yViolations(container);
  });

  it('o resumo do topo vem só das entregas lidas', async () => {
    renderSection(clientFor().client);

    const summary = await screen.findByRole('list', { name: 'Resumo das entregas lidas' });
    expect(within(summary).getByText('Entregas').parentElement).toHaveTextContent('3');
    expect(within(summary).getByText('Para quem').parentElement).toHaveTextContent('3 ferramentas');
    expect(within(summary).getByText('Para quem').parentElement).toHaveTextContent(
      'Claude Code 1 · Cursor 1 · Fluxo interno 1'
    );
    expect(within(summary).getByText('Orçamento usado').parentElement).toHaveTextContent('31%');
    expect(within(summary).getByText('Ficou de fora').parentElement).toHaveTextContent('3');
    expect(within(summary).getByText('Ficou de fora').parentElement).toHaveTextContent(
      'Mais frequente: passou do orçamento (3)'
    );
  });

  it('sem entregas, diz que nada foi entregue ainda e mostra a silhueta do que vai aparecer', async () => {
    renderSection(clientFor([]).client);

    expect(await screen.findByText(/Nenhum pacote de contexto foi entregue/)).toBeInTheDocument();
    expect(screen.queryByRole('list', { name: 'Resumo das entregas lidas' })).not.toBeInTheDocument();
    expect(screen.getAllByText('Tokens usados')).toHaveLength(3);
  });
});

describe('Projeto · contexto entregue · detalhe', () => {
  it('abre o painel com as perguntas na ordem: para quem, por quê, o que foi, quais informações, o que ficou de fora', async () => {
    const user = userEvent.setup();
    const { container } = renderSection(clientFor().client);

    await user.click(await row(CURSOR_ROW));

    const panel = detail();
    expect(
      within(panel)
        .getAllByRole('heading', { level: 3 })
        .map((heading) => heading.textContent)
    ).toEqual([
      'Para quem e quando',
      'Por que foi entregue',
      'O que foi entregue',
      'Quais informações foram usadas',
      'O que ficou de fora',
      'Impacto'
    ]);
    expect(within(panel).getByText('Papel').nextSibling).toHaveTextContent('Implementação');
    expect(
      within(panel).getByText(/A ferramenta pediu contexto para desenvolver, com foco na pasta src\/Pedidos\./)
    ).toBeVisible();
    expect(within(panel).getByText('Passou do orçamento (1)')).toBeVisible();
    expect(within(panel).getByText('O Spock ainda não mede quanto esta entrega melhorou o resultado.')).toBeVisible();
    expect(within(panel).getByRole('meter', { name: 'Orçamento de tokens usado' })).toHaveAttribute(
      'aria-valuetext',
      '1840 de 6000 tokens'
    );
    expect(await screen.findByRole('button', { name: CURSOR_ROW })).toHaveAttribute('aria-current', 'true');
    await expectNoA11yViolations(container);
  });

  it('o fluxo da entrega mostra origem, peças com o estado em texto e destino, só com o que o registro tem', async () => {
    const user = userEvent.setup();
    renderSection(clientFor().client);
    await user.click(await row(CURSOR_ROW));

    const flow = within(detail()).getByRole('list', { name: 'Fluxo da entrega' });
    expect(
      within(flow)
        .getAllByRole('heading', { level: 4 })
        .map((heading) => heading.textContent)
    ).toEqual(['Origem', 'O Spock seleciona', 'Destino']);
    // O assunto aparece na origem e, de novo, na explicação da peça Estrutural.
    expect(within(flow).getAllByText('como os arquivos se relacionam')).toHaveLength(2);
    expect(within(flow).getByText('Identidade: usou · 1 item(ns)')).toBeVisible();
    expect(within(flow).getByText('Léxico: vazio · focus sem trechos no índice')).toBeVisible();
    expect(within(flow).getByText('o vocabulário do projeto')).toBeVisible();
    expect(within(flow).getByText('Cursor · MCP')).toBeVisible();
    expect(within(flow).getByText(/Recebeu 4 itens, 1840 de 6000 tokens\./)).toBeVisible();
  });

  it('agrupa as informações por classificação, com a atualidade em texto', async () => {
    const user = userEvent.setup();
    renderSection(clientFor().client);
    await user.click(await row(CURSOR_ROW));

    const approved = within(detail()).getByRole('list', { name: 'Aprovado por você, itens da entrega' });
    expect(approved).toHaveTextContent('kn-000000000001');
    expect(approved).toHaveTextContent('conhecimento aprovado · desatualizado');
    expect(
      within(detail()).getByRole('list', { name: 'Referência de outro projeto, itens da entrega' })
    ).toHaveTextContent('sk-000000000001');
  });

  it('os detalhes técnicos ficam recolhidos e trazem o hash do pacote e o de cada fonte', async () => {
    const user = userEvent.setup();
    renderSection(clientFor().client);
    await user.click(await row(CURSOR_ROW));

    await user.click(within(detail()).getByText('Detalhes técnicos'));

    expect(within(detail()).getByText('Hash do pacote').nextSibling).toHaveTextContent('1ea5e76965567726');
    expect(within(detail()).getByText('Versão do contexto').nextSibling).toHaveTextContent('v-1234abcd');
    expect(within(detail()).getByText('Contagem de tokens').nextSibling).toHaveTextContent('o200k_base');
    expect(within(detail()).getByRole('list', { name: 'Hash de cada fonte' })).toHaveTextContent('468e34654d0a3c4d');
  });

  it('com mais de dez itens, mostra dez e oferece Ver todas', async () => {
    const user = userEvent.setup();
    const base = deliveriesList.deliveries[1]!;
    const many = Array.from({ length: 12 }, (_, index) => ({ ...base.sources[0]!, ref: `item-${index}` }));
    renderSection(clientFor([{ ...base, sources: many }]).client);
    await user.click(await row(CURSOR_ROW));

    const items = within(detail()).getByRole('list', { name: 'Declarado, itens da entrega' });
    expect(within(items).getAllByRole('listitem')).toHaveLength(10);

    await user.click(within(detail()).getByRole('button', { name: 'Ver todas (12)' }));
    expect(within(items).getAllByRole('listitem')).toHaveLength(12);
    expect(within(detail()).queryByRole('button', { name: /Ver todas/ })).not.toBeInTheDocument();
  });

  it('registro antigo, sem a lista dos omitidos, ainda diz a contagem de orçamento; sem fontes nem peças, diz que não traz', async () => {
    const user = userEvent.setup();
    const legacy = { ...deliveriesList.deliveries[1], sources: [], selection: [], omitted: 2, omittedItems: [] };
    renderSection(clientFor([legacy]).client);

    const old = await row(CURSOR_ROW);
    expect(old).toHaveTextContent('2 itens fora');
    expect(old).not.toHaveTextContent('peças usadas');
    await user.click(old);

    expect(within(detail()).getByText('Passou do orçamento (2)')).toBeVisible();
    expect(within(detail()).getByText('Este registro não traz as peças avaliadas.')).toBeVisible();
    expect(within(detail()).getAllByText('Este registro não lista as fontes.')).toHaveLength(2);
  });

  it('a execução relacionada só aparece quando há runId, e leva a ela', async () => {
    const user = userEvent.setup();
    const withRun = { ...deliveriesList.deliveries[1], runId: 'run-77', taskKey: 'PROJ-9' };
    renderSection(clientFor([withRun]).client);
    await user.click(await row(CURSOR_ROW));

    expect(within(detail()).getByText('Tarefa').nextSibling).toHaveTextContent('PROJ-9');
    await user.click(within(detail()).getByRole('button', { name: 'Execução relacionada' }));

    expect(screen.getByTestId('where')).toHaveTextContent('/execucao/run-77');
  });

  it('sem runId o link não existe, nem desabilitado', async () => {
    const user = userEvent.setup();
    renderSection(clientFor().client);
    await user.click(await row(CURSOR_ROW));

    expect(within(detail()).queryByRole('button', { name: 'Execução relacionada' })).not.toBeInTheDocument();
    expect(within(detail()).queryByText('Tarefa')).not.toBeInTheDocument();
  });
});

describe('Projeto · contexto entregue · efeito no resultado', () => {
  const group = (completed: number, failed: number, open = 0) => ({
    runs: completed + failed + open,
    completed,
    completedWithLimitations: 0,
    failed,
    open
  });

  it('com poucas execuções terminadas mostra as contagens e diz que a proporção ainda não aparece', async () => {
    renderSection(clientFor().client);

    const effect = await screen.findByRole('list', { name: 'Resultado das execuções, com e sem contexto entregue' });
    expect(within(effect).getByText('Com contexto entregue').parentElement).toHaveTextContent('1 de 2 terminadas');
    expect(within(effect).getByText('Sem contexto entregue').parentElement).toHaveTextContent('1 de 1 terminada');
    const note = screen.getByText(/Poucas execuções para comparar/);
    expect(note).toHaveTextContent('pelo menos 5 terminadas em cada grupo');
    expect(note).toHaveTextContent('não prova que o contexto causou o resultado');
    expect(screen.queryByText('%', { exact: false, selector: 'dd' })).not.toBeInTheDocument();
  });

  it('com execuções o bastante nos dois grupos mostra a proporção sem falha', async () => {
    renderSection(
      clientFor(deliveriesList.deliveries, {
        ...deliveriesEffect,
        withContext: group(4, 1, 2),
        withoutContext: group(3, 2)
      }).client
    );

    const effect = await screen.findByRole('list', { name: 'Resultado das execuções, com e sem contexto entregue' });
    expect(within(effect).getByText('Com contexto entregue').parentElement).toHaveTextContent('80%');
    expect(within(effect).getByText('Sem contexto entregue').parentElement).toHaveTextContent('60%');
    expect(screen.getByText(/Proporção das execuções terminadas sem falha/)).toBeVisible();
  });

  it('sem execução que tenha recebido contexto diz que não há o que comparar', async () => {
    renderSection(
      clientFor(deliveriesList.deliveries, { ...deliveriesEffect, withContext: group(0, 0), runs: [] }).client
    );

    expect(await screen.findByText(/nenhuma execução do Spock recebeu contexto neste registro ainda/)).toBeVisible();
  });

  it('se o efeito não puder ser lido, a lista de entregas continua inteira', async () => {
    renderSection(clientFor(deliveriesList.deliveries, new Error('falhou')).client);

    expect(await screen.findByText(/Não foi possível ler como terminaram as execuções/)).toBeVisible();
    expect(await row(CURSOR_ROW)).toBeVisible();
  });

  it('o detalhe da entrega diz como a execução relacionada terminou, ou que não há dado', async () => {
    const user = userEvent.setup();
    const finished = { ...deliveriesList.deliveries[1], runId: 'run-000000000002' };
    const missing = { ...deliveriesList.deliveries[0], runId: 'run-ffffffffffff' };
    renderSection(clientFor([finished, missing]).client);

    await user.click(await row(CURSOR_ROW));
    expect(within(detail()).getByText('Resultado da execução').nextSibling).toHaveTextContent('Falhou');

    await user.click(
      within(screen.getByRole('region', { name: 'Entregas de Hoje' })).getByRole('button', { name: /Fluxo interno/ })
    );
    expect(screen.getByRole('complementary').textContent).toContain('Sem dado');
  });
});

describe('Projeto · contexto entregue · efeito por qualidade e tamanho', () => {
  const OPEN = /Separar por qualidade do contexto e por tamanho do impacto/;
  const workflow = () => within(screen.getByRole('region', { name: 'Detalhamento: Pedido de engenharia' }));
  const apply = () => within(screen.getByRole('region', { name: 'Detalhamento: Configuração aplicada' }));
  const openBreakdown = async () => {
    const user = userEvent.setup();
    await user.click(await screen.findByText(OPEN));
  };
  const rowOf = (scope: ReturnType<typeof workflow>, table: string, label: string) =>
    within(scope.getByRole('table', { name: table })).getByRole('row', { name: new RegExp(label) });

  it('fica recolhido e, aberto, diz que é relação observada, sem taxa, nota nem ordem', async () => {
    const { container } = renderSection(clientFor(deliveriesList.deliveries, deliveriesEffectBreakdown).client);
    await openBreakdown();

    expect(screen.getByText(/Relação observada, não causa/)).toBeVisible();
    expect(screen.getByText(/não há taxa, nota nem ordem de melhor ou pior/)).toBeVisible();
    expect(screen.getByText(/Com menos de 5 execuções terminadas num grupo/)).toBeVisible();
    expect(
      screen.getByText(/Lê 8 entregas do registro, que guarda no máximo as últimas 300 por projeto/)
    ).toBeVisible();
    expect(container.querySelector('details')).not.toBeNull();
    const text = screen.getByText(/Relação observada, não causa/).closest('details')!.textContent ?? '';
    expect(text).not.toContain('%');
    expect(text).not.toMatch(/melhor:|pior:|taxa de sucesso/i);
    await expectNoA11yViolations(container);
  });

  it('por qualidade: dois grupos, as contagens do veredito com a fonte dita e quantas terminadas faltam', async () => {
    renderSection(clientFor(deliveriesList.deliveries, deliveriesEffectBreakdown).client);
    await openBreakdown();

    const flow = workflow();
    expect(flow.getByText(/Resultado principal: veredito da avaliação por modelo/)).toBeVisible();
    const degraded = rowOf(flow, 'Por qualidade do contexto entregue', 'Entrega com omissão ou fonte velha');
    expect(degraded).toHaveTextContent('3');
    expect(degraded).toHaveTextContent('3 terminadas: faltam 2');
    expect(degraded).toHaveTextContent('Atingiu o mínimo: 1; Abaixo do mínimo: 1; Sem veredito: 1');
    expect(degraded).toHaveTextContent('2 com ressalvas, 1 com falha');
    const complete = rowOf(flow, 'Por qualidade do contexto entregue', 'Entrega completa e atual');
    expect(complete).toHaveTextContent('2 terminadas: faltam 3');
    expect(
      within(flow.getByRole('table', { name: 'Por qualidade do contexto entregue' })).getByRole('row', {
        name: /^Sem dado/
      })
    ).toBeVisible();
  });

  it('por tamanho do impacto: diz que não é nota de dificuldade, o corte e põe quem não tem grafo em Sem dado', async () => {
    renderSection(clientFor(deliveriesList.deliveries, deliveriesEffectBreakdown).client);
    await openBreakdown();

    const flow = workflow();
    expect(flow.getByText(/Não é uma nota de dificuldade: é o tamanho do impacto/)).toBeVisible();
    expect(flow.getByText(/por isso o corte é 4/)).toBeVisible();
    expect(rowOf(flow, 'Por tamanho do impacto', 'Poucos arquivos \\(1 a 3\\), com contexto')).toHaveTextContent(
      'Atingiu o mínimo: 3'
    );
    expect(rowOf(flow, 'Por tamanho do impacto', 'Muitos arquivos \\(4 ou mais\\), sem contexto')).toHaveTextContent(
      'Sem veredito: 1'
    );
    expect(rowOf(flow, 'Por tamanho do impacto', 'Sem dado, com contexto')).toHaveTextContent('1 com falha');
  });

  it('cruza os dois eixos só entre grupos com dado e mostra as quatro células', async () => {
    renderSection(clientFor(deliveriesList.deliveries, deliveriesEffectBreakdown).client);
    await openBreakdown();

    const table = workflow().getByRole('table', { name: 'Qualidade e tamanho juntos' });
    expect(within(table).getAllByRole('row')).toHaveLength(5);
    expect(
      within(table).getByRole('row', { name: /Entrega com omissão ou fonte velha; Muitos arquivos/ })
    ).toHaveTextContent('2 terminadas: faltam 3');
  });

  it('o estado final do workflow vem com o aviso de que todo concluído termina com ressalvas; o apply não', async () => {
    renderSection(clientFor(deliveriesList.deliveries, deliveriesEffectBreakdown).client);
    await openBreakdown();

    expect(
      workflow().getByText(/Todo workflow concluído termina como "com ressalvas" por desenho do motor/)
    ).toBeVisible();
    expect(apply().queryByText(/por desenho do motor/)).not.toBeInTheDocument();
    expect(apply().getByText(/Resultado principal: veredito da revisão de código/)).toBeVisible();
    expect(rowOf(apply(), 'Por qualidade do contexto entregue', 'Entrega completa e atual')).toHaveTextContent(
      'Aprovada com ressalvas: 1'
    );
    // Só o workflow grava o impacto: em apply tudo cai em Sem dado.
    expect(rowOf(apply(), 'Por tamanho do impacto', 'Sem dado, com contexto')).toHaveTextContent('1 concluída');
  });

  it('motor anterior ao detalhamento: nada além da comparação simples', async () => {
    const older = { ...deliveriesEffectBreakdown, breakdown: undefined };
    renderSection(clientFor(deliveriesList.deliveries, older).client);

    expect(await screen.findByText(/Poucas execuções para comparar/)).toBeVisible();
    expect(screen.queryByText(OPEN)).not.toBeInTheDocument();
  });

  it('sem execução que tenha recebido contexto, não repete zeros', async () => {
    renderSection(
      clientFor(deliveriesList.deliveries, {
        ...deliveriesEffectBreakdown,
        withContext: { runs: 0, completed: 0, completedWithLimitations: 0, failed: 0, open: 0 },
        runs: []
      }).client
    );

    expect(await screen.findByText(/nenhuma execução do Spock recebeu contexto neste registro ainda/)).toBeVisible();
    expect(screen.queryByText(OPEN)).not.toBeInTheDocument();
  });
});

describe('Projeto · contexto entregue · teclado', () => {
  it('↓ e ↑ passam de uma entrega para a vizinha, levando o foco', async () => {
    const user = userEvent.setup();
    renderSection(clientFor().client);
    const internal = await row(/Fluxo interno.*Desenvolvimento/);
    internal.focus();

    await user.keyboard('{ArrowDown}');
    const cursor = screen.getByRole('button', { name: CURSOR_ROW });
    expect(cursor).toHaveFocus();
    expect(cursor).toHaveAttribute('aria-current', 'true');
    expect(detail()).toBeVisible();

    await user.keyboard('{ArrowUp}');
    expect(internal).toHaveFocus();
    expect(internal).toHaveAttribute('aria-current', 'true');
  });

  it('Esc fecha o painel e devolve o foco à linha', async () => {
    const user = userEvent.setup();
    renderSection(clientFor().client);
    const cursor = await row(CURSOR_ROW);
    await user.click(cursor);

    within(detail())
      .getByRole('button', { name: /^Fechar o detalhe/ })
      .focus();
    await user.keyboard('{Escape}');

    expect(screen.queryByRole('complementary')).not.toBeInTheDocument();
    expect(cursor).toHaveFocus();
    expect(cursor).not.toHaveAttribute('aria-current');
  });

  it('o painel anda pela lista com anterior e próximo, e diz onde está', async () => {
    const user = userEvent.setup();
    renderSection(clientFor().client);
    await user.click(await row(CURSOR_ROW));

    const nav = within(detail()).getByRole('navigation', { name: 'Navegar entre os itens' });
    expect(nav).toHaveTextContent('2 de 3');
    await user.click(within(nav).getByRole('button', { name: 'Próximo item' }));

    expect(screen.getByRole('complementary', { name: /Claude Code · Hook de sessão/ })).toBeVisible();
    expect(
      within(screen.getByRole('navigation', { name: 'Navegar entre os itens' })).getByRole('button', {
        name: 'Próximo item'
      })
    ).toBeDisabled();
  });
});

describe('Projeto · contexto entregue · filtros', () => {
  const group = (name: string) => within(screen.getByRole('group', { name }));

  it('filtra por ferramenta, mostra o filtro em vigor e o contador, e desfaz', async () => {
    const user = userEvent.setup();
    renderSection(clientFor().client);
    await row(CURSOR_ROW);
    expect(screen.getByRole('status')).toHaveTextContent('3 entregas');

    await user.click(group('Filtrar entregas por ferramenta').getByRole('button', { name: 'Cursor 1' }));

    expect(screen.getByRole('status')).toHaveTextContent('1 de 3 entregas');
    expect(screen.queryByRole('button', { name: /Fluxo interno.*Desenvolvimento/ })).not.toBeInTheDocument();
    expect(screen.getByRole('button', { name: CURSOR_ROW })).toBeVisible();
    const active = screen.getByRole('list', { name: 'Filtros em vigor' });
    expect(within(active).getByText('Ferramenta: Cursor')).toBeVisible();

    await user.click(within(active).getByRole('button', { name: 'Remover filtro: Ferramenta: Cursor' }));
    expect(screen.getByRole('status')).toHaveTextContent('3 entregas');
    expect(screen.queryByRole('list', { name: 'Filtros em vigor' })).not.toBeInTheDocument();
  });

  it('filtra por intenção e por período, e "Limpar filtros" tira todos', async () => {
    const user = userEvent.setup();
    const old = { ...deliveriesList.deliveries[2], id: 'ctxd-antiga', deliveredAt: '2026-11-01T12:00:00.000Z' };
    renderSection(clientFor([...deliveriesList.deliveries, old]).client);
    await row(CURSOR_ROW);

    await user.click(group('Filtrar entregas por período').getByRole('button', { name: 'Últimas 24 horas 3' }));
    expect(screen.getByRole('status')).toHaveTextContent('3 de 4 entregas');

    await user.click(group('Filtrar entregas por intenção').getByRole('button', { name: 'Abertura de sessão 1' }));
    expect(screen.getByRole('status')).toHaveTextContent('1 de 4 entregas');
    expect(screen.getAllByRole('button', { name: /Claude Code/ })).toHaveLength(2);

    await user.click(screen.getByRole('button', { name: 'Limpar filtros' }));
    expect(screen.getByRole('status')).toHaveTextContent('4 entregas');
  });

  it('sem entrega que case, diz isso; e um filtro que tira a entrega aberta fecha o painel', async () => {
    const user = userEvent.setup();
    renderSection(clientFor().client);
    await user.click(await row(CURSOR_ROW));
    expect(screen.getByRole('complementary')).toBeVisible();

    await user.click(group('Filtrar entregas por intenção').getByRole('button', { name: 'Abertura de sessão 1' }));
    expect(screen.queryByRole('complementary')).not.toBeInTheDocument();

    await user.click(group('Filtrar entregas por ferramenta').getByRole('button', { name: 'Cursor 0' }));
    expect(screen.getByText(/Nenhuma entrega com estes filtros/)).toBeVisible();
    expect(screen.getByRole('status')).toHaveTextContent('0 de 3 entregas');
  });
});
