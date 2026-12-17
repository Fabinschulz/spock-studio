import { RecentBoots, type BootApi } from '@/features/boot';
import { RecentProjectsList } from '@/features/project-selection';
import type { ActivityFeed } from '@/features/runs';
import type { EngineClient } from '@/shared/api';
import type { UndoNotice } from '@/shared/hooks';
import type { BootRecord } from '@/shared/schema';

import { HomeOverview } from './home-overview';

interface HomeHistoryPanelProps {
  client: EngineClient;
  engineReady: boolean;
  activityFeed: ActivityFeed | null;
  /** Quantos projetos recentes há; sem projeto aberto, a lista deles é o que a Home oferece. */
  projectId: string | null;
  recentProjects: number;
  bootApi: BootApi | null;
  busy: boolean;
  /** O resultado à vista: a lista de pedidos relê quando ele muda. */
  resultBootId: string | null;
  onResume: (bootId: string) => Promise<BootRecord | null>;
  onOpen: (bootId: string) => Promise<unknown>;
  onRemoved: (notice: UndoNotice) => void;
  /** Quem escolhe um pedido antigo sai do painel que o mostrava. */
  onPicked?: () => void;
}

/** O que veio antes: atividade recente, os pedidos do projeto aberto e, sem projeto, os projetos recentes. */
export function HomeHistoryPanel({
  client,
  engineReady,
  activityFeed,
  projectId,
  recentProjects,
  bootApi,
  busy,
  resultBootId,
  onResume,
  onOpen,
  onRemoved,
  onPicked
}: HomeHistoryPanelProps) {
  return (
    <HomeOverview
      client={client}
      engineReady={engineReady}
      activityFeed={engineReady ? activityFeed : undefined}
      recentProjects={projectId ? 0 : recentProjects}
      onRemoved={onRemoved}
      projects={projectId ? null : <RecentProjectsList onRemoved={onRemoved} />}
      requests={
        bootApi && projectId ? (
          <RecentBoots
            api={bootApi}
            projectId={projectId}
            busy={busy}
            refreshKey={resultBootId}
            onResume={(bootId) => {
              onPicked?.();
              return onResume(bootId);
            }}
            onOpen={(bootId) => {
              onPicked?.();
              return onOpen(bootId);
            }}
            onRemoved={onRemoved}
          />
        ) : null
      }
    />
  );
}
