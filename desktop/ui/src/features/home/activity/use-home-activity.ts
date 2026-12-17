import { countOpenActivity, useActivityFeed, type ActivityFeed } from '@/features/runs';
import type { EngineClient } from '@/shared/api';
import { useEffect, useMemo, useState } from 'react';

/** O que o motor listou de atividade do projeto, e o que dela espera a pessoa ou está rodando. */
export function useHomeActivity(projectId: string | null) {
  const [feed, setFeed] = useState<ActivityFeed | null>(null);
  const [seenProjectId, setSeenProjectId] = useState(projectId);
  if (projectId !== seenProjectId) {
    setSeenProjectId(projectId);
    setFeed(null);
  }
  const counts = useMemo(() => (feed ? countOpenActivity(feed.tasks) : null), [feed]);
  return { feed, counts, setFeed };
}

/** Só lê: a leitura precisa de um componente porque o hook do feed não pode ser chamado condicionalmente. */
export function HomeActivityReader({
  client,
  onRead
}: {
  client: EngineClient;
  onRead: (feed: ActivityFeed | null) => void;
}) {
  const feedState = useActivityFeed(client);
  useEffect(() => {
    if (feedState.status === 'ready') onRead(feedState.value);
    else if (feedState.status === 'error') onRead(null);
  }, [feedState, onRead]);
  return null;
}
