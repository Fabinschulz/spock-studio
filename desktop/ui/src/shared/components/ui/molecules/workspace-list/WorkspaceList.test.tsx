import { render, screen, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { describe, expect, it, vi } from 'vitest';

import { expectNoA11yViolations } from '@/test/a11y';

import { labelOfItem, WorkspaceList } from './WorkspaceList';

const groups = [
  {
    id: 'indice',
    label: 'Índice',
    items: [
      { id: 'files', label: 'Arquivos', detail: '12 arquivos' },
      { id: 'map', label: 'Mapa' }
    ]
  },
  { id: 'curadoria', label: 'Curadoria', items: [{ id: 'approved', label: 'Aprovado' }] }
];

describe('WorkspaceList', () => {
  it('mostra os grupos com título e os itens, e marca o atual', () => {
    render(<WorkspaceList label="Áreas" groups={groups} value="map" onChange={() => {}} />);

    const index = screen.getByRole('region', { name: 'Índice' });
    expect(within(index).getByRole('button', { name: /Arquivos/ })).not.toHaveAttribute('aria-current');
    expect(within(index).getByRole('button', { name: 'Mapa' })).toHaveAttribute('aria-current', 'true');
    expect(screen.getByRole('button', { name: 'Aprovado' })).toBeVisible();
  });

  it('o detalhe só aparece quando o item o traz', () => {
    render(<WorkspaceList label="Áreas" groups={groups} value="files" onChange={() => {}} />);

    expect(screen.getByText('12 arquivos')).toBeVisible();
    expect(screen.getByRole('button', { name: 'Mapa' })).toHaveTextContent(/^Mapa$/);
  });

  it('escolher um item avisa qual foi', async () => {
    const user = userEvent.setup();
    const onChange = vi.fn();
    render(<WorkspaceList label="Áreas" groups={groups} value="files" onChange={onChange} />);

    await user.click(screen.getByRole('button', { name: 'Aprovado' }));

    expect(onChange).toHaveBeenCalledWith('approved');
  });

  it('não tem violações de acessibilidade', async () => {
    const { container } = render(<WorkspaceList label="Áreas" groups={groups} value="files" onChange={() => {}} />);

    await expectNoA11yViolations(container);
  });
});

describe('labelOfItem', () => {
  it('devolve o nome do item escolhido e nada quando o item não existe', () => {
    const id = groups[0]?.items[0]?.id ?? '';
    expect(labelOfItem(groups, id)).toBe(groups[0]?.items[0]?.label);
    expect(labelOfItem(groups, 'inexistente')).toBeUndefined();
  });
});
