import { act, render, screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { afterEach, describe, expect, it, vi } from 'vitest';

import { useUndoFeedback } from '@/shared/hooks';
import { expectNoA11yViolations } from '@/test/a11y';

import { UNDO_VISIBLE_MS, UndoFeedback } from './UndoFeedback';

function Harness({ undo }: { undo?: () => void }) {
  const feedback = useUndoFeedback();
  return (
    <>
      <button type="button" onClick={() => feedback.announce({ message: 'Item removido da lista.', undo })}>
        Remover
      </button>
      <UndoFeedback feedback={feedback} />
    </>
  );
}

describe('UndoFeedback', () => {
  afterEach(() => {
    vi.useRealTimers();
  });

  it('a região de aviso está sempre na página e sem aviso não mostra botões', () => {
    render(<Harness />);
    expect(screen.getByRole('status')).toBeEmptyDOMElement();
  });

  it('mostra o aviso e Desfazer chama o caminho de volta uma vez e fecha o aviso', async () => {
    const undo = vi.fn();
    render(<Harness undo={undo} />);

    await userEvent.click(screen.getByRole('button', { name: 'Remover' }));
    expect(screen.getByRole('status')).toHaveTextContent('Item removido da lista.');

    await userEvent.click(screen.getByRole('button', { name: 'Desfazer' }));

    expect(undo).toHaveBeenCalledTimes(1);
    expect(screen.getByRole('status')).toBeEmptyDOMElement();
  });

  it('sem caminho de volta o aviso só informa, e Fechar o dispensa', async () => {
    render(<Harness />);

    await userEvent.click(screen.getByRole('button', { name: 'Remover' }));
    expect(screen.queryByRole('button', { name: 'Desfazer' })).not.toBeInTheDocument();

    await userEvent.click(screen.getByRole('button', { name: 'Fechar' }));
    expect(screen.getByRole('status')).toBeEmptyDOMElement();
  });

  it('some sozinho depois de um tempo', () => {
    vi.useFakeTimers();
    render(<Harness />);

    act(() => screen.getByRole('button', { name: 'Remover' }).click());
    expect(screen.getByRole('status')).toHaveTextContent('Item removido');

    act(() => {
      vi.advanceTimersByTime(UNDO_VISIBLE_MS + 10);
    });
    expect(screen.getByRole('status')).toBeEmptyDOMElement();
  });

  it('não tem violações de acessibilidade com o aviso aberto', async () => {
    const { container } = render(<Harness undo={() => undefined} />);
    await userEvent.click(screen.getByRole('button', { name: 'Remover' }));
    await expectNoA11yViolations(container);
  });
});
