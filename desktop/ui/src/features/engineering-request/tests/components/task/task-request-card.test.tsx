import reviewFixture from '@contracts/fixtures/context/review.json';
import { cleanup, render, screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { MemoryRouter } from 'react-router';
import { afterEach, describe, expect, it, vi } from 'vitest';

import { EngineError, type EngineClient } from '@/shared/api';
import { AppProviders } from '@/shared/components';
import { workflowStartParamsSchema, workflowStartResultSchema } from '@/shared/schema';
import { expectNoA11yViolations } from '@/test/a11y';

import { TaskRequestCard } from '../../../components/task/task-request-card';

afterEach(cleanup);

const GOAL = 'Atuar na tarefa ESM0019-130: Corrigir o saldo do estoque';

function clientFor(start: () => unknown = () => ({ runId: 'run-1' })) {
  const calls: { method: string; params: unknown }[] = [];
  const client: EngineClient & { calls: typeof calls } = {
    calls,
    async request(method, params, schema) {
      calls.push({ method, params });
      if (method === 'model.status') return schema.parse({ configured: false, provider: '' });
      if (method === 'context.review') return schema.parse(reviewFixture);
      if (method === 'pipeline.task.open') throw new Error('sem ciclo neste teste');
      if (method === 'workflow.start') {
        workflowStartParamsSchema.parse(params);
        return schema.parse(workflowStartResultSchema.parse(start()));
      }
      throw new Error(method);
    },
    async onEvent() {
      return () => undefined;
    }
  };
  return client;
}

function show(client: EngineClient, draft = { goal: GOAL, taskType: 'Bug' }) {
  const onStarted = vi.fn();
  const onClose = vi.fn();
  const onOpenFullForm = vi.fn();
  const view = render(
    <AppProviders>
      <MemoryRouter>
        <TaskRequestCard
          client={client}
          projectId="p-1"
          draft={draft}
          onStarted={onStarted}
          onClose={onClose}
          onOpenFullForm={onOpenFullForm}
        />
      </MemoryRouter>
    </AppProviders>
  );
  return { ...view, onStarted, onClose, onOpenFullForm };
}

describe('TaskRequestCard', () => {
  it('traz o objetivo da tarefa escrito e não inicia nada sem o clique', async () => {
    const client = clientFor();
    const { container } = show(client);

    expect(await screen.findByRole('textbox', { name: /Objetivo/ })).toHaveValue(GOAL);
    expect(client.calls.some((call) => call.method === 'workflow.start')).toBe(false);
    await expectNoA11yViolations(container);
  });

  it('inicia o pedido com o objetivo da tarefa e avisa quem acompanha, com a chave do ciclo', async () => {
    const client = clientFor();
    const { onStarted } = show(client);

    await userEvent.click(await screen.findByRole('button', { name: 'Iniciar pedido' }));

    await waitFor(() => expect(onStarted).toHaveBeenCalledWith({ runId: 'run-1', cycleKey: 'ESM0019-130' }));
    const start = client.calls.find((call) => call.method === 'workflow.start')!;
    expect(start.params).toMatchObject({ projectId: 'p-1', input: { goal: GOAL, impact: true } });
  });

  it('o objetivo editado é o que vai ao motor', async () => {
    const client = clientFor();
    const { onStarted } = show(client);

    const goal = await screen.findByRole('textbox', { name: /Objetivo/ });
    await userEvent.clear(goal);
    await userEvent.type(goal, 'Só analisar o impacto de ESM0019-130');
    await userEvent.click(screen.getByRole('button', { name: 'Iniciar pedido' }));

    await waitFor(() => expect(onStarted).toHaveBeenCalled());
    expect(client.calls.find((call) => call.method === 'workflow.start')!.params).toMatchObject({
      input: { goal: 'Só analisar o impacto de ESM0019-130' }
    });
  });

  it('o erro do motor aparece, o objetivo fica e nada é dado como iniciado', async () => {
    const client = clientFor(() => {
      throw new EngineError('MODEL_REQUIRED', 'Escolha um modelo antes.');
    });
    const { onStarted } = show(client);

    await userEvent.click(await screen.findByRole('button', { name: 'Iniciar pedido' }));

    expect(await screen.findByText('Escolha um modelo antes.')).toBeInTheDocument();
    expect(screen.getByRole('textbox', { name: /Objetivo/ })).toHaveValue(GOAL);
    expect(onStarted).not.toHaveBeenCalled();
  });

  it('revisa o contexto sem iniciar, e Mais opções leva o objetivo atual ao formulário completo', async () => {
    const client = clientFor();
    const { onOpenFullForm, onClose } = show(client);

    await userEvent.click(await screen.findByRole('button', { name: 'Revisar contexto' }));
    await waitFor(() => expect(client.calls.some((call) => call.method === 'context.review')).toBe(true));
    expect(client.calls.some((call) => call.method === 'workflow.start')).toBe(false);

    await userEvent.click(screen.getByRole('button', { name: 'Mais opções' }));
    expect(onOpenFullForm).toHaveBeenCalledWith(GOAL);
    await userEvent.click(screen.getByRole('button', { name: 'Fechar' }));
    expect(onClose).toHaveBeenCalled();
  });
});
