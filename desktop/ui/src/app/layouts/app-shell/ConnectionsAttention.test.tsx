import { render, screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { MemoryRouter, useLocation } from 'react-router';
import { describe, expect, it } from 'vitest';

import { expectNoA11yViolations } from '@/test/a11y';

import { ConnectionsAttention } from './ConnectionsAttention';

function Where() {
  return <p data-testid="where">{useLocation().pathname}</p>;
}

const renderItem = (count: number) =>
  render(
    <MemoryRouter initialEntries={['/projeto']}>
      <ConnectionsAttention count={count} />
      <Where />
    </MemoryRouter>
  );

describe('ConnectionsAttention', () => {
  it('com uma conexão a olhar, diz a frase no singular e leva à Visão geral', async () => {
    renderItem(1);

    const link = screen.getByRole('link', { name: '1 conexão precisa de atenção' });
    expect(link).toHaveAttribute('href', '/conexoes');
    await userEvent.click(link);
    expect(screen.getByTestId('where')).toHaveTextContent('/conexoes');
  });

  it('com várias, diz a frase no plural, e o nome acessível é o texto visível', () => {
    renderItem(3);

    const link = screen.getByRole('link', { name: '3 conexões precisam de atenção' });
    expect(link).toHaveTextContent('3 conexões precisam de atenção');
  });

  it('sem nenhuma não aparece: a barra não ganha um "tudo bem" permanente', () => {
    const { container } = renderItem(0);

    expect(screen.queryByRole('link')).not.toBeInTheDocument();
    expect(container.querySelector('svg')).not.toBeInTheDocument();
  });

  it('o ícone é decorativo e o foco chega ao link pelo teclado', async () => {
    const { container } = renderItem(2);

    await userEvent.tab();

    expect(screen.getByRole('link')).toHaveFocus();
    expect(container.querySelector('svg')).toHaveAttribute('aria-hidden', 'true');
  });

  it('não tem violações estruturais de acessibilidade', async () => {
    const { container } = renderItem(2);

    await expectNoA11yViolations(container);
  });
});
