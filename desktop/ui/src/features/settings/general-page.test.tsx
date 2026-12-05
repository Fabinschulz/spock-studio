import { render, screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { beforeEach, describe, expect, it } from 'vitest';

import { readRestoreLastProject } from '@/shared/utils';

import { GeneralPage } from './general-page';

beforeEach(() => {
  window.localStorage.clear();
});

describe('GeneralPage', () => {
  it('reabrir o último projeto vem ligado e a escolha fica guardada para a próxima abertura', async () => {
    render(<GeneralPage />);
    const box = screen.getByRole('checkbox', { name: 'Ativado' });
    expect(box).toBeChecked();
    expect(readRestoreLastProject()).toBe(true);

    await userEvent.click(box);

    expect(screen.getByRole('checkbox', { name: 'Desativado' })).not.toBeChecked();
    expect(readRestoreLastProject()).toBe(false);
  });
});
