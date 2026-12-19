import { act, cleanup, render, screen, within } from '@testing-library/react';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';

import { expectNoA11yViolations } from '@/test/a11y';
import { mockMotionPreference, resetMotionAfterEach } from '@/test/motion';
import { baseIterations, baseReadiness, baseTask, done, withSteps } from '@/test/cycle-engine';
import type { PipelineSyncItem, PipelineTask } from '@/shared/schema/pipeline';

import { deriveCycle } from '../../../domain/cycle-stages';
import { ExecutionPanel } from '../../../components/detail/execution-panel';

const START = Date.parse(baseTask.createdAt);

resetMotionAfterEach();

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
    expect(within(panel).getByRole('meter', { name: 'Passos obrigatórios concluídos do ciclo' })).toHaveAttribute(
      'aria-valuetext',
      '1 de 9 passos obrigatórios concluídos'
    );
    expect(within(panel).getByText('12 min')).toBeInTheDocument();
    expect(within(panel).getByText('8 pendentes')).toBeInTheDocument();
    expect(within(panel).getByRole('status')).toHaveTextContent(/vez do spock/i);
    await expectNoA11yViolations(container);
  });

  it('passo do Spock parado com o motivo da leitura vira aviso, e o cabeçalho não promete que o Spock age', async () => {
    const reading: PipelineSyncItem = {
      source: 'engine',
      stepId: 'context',
      result: 'pending',
      advanced: false,
      code: null,
      detail: 'Precisa de um modelo de IA que esta máquina não tem.'
    };
    const { container } = show(baseTask, [reading]);

    const panel = screen.getByRole('region', { name: 'Execução da tarefa' });
    expect(within(panel).getByRole('status')).toHaveTextContent(/só observa este passo/i);
    expect(within(panel).getByRole('status')).not.toHaveTextContent(/vez do spock/i);
    expect(within(panel).getByText(/Esperando um registro:/)).toBeInTheDocument();
    expect(within(panel).getByText(/modelo de IA que esta máquina não tem/)).toBeInTheDocument();
    await expectNoA11yViolations(container);
  });

  it('o último sinal vem de quem trabalha, não da releitura do Spock', () => {
    show();
    expect(screen.getByText('Último sinal de quem trabalha')).toBeInTheDocument();
    expect(screen.queryByText('Última atividade')).not.toBeInTheDocument();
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
    expect(screen.getByRole('status')).toHaveTextContent(/vez do agente/i);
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

describe('ExecutionPanel · movimento', () => {
  function panelOf(task: PipelineTask, syncItems: PipelineSyncItem[] = []) {
    const stages = deriveCycle({ task, readiness: baseReadiness, iterations: baseIterations, syncItems });
    return <ExecutionPanel task={task} stages={stages} syncItems={syncItems} />;
  }

  const failed = withSteps(baseTask, { context: { state: 'failed', stateReason: 'Sem índice do projeto.' } });
  const advanced: PipelineTask = {
    ...done(baseTask, 'context', 'feasibility', 'knowledge', 'impact', 'risk', 'tech_plan', 'workspace'),
    currentStep: 'implementation'
  };

  it('a primeira leitura não anima nada: o painel já nasce no estado final', () => {
    mockMotionPreference(true);
    const { container } = render(panelOf(failed));

    expect(container.querySelectorAll('[style*="opacity"]')).toHaveLength(0);
  });

  it('o aviso que acabou de chegar entra uma vez, e o que já estava lá não se mexe', () => {
    mockMotionPreference(true);
    const { container, rerender } = render(panelOf(baseTask));
    expect(container.querySelector('[data-alert]')).toBeNull();

    rerender(panelOf(failed));
    const alert = container.querySelector<HTMLElement>('[data-alert]')!;
    expect(alert.style.opacity).toBe('0');

    // Reler o mesmo aviso (o relógio, outra leitura) não o anima de novo.
    alert.style.opacity = '';
    rerender(panelOf({ ...failed }));
    expect(alert.style.opacity).toBe('');
  });

  it('o estado e o passo que mudaram reacendem uma vez, sem sumir', () => {
    mockMotionPreference(true);
    const { container, rerender } = render(panelOf(baseTask));
    const chip = container.querySelector('[class*="head"]')!.firstElementChild as HTMLElement;
    const where = container.querySelector<HTMLElement>('[data-where]')!;
    expect(chip.style.opacity).toBe('');

    rerender(panelOf(failed));
    expect(Number(chip.style.opacity)).toBeGreaterThan(0);
    expect(Number(chip.style.opacity)).toBeLessThan(1);

    where.style.opacity = '';
    rerender(panelOf(advanced));
    expect(Number(where.style.opacity)).toBeGreaterThan(0);
    expect(Number(where.style.opacity)).toBeLessThan(1);
  });

  it('com movimento reduzido nada anima e o conteúdo novo já está final', () => {
    mockMotionPreference(false);
    const { container, rerender } = render(panelOf(baseTask));
    rerender(panelOf(failed));

    expect(container.querySelectorAll('[style*="opacity"]')).toHaveLength(0);
    expect(container.querySelectorAll('[style*="transform"]')).toHaveLength(0);
    expect(screen.getByText(/Sem índice do projeto\./)).toBeInTheDocument();
  });

  it('a barra de passos acompanha o valor real: o preenchimento vem do dado, nunca de um relógio', () => {
    mockMotionPreference(true);
    const { rerender } = render(panelOf(baseTask));
    const meter = screen.getByRole('meter', { name: 'Passos obrigatórios concluídos do ciclo' });
    const before = Number(meter.getAttribute('aria-valuenow'));
    const fill = meter.firstElementChild as HTMLElement;
    expect(fill.style.inlineSize).toBe(`${before * 100}%`);

    rerender(panelOf(advanced));
    const after = Number(meter.getAttribute('aria-valuenow'));
    expect(after).toBeGreaterThan(before);
    expect(fill.style.inlineSize).toBe(`${after * 100}%`);
  });

  it('sem violações de acessibilidade com o aviso em cena', async () => {
    mockMotionPreference(true);
    const { container, rerender } = render(panelOf(baseTask));
    rerender(panelOf(failed));

    await expectNoA11yViolations(container);
  });
});
