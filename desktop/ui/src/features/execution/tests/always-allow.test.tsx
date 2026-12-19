import permissionRuleAdd from '@contracts/fixtures/permissions/rule-add.json';
import { act, render, renderHook, screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { MemoryRouter } from 'react-router';
import { describe, expect, it } from 'vitest';

import { EngineError, type EngineClient } from '@/shared/api';
import { AppProviders } from '@/shared/components';
import { expectNoA11yViolations } from '@/test/a11y';

import { fromSnapshot } from '../domain/run-timeline';
import { ExecutionPage, type WorkflowSnapshot } from '../execution-page';
import { useApproval } from '../hooks/use-approval';

const action = (extra: Record<string, unknown> = {}) => ({
  id: 'act-decisao-impacto',
  kind: 'file.write',
  summary: 'Registrar a decisão de arquitetura',
  target: '.spock/decisions/ex-0123456789ab-impacto.md',
  ...extra
});

const pausedWith = (actions: unknown[], approvalId = 'apr-0123456789ab'): WorkflowSnapshot => ({
  runId: 'run-1',
  projectId: 'p-aaaaaaaaaaaa',
  kind: 'workflow',
  state: 'awaiting_approval',
  lastSeq: 2,
  events: [
    { seq: 1, type: 'agent.completed', data: { agentId: 'architecture' } },
    { seq: 2, type: 'approval.required', data: { approvalId, executionId: 'ex-0123456789ab', actions } }
  ],
  result: null
});

const finished: WorkflowSnapshot = { ...pausedWith([]), state: 'completed', events: [], result: null };

/** Cada chamada ao motor fica na ordem em que aconteceu; a criação da regra pode falhar. */
function clientFor(first: WorkflowSnapshot, options: { ruleError?: Error; resumeError?: Error } = {}) {
  const calls: { method: string; params: Record<string, unknown> }[] = [];
  let resumed = false;
  const client: EngineClient = {
    async request(method, params, schema) {
      if (method !== 'model.status') calls.push({ method, params });
      if (method === 'run.snapshot') return schema.parse(resumed ? finished : first);
      if (method === 'permission.rule.add') {
        if (options.ruleError) throw options.ruleError;
        return schema.parse(permissionRuleAdd);
      }
      if (method === 'workflow.resume') {
        if (options.resumeError) throw options.resumeError;
        resumed = true;
        return schema.parse({ runId: first.runId });
      }
      throw new Error(method);
    },
    async onEvent() {
      return () => undefined;
    }
  };
  return { client, calls, methods: () => calls.map((call) => call.method) };
}

const renderPage = (client: EngineClient) =>
  render(
    <AppProviders>
      <MemoryRouter>
        <ExecutionPage runId="run-1" client={client} />
      </MemoryRouter>
    </AppProviders>
  );

const RULE = 'Sempre permitir este tipo de ação neste projeto';
const ACTION = /Registrar a decisão de arquitetura/;

describe('Execução · aprovada por regra', () => {
  const grantedRun: WorkflowSnapshot = {
    ...pausedWith([action({ alwaysAllowable: true })]),
    // O motor não publica run.state = awaiting_approval quando a regra aprova: a execução segue como rodando.
    state: 'running',
    lastSeq: 3,
    events: [
      ...pausedWith([]).events.slice(0, 1),
      {
        seq: 3,
        type: 'approval.auto_granted',
        data: {
          approvalId: 'apr-0123456789ab',
          executionId: 'ex-0123456789ab',
          ruleIds: ['rul-0123456789ab'],
          actionIds: ['act-decisao-impacto'],
          at: '2026-12-01T09:00:00.0000000+00:00'
        }
      }
    ]
  };

  it('mostra na linha do tempo qual regra aprovou e não fica esperando a pessoa', async () => {
    const { client, methods } = clientFor(grantedRun);
    const { container } = renderPage(client);

    expect(
      await screen.findByText('Aprovada pela regra "sempre permitir" rul-0123456789ab, sem esperar por você')
    ).toBeInTheDocument();
    expect(
      within(screen.getByRole('list', { name: /^Etapas \(/ }))
        .getByText('Aprovação')
        .closest('li')
    ).toHaveTextContent('Aprovada pela regra "sempre permitir"');
    expect(screen.queryByRole('button', { name: /Aprovar/ })).not.toBeInTheDocument();
    expect(screen.queryByRole('heading', { name: 'Ações propostas' })).not.toBeInTheDocument();
    expect(screen.queryByRole('checkbox')).not.toBeInTheDocument();
    expect(methods()).toEqual(['run.snapshot']);
    await expectNoA11yViolations(container);
  });
});

describe('Execução · sempre permitir', () => {
  it('só oferece a opção quando toda ação da pausa é cobrível por regra, e desligada', async () => {
    const { client } = clientFor(pausedWith([action({ alwaysAllowable: true })]));
    const { container } = renderPage(client);

    const rule = await screen.findByRole('checkbox', { name: RULE });
    expect(rule).not.toBeChecked();
    expect(rule).toBeDisabled();
    expect(screen.getByText(/Marque uma ação para executar para poder ligar esta opção/)).toBeInTheDocument();
    await expectNoA11yViolations(container);
  });

  it('não oferece a opção sem o sinal do motor, nem quando só parte das ações o traz', async () => {
    const without = clientFor(pausedWith([action()]));
    const { unmount } = renderPage(without.client);
    expect(await screen.findByRole('checkbox', { name: ACTION })).toBeInTheDocument();
    expect(screen.queryByRole('checkbox', { name: RULE })).not.toBeInTheDocument();
    unmount();

    const mixed = clientFor(
      pausedWith([action({ alwaysAllowable: true }), action({ id: 'act-outra', summary: 'Outra ação' })])
    );
    renderPage(mixed.client);
    expect(await screen.findByRole('checkbox', { name: 'Outra ação' })).toBeInTheDocument();
    expect(screen.queryByRole('checkbox', { name: RULE })).not.toBeInTheDocument();
  });

  it('com a opção ligada cria a regra com o tipo da ação e só então retoma a execução', async () => {
    const { client, calls, methods } = clientFor(pausedWith([action({ alwaysAllowable: true })]));
    renderPage(client);

    await userEvent.click(await screen.findByRole('checkbox', { name: ACTION }));
    expect(screen.getByRole('checkbox', { name: RULE })).toBeEnabled();
    await userEvent.click(screen.getByRole('checkbox', { name: RULE }));
    await userEvent.click(screen.getByRole('button', { name: 'Aprovar, executar e sempre permitir' }));

    expect(await screen.findByText('Concluído')).toBeInTheDocument();
    // Terminada a análise, a tela também pergunta ao motor se há agente trabalhando na tarefa.
    await waitFor(() =>
      expect(methods()).toEqual([
        'run.snapshot',
        'permission.rule.add',
        'workflow.resume',
        'run.snapshot',
        'taskenv.agent'
      ])
    );
    expect(calls[1]?.params).toEqual({
      projectId: 'p-aaaaaaaaaaaa',
      runId: 'run-1',
      approvalId: 'apr-0123456789ab',
      kind: 'file.write'
    });
    expect(calls[2]?.params).toEqual({
      projectId: 'p-aaaaaaaaaaaa',
      runId: 'run-1',
      approvalId: 'apr-0123456789ab',
      actionIds: ['act-decisao-impacto']
    });
  });

  it('aprovar sem ligar a opção não cria regra nenhuma', async () => {
    const { client, methods } = clientFor(pausedWith([action({ alwaysAllowable: true })]));
    renderPage(client);

    await userEvent.click(await screen.findByRole('checkbox', { name: ACTION }));
    await userEvent.click(screen.getByRole('button', { name: 'Aprovar e executar as ações marcadas' }));

    expect(await screen.findByText('Concluído')).toBeInTheDocument();
    await waitFor(() =>
      expect(methods()).toEqual(['run.snapshot', 'workflow.resume', 'run.snapshot', 'taskenv.agent'])
    );
  });

  it('a opção só vale junto de uma ação marcada: desmarcar a ação apaga a opção e nenhuma regra nasce', async () => {
    const { client, methods } = clientFor(pausedWith([action({ alwaysAllowable: true })]));
    renderPage(client);

    await userEvent.click(await screen.findByRole('checkbox', { name: ACTION }));
    await userEvent.click(screen.getByRole('checkbox', { name: RULE }));
    await userEvent.click(screen.getByRole('checkbox', { name: ACTION }));

    expect(screen.getByRole('checkbox', { name: RULE })).not.toBeChecked();
    expect(screen.getByRole('checkbox', { name: RULE })).toBeDisabled();
    await userEvent.click(screen.getByRole('button', { name: 'Aprovar sem executar ações' }));

    expect(await screen.findByText('Concluído')).toBeInTheDocument();
    expect(methods()).not.toContain('permission.rule.add');
  });

  it('se a regra não for criada mostra o motivo e não retoma a execução, que segue pausada', async () => {
    const { client, methods } = clientFor(pausedWith([action({ alwaysAllowable: true })]), {
      ruleError: new EngineError(
        'PERMISSION_APPROVAL_NOT_PENDING',
        'Não há uma aprovação aberta com este identificador.'
      )
    });
    renderPage(client);

    await userEvent.click(await screen.findByRole('checkbox', { name: ACTION }));
    await userEvent.click(screen.getByRole('checkbox', { name: RULE }));
    await userEvent.click(screen.getByRole('button', { name: 'Aprovar, executar e sempre permitir' }));

    const alert = await screen.findByText(/Não foi possível criar a regra "sempre permitir"/);
    expect(alert).toHaveTextContent('A execução continua pausada');
    expect(alert).toHaveTextContent('Não há uma aprovação aberta com este identificador.');
    expect(methods()).toEqual(['run.snapshot', 'permission.rule.add']);
    expect(screen.getByText('Aguardando aprovação')).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Aprovar, executar e sempre permitir' })).toBeEnabled();
  });

  it('se a regra nasceu e a retomada falhou, avisa que a regra já existe', async () => {
    const { client } = clientFor(pausedWith([action({ alwaysAllowable: true })]), {
      resumeError: new EngineError('RUN_NOT_FOUND', 'A execução não está mais disponível.')
    });
    renderPage(client);

    await userEvent.click(await screen.findByRole('checkbox', { name: ACTION }));
    await userEvent.click(screen.getByRole('checkbox', { name: RULE }));
    await userEvent.click(screen.getByRole('button', { name: 'Aprovar, executar e sempre permitir' }));

    const alert = await screen.findByText(/A execução não está mais disponível/);
    expect(alert).toHaveTextContent('A regra "sempre permitir" já foi criada.');
  });

  it('uma nova pausa começa com a opção desligada, mesmo que a anterior a tenha ligado', () => {
    const noop = () => Promise.resolve();
    const view = (approvalId: string) => fromSnapshot(pausedWith([action({ alwaysAllowable: true })], approvalId));
    const { client } = clientFor(pausedWith([]));
    const { result, rerender } = renderHook(
      ({ current }) => useApproval(client, 'run-1', current, noop, () => undefined),
      { initialProps: { current: view('apr-0123456789ab') } }
    );

    act(() => result.current.toggle('act-decisao-impacto'));
    act(() => result.current.toggleAlwaysAllow());
    expect(result.current.alwaysAllow).toBe(true);

    rerender({ current: view('apr-ffffffffffff') });

    expect(result.current.alwaysAllow).toBe(false);
  });
});
