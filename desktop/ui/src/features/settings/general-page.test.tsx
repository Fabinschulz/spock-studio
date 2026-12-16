import planFixture from '@contracts/fixtures/golden/repo-cleanup-plan.json';
import { render, screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { beforeEach, describe, expect, it } from 'vitest';

import type { EngineClient } from '@/shared/api';
import { AppProviders } from '@/shared/components';
import { readOnboarding } from '@/shared/usage-profile';
import { readAppearance, readRestoreLastProject } from '@/shared/utils';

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
  document.documentElement.dataset.theme = 'dark';
});

describe('GeneralPage', () => {
  it('traz o prefixo Configurações no cabeçalho', () => {
    renderPage();
    expect(screen.getByRole('heading', { level: 1, name: 'Geral' })).toBeInTheDocument();
    expect(screen.getByText('Configurações')).toBeVisible();
  });

  it('reabrir o último projeto vem ligado e a escolha fica guardada para a próxima abertura', async () => {
    renderPage();
    const box = screen.getByRole('checkbox', { name: 'Ativado' });
    expect(box).toBeChecked();
    expect(readRestoreLastProject()).toBe(true);

    await userEvent.click(box);

    expect(screen.getByRole('checkbox', { name: 'Desativado' })).not.toBeChecked();
    expect(readRestoreLastProject()).toBe(false);
  });

  it('o tema claro começa desligado e a escolha fica neste computador', async () => {
    renderPage();
    const box = screen.getByRole('checkbox', { name: 'Escuro' });
    expect(box).not.toBeChecked();
    expect(readAppearance()).toBe('dark');
    expect(document.documentElement.dataset.theme).toBe('dark');

    await userEvent.click(box);

    expect(screen.getByRole('checkbox', { name: 'Claro' })).toBeChecked();
    expect(readAppearance()).toBe('light');
    expect(document.documentElement.dataset.theme).toBe('light');
  });

  it('traz o cartão dos ambientes de tarefa, que só lê ao abrir', async () => {
    renderPage();

    expect(await screen.findByRole('heading', { name: 'Ambientes de tarefa' })).toBeInTheDocument();
    expect(await screen.findByRole('checkbox', { name: 'projeto: spock/app-1-segura' })).not.toBeChecked();
  });

  it('o perfil de uso pode ser trocado aqui e fica guardado', async () => {
    const user = userEvent.setup();
    renderPage();
    await user.click(screen.getByRole('radio', { name: 'Infraestrutura e Cloud' }));
    expect(readOnboarding().profile).toBe('infrastructure');
  });
});
