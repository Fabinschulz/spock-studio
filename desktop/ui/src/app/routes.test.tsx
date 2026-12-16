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
    'na primeira abertura, %s mostra só a escolha de perfil, sem navegação',
    async (path) => {
      window.localStorage.clear();
      renderAt(path);

      expect(
        await screen.findByRole('heading', { level: 1, name: 'Como você pretende utilizar o SPOCK?' })
      ).toBeInTheDocument();
      expect(screen.queryByRole('navigation', { name: 'Navegação principal' })).not.toBeInTheDocument();
      expect(screen.getByRole('button', { name: 'Começar' })).toBeDisabled();
    }
  );

  it('escolher ao menos um perfil guarda a escolha e libera o ambiente', async () => {
    window.localStorage.clear();
    const user = userEvent.setup();
    renderAt(paths.home);

    await user.click(await screen.findByRole('checkbox', { name: 'Qualidade' }));
    await user.click(screen.getByRole('checkbox', { name: 'Gestão' }));
    await user.click(screen.getByRole('button', { name: 'Começar' }));

    expect(await screen.findByRole('navigation', { name: 'Navegação principal' })).toBeInTheDocument();
    expect(readUsageProfiles().profiles).toEqual(['quality', 'management']);
  });

  it('as rotas montadas a partir de paths resolvem as páginas', async () => {
    renderAt(paths.configure);

    expect(await screen.findByRole('heading', { level: 1 })).toBeInTheDocument();
    expect(screen.queryByText('Disponível apenas no aplicativo desktop')).not.toBeInTheDocument();
  });
});
