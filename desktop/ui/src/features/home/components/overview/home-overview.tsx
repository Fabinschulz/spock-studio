import { useActivityFeed, type ActivityFeed } from '@/features/runs';
import type { EngineClient } from '@/shared/api';
import { AppIcon, MetricGrid, MetricItem } from '@/shared/components';
import type { UndoNotice } from '@/shared/hooks';

import type { ReactNode } from 'react';

import { RecentActivity } from '../recent-activity/recent-activity';
import styles from './home-overview.module.scss';

interface HomeOverviewProps {
  client: EngineClient;
  engineReady: boolean;
  activityFeed?: ActivityFeed | null;
  recentProjects: number;
  projects: ReactNode;
  requests: ReactNode;
  onRemoved: (notice: UndoNotice) => void;
}

export function HomeOverview({ engineReady, activityFeed, client, ...rest }: HomeOverviewProps) {
  if (!engineReady) {
    return <Layout recentProjects={rest.recentProjects} projects={rest.projects} requests={rest.requests} />;
  }
  if (activityFeed !== undefined) {
    return (
      <Layout
        recentProjects={rest.recentProjects}
        projects={rest.projects}
        requests={rest.requests}
        activity={
          activityFeed ? <RecentActivity client={client} feed={activityFeed} onRemoved={rest.onRemoved} /> : null
        }
      />
    );
  }
  return <WithActivity client={client} {...rest} />;
}

function WithActivity({ client, onRemoved, ...rest }: Omit<HomeOverviewProps, 'engineReady' | 'activityFeed'>) {
  const feed = useActivityFeed(client);
  const ready = feed.status === 'ready' ? feed.value : null;
  return (
    <Layout {...rest} activity={ready ? <RecentActivity client={client} feed={ready} onRemoved={onRemoved} /> : null} />
  );
}

interface LayoutProps extends Pick<HomeOverviewProps, 'recentProjects' | 'projects' | 'requests'> {
  activity?: ReactNode;
}

function Layout({ recentProjects, projects, requests, activity = null }: LayoutProps) {
  const hasMetrics = recentProjects > 0;
  return (
    <>
      {hasMetrics ? (
        <MetricGrid aria-label="Resumo do seu trabalho" density="compact">
          <MetricItem
            label="Projetos recentes"
            value={recentProjects}
            icon={<AppIcon name="project" size="inherit" />}
          />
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
