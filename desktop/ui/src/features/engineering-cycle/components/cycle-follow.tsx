import type { EngineClient } from '@/shared/api';
import { SurfaceCard } from '@/shared/components/ui';
import { cyclePath } from '@/shared/routing';
import { Button } from '@mariliz/ui-kit';
import { useId } from 'react';

import type { FollowedCycle } from '../domain/followed-cycle';
import { useCycle } from '../hooks/use-cycle';
import { CycleView } from './cycle-detail';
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
  return (
    <SurfaceCard as="section" aria-labelledby={titleId} className={styles.follow}>
      <header className={styles.followHeader}>
        <h2 id={titleId} className={styles.followTitle}>
          Ciclo de {followed.active}
        </h2>
        <div className={styles.followActions}>
          <Button variant="outlined" size="small" disabled={cycle.refreshing} onClick={() => cycle.reload()}>
            {cycle.refreshing ? 'Atualizando…' : 'Atualizar'}
          </Button>
          <Button variant="text" size="small" href={cyclePath(followed.active)}>
            Tela cheia
          </Button>
          <Button variant="text" size="small" onClick={onClose}>
            Fechar
          </Button>
        </div>
      </header>
      {followed.keys.length > 1 ? (
        <div className={styles.followTasks} role="group" aria-label="Tarefas do plano, na ordem do cronograma">
          {followed.keys.map((key) => (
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
      <CycleView client={client} projectId={projectId} cycle={cycle} />
    </SurfaceCard>
  );
}
