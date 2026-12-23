import destinationFixture from '@contracts/fixtures/engineering/modernization-destination.json';
import destinationRecord from '@contracts/fixtures/engineering/modernization-destination-record.json';
import { render, screen, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { describe, expect, it, vi } from 'vitest';

import type { EngineClient } from '@/shared/api';
import { AppProviders } from '@/shared/components';
import { expectNoA11yViolations } from '@/test/a11y';

import { DestinationPanel } from '../../../components/modernization/modernization-destination';

const none = {
  destination: { ...destinationFixture.destination, current: null, previous: [], previousTotal: 0 }
};

/** Cada método tem a própria fila de respostas; a última se repete. */
function clientWith(reads: unknown[], record: unknown = destinationRecord) {
  const queues: Record<string, unknown[]> = {
    'modernization.destination.get': [...reads],
    'modernization.destination.record': [record]
  };
  const request = vi.fn(async (method: string, _params: unknown, schema: { parse(value: unknown): unknown }) => {
    const queue = queues[method];
    if (!queue) throw new Error(`método inesperado: ${method}`);
    const next = queue.length > 1 ? queue.shift() : queue[0];
    if (next instanceof Error) throw next;
    return schema.parse(next);
  });
  return { client: { request, onEvent: vi.fn() } as unknown as EngineClient, request };
}

const renderPanel = (client: EngineClient) =>
  render(
    <AppProviders>
      <DestinationPanel client={client} projectId="p-000000000001" />
    </AppProviders>
  );

async function choose(user: ReturnType<typeof userEvent.setup>, field: string, option: RegExp | string) {
  await user.click(screen.getByRole('combobox', { name: field }));
  await user.click(within(await screen.findByRole('listbox')).getByRole('option', { name: option }));
}

describe('Plano de modernização · decisão do destino', () => {
  it('sem decisão, diz que o destino é "Sem dado" e que a versão mais recente não é presumida', async () => {
    const { client } = clientWith([none]);
    renderPanel(client);

    expect(await screen.findByText(/Nenhuma decisão do destino registrada/)).toHaveTextContent(
      'o destino desta modernização é Sem dado. A versão mais recente não é presumida'
    );
    expect(screen.getByRole('button', { name: 'Registrar a decisão do destino' })).toBeEnabled();
    expect(screen.queryByText(/Decisões anteriores/)).toBeNull();
  });

  it('mostra a decisão que vale com o suporte em texto e "Sem dado" onde o catálogo não sabe', async () => {
    const { client } = clientWith([destinationFixture]);
    renderPanel(client);

    const panel = within(await screen.findByRole('region', { name: 'Decisão do destino' }));
    expect(await panel.findByText('Vigente')).toBeVisible();
    expect(panel.getByText('Justificativa: O Node 24 sai do suporte ativo antes do fim da migração.')).toBeVisible();
    // A data fica num <time>, então a linha é lida pelo texto do parágrafo inteiro.
    expect(
      panel.getByText(
        (_, element) =>
          element?.tagName === 'P' &&
          /^dec-000000000002 · registrada .+ · substitui dec-000000000001$/.test(element.textContent ?? '')
      )
    ).toBeVisible();

    const table = within(panel.getAllByRole('table', { name: 'Versões candidatas do destino' })[0]!);
    const node = within(table.getByRole('row', { name: /^Node\.js/ }));
    expect(node.getByText('LTS')).toBeVisible();
    expect(node.getByText('Suporte ativo')).toBeVisible();
    expect(node.getByText('30/04/2029')).toBeVisible();
    const flutter = within(table.getByRole('row', { name: /^Flutter/ }));
    expect(flutter.getByText('Sem dado (tecnologia fora do catálogo)')).toBeVisible();
    expect(flutter.getAllByText('Sem dado')).toHaveLength(3);
    expect(panel.getAllByText('Lido em 19/11/2026, sem consulta à rede.').length).toBeGreaterThan(0);
  });

  it('as substituídas ficam no histórico, marcadas com quem as substituiu', async () => {
    const user = userEvent.setup();
    const { client } = clientWith([destinationFixture]);
    renderPanel(client);

    await user.click(await screen.findByText('Decisões anteriores (1)'));

    expect(screen.getByText('Substituída por dec-000000000002')).toBeVisible();
    expect(screen.getByText('Justificativa: O backend já roda em Node 24 e a equipe conhece o Next.js.')).toBeVisible();
    expect(screen.getByText('Angular 22: Ninguém da equipe conhece.')).toBeVisible();
    expect(screen.getByText('Loja Web (p-000000000002)')).toBeVisible();
  });

  it('sem justificativa o registro não sai; com ela, o pedido leva só a escolha e o motor devolve a decisão', async () => {
    const user = userEvent.setup();
    const { client, request } = clientWith([none, destinationFixture]);
    renderPanel(client);

    await user.click(await screen.findByRole('button', { name: 'Registrar a decisão do destino' }));
    const form = within(screen.getByRole('form', { name: 'Registrar a decisão do destino' }));
    const submit = form.getByRole('button', { name: 'Registrar decisão' });
    expect(submit).toBeDisabled();

    await choose(user, 'Tecnologia 1', 'Node.js');
    await choose(
      user,
      'Linha candidata 1',
      /^26 · LTS · Suporte ativo · fim do suporte: 30\/04\/2029 · recomendada hoje$/
    );
    expect(submit).toBeDisabled();
    expect(
      within(form.getByRole('list', { name: 'O que falta para registrar' })).getAllByRole('listitem')
    ).toHaveLength(1);

    await user.type(form.getByRole('textbox', { name: /Justificativa/ }), 'LTS com suporte até 2029.');
    await user.type(form.getByRole('textbox', { name: 'Banco' }), 'PostgreSQL 16');
    await user.click(form.getByRole('button', { name: 'Adicionar alternativa descartada' }));
    await user.type(form.getByRole('textbox', { name: 'Alternativa descartada 1' }), 'Node.js 27');
    expect(submit).toBeDisabled();
    await user.type(
      form.getByRole('textbox', { name: 'Motivo de descartar a alternativa 1' }),
      'Ainda não foi lançada.'
    );
    await choose(user, 'Projeto de destino', 'Loja Web');
    await user.click(submit);

    expect(await screen.findByText(/Decisão do destino registrada como dec-000000000002\./)).toBeVisible();
    expect(request).toHaveBeenCalledWith(
      'modernization.destination.record',
      {
        projectId: 'p-000000000001',
        versions: [{ technology: 'node', version: '26' }],
        rationale: 'LTS com suporte até 2029.',
        constraints: { database: 'PostgreSQL 16', hosting: null, pipeline: null },
        discarded: [{ option: 'Node.js 27', reason: 'Ainda não foi lançada.' }],
        destinationProjectId: 'p-000000000002'
      },
      expect.anything()
    );
    expect(await screen.findByText('Vigente')).toBeVisible();
    expect(screen.queryByRole('form', { name: 'Registrar a decisão do destino' })).toBeNull();
  });

  it('tecnologia fora do catálogo é escrita à mão, e a nova decisão avisa que substitui a atual', async () => {
    const user = userEvent.setup();
    const { client, request } = clientWith([destinationFixture]);
    renderPanel(client);

    await user.click(await screen.findByRole('button', { name: 'Registrar nova decisão (substitui a atual)' }));
    const form = within(screen.getByRole('form', { name: 'Registrar a decisão do destino' }));
    expect(
      form.getByText(
        'Registrar cria uma decisão nova que substitui dec-000000000002. A anterior não é editada nem apagada.'
      )
    ).toBeVisible();

    await choose(user, 'Tecnologia 1', 'Outra, fora do catálogo');
    await user.type(form.getByRole('textbox', { name: 'Nome da tecnologia 1' }), 'Flutter');
    await user.type(form.getByRole('textbox', { name: 'Versão candidata 1' }), '3.35');
    await user.type(form.getByRole('textbox', { name: /Justificativa/ }), 'O aplicativo já é Flutter.');
    await user.click(form.getByRole('button', { name: 'Registrar decisão' }));

    expect(await screen.findByText(/A anterior \(dec-000000000002\) continua no histórico/)).toBeVisible();
    expect(request.mock.calls.find(([method]) => method === 'modernization.destination.record')?.[1]).toMatchObject({
      versions: [{ technology: 'Flutter', version: '3.35' }],
      destinationProjectId: null
    });
  });

  it('a recusa do motor aparece e o formulário fica aberto para corrigir', async () => {
    const user = userEvent.setup();
    const { client } = clientWith([none], new Error('O projeto de destino não está autorizado.'));
    renderPanel(client);

    await user.click(await screen.findByRole('button', { name: 'Registrar a decisão do destino' }));
    await choose(user, 'Tecnologia 1', 'Node.js');
    await choose(user, 'Linha candidata 1', /^24 /);
    await user.type(screen.getByRole('textbox', { name: /Justificativa/ }), 'O backend já roda nesta linha.');
    await user.click(screen.getByRole('button', { name: 'Registrar decisão' }));

    expect(
      await screen.findByText(/O projeto de destino não está autorizado|Não foi possível registrar/)
    ).toBeVisible();
    expect(screen.getByRole('form', { name: 'Registrar a decisão do destino' })).toBeVisible();
  });

  it('não tem violações de acessibilidade, lendo e registrando', async () => {
    const user = userEvent.setup();
    const { client } = clientWith([destinationFixture]);
    const { container } = renderPanel(client);
    await screen.findByText('Vigente');
    await expectNoA11yViolations(container);

    await user.click(screen.getByRole('button', { name: 'Registrar nova decisão (substitui a atual)' }));
    await expectNoA11yViolations(container);
  });
});
