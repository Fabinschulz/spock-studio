import outcomeFixture from '@contracts/fixtures/golden/repo-cleanup-outcome.json';
import planFixture from '@contracts/fixtures/golden/repo-cleanup-plan.json';
import { cleanup, render, screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { afterEach, describe, expect, it } from 'vitest';

import type { EngineClient } from '@/shared/api';
import { AppProviders } from '@/shared/components';
import { chooseOption } from '@/test/choose-option';
import { expectNoA11yViolations } from '@/test/a11y';

import { EnvironmentCleanupCard } from '../../components/environment-cleanup-card';

type Params = Record<string, unknown>;
type Handler = (params: Params) => unknown;

const SAFE = planFixture.plan.workspaces[0]!;
const KEPT = planFixture.plan.workspacesKept[0]!;

// Responde com o que o motor respondeu de verdade (fixtures geradas pelo motor), não com formatos inventados.
function fakeEngine(handlers: { plan?: Handler; apply?: Handler }) {
  const calls: Params[] = [];
  const client = {
    async request(method: string, params: Params, schema: { parse: (value: unknown) => unknown }) {
      if (method !== 'repo.cleanup') throw new Error(`sem resposta para ${method}`);
      calls.push(params);
      const handler = params.apply ? handlers.apply : handlers.plan;
      if (!handler) throw new Error('sem resposta');
      return schema.parse(handler(params));
    },
    async onEvent() {
      return () => undefined;
    }
  } as unknown as EngineClient;
  return {
    client,
    calls,
    plans: () => calls.filter((params) => !params.apply),
    applies: () => calls.filter((params) => params.apply)
  };
}

function setup(handlers: Parameters<typeof fakeEngine>[0]) {
  const engine = fakeEngine(handlers);
  const view = render(
    <AppProviders>
      <EnvironmentCleanupCard client={engine.client} />
    </AppProviders>
  );
  return { ...engine, view, user: userEvent.setup() };
}

const card = async () => within(await screen.findByTestId('environment-cleanup'));

const emptyPlan = { plan: { ...planFixture.plan, workspaces: [], workspacesKept: [], recent: 2 } };
const secondWorkspace = {
  ...SAFE,
  workspaceId: 'app-3-outra-77ccdd',
  branch: 'spock/app-3-outra',
  idleDays: 35
};
const clone = { cloneId: 'clone-acme-loja', projectId: 'p-000000000000', repository: 'acme/loja', idleDays: 45 };

afterEach(cleanup);

describe('Ambientes de tarefa', () => {
  it('ao abrir só planeja: lista o que pode sair sem marcar nada e não apaga', async () => {
    const { plans, applies } = setup({ plan: () => planFixture });
    const section = await card();

    expect(await section.findByRole('checkbox', { name: 'projeto: spock/app-1-segura' })).not.toBeChecked();
    expect(section.getByText('parado há 20 dias')).toBeInTheDocument();
    expect(section.getByText('1 pode sair')).toBeInTheDocument();
    expect(section.getByText('Nada marcado')).toBeInTheDocument();
    expect(section.getByRole('button', { name: 'Limpar selecionados' })).toBeDisabled();
    expect(plans()).toEqual([{ minIdleDays: 14 }]);
    expect(applies()).toHaveLength(0);
  });

  it('os que ficam aparecem recolhidos, com o motivo dado pelo motor', async () => {
    const { user } = setup({ plan: () => planFixture });
    const section = await card();

    const summary = await section.findByText('Ficam como estão: 1 item');
    expect(section.getByText(KEPT.reasons[0]!)).not.toBeVisible();
    await user.click(summary);

    expect(section.getByText(KEPT.reasons[0]!)).toBeVisible();
    expect(section.getByText(KEPT.branch)).toBeInTheDocument();
    expect(section.queryByRole('checkbox', { name: new RegExp(KEPT.branch) })).not.toBeInTheDocument();
  });

  it('marcar, pedir, ver o que será apagado e confirmar limpa só o escolhido e planeja de novo', async () => {
    let applied = false;
    const { user, plans, applies } = setup({
      plan: () => (applied ? emptyPlan : planFixture),
      apply: () => {
        applied = true;
        return outcomeFixture;
      }
    });
    const section = await card();

    await user.click(await section.findByRole('checkbox', { name: 'projeto: spock/app-1-segura' }));
    expect(section.getByText('1 item marcado')).toBeInTheDocument();
    await user.click(section.getByRole('button', { name: 'Limpar selecionados' }));

    const confirmation = within(section.getByRole('group', { name: 'Confirmar a limpeza dos itens marcados' }));
    expect(confirmation.getByText(/Vai apagar 1 ambiente de tarefa/)).toBeInTheDocument();
    expect(confirmation.getByText(/a pasta de trabalho e a branch local/)).toBeInTheDocument();
    expect(confirmation.getByText(/O trabalho já está no servidor/)).toBeInTheDocument();
    expect(confirmation.getByText(/registro do descarte fica guardado como evidência/)).toBeInTheDocument();
    expect(applies()).toHaveLength(0);

    await user.click(confirmation.getByRole('button', { name: 'Limpar' }));

    expect(await section.findByText('1 item saiu.')).toBeInTheDocument();
    expect(section.getByText('Saiu')).toBeInTheDocument();
    expect(section.getByText('projeto: spock/app-1-segura')).toBeInTheDocument();
    expect(applies()).toEqual([{ apply: true, minIdleDays: 14, workspaces: [SAFE.workspaceId], clones: [] }]);
    await waitFor(() => expect(plans()).toHaveLength(2));
    expect(await section.findByText('Nenhum ambiente abandonado')).toBeInTheDocument();
    expect(section.queryByRole('checkbox')).not.toBeInTheDocument();
  });

  it('cancelar a confirmação não chama o motor e mantém o que estava marcado', async () => {
    const { user, calls, applies } = setup({ plan: () => planFixture });
    const section = await card();
    await user.click(await section.findByRole('checkbox', { name: 'projeto: spock/app-1-segura' }));
    await user.click(section.getByRole('button', { name: 'Limpar selecionados' }));

    await user.click(section.getByRole('button', { name: 'Cancelar' }));

    expect(section.queryByRole('group', { name: 'Confirmar a limpeza dos itens marcados' })).not.toBeInTheDocument();
    expect(section.getByRole('checkbox', { name: 'projeto: spock/app-1-segura' })).toBeChecked();
    expect(applies()).toHaveLength(0);
    expect(calls).toHaveLength(1);
  });

  it('o resultado parcial diz item a item o que saiu e o que ficou, com o motivo do motor', async () => {
    const refusal = 'Este ambiente não está mais entre os abandonados e seguros; nada foi apagado.';
    const plan = { plan: { ...planFixture.plan, workspaces: [SAFE, secondWorkspace] } };
    const { user, applies } = setup({
      plan: () => plan,
      apply: () => ({
        outcome: {
          results: [
            { id: SAFE.workspaceId, kind: 'workspace', removed: true, reason: null },
            { id: secondWorkspace.workspaceId, kind: 'workspace', removed: false, reason: refusal }
          ]
        }
      })
    });
    const section = await card();

    await user.click(await section.findByRole('button', { name: 'Marcar todos' }));
    expect(section.getByText('2 itens marcados')).toBeInTheDocument();
    await user.click(section.getByRole('button', { name: 'Limpar selecionados' }));
    await user.click(section.getByRole('button', { name: 'Limpar' }));

    const rows = within(await section.findByRole('list', { name: 'Resultado da limpeza' })).getAllByRole('listitem');
    expect(rows).toHaveLength(2);
    expect(within(rows[0]!).getByText('Saiu')).toBeInTheDocument();
    expect(within(rows[1]!).getByText('Ficou')).toBeInTheDocument();
    expect(within(rows[1]!).getByText('projeto: spock/app-3-outra')).toBeInTheDocument();
    expect(within(rows[1]!).getByText(refusal)).toBeInTheDocument();
    expect(section.getByText('1 item saiu e 1 ficou. Veja o motivo abaixo.')).toBeInTheDocument();
    expect(applies()[0]).toMatchObject({ workspaces: [SAFE.workspaceId, secondWorkspace.workspaceId] });
  });

  it('ambientes e clones vão em listas separadas, e a confirmação conta os dois', async () => {
    const plan = { plan: { ...planFixture.plan, clones: [clone] } };
    const { user, applies } = setup({ plan: () => plan, apply: () => outcomeFixture });
    const section = await card();

    await user.click(await section.findByRole('checkbox', { name: 'projeto: spock/app-1-segura' }));
    await user.click(section.getByRole('checkbox', { name: 'acme/loja' }));
    await user.click(section.getByRole('button', { name: 'Limpar selecionados' }));

    expect(section.getByText(/Vai apagar 1 ambiente de tarefa/)).toBeInTheDocument();
    expect(section.getByText(/Vai apagar também 1 clone/)).toBeInTheDocument();
    await user.click(section.getByRole('button', { name: 'Limpar' }));
    await waitFor(() => expect(applies()).toHaveLength(1));
    expect(applies()[0]).toMatchObject({ workspaces: [SAFE.workspaceId], clones: [clone.cloneId] });
  });

  it('trocar a idade mínima planeja de novo com o novo valor e desmarca o que não está mais na lista', async () => {
    const { user, plans } = setup({
      plan: (params) => (params.minIdleDays === 30 ? emptyPlan : planFixture)
    });
    const section = await card();
    await user.click(await section.findByRole('checkbox', { name: 'projeto: spock/app-1-segura' }));

    await chooseOption(await section.findByRole('combobox', { name: 'Parados há pelo menos' }), '30 dias');

    expect(await section.findByText('Nenhum ambiente abandonado'));
    expect(plans().map((params) => params.minIdleDays)).toEqual([14, 30]);
    expect(section.getByText('2 ambientes foram mexidos há menos de 14 dias e ficam como estão.')).toBeInTheDocument();
  });

  it('sem nada abandonado diz que não há ambiente abandonado', async () => {
    setup({ plan: () => ({ plan: { ...emptyPlan.plan, recent: 0 } }) });
    const section = await card();

    expect(await section.findByText('Nenhum ambiente abandonado')).toBeInTheDocument();
    expect(section.getByText('Um ambiente aparece aqui quando passa de 14 dias sem mexida.')).toBeInTheDocument();
    expect(section.queryByRole('button', { name: 'Limpar selecionados' })).not.toBeInTheDocument();
  });

  it('erro do motor ao planejar mostra o alerta e deixa tentar de novo', async () => {
    let attempts = 0;
    const { user, plans } = setup({
      plan: () => {
        attempts += 1;
        if (attempts === 1) throw new Error('motor indisponível');
        return planFixture;
      }
    });
    const section = await card();

    expect(await section.findByRole('alert')).toHaveTextContent('Não consegui procurar os ambientes agora.');
    await user.click(section.getByRole('button', { name: 'Tentar de novo' }));

    expect(await section.findByRole('checkbox', { name: 'projeto: spock/app-1-segura' })).toBeInTheDocument();
    expect(section.queryByRole('alert')).not.toBeInTheDocument();
    expect(plans()).toHaveLength(2);
  });

  it('se o motor falha ao limpar, avisa e lê o plano de novo em vez de supor o que saiu', async () => {
    const { user, plans } = setup({
      plan: () => planFixture,
      apply: () => {
        throw new Error('disco ocupado');
      }
    });
    const section = await card();
    await user.click(await section.findByRole('checkbox', { name: 'projeto: spock/app-1-segura' }));
    await user.click(section.getByRole('button', { name: 'Limpar selecionados' }));

    await user.click(section.getByRole('button', { name: 'Limpar' }));

    expect(await section.findByRole('alert')).toHaveTextContent('Não foi possível limpar agora.');
    await waitFor(() => expect(plans()).toHaveLength(2));
    expect(await section.findByRole('checkbox', { name: 'projeto: spock/app-1-segura' })).not.toBeChecked();
  });

  it('não tem violações de acessibilidade, nem com a confirmação aberta', async () => {
    const plan = { plan: { ...planFixture.plan, clones: [clone] } };
    const { user, view } = setup({ plan: () => plan });
    const section = await card();
    await user.click(await section.findByRole('checkbox', { name: 'projeto: spock/app-1-segura' }));
    await expectNoA11yViolations(view.container);

    await user.click(section.getByRole('button', { name: 'Limpar selecionados' }));
    await section.findByRole('group', { name: 'Confirmar a limpeza dos itens marcados' });

    await expectNoA11yViolations(view.container);
  });
});
