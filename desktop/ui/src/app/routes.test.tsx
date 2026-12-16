import { render, screen } from '@testing-library/react';
import { createMemoryRouter, RouterProvider } from 'react-router';
import userEvent from '@testing-library/user-event';
import { beforeEach, describe, expect, it, vi } from 'vitest';

import { ProjectSelectionProvider } from '@/features/project-selection';
import { AppProviders } from '@/shared/components';
import { cyclePath, executionPath, paths } from '@/shared/routing';
import { readUsageProfiles, saveUsageProfiles } from '@/shared/usage-profile';

import { routes } from './routes';

vi.mock('@tauri-apps/api/core', () => ({ invoke: vi.fn().mockRejectedValue(new Error('sem host')) }));
vi.mock('@tauri-apps/api/event', () => ({ listen: vi.fn().mockResolvedValue(() => undefined) }));

function renderAt(path: string) {
  const router = createMemoryRouter(routes, { initialEntries: [path] });
  render(
    <AppProviders>
      <ProjectSelectionProvider picker={{ pick: vi.fn() }}>
        <RouterProvider router={router} />
      </ProjectSelectionProvider>
    </AppProviders>
  );
}

beforeEach(() => {
  window.localStorage.clear();
  saveUsageProfiles(['engineering', 'quality', 'management']);
});

describe('rotas', () => {
  it.each([
    ['modelos de IA', paths.connectionsModels],
    ['atalho antigo dos modelos de IA', paths.settingsAi],
    ['infraestrutura', paths.infrastructure],
    ['para revisar', paths.review],
    ['uso de modelos', paths.usage],
    ['execução', executionPath('run-000000000000')],
    ['ciclo de engenharia', paths.cycle],
    ['tarefa do ciclo', cyclePath('ABC-123')]
  ])('no navegador, %s diz que precisa do aplicativo em vez de falhar', async (_, path) => {
    renderAt(path);

    expect(await screen.findByText('Disponível apenas no aplicativo desktop')).toBeInTheDocument();
    expect(screen.getByRole('link', { name: 'Voltar para o início' })).toHaveAttribute('href', '/');
  });

  it.each([paths.home, paths.review, paths.settingsGeneral])(
    'na primeira abertura, %s mostra só as boas-vindas, sem navegação',
    async (path) => {
      window.localStorage.clear();
      renderAt(path);

      expect(
        await screen.findByRole('heading', { level: 1, name: 'Seu ambiente de engenharia com inteligência artificial' })
      ).toBeInTheDocument();
      expect(screen.queryByRole('navigation', { name: 'Navegação principal' })).not.toBeInTheDocument();
      expect(screen.getByRole('button', { name: 'Começar' })).toBeEnabled();
    }
  );

  it('a primeira abertura vai das boas-vindas aos perfis, à preparação e ao Início, e só guarda no fim', async () => {
    window.localStorage.clear();
    const user = userEvent.setup();
    renderAt(paths.review);

    await user.click(await screen.findByRole('button', { name: 'Começar' }));
    const title = await screen.findByRole('heading', { level: 1, name: 'Como você pretende utilizar o SPOCK?' });
    expect(title).toHaveFocus();
    expect(screen.getByRole('button', { name: 'Continuar' })).toBeDisabled();
    expect(screen.getByRole('status')).toHaveTextContent('Nenhum perfil selecionado');

    await user.click(screen.getByRole('checkbox', { name: 'Qualidade' }));
    expect(screen.getByRole('button', { name: 'Continuar com 1 perfil' })).toBeEnabled();
    await user.click(screen.getByRole('checkbox', { name: 'Gestão' }));
    expect(screen.getByRole('status')).toHaveTextContent('2 de 3 selecionados');
    await user.click(screen.getByRole('button', { name: 'Continuar com 2 perfis' }));

    expect(await screen.findByText(/Perfis escolhidos: Qualidade e Gestão/)).toBeInTheDocument();
    expect(screen.getByRole('list')).toHaveTextContent('Motor do Spock');
    // Até abrir o Spock a escolha não é guardada: voltar e ajustar não deixa nada pela metade.
    expect(readUsageProfiles().profiles).toEqual([]);

    await user.click(screen.getByRole('button', { name: 'Voltar e ajustar' }));
    expect(await screen.findByRole('checkbox', { name: 'Qualidade' })).toBeChecked();
    expect(screen.getByRole('checkbox', { name: 'Gestão' })).toBeChecked();
    expect(screen.getByRole('checkbox', { name: 'Engenharia' })).not.toBeChecked();
    await user.click(screen.getByRole('button', { name: 'Continuar com 2 perfis' }));

    await user.click(await screen.findByRole('button', { name: 'Abrir o Spock' }));
    expect(await screen.findByRole('navigation', { name: 'Navegação principal' })).toBeInTheDocument();
    expect(readUsageProfiles().profiles).toEqual(['quality', 'management']);
  });

  it('com o perfil já escolhido, a janela abre direto no ambiente', async () => {
    renderAt(paths.home);

    expect(await screen.findByRole('navigation', { name: 'Navegação principal' })).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Começar' })).not.toBeInTheDocument();
  });

  it('as rotas montadas a partir de paths resolvem as páginas', async () => {
    renderAt(paths.configure);

    expect(await screen.findByRole('heading', { level: 1 })).toBeInTheDocument();
    expect(screen.queryByText('Disponível apenas no aplicativo desktop')).not.toBeInTheDocument();
  });
});
