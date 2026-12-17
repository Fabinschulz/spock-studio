import { act, cleanup, render, screen, within } from '@testing-library/react';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';

import { expectNoA11yViolations } from '@/test/a11y';
import { baseIterations, baseReadiness, baseTask, done, withSteps } from '@/test/cycle-engine';
import type { PipelineSyncItem, PipelineTask } from '@/shared/schema/pipeline';

import { deriveCycle } from '../domain/cycle-stages';
import { ExecutionPanel } from './execution-panel';

const START = Date.parse(baseTask.createdAt);

beforeEach(() => {
  vi.useFakeTimers({ toFake: ['Date', 'setInterval', 'clearInterval'] });
  vi.setSystemTime(START + 12 * 60_000);
});

afterEach(() => {
  cleanup();
  vi.useRealTimers();
});

function show(task: PipelineTask = baseTask, syncItems: PipelineSyncItem[] = []) {
  const stages = deriveCycle({ task, readiness: baseReadiness, iterations: baseIterations, syncItems });
  return render(<ExecutionPanel task={task} stages={stages} syncItems={syncItems} />);
}

describe('ExecutionPanel', () => {
  it('mostra estado, passos concluídos e tempo no ciclo vindos dos registros', async () => {
    const { container } = show();

    const panel = screen.getByRole('region', { name: 'Execução da tarefa' });
    expect(within(panel).getByText('Aguardando')).toBeInTheDocument();
    expect(within(panel).getByRole('meter', { name: 'Passos concluídos do ciclo' })).toHaveAttribute(
      'aria-valuetext',
      '1 de 13 passos concluídos'
    );
    expect(within(panel).getByText('12 min')).toBeInTheDocument();
    expect(within(panel).getByText('12 pendentes')).toBeInTheDocument();
    expect(within(panel).getByRole('status')).toHaveTextContent(/a cargo de spock/i);
    await expectNoA11yViolations(container);
  });

  it('nunca inventa uma previsão: a estimativa é dita indisponível, com o motivo', () => {
    show();
    expect(screen.getByText('Indisponível')).toBeInTheDocument();
    expect(screen.getByText(/não tem histórico de duração/i)).toBeInTheDocument();
    expect(screen.queryByText(/restantes/i)).not.toBeInTheDocument();
    expect(screen.queryByText(/%/)).not.toBeInTheDocument();
  });

  it('o tempo acompanha o relógio sem nova leitura do motor', () => {
    show();
    expect(screen.getByText('12 min')).toBeInTheDocument();

    act(() => {
      vi.setSystemTime(START + 14 * 60_000);
      vi.advanceTimersByTime(30_000);
    });

    expect(screen.getByText('14 min')).toBeInTheDocument();
  });

  it('diz quando o agente tem a vez e ainda não registrou nada, sem dizer que ele trabalha', () => {
    const task = {
      ...done(baseTask, 'context', 'feasibility', 'knowledge', 'impact', 'risk', 'tech_plan', 'workspace'),
      currentStep: 'implementation',
      history: baseTask.history.filter((entry) => entry.actor !== 'agent')
    };
    show(task);

    const actors = screen.getByRole('list', { name: 'Quem trabalha nesta tarefa' });
    const agent = within(actors).getByText('Agente').closest('li')!;
    expect(within(agent).getByText('É a vez')).toBeInTheDocument();
    expect(within(agent).getByText(/ainda não registrou nada/)).toBeInTheDocument();
    expect(screen.getByRole('status')).toHaveTextContent(/a cargo de agente/i);
  });

  it('passo que falhou vira alerta à vista, com o motivo do motor', () => {
    show(withSteps(baseTask, { context: { state: 'failed', stateReason: 'Sem índice do projeto.' } }));

    // O estado geral e a etapa atual dizem a mesma coisa em palavras: a cor nunca é a única pista.
    expect(screen.getAllByText('Falhou').length).toBeGreaterThanOrEqual(1);
    expect(screen.getByText(/Sem índice do projeto\./)).toBeInTheDocument();
  });

  it('leitura que falhou na sincronização aparece, e o estado pede atenção', () => {
    show(baseTask, [
      { source: 'git', stepId: 'workspace', result: 'failed', advanced: false, code: 'GIT_FAIL', detail: 'Sem acesso.' }
    ]);

    expect(screen.getByText('Atenção necessária')).toBeInTheDocument();
    expect(screen.getByText('O Spock não conseguiu ler git')).toBeInTheDocument();
  });

  it('explica de onde vêm os números e o limite do que o Spock enxerga do agente', () => {
    show();
    expect(screen.getByText('Como ler este painel')).toBeInTheDocument();
    expect(screen.getByText(/Ele não vê o agente trabalhando/)).toBeInTheDocument();
    expect(screen.getByText(/declaradas por quem executou, sem conferência/)).toBeInTheDocument();
  });
});
