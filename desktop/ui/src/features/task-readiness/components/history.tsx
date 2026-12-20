import { Disclosure } from '@/shared/components/ui';
import type { TaskReadinessView } from '@/shared/schema';

import { formatMoment, STATE_LABEL, TRIGGER_LABEL } from '../domain/labels';
import styles from './task-readiness.module.scss';

/** Cada rodada fica: nada é apagado, então dá para ver quando a tarefa foi impedida, o que foi respondido e quando ela foi liberada. */
export function History({ view }: { view: TaskReadinessView }) {
  if (view.history.length === 0) return null;
  return (
    <Disclosure summary={`Histórico (${view.history.length} ${view.history.length === 1 ? 'rodada' : 'rodadas'})`}>
      <ol className={styles.history} aria-label="Rodadas da avaliação">
        {[...view.history].reverse().map((item) => (
          <li key={item.round}>
            <strong>Rodada {item.round}</strong>
            {' · '}
            {TRIGGER_LABEL[item.trigger] ?? item.trigger}
            {' · '}
            {formatMoment(item.at)}
            <span className={styles.answerText}>
              {STATE_LABEL[item.state]}: {item.blockingOpen}{' '}
              {item.blockingOpen === 1 ? 'pergunta obrigatória' : 'perguntas obrigatórias'} em aberto. Abriu{' '}
              {item.opened.length}, fechou {item.closed.length}.
            </span>
          </li>
        ))}
      </ol>
    </Disclosure>
  );
}
