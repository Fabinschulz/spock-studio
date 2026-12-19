import { RefreshButton } from '@/shared/components/ui/molecules';
import type { EngineClient } from '@/shared/api';
import { InlineNotice, SurfaceCard } from '@/shared/components/ui';
import { cyclePath, executionPath } from '@/shared/routing';
import { Button } from '@mariliz/ui-kit';
import { useId } from 'react';

import { activeBlocker, type FollowedCycle } from '../domain/followed-cycle';
import { useCycle } from '../hooks/use-cycle';
import { CycleView } from './detail/cycle-detail';
import styles from './engineering-cycle.module.scss';

interface CycleFollowProps {
  client: EngineClient;
  projectId: string;
  followed: FollowedCycle;
  onShow: (key: string) => void;
  onClose: () => void;
}

/**
 * O ciclo das tarefas de um plano aprovado, na própria conversa: as mesmas etapas, juízes, PR e QA da tela cheia, uma tarefa por vez.
 * Fechar só tira o acompanhamento da tela; a tarefa segue no ciclo.
 */
export function CycleFollow({ client, projectId, followed, onShow, onClose }: CycleFollowProps) {
  const titleId = useId();
  const cycle = useCycle(client, projectId, followed.active);
  const blocker = activeBlocker(followed);
  return (
    <SurfaceCard as="section" aria-labelledby={titleId} className={styles.follow}>
      <header className={styles.followHeader}>
        <h2 id={titleId} className={styles.followTitle}>
          Ciclo de {followed.active}
        </h2>
        <div className={styles.followActions}>
          <RefreshButton busy={cycle.refreshing} busyLabel="Atualizando…" onClick={() => cycle.reload()} />
          {followed.runId ? (
            <Button variant="text" size="small" href={executionPath(followed.runId)}>
              Execução
            </Button>
          ) : null}
          <Button variant="text" size="small" href={cyclePath(followed.active)}>
            Tela cheia
          </Button>
          <Button variant="text" size="small" onClick={onClose}>
            Fechar
          </Button>
        </div>
      </header>
      {followed.targets.length > 1 ? (
        <div className={styles.followTasks} role="group" aria-label="Tarefas do plano, na ordem do cronograma">
          {followed.targets.map(({ key }) => (
            <Button
              key={key}
              type="button"
              size="small"
              variant={key === followed.active ? 'contained' : 'outlined'}
              aria-pressed={key === followed.active}
              onClick={() => onShow(key)}
            >
              {key}
            </Button>
          ))}
        </div>
      ) : null}
      {blocker ? (
        <InlineNotice tone="warning" title="Bloqueada no plano aprovado">
          {blocker} Ela só entra no cronograma quando isso for resolvido no Jira ou no GitHub e o plano for atualizado.
        </InlineNotice>
      ) : null}
      <CycleView client={client} projectId={projectId} cycle={cycle} layout="panel" />
    </SurfaceCard>
  );
}
