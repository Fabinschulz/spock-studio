import { beforeEach, describe, expect, it, vi } from 'vitest';

const invoke = vi.fn();
vi.mock('@tauri-apps/api/core', () => ({ invoke: (...args: unknown[]) => invoke(...args) }));

import { tauriProjectPicker } from '../../domain/tauri-project-picker';
import { ProjectPickError } from '../../domain/types';

describe('seletor de projeto do host', () => {
  beforeEach(() => {
    invoke.mockReset();
  });

  it('resposta do host fora do formato não chega ao resto da interface', async () => {
    invoke.mockResolvedValue({ displayName: 'Loja' });

    await expect(tauriProjectPicker.pick()).rejects.toBeInstanceOf(ProjectPickError);
  });

  it('diálogo cancelado volta como nulo e escolha válida passa', async () => {
    invoke.mockResolvedValueOnce(null);
    await expect(tauriProjectPicker.pick()).resolves.toBeNull();

    const project = { projectId: 'p-0123456789ab', displayName: 'Loja', displayPath: '~/loja' };
    invoke.mockResolvedValueOnce(project);
    await expect(tauriProjectPicker.pick()).resolves.toEqual(project);
  });

  it('esquecer e restaurar um recente mandam só o id ao host', async () => {
    invoke.mockResolvedValue(undefined);

    await tauriProjectPicker.forgetRecent?.('r-1');
    await tauriProjectPicker.restoreRecent?.('r-1');

    expect(invoke).toHaveBeenNthCalledWith(1, 'forget_recent_project', { id: 'r-1' });
    expect(invoke).toHaveBeenNthCalledWith(2, 'restore_recent_project', { id: 'r-1' });
  });

  it('a recusa do host ao esquecer chega com o motivo dele', async () => {
    invoke.mockRejectedValue({ code: 'RECENT_SAVE_FAILED', message: 'Não foi possível atualizar a lista.' });

    const refused = await tauriProjectPicker.forgetRecent?.('r-1').catch((error: unknown) => error);

    expect(refused).toBeInstanceOf(ProjectPickError);
    expect((refused as ProjectPickError).code).toBe('RECENT_SAVE_FAILED');
    expect((refused as ProjectPickError).message).toBe('Não foi possível atualizar a lista.');
  });
});
