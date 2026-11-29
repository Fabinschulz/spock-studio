import { render } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';

import { useRevealReadOnlyFocus } from './use-reveal-read-only-focus';

function Fields() {
  useRevealReadOnlyFocus();
  return (
    <>
      <textarea aria-label="Pedido para o agente" readOnly defaultValue="Use a ferramenta" />
      <input aria-label="Nome" />
      <button type="button">Copiar</button>
    </>
  );
}

describe('useRevealReadOnlyFocus', () => {
  const scrollIntoView = vi.fn();

  beforeEach(() => {
    // O jsdom não implementa a rolagem.
    Element.prototype.scrollIntoView = scrollIntoView;
  });

  afterEach(() => {
    scrollIntoView.mockClear();
  });

  it('rola até o campo somente leitura quando ele recebe o foco por Tab', async () => {
    const { getByLabelText } = render(<Fields />);

    await userEvent.tab();

    expect(getByLabelText('Pedido para o agente')).toHaveFocus();
    expect(scrollIntoView).toHaveBeenCalledOnce();
    expect(scrollIntoView).toHaveBeenCalledWith({ block: 'nearest', inline: 'nearest' });
  });

  it('não mexe na rolagem de campo editável nem de botão', async () => {
    render(<Fields />);

    await userEvent.tab();
    scrollIntoView.mockClear();
    await userEvent.tab();
    await userEvent.tab();

    expect(scrollIntoView).not.toHaveBeenCalled();
  });

  it('para de ouvir o foco quando sai da tela', async () => {
    const { unmount } = render(<Fields />);
    unmount();
    const outside = document.body.appendChild(document.createElement('textarea'));
    outside.readOnly = true;

    outside.focus();

    expect(scrollIntoView).not.toHaveBeenCalled();
    outside.remove();
  });
});
