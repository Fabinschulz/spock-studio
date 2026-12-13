import { QaHandoffCard, qaPrefillState } from '@/features/qa-handoff';
import { InlineNotice } from '@/shared/components/ui';
import { cyclePath, pathTo, returnState } from '@/shared/routing';
import { useNavigate } from 'react-router';

import styles from '../engineering-cycle.module.scss';
import type { StageContentProps } from './types';

/**
 * Só o cartão da passagem para o QA já existente, que lê a worktree da tarefa. Quando ele não se aplica (a mudança não toca a interface ou
 * ainda não há worktree), a etapa diz isso em vez de ficar em branco.
 */
export function QaContent({ client, projectId, snapshot, onChanged }: StageContentProps) {
  const navigate = useNavigate();
  const { task } = snapshot.result;
  if (!task.branch)
    return (
      <InlineNotice tone="info">
        Esta tarefa ainda não tem branch ligada, então não há worktree para o Spock ler. A passagem para o QA nasce da
        mudança real, não do ticket.
      </InlineNotice>
    );
  return (
    <>
      <QaHandoffCard
        client={client}
        projectId={projectId}
        branch={task.branch}
        onRead={onChanged}
        fallback={
          <InlineNotice tone="info">
            O Spock leu a worktree e não há interface a validar (ou a worktree ainda não existe). Nada é inventado: sem
            tela afetada, não há cenário sugerido.
          </InlineNotice>
        }
        onOpenQa={(prefill) =>
          navigate(pathTo('qualityAssessments'), {
            state: {
              ...returnState({ to: 'cycle', label: 'o ciclo da tarefa', path: cyclePath(task.key) }),
              ...qaPrefillState(prefill)
            }
          })
        }
      />
      <p className={styles.muted}>
        O QA de interface só roda o plano que você aprovar na tela de Avaliações. O resultado volta para cá como
        relatório ligado à tarefa.
      </p>
    </>
  );
}
