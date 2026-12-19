import deliveriesList from '@contracts/fixtures/engineering/context-deliveries-list.json';
import { render, screen, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { describe, expect, it } from 'vitest';

import { type EngineClient } from '@/shared/api';
import { AppProviders } from '@/shared/components';
import { expectNoA11yViolations } from '@/test/a11y';

import { ContextDeliveriesSection } from '../../../components/knowledge/context-deliveries-section';

const PROJECT = 'p-000000000001';

function clientFor(deliveries: unknown[] = deliveriesList.deliveries) {
  const calls: { method: string; params: Record<string, unknown> }[] = [];
  const client: EngineClient = {
    async request(method, params, schema) {
      calls.push({ method, params });
      if (method === 'context.deliveries.list') return schema.parse({ deliveries });
      throw new Error(method);
    },
    async onEvent() {
      return () => undefined;
    }
  };
  return { client, calls };
}

const renderSection = (client: EngineClient) =>
  render(
    <AppProviders>
      <ContextDeliveriesSection client={client} projectId={PROJECT} />
    </AppProviders>
  );

const TOOL_ID = /^Entrega ctxd-20261204T120000000Z-00000002$/;

describe('Projeto · contexto entregue', () => {
  it('resume cada entrega numa linha, com a intenção em português e o que ficou de fora', async () => {
    const { client, calls } = clientFor();
    const { container } = renderSection(client);

    const list = await screen.findByRole('list', { name: 'Entregas de contexto' });
    const tool = within(list).getByRole('listitem', { name: TOOL_ID });
    expect(tool).toHaveTextContent('Ferramenta MCP · cursor');
    expect(tool).toHaveTextContent('Desenvolvimento');
    expect(tool).not.toHaveTextContent('development');
    expect(within(tool).getByRole('meter', { name: 'Orçamento de tokens usado' })).toHaveAttribute(
      'aria-valuetext',
      '1840 de 6000 tokens'
    );
    expect(tool).toHaveTextContent('3 de 4 peças usadas');
    expect(tool).toHaveTextContent('1 item fora');
    expect(screen.getByText('Reaproveitado')).toBeInTheDocument();
    // Itens e peças ficam atrás de "Ver detalhes": a linha não vira uma coluna de texto.
    expect(within(tool).queryByText('Referência de outro projeto')).not.toBeInTheDocument();
    expect(calls).toEqual([{ method: 'context.deliveries.list', params: { projectId: PROJECT, limit: 20 } }]);
    await expectNoA11yViolations(container);
  });

  it('ao abrir os detalhes, mostra foco, peças explicadas e a classificação de cada item', async () => {
    const user = userEvent.setup();
    const { client } = clientFor();
    const { container } = renderSection(client);

    const tool = await screen.findByRole('listitem', { name: TOOL_ID });
    const toggle = within(tool).getByRole('button', { name: /^Ver detalhes da entrega/ });
    expect(toggle).toHaveAttribute('aria-expanded', 'false');
    await user.click(toggle);

    expect(within(tool).getByRole('button', { name: /^Ocultar detalhes da entrega/ })).toHaveAttribute(
      'aria-expanded',
      'true'
    );
    expect(tool).toHaveTextContent('foco src/Pedidos');
    expect(tool).toHaveTextContent('Referência de outro projeto');
    expect(tool).toHaveTextContent('Aprovado por você');
    expect(tool).toHaveTextContent('desatualizado');
    expect(tool).toHaveTextContent('como os arquivos se relacionam');
    expect(tool).toHaveTextContent('conhecimento de outros projetos');
    expect(within(tool).getByText(/Identidade: usou/)).toBeInTheDocument();
    expect(within(tool).getByText(/o vocabulário do projeto/)).toBeInTheDocument();
    expect(within(tool).getByText(/1 item ficou de fora: orçamento/)).toBeInTheDocument();
    await expectNoA11yViolations(container);
  });

  it('com mais de dez itens, mostra dez e oferece Ver todas', async () => {
    const user = userEvent.setup();
    const base = deliveriesList.deliveries[1]!;
    const many = Array.from({ length: 12 }, (_, index) => ({ ...base.sources[0]!, ref: `item-${index}` }));
    const { client } = clientFor([{ ...base, sources: many }]);
    renderSection(client);

    const row = await screen.findByRole('listitem', { name: TOOL_ID });
    await user.click(within(row).getByRole('button', { name: /^Ver detalhes/ }));
    const items = within(row).getByRole('list', { name: /^Itens da entrega/ });
    expect(within(items).getAllByRole('listitem')).toHaveLength(10);

    await user.click(within(row).getByRole('button', { name: 'Ver todas (12)' }));
    expect(within(items).getAllByRole('listitem')).toHaveLength(12);
    expect(within(row).queryByRole('button', { name: /Ver todas/ })).not.toBeInTheDocument();
  });

  it('sem omittedItems, ainda mostra a contagem antiga de orçamento', async () => {
    const user = userEvent.setup();
    const { client } = clientFor([
      {
        ...deliveriesList.deliveries[0],
        omitted: 2,
        omittedItems: []
      }
    ]);
    renderSection(client);

    const row = await screen.findByRole('listitem', { name: /^Entrega ctxd-20261204T120000000Z-00000001$/ });
    expect(row).toHaveTextContent('2 itens fora');
    await user.click(within(row).getByRole('button', { name: /^Ver detalhes/ }));
    expect(row).toHaveTextContent(/2 item\(ns\) ficaram de fora pelo orçamento/);
  });

  it('sem entregas, diz que nada foi entregue ainda', async () => {
    const { client } = clientFor([]);
    renderSection(client);

    expect(await screen.findByText(/Nenhum pacote de contexto foi entregue/)).toBeInTheDocument();
  });
});
