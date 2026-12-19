import { render, screen, within } from '@testing-library/react';
import { describe, expect, it } from 'vitest';

import { AttentionList } from './AttentionList';

describe('AttentionList', () => {
  it('põe o número no título e a gravidade em texto em cada item, com o botão que resolve', () => {
    render(
      <AttentionList
        items={[
          {
            id: 'a',
            tone: 'warning',
            text: 'O índice está 3 commits atrás.',
            action: <button type="button">Conferir</button>
          },
          { id: 'b', tone: 'info', text: 'A base veio da última versão conhecida.' }
        ]}
      />
    );

    const list = within(screen.getByRole('region', { name: 'Atenção (2)' }));
    const [first, second] = list.getAllByRole('listitem');
    expect(first).toHaveTextContent('Atenção');
    expect(first).toHaveTextContent('O índice está 3 commits atrás.');
    expect(within(first!).getByRole('button', { name: 'Conferir' })).toBeInTheDocument();
    expect(second).toHaveTextContent('Aviso');
    expect(within(second!).queryByRole('button')).not.toBeInTheDocument();
  });

  it('sem itens, some; com o texto de vazio, diz que nada pede atenção', () => {
    const { container, rerender } = render(<AttentionList items={[]} />);
    expect(container).toBeEmptyDOMElement();

    rerender(<AttentionList items={[]} emptyText="Nada pede atenção." />);
    expect(screen.getByRole('region', { name: 'Atenção' })).toHaveTextContent('Nada pede atenção.');
  });
});
