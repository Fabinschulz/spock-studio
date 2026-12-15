import { JourneyStoreProvider } from '@/features/configure-project';
import { ConversationProvider } from '@/features/conversation-state';
import { ProjectSelectionProvider } from '@/features/project-selection';
import { AppProviders } from '@/shared/components';
import '@/shared/styles/index.scss';
import { readRestoreLastProject } from '@/shared/utils';
import { createHashRouter, RouterProvider } from 'react-router';
import { routes } from './routes';

// Roteador por hash: o aplicativo é servido pelo host Tauri, sem servidor que resolva caminhos.
const router = createHashRouter(routes);

// Lida uma vez por abertura: mudar a preferência vale na próxima.
const restoreLast = readRestoreLastProject();

export function Root() {
  return (
    <AppProviders>
      <ProjectSelectionProvider restoreLast={restoreLast}>
        <JourneyStoreProvider>
          <ConversationProvider>
            <RouterProvider router={router} />
          </ConversationProvider>
        </JourneyStoreProvider>
      </ProjectSelectionProvider>
    </AppProviders>
  );
}
