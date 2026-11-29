import { render, screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { beforeEach, describe, expect, it, vi } from 'vitest';

import { WindowControls } from './WindowControls';

const win = {
  minimize: vi.fn(),
  toggleMaximize: vi.fn(),
  close: vi.fn(),
  isMaximized: vi.fn(),
  onResized: vi.fn()
};
vi.mock('@tauri-apps/api/window', () => ({ getCurrentWindow: () => win }));

beforeEach(() => {
  win.minimize.mockReset().mockResolvedValue(undefined);
  win.toggleMaximize.mockReset().mockResolvedValue(undefined);
  win.close.mockReset().mockResolvedValue(undefined);
  win.isMaximized.mockReset().mockResolvedValue(false);
  win.onResized.mockReset().mockResolvedValue(() => undefined);
});

describe('WindowControls', () => {
  it('minimiza, maximiza e fecha a janela', async () => {
    const user = userEvent.setup();
    render(<WindowControls />);

    await user.click(screen.getByRole('button', { name: 'Minimizar' }));
    await user.click(await screen.findByRole('button', { name: 'Maximizar' }));
    await user.click(screen.getByRole('button', { name: 'Fechar' }));

    expect(win.minimize).toHaveBeenCalledOnce();
    expect(win.toggleMaximize).toHaveBeenCalledOnce();
    expect(win.close).toHaveBeenCalledOnce();
  });

  it('oferece Restaurar quando a janela já está maximizada', async () => {
    win.isMaximized.mockResolvedValue(true);
    render(<WindowControls />);

    expect(await screen.findByRole('button', { name: 'Restaurar' })).toBeInTheDocument();
  });

  it('relê o estado quando a janela muda de tamanho e para de escutar ao sair', async () => {
    const stop = vi.fn();
    win.onResized.mockResolvedValue(stop);
    const { unmount } = render(<WindowControls />);
    await waitFor(() => expect(win.onResized).toHaveBeenCalled());

    win.isMaximized.mockResolvedValue(true);
    const [onResize] = win.onResized.mock.calls[0] as [() => void];
    onResize();
    expect(await screen.findByRole('button', { name: 'Restaurar' })).toBeInTheDocument();

    unmount();
    expect(stop).toHaveBeenCalled();
  });

  it('sem o módulo da janela, os botões continuam sem derrubar a tela', async () => {
    win.isMaximized.mockRejectedValue(new Error('sem host'));
    win.onResized.mockRejectedValue(new Error('sem host'));
    render(<WindowControls />);

    expect(await screen.findByRole('button', { name: 'Maximizar' })).toBeInTheDocument();
  });
});
