import previewFixture from '@contracts/fixtures/golden/task-readiness-ticket-preview.json';
import viewFixture from '@contracts/fixtures/golden/task-readiness-view.json';
import { cleanup, render, screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { afterEach, describe, expect, it } from 'vitest';

import type { EngineClient } from '@/shared/api';
import { AppProviders } from '@/shared/components';
import {
  taskReadinessViewSchema,
  type ReadinessSpecState,
  type ReadinessTicketState,
  type TaskReadinessView
} from '@/shared/schema';
import { expectNoA11yViolations } from '@/test/a11y';

import { TaskReadinessPanel } from '../../components/task-readiness-panel';

afterEach(cleanup);

const none: ReadinessTicketState = {
  state: 'none',
  round: 2,
  reason: null,
  at: null,
  available: true,
  unavailable: null
};
const pending: ReadinessSpecState = {
  state: 'pending',
  path: null,
  rounds: 0,
  commit: null,
  reason: 'O ambiente da tarefa ainda não existe. O histórico fica nesta máquina e no ticket.',
  at: null
};

function withRecord(spec: ReadinessSpecState, ticket: ReadinessTicketState): TaskReadinessView {
  return taskReadinessViewSchema.parse({ ...(viewFixture as object), record: { spec, ticket } });
}

type Handler = (params: Record<string, unknown>) => unknown;

function fakeEngine(handlers: Record<string, Handler>) {
  const calls: { method: string; params: Record<string, unknown> }[] = [];
  const client: EngineClient = {
    async request(method, params, schema) {
      calls.push({ method, params });
      const handler = handlers[method];
      if (!handler) throw new Error(`Método sem resposta no dublê: ${method}`);
      return schema.parse(handler(params));
    },
    async onEvent() {
      return () => {};
    }
  };
  return { client, calls };
}

function show(client: EngineClient) {
  return render(
    <AppProviders>
      <TaskReadinessPanel client={client} projectId="p-000000000001" taskKey="APP-7" />
    </AppProviders>
  );
}

describe('registro da prontidão (spec e ticket)', () => {
  it('diz onde a avaliação está guardada: a spec ainda não existe sem ambiente e o ticket ainda não foi avisado', async () => {
    const { client } = fakeEngine({ 'task.readiness.get': () => withRecord(pending, none) });
    show(client);

    const record = await screen.findByRole('region', { name: 'Onde a avaliação fica registrada' });

    expect(within(record).getByText(/Spec da tarefa: O ambiente da tarefa ainda não existe/)).toBeInTheDocument();
    expect(within(record).getByText(/Ticket: ainda não registrado/)).toBeInTheDocument();
    expect(within(record).getByRole('button', { name: 'Registrar no ticket' })).toBeInTheDocument();
  });

  it('diz a ordem de verdade: o ticket é o registro de todos, a spec é a auditoria e a cópia local se refaz', async () => {
    const { client } = fakeEngine({ 'task.readiness.get': () => withRecord(pending, none) });
    show(client);

    const record = await screen.findByRole('region', { name: 'Onde a avaliação fica registrada' });

    expect(within(record).getByText(/O comentário no ticket é o registro que todos veem/)).toBeInTheDocument();
    expect(
      within(record).getByText(/A cópia desta máquina só acelera a leitura e se refaz a partir dos dois/)
    ).toBeInTheDocument();
  });

  it('com a spec gravada diz quantas rodadas e que viaja no pull request', async () => {
    const recorded: ReadinessSpecState = {
      state: 'recorded',
      path: '.spock/tasks/APP-7/prontidao',
      rounds: 3,
      commit: 'a'.repeat(40),
      reason: null,
      at: null
    };
    const { client } = fakeEngine({ 'task.readiness.get': () => withRecord(recorded, none) });
    show(client);

    expect(
      await screen.findByText(/3 rodadas gravadas e commitada na branch \(\.spock\/tasks\/APP-7\/prontidao\)/)
    ).toBeInTheDocument();
    expect(screen.getByText(/Viaja no pull request/)).toBeInTheDocument();
  });

  it('a spec recusada por segredo ou caminho da máquina aparece como aviso com o que fazer', async () => {
    const refused: ReadinessSpecState = {
      state: 'refused',
      path: '.spock/tasks/APP-7/prontidao',
      rounds: 1,
      commit: null,
      reason:
        'Não gravei a rodada 2 na spec: contém um caminho absoluto desta máquina. Remova esse trecho e reavalie a tarefa.',
      at: null
    };
    const { client } = fakeEngine({ 'task.readiness.get': () => withRecord(refused, none) });
    show(client);

    const record = await screen.findByRole('region', { name: 'Onde a avaliação fica registrada' });

    expect(within(record).getAllByText(/Remova esse trecho e reavalie a tarefa/).length).toBeGreaterThan(0);
  });

  it('o comentário só sai depois de ver o texto exato e confirmar: abrir não envia nada', async () => {
    const user = userEvent.setup();
    const registered: ReadinessTicketState = { ...none, state: 'registered', at: '2026-12-20T10:05:00+00:00' };
    const { client, calls } = fakeEngine({
      'task.readiness.get': () => withRecord(pending, none),
      'task.readiness.ticket.preview': () => previewFixture,
      'task.readiness.ticket.register': () => withRecord(pending, registered)
    });
    show(client);

    await user.click(await screen.findByRole('button', { name: 'Registrar no ticket' }));

    const text = await screen.findByLabelText('Texto exato do comentário');
    expect((text as HTMLTextAreaElement).value).toBe((previewFixture as { text: string }).text);
    expect(screen.getByText(/Nada é enviado antes de você confirmar/)).toBeInTheDocument();
    expect(calls.some((call) => call.method === 'task.readiness.ticket.register')).toBe(false);

    await user.click(screen.getByRole('button', { name: 'Enviar comentário ao ticket' }));

    await waitFor(() => expect(calls.some((call) => call.method === 'task.readiness.ticket.register')).toBe(true));
    const sent = calls.find((call) => call.method === 'task.readiness.ticket.register')!;
    expect(sent.params).toMatchObject({
      projectId: 'p-000000000001',
      taskKey: 'APP-7',
      round: (previewFixture as { round: number }).round,
      previewHash: (previewFixture as { hash: string }).hash,
      confirmed: true
    });
    expect(await screen.findByText('Comentário registrado no ticket.')).toBeInTheDocument();
    expect(screen.getByText(/Ticket: rodada 2 registrada em/)).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Registrar no ticket' })).not.toBeInTheDocument();
  });

  it('cancelar a prévia não envia nada e deixa o botão para depois', async () => {
    const user = userEvent.setup();
    const { client, calls } = fakeEngine({
      'task.readiness.get': () => withRecord(pending, none),
      'task.readiness.ticket.preview': () => previewFixture
    });
    show(client);

    await user.click(await screen.findByRole('button', { name: 'Registrar no ticket' }));
    await screen.findByLabelText('Texto exato do comentário');
    await user.click(screen.getByRole('button', { name: 'Cancelar' }));

    expect(calls.some((call) => call.method === 'task.readiness.ticket.register')).toBe(false);
    expect(await screen.findByRole('button', { name: 'Registrar no ticket' })).toBeInTheDocument();
  });

  it('falha do provedor fica dita, sem repetir sozinha, e a pessoa pode conferir e tentar de novo depois', async () => {
    const user = userEvent.setup();
    const failed: ReadinessTicketState = {
      ...none,
      state: 'failed',
      reason:
        'O Jira não respondeu. Confira o ticket: uma escrita cortada pode ter chegado. O Spock não repete sozinho.'
    };
    const { client, calls } = fakeEngine({
      'task.readiness.get': () => withRecord(pending, none),
      'task.readiness.ticket.preview': () => previewFixture,
      'task.readiness.ticket.register': () => withRecord(pending, failed)
    });
    show(client);

    await user.click(await screen.findByRole('button', { name: 'Registrar no ticket' }));
    await screen.findByLabelText('Texto exato do comentário');
    await user.click(screen.getByRole('button', { name: 'Enviar comentário ao ticket' }));

    const alert = await screen.findByRole('alert');
    expect(alert).toHaveTextContent('Confira o ticket');
    expect(calls.filter((call) => call.method === 'task.readiness.ticket.register')).toHaveLength(1);
    expect(screen.queryByRole('button', { name: 'Enviar comentário ao ticket' })).not.toBeInTheDocument();

    await user.click(screen.getByRole('button', { name: 'Cancelar' }));

    expect(await screen.findByRole('button', { name: 'Conferir e registrar de novo no ticket' })).toBeInTheDocument();
    expect(calls.filter((call) => call.method === 'task.readiness.ticket.register')).toHaveLength(1);
  });

  it('rodada já registrada no ticket desabilita o envio e diz por quê', async () => {
    const user = userEvent.setup();
    const { client } = fakeEngine({
      'task.readiness.get': () => withRecord(pending, none),
      'task.readiness.ticket.preview': () => ({ ...(previewFixture as object), alreadyRegistered: true })
    });
    show(client);

    await user.click(await screen.findByRole('button', { name: 'Registrar no ticket' }));

    expect(await screen.findByText(/Esta rodada já está registrada no ticket/)).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Enviar comentário ao ticket' })).toBeDisabled();
  });

  it('sem vínculo de ticket não há botão e a tela diz o motivo', async () => {
    const { client } = fakeEngine({
      'task.readiness.get': () =>
        withRecord(pending, {
          ...none,
          available: false,
          unavailable:
            'Esta tarefa não tem um vínculo de tickets neste projeto: sem ticket, o registro fica só na spec da tarefa.'
        })
    });
    show(client);

    const record = await screen.findByRole('region', { name: 'Onde a avaliação fica registrada' });

    expect(within(record).getByText(/Ticket: Esta tarefa não tem um vínculo de tickets/)).toBeInTheDocument();
    expect(within(record).queryByRole('button')).not.toBeInTheDocument();
  });

  it('um envio que não terminou manda conferir o ticket antes de tentar de novo', async () => {
    const { client } = fakeEngine({
      'task.readiness.get': () =>
        withRecord(pending, {
          ...none,
          state: 'sending',
          reason:
            'O envio começou e não terminou: o comentário pode ter chegado ao ticket. Confira o ticket antes de tentar de novo.'
        })
    });
    show(client);

    const record = await screen.findByRole('region', { name: 'Onde a avaliação fica registrada' });

    expect(within(record).getAllByText(/pode ter chegado ao ticket/).length).toBeGreaterThan(0);
    expect(within(record).getByRole('button', { name: 'Conferir e registrar de novo no ticket' })).toBeInTheDocument();
  });

  it('não tem violação de acessibilidade com o registro na tela', async () => {
    const { client } = fakeEngine({ 'task.readiness.get': () => withRecord(pending, none) });
    const { container } = show(client);
    await screen.findByRole('region', { name: 'Onde a avaliação fica registrada' });

    await expectNoA11yViolations(container);
  });
});
