import planFixture from '@contracts/fixtures/golden/repo-cleanup-plan.json';
import { render, screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { beforeEach, describe, expect, it } from 'vitest';

import type { EngineClient } from '@/shared/api';
import { AppProviders } from '@/shared/components';
import { readRestoreLastProject } from '@/shared/utils';

import { GeneralPage } from './general-page';

const client = {
  async request(_method: string, _params: unknown, schema: { parse: (value: unknown) => unknown }) {
    return schema.parse(planFixture);
  }
} as unknown as EngineClient;

const renderPage = () =>
  render(
    <AppProviders>
      <GeneralPage client={client} />
    </AppProviders>
  );

beforeEach(() => {
  window.localStorage.clear();
});

describe('GeneralPage', () => {
  it('reabrir o último projeto vem ligado e a escolha fica guardada para a próxima abertura', async () => {
    renderPage();
    const box = screen.getByRole('checkbox', { name: 'Ativado' });
    expect(box).toBeChecked();
    expect(readRestoreLastProject()).toBe(true);

    await userEvent.click(box);

    expect(screen.getByRole('checkbox', { name: 'Desativado' })).not.toBeChecked();
    expect(readRestoreLastProject()).toBe(false);
  });

  it('traz o cartão dos ambientes de tarefa, que só lê ao abrir', async () => {
    renderPage();

    expect(await screen.findByRole('heading', { name: 'Ambientes de tarefa' })).toBeInTheDocument();
    expect(await screen.findByRole('checkbox', { name: 'projeto: spock/app-1-segura' })).not.toBeChecked();
  });
});
