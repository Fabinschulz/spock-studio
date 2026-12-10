import { countOpenActivity, useActivityFeed, type ActivityCounts } from '@/features/runs';
import type { EngineClient } from '@/shared/api';
import { MetricGrid, MetricItem } from '@/shared/components';
import type { UndoNotice } from '@/shared/hooks';
import { FolderIcon, PlayIcon, TimeOClockIcon } from '@mariliz/ui-kit';
import type { ReactNode } from 'react';

import { RecentActivity } from '../recent-activity';
import styles from './home-overview.module.scss';

interface HomeOverviewProps {
  client: EngineClient;
  /** Sem o motor não há atividade a ler: o resumo mostra só o que o aplicativo sabe sozinho. */
  engineReady: boolean;
  recentProjects: number;
  /** Os projetos recentes, que moram na seleção de projeto. */
  projects: ReactNode;
  /** Os pedidos recentes do projeto aberto, quando há. */
  requests: ReactNode;
  onRemoved: (notice: UndoNotice) => void;
}

/**
 * O resumo e as listas para retomar o trabalho. A atividade é lida uma vez só aqui e alimenta os dois lados: os números
 * do topo e a lista, para um nunca contradizer o outro.
 */
export function HomeOverview({ engineReady, ...rest }: HomeOverviewProps) {
  if (engineReady) return <WithActivity {...rest} />;
  return <Layout recentProjects={rest.recentProjects} projects={rest.projects} requests={rest.requests} />;
}

function WithActivity({ client, onRemoved, ...rest }: Omit<HomeOverviewProps, 'engineReady'>) {
  const feed = useActivityFeed(client);
  const ready = feed.status === 'ready' ? feed.value : null;
  return (
    <Layout
      {...rest}
      counts={ready ? countOpenActivity(ready.tasks) : null}
      activity={ready ? <RecentActivity client={client} feed={ready} onRemoved={onRemoved} /> : null}
    />
  );
}

interface LayoutProps extends Pick<HomeOverviewProps, 'recentProjects' | 'projects' | 'requests'> {
  counts?: ActivityCounts | null;
  activity?: ReactNode;
}

function Layout({ recentProjects, projects, requests, counts = null, activity = null }: LayoutProps) {
  const hasMetrics = recentProjects > 0 || counts !== null;
  return (
    <>
      {hasMetrics ? (
        <MetricGrid aria-label="Resumo do seu trabalho" density="compact">
          {recentProjects > 0 ? (
            <MetricItem label="Projetos recentes" value={recentProjects} icon={<FolderIcon />} />
          ) : null}
          {counts ? (
            <>
              <MetricItem
                label="Esperando você"
                value={counts.waiting}
                icon={<TimeOClockIcon />}
                tone={counts.waiting > 0 ? 'warning' : 'neutral'}
              />
              <MetricItem label="Em andamento" value={counts.running} icon={<PlayIcon />} />
            </>
          ) : null}
        </MetricGrid>
      ) : null}
      <div className={styles.grid}>
        <div className={styles.column}>
          {activity}
          {requests}
        </div>
        <div className={styles.column}>{projects}</div>
      </div>
    </>
  );
}
