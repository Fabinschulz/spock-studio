import { render, screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { MemoryRouter, useLocation } from 'react-router';
import { describe, expect, it } from 'vitest';

import { expectNoA11yViolations } from '@/test/a11y';

import { RunningAttention } from './RunningAttention';

function Where() {
  return <p data-testid="where">{useLocation().pathname}</p>;
}

const renderItem = (count: number) =>
  render(
    <MemoryRouter initialEntries={['/projeto']}>
      <RunningAttention count={count} />
      <Where />
    </MemoryRouter>
  );

describe('RunningAttention', () => {
  it('com uma execução andando, diz a frase no singular e leva a Execuções', async () => {
    renderItem(1);

    const link = screen.getByRole('link', { name: '1 execução em andamento' });
    expect(link).toHaveAttribute('href', '/execucoes');
    await userEvent.click(link);
    expect(screen.getByTestId('where')).toHaveTextContent('/execucoes');
  });

  it('com várias, diz a frase no plural, e o nome acessível é o texto visível', () => {
    renderItem(3);

    const link = screen.getByRole('link', { name: '3 execuções em andamento' });
    expect(link).toHaveTextContent('3 execuções em andamento');
  });

  it('sem nenhuma não aparece: a barra não ganha um "tudo parado" permanente', () => {
    renderItem(0);

    expect(screen.queryByRole('link')).not.toBeInTheDocument();
    expect(screen.queryByRole('status')).not.toBeInTheDocument();
  });

  it('o orb e os pontos são decorativos e o foco chega ao link pelo teclado', async () => {
    const { container } = renderItem(2);

    await userEvent.tab();

    expect(screen.getByRole('link')).toHaveFocus();
    const decorative = container.querySelectorAll('[aria-hidden="true"]');
    expect(decorative.length).toBeGreaterThan(0);
    decorative.forEach((node) => expect(node.textContent).toBe(''));
  });

  it('não tem violações estruturais de acessibilidade', async () => {
    const { container } = renderItem(2);

    await expectNoA11yViolations(container);
  });
});
