import planFixture from '@contracts/fixtures/golden/repo-cleanup-plan.json';
import { render, screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { beforeEach, describe, expect, it } from 'vitest';

import type { EngineClient } from '@/shared/api';
import { AppProviders } from '@/shared/components';
import { readUsageProfiles, saveUsageProfiles } from '@/shared/usage-profile';
import { readAppearance, readRestoreLastProject } from '@/shared/utils';

import { GeneralPage } from '../general-page';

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

  it('o aviso de como o Spock abre aparece só com Reabrir desligado, e o tema fica em Aparência', async () => {
    renderPage();
    const notice = /Desativado, o Spock abre na Home/;
    expect(screen.queryByText(notice)).not.toBeInTheDocument();

    await userEvent.click(screen.getByRole('checkbox', { name: 'Ativado' }));

    expect(screen.getByText(notice)).toBeInTheDocument();
    expect(screen.getByRole('heading', { name: 'Ao abrir o Spock' })).toBeInTheDocument();
    expect(screen.getByRole('heading', { name: 'Aparência' })).toBeInTheDocument();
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

  it('os perfis de utilização podem ser combinados aqui e ficam guardados na hora', async () => {
    const user = userEvent.setup();
    saveUsageProfiles(['engineering']);
    renderPage();
    await user.click(screen.getByRole('checkbox', { name: 'Gestão' }));
    expect(readUsageProfiles().profiles).toEqual(['engineering', 'management']);
  });

  it('desmarcar o último perfil não apaga a escolha e pede ao menos um', async () => {
    const user = userEvent.setup();
    saveUsageProfiles(['quality']);
    renderPage();
    await user.click(screen.getByRole('checkbox', { name: 'Qualidade' }));
    expect(readUsageProfiles().profiles).toEqual(['quality']);
    expect(screen.getByText('Deixe ao menos um perfil marcado.')).toBeInTheDocument();
  });

  it('redefinir volta à escolha da primeira abertura', async () => {
    const user = userEvent.setup();
    saveUsageProfiles(['quality']);
    renderPage();
    await user.click(screen.getByRole('button', { name: 'Redefinir e escolher de novo' }));
    expect(readUsageProfiles().profiles).toEqual([]);
  });
});
