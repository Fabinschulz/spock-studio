import deliveriesList from '@contracts/fixtures/engineering/context-deliveries-list.json';
import { render, screen, within } from '@testing-library/react';
import { describe, expect, it } from 'vitest';

import { type EngineClient } from '@/shared/api';
import { AppProviders } from '@/shared/components';
import { expectNoA11yViolations } from '@/test/a11y';

import { ContextDeliveriesSection } from './components/context-deliveries-section';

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

describe('Projeto · contexto entregue', () => {
  it('lista cada entrega com canal, foco e a classificação de cada item, e passa no axe', async () => {
    const { client, calls } = clientFor();
    const { container } = renderSection(client);

    const list = await screen.findByRole('list', { name: 'Entregas de contexto' });
    const tool = within(list).getByRole('listitem', { name: /^Entrega ctxd-20261204T120000000Z-00000002$/ });
    expect(tool).toHaveTextContent('Ferramenta MCP · cursor');
    expect(tool).toHaveTextContent('foco src/Pedidos');
    expect(tool).toHaveTextContent('Referência de outro projeto');
    expect(tool).toHaveTextContent('Aprovado por você');
    expect(tool).toHaveTextContent('desatualizado');
    expect(screen.getByText('Reaproveitado')).toBeInTheDocument();
    expect(within(tool).getByText(/Identidade: usou/)).toBeInTheDocument();
    expect(within(tool).getByText(/1 de fora: orçamento/)).toBeInTheDocument();
    expect(calls).toEqual([{ method: 'context.deliveries.list', params: { projectId: PROJECT, limit: 20 } }]);
    await expectNoA11yViolations(container);
  });

  it('sem omittedItems, ainda mostra a contagem antiga de orçamento', async () => {
    const { client } = clientFor([
      {
        ...deliveriesList.deliveries[0],
        omitted: 2,
        omittedItems: []
      }
    ]);
    renderSection(client);

    const row = await screen.findByRole('listitem', { name: /^Entrega ctxd-20261204T120000000Z-00000001$/ });
    expect(row).toHaveTextContent(/2 item\(ns\) ficaram de fora pelo orçamento/);
  });

  it('sem entregas, diz que nada foi entregue ainda', async () => {
    const { client } = clientFor([]);
    renderSection(client);

    expect(await screen.findByText(/Nenhum pacote de contexto foi entregue/)).toBeInTheDocument();
  });
});
