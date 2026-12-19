import { act, cleanup, render, screen } from '@testing-library/react';
import { afterEach, describe, expect, it } from 'vitest';

import { expectNoA11yViolations } from '@/test/a11y';
import { mockMotionPreference, resetMotionAfterEach } from '@/test/motion';
import { gsap } from '@/shared/motion';

import type { BootProgress, ProgressStep } from '../../../domain/boot-progress';
import { BootProgressList } from '../../../components/result/boot-progress-list';

resetMotionAfterEach();
afterEach(cleanup);

const step = (id: string, status: ProgressStep['status'], title = `Passo ${id}`): ProgressStep => ({
  id,
  title,
  status,
  summary: ''
});

const progress = (phase: BootProgress['phase'], steps: ProgressStep[] = []): BootProgress => ({ phase, steps });

function item(id: string): HTMLElement {
  return screen.getByText(`Passo ${id}`).closest('li')!;
}

describe('BootProgressList · movimento', () => {
  it('sem evento do motor só mostra a frase do início, e nada se mexe', () => {
    mockMotionPreference(true);
    const { container } = render(<BootProgressList label="Entendendo o pedido…" progress={progress(null)} />);

    expect(screen.getByText('Entendendo o pedido…')).toBeInTheDocument();
    expect(container.querySelectorAll('[style*="opacity"]')).toHaveLength(0);
    expect(screen.queryByRole('list')).not.toBeInTheDocument();
  });

  it('a fase que mudou reacende o texto, sem esconder', () => {
    mockMotionPreference(true);
    const { container, rerender } = render(<BootProgressList label="Enviando…" progress={progress(null)} />);
    const label = container.firstElementChild!.firstElementChild as HTMLElement;
    expect(label.style.opacity).toBe('');

    rerender(<BootProgressList label="Enviando…" progress={progress('interpreting')} />);
    expect(screen.getByText('Entendendo o pedido…')).toBeInTheDocument();
    expect(Number(label.style.opacity)).toBeGreaterThan(0);
    expect(Number(label.style.opacity)).toBeLessThan(1);
  });

  it('o plano que chega entra passo a passo, e o passo que já estava lá não se mexe', () => {
    mockMotionPreference(true);
    const { rerender } = render(<BootProgressList label="x" progress={progress('planned')} />);

    rerender(
      <BootProgressList label="x" progress={progress('planned', [step('a', 'pending'), step('b', 'pending')])} />
    );
    expect(item('a').style.opacity).toBe('0');
    expect(item('b').style.opacity).toBe('0');

    gsap.globalTimeline.clear();
    item('a').style.opacity = '';
    rerender(
      <BootProgressList
        label="x"
        progress={progress('executing', [step('a', 'pending'), step('b', 'pending'), step('c', 'pending')])}
      />
    );
    expect(item('a').style.opacity).toBe('');
    expect(item('c').style.opacity).toBe('0');
  });

  it('o passo que o motor passou a executar ganha a marca nova, uma vez, e o estado reacende', () => {
    mockMotionPreference(true);
    const { rerender } = render(
      <BootProgressList label="x" progress={progress('executing', [step('a', 'pending')])} />
    );
    const mark = item('a').querySelector<HTMLElement>('[data-mark]')!;
    expect(mark.style.transform).toBe('');

    rerender(<BootProgressList label="x" progress={progress('executing', [step('a', 'running')])} />);
    expect(mark.style.transform).not.toBe('');
    expect(screen.getByText('em andamento')).toBeInTheDocument();
    // O que mudou de estado anima uma vez: não há tween que repita.
    for (const tween of gsap.getTweensOf(mark)) expect(tween.repeat()).toBe(0);
  });

  it('com movimento reduzido nada anima e tudo já aparece final', () => {
    mockMotionPreference(false);
    const { container, rerender } = render(<BootProgressList label="x" progress={progress(null)} />);
    rerender(
      <BootProgressList label="x" progress={progress('executing', [step('a', 'running'), step('b', 'pending')])} />
    );

    expect(screen.getByText('Executando os passos…')).toBeInTheDocument();
    expect(container.querySelectorAll('[style*="opacity"]')).toHaveLength(0);
    expect(container.querySelectorAll('[style*="transform"]')).toHaveLength(0);
  });

  it('ao sair do ar não deixa tween para trás', () => {
    mockMotionPreference(true);
    const { rerender, unmount } = render(<BootProgressList label="x" progress={progress('planned')} />);
    rerender(<BootProgressList label="x" progress={progress('planned', [step('a', 'pending')])} />);
    const li = item('a');
    expect(gsap.getTweensOf(li).length).toBeGreaterThan(0);

    unmount();
    expect(gsap.getTweensOf(li)).toHaveLength(0);
  });

  it('segue acessível com o plano em andamento', async () => {
    mockMotionPreference(true);
    const { container, rerender } = render(<BootProgressList label="x" progress={progress('planned')} />);
    act(() => {
      rerender(
        <BootProgressList label="x" progress={progress('executing', [step('a', 'completed'), step('b', 'running')])} />
      );
    });

    await expectNoA11yViolations(container);
  });
});
