import listFixture from '@contracts/fixtures/golden/pipeline-task-list.json';
import planFixture from '@contracts/fixtures/golden/planning-approve.json';
import { cleanup, render, screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { MemoryRouter, Route, Routes } from 'react-router';
import { afterEach, describe, expect, it } from 'vitest';

import { EngineError } from '@/shared/api';
import { expectNoA11yViolations } from '@/test/a11y';
import { baseReadiness, baseTask, done, fakeCycleEngine, withSteps } from '@/test/cycle-engine';

import { STAGE_ORDER } from '../../domain/cycle-stages';
import { STAGE_STATE_LABEL, STAGE_TITLE } from '../../domain/labels';
import { OVERVIEW_LIMIT } from '../../hooks/use-cycle-overview';
import { CycleOverview } from '../../components/cycle-overview';

afterEach(cleanup);

const PROJECT = 'p-000000000001';

const summaryOf = (key: string, taskId: string) => ({ ...listFixture.tasks[0]!, key, taskId });
const taskOf = (key: string, taskId: string, patch = baseTask) => ({ ...patch, key, keys: [key], taskId });

/** O motor com várias tarefas: cada `taskId` devolve o seu retrato. */
function engineWith(tasks: ReturnType<typeof taskOf>[], extra: Parameters<typeof fakeCycleEngine>[0] = {}) {
  return fakeCycleEngine({
    ...extra,
    handlers: {
      'pipeline.task.list': () => ({ tasks: tasks.map((task) => summaryOf(task.key, task.taskId)) }),
      'pipeline.task.get': (params) => {
        const task = tasks.find((candidate) => candidate.taskId === params.taskId);
        if (!task) throw new EngineError('TASK_NOT_FOUND', 'Tarefa não encontrada.');
        return { task, readiness: baseReadiness };
      },
      'pipeline.decision.get': (params) => ({
        iterations: {
          taskId: params.taskId,
          iteration: 1,
          maxIterations: 3,
          exhausted: false,
          decisions: [],
          outsideSpock: []
        }
      }),
      ...extra.handlers
    }
  });
}

function show(engine: ReturnType<typeof fakeCycleEngine>) {
  return render(
    <MemoryRouter initialEntries={['/ciclo']}>
      <Routes>
        <Route
          path="/ciclo"
          element={<CycleOverview client={engine.client} projectId={PROJECT} projectName="loja" />}
        />
        <Route path="/ciclo/:key" element={<p>detalhe aberto</p>} />
      </Routes>
    </MemoryRouter>
  );
}

const row = (key: string) => screen.getByRole('row', { name: new RegExp(`^${key}`) });

describe('CycleOverview', () => {
  it('mostra o carregamento e depois uma linha por tarefa, com as sete etapas como colunas', async () => {
    const engine = engineWith([taskOf('ABC-1', 't-1'), taskOf('ABC-2', 't-2', done(baseTask, 'context'))]);
    show(engine);

    expect(screen.getByText('Lendo as tarefas do ciclo…')).toBeInTheDocument();
    const table = await screen.findByRole('table');
    const headers = within(table)
      .getAllByRole('columnheader')
      .map((header) => header.textContent);
    expect(headers).toEqual([
      'Tarefa',
      'Etapa atual',
      ...STAGE_ORDER.map((id) => STAGE_TITLE[id]),
      'Plano e bloqueios'
    ]);
    expect(within(table).getAllByRole('row')).toHaveLength(3);
  });

  it('ensina o caminho em Como funciona e o resumo em Como ler, sem inventar saude', async () => {
    show(engineWith([taskOf('ABC-1', 't-1')]));
    await screen.findByRole('table');

    expect(screen.getByText('Como funciona')).toBeInTheDocument();
    expect(screen.getByRole('list', { name: 'Resumo do ciclo' })).toBeInTheDocument();
    expect(screen.getByText('Como ler este resumo')).toBeInTheDocument();
    await userEvent.click(screen.getByText('Como ler este resumo'));
    expect(screen.getByText(/Nao e uma nota de saude do portfolio/)).toBeInTheDocument();
  });

  it('cada linha diz o estado de cada etapa em texto e qual é a etapa atual', async () => {
    show(engineWith([taskOf('ABC-1', 't-1')]));
    await screen.findByRole('table');

    const cells = within(row('ABC-1')).getAllByRole('cell');
    expect(cells[0]).toHaveTextContent('Planejamento');
    expect(cells.slice(1, 8).map((cell) => cell.textContent)).toEqual([
      STAGE_STATE_LABEL.done,
      STAGE_STATE_LABEL.pending,
      STAGE_STATE_LABEL.pending,
      STAGE_STATE_LABEL.pending,
      STAGE_STATE_LABEL.pending,
      STAGE_STATE_LABEL.pending,
      STAGE_STATE_LABEL.pending
    ]);
  });

  it('a chave da tarefa leva ao detalhe dela', async () => {
    show(engineWith([taskOf('ABC-1', 't-1')]));
    await userEvent.click(await screen.findByRole('link', { name: 'ABC-1' }));

    expect(screen.getByText('detalhe aberto')).toBeInTheDocument();
  });

  it('lê a visão geral só por leitura: nada sincroniza nem roda em paralelo', async () => {
    const engine = engineWith([taskOf('ABC-1', 't-1'), taskOf('ABC-2', 't-2')]);
    show(engine);
    await screen.findByRole('table');

    const methods = new Set(engine.methods());
    expect(methods.has('pipeline.task.sync')).toBe(false);
    expect([...methods].sort()).toEqual(['pipeline.decision.get', 'pipeline.task.get', 'pipeline.task.list']);
  });

  it('sem plano, a coluna diz que não há plano de várias tarefas', async () => {
    show(engineWith([taskOf('ABC-1', 't-1')]));
    await screen.findByRole('table');

    expect(within(row('ABC-1')).getByText('Sem plano de várias tarefas.')).toBeInTheDocument();
  });

  it('com plano aprovado, mostra a classe e as dependências do plano', async () => {
    const plan = planFixture.plan;
    const linked = taskOf('ABC-1', 't-1', {
      ...baseTask,
      plan: { planId: plan.planId, version: plan.version, contentHash: plan.contentHash, status: 'approved' }
    } as typeof baseTask);
    const engine = engineWith([linked], { handlers: { 'planning.get': () => planFixture } });
    show(engine);
    await screen.findByRole('table');

    expect(engine.methods()).toContain('planning.get');
    expect(within(row('ABC-1')).getByText(/^Plano v2: /)).toBeInTheDocument();
  });

  it('etapa bloqueada aparece na coluna de bloqueios, com o motivo', async () => {
    const blocked = withSteps(baseTask, { workspace: { state: 'blocked', stateReason: 'Sem permissão.' } });
    show(engineWith([taskOf('ABC-1', 't-1', blocked)]));
    await screen.findByRole('table');

    expect(within(row('ABC-1')).getByText(/Engenharia: bloqueada\./)).toBeInTheDocument();
  });

  it('a tarefa que não deu para ler diz que o estado é desconhecido, sem inventar etapas', async () => {
    const engine = engineWith([taskOf('ABC-1', 't-1'), taskOf('ABC-2', 't-2')], {
      handlers: {
        'pipeline.task.get': (params) => {
          if (params.taskId === 't-2') throw new Error('falhou');
          return { task: taskOf('ABC-1', 't-1'), readiness: baseReadiness };
        }
      }
    });
    show(engine);
    await screen.findByRole('table');

    expect(within(row('ABC-2')).getByText(/o estado das etapas é desconhecido/)).toBeInTheDocument();
    expect(within(row('ABC-2')).queryByText(STAGE_STATE_LABEL.done)).not.toBeInTheDocument();
    expect(screen.getByText(/1 tarefa não pôde ser lida/)).toBeInTheDocument();
    expect(within(row('ABC-1')).getByText(STAGE_STATE_LABEL.done)).toBeInTheDocument();
  });

  it('sem tarefas, diz como uma tarefa entra no ciclo', async () => {
    show(engineWith([]));

    expect(await screen.findByText(/Uma tarefa entra quando o pedido é aberto a partir dela/)).toBeInTheDocument();
    expect(screen.queryByRole('table')).not.toBeInTheDocument();
  });

  it('falha ao listar vira erro com nova tentativa', async () => {
    let fail = true;
    const engine = engineWith([taskOf('ABC-1', 't-1')], {
      handlers: {
        'pipeline.task.list': () => {
          if (fail) throw new Error('falhou');
          return { tasks: [summaryOf('ABC-1', 't-1')] };
        }
      }
    });
    show(engine);

    expect(await screen.findByText('Não consegui ler as tarefas do ciclo agora.')).toBeInTheDocument();
    fail = false;
    await userEvent.click(screen.getByRole('button', { name: /tentar de novo/i }));
    await screen.findByRole('table');
  });

  it('acima do limite, lê só as primeiras e diz quantas ficaram de fora', async () => {
    const many = Array.from({ length: OVERVIEW_LIMIT + 5 }, (_, index) => taskOf(`ABC-${index + 1}`, `t-${index + 1}`));
    const engine = engineWith(many);
    show(engine);
    await screen.findByRole('table');

    expect(screen.getByText(`Mostrando ${OVERVIEW_LIMIT} de ${OVERVIEW_LIMIT + 5} tarefas.`)).toBeInTheDocument();
    expect(engine.methods().filter((method) => method === 'pipeline.task.get')).toHaveLength(OVERVIEW_LIMIT);
  });

  it('Atualizar lê de novo', async () => {
    const engine = engineWith([taskOf('ABC-1', 't-1')]);
    show(engine);
    await screen.findByRole('table');

    await userEvent.click(screen.getByRole('button', { name: 'Atualizar' }));
    await waitFor(() => expect(engine.methods().filter((method) => method === 'pipeline.task.list')).toHaveLength(2));
  });

  it('tabela com legenda, cabeçalhos de coluna e de linha e sem violações de acessibilidade', async () => {
    show(engineWith([taskOf('ABC-1', 't-1'), taskOf('ABC-2', 't-2')]));
    await screen.findByRole('table');

    expect(screen.getByRole('table', { name: 'Estado de cada etapa, por tarefa' })).toBeInTheDocument();
    expect(within(row('ABC-1')).getByRole('rowheader')).toHaveTextContent('ABC-1');
    expect(screen.getByRole('region', { name: 'Tarefas do ciclo' })).toBeInTheDocument();
    await expectNoA11yViolations();
  });
});
