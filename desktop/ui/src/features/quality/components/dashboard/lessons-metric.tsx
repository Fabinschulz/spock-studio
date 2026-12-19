import { Disclosure, InlineNotice, MetricGrid, MetricItem } from '@/shared/components';
import type { TraceLessons } from '@/shared/schema';

import styles from '../../quality-page.module.scss';

/** `reappearedApproved` nulo é "sem dado": as entregas de contexto não puderam ser lidas, e isso não é zero. */
export function LessonsMetric({ lessons }: { lessons: TraceLessons | null }) {
  if (lessons === null) {
    return (
      <InlineNotice tone="warning" title="Sem dado">
        O registro de conhecimento não pôde ser lido, então não há como contar as lições deste projeto.
      </InlineNotice>
    );
  }
  const reappeared = lessons.reappearedApproved;
  return (
    <>
      <MetricGrid aria-label="Lições dos agentes" density="compact">
        <MetricItem
          label="Propostas"
          value={lessons.proposed}
          hint={`${lessons.rejected} ${lessons.rejected === 1 ? 'recusada' : 'recusadas'} pela pessoa`}
        />
        <MetricItem label="Esperando a pessoa" value={lessons.waiting} hint={`no máximo ${lessons.limit} de uma vez`} />
        <MetricItem
          label="Aprovadas"
          value={lessons.approved}
          hint={lessons.approved === 1 ? 'aprovada pela pessoa' : 'aprovadas pela pessoa'}
        />
        <MetricItem
          label="Reaparecidas"
          value={reappeared ?? 'Sem dado'}
          hint={
            reappeared === null
              ? 'as entregas de contexto não puderam ser lidas'
              : 'aprovadas que voltaram como evidência em outra sessão'
          }
        />
      </MetricGrid>
      <Disclosure summary="O que conta como reaparecida">
        <p className={styles.note}>
          Reaparecida conta entregas de contexto à IDE depois da aprovação, fora da sessão que propôs. Não conta
          tarefas, e só alcança as entregas que o Spock ainda guarda.
        </p>
      </Disclosure>
    </>
  );
}
