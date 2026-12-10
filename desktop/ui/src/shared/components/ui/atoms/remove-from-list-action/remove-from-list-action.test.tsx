import { render, screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { describe, expect, it, vi } from 'vitest';

import { expectNoA11yViolations } from '@/test/a11y';

import { RemoveFromListAction } from './RemoveFromListAction';

describe('RemoveFromListAction', () => {
  it('o nome acessível diz qual item sai, e o clique chama a remoção', async () => {
    const onRemove = vi.fn();
    render(<RemoveFromListAction itemLabel="loja-api" onRemove={onRemove} />);

    await userEvent.click(screen.getByRole('button', { name: 'Remover da lista: loja-api' }));

    expect(onRemove).toHaveBeenCalledTimes(1);
  });

  it('chega pelo teclado e a dica diz "Remover da lista"', async () => {
    const onRemove = vi.fn();
    render(<RemoveFromListAction itemLabel="loja-api" onRemove={onRemove} />);

    await userEvent.tab();
    const button = screen.getByRole('button', { name: 'Remover da lista: loja-api' });
    expect(button).toHaveFocus();
    expect(await screen.findByRole('tooltip')).toHaveTextContent('Remover da lista');

    await userEvent.keyboard('{Enter}');
    expect(onRemove).toHaveBeenCalledTimes(1);
  });

  it('desabilitado fica fora do alcance e não remove', () => {
    const onRemove = vi.fn();
    render(<RemoveFromListAction itemLabel="loja-api" onRemove={onRemove} disabled />);

    const button = screen.getByRole('button', { name: 'Remover da lista: loja-api' });
    expect(button).toBeDisabled();
    button.click();
    expect(onRemove).not.toHaveBeenCalled();
  });

  it('não tem violações de acessibilidade', async () => {
    const { container } = render(<RemoveFromListAction itemLabel="loja-api" onRemove={() => undefined} />);
    await expectNoA11yViolations(container);
  });
});
