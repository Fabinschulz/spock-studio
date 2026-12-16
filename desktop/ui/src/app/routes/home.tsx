import { findScreens } from '@/app/layouts/app-shell';
import { HomePage } from '@/features/home';
import { isTauriRuntime, tauriEngineClient } from '@/shared/api';
import { paths } from '@/shared/routing';
import { isFirstRun } from '@/shared/usage-profile';
import { Navigate } from 'react-router';

export default function Home() {
  // Só no aplicativo: a prévia no navegador não tem motor para os passos de projeto, conexões e modelo.
  if (isTauriRuntime() && isFirstRun()) return <Navigate to={paths.onboarding} replace />;
  return <HomePage client={tauriEngineClient} findShortcuts={findScreens} />;
}
