import { render, screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { describe, expect, it, vi } from 'vitest';

import { AppProviders } from '@/shared/components/providers';

import { RefreshButton } from './RefreshButton';

describe('RefreshButton', () => {
  it('mostra o ícone de atualizar junto do rótulo, que é "Atualizar" por padrão', async () => {
    const onClick = vi.fn();
    render(
      <AppProviders>
        <RefreshButton onClick={onClick} />
      </AppProviders>
    );

    const button = screen.getByRole('button', { name: 'Atualizar' });
    expect(button.querySelector('svg')).not.toBeNull();
    await userEvent.click(button);
    expect(onClick).toHaveBeenCalledTimes(1);
  });

  it('troca o texto e fica parado enquanto a leitura roda', () => {
    render(
      <AppProviders>
        <RefreshButton label="Ler de novo" busy busyLabel="Lendo…" />
      </AppProviders>
    );

    expect(screen.getByRole('button', { name: 'Lendo…' })).toBeDisabled();
    expect(screen.queryByRole('button', { name: 'Ler de novo' })).toBeNull();
  });
});
