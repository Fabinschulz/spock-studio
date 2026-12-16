import { ErrorContent } from '@/shared/components';
import { isConfigured, useUsageProfiles } from '@/shared/usage-profile';
import type { ReactNode } from 'react';
import { Outlet, useRouteError } from 'react-router';

import { AppShell } from './app-shell';
import { FirstRunLayout } from './first-run/FirstRunLayout';

/** Sem perfil escolhido, nenhuma rota abre o ambiente: a escolha vem antes da navegação, qualquer que seja o endereço. */
function ProfileGate({ children }: { children: ReactNode }) {
  const profiles = useUsageProfiles();
  return isConfigured(profiles) ? children : <FirstRunLayout />;
}

export function WindowLayout() {
  return (
    <ProfileGate>
      <AppShell>
        <Outlet />
      </AppShell>
    </ProfileGate>
  );
}

export function WindowLayoutError() {
  const error = useRouteError();

  return (
    <AppShell>
      <ErrorContent error={error} source="route-error" />
    </AppShell>
  );
}
