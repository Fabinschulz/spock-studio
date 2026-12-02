import { Disclosure, StatusGlyph } from '@/shared/components/ui';

import styles from './participants-section.module.scss';
import type { ParticipantsSectionProps } from './types';

/** Quem participa fica recolhido: o Resumo e a Atividade respondem primeiro. */
export function ParticipantsSection({ participants }: ParticipantsSectionProps) {
  return (
    <Disclosure summary={`Participantes (${participants.length})`}>
      <ul className={styles.actors}>
        {participants.map((p) => (
          <li key={p.id} className={styles.actor}>
            <StatusGlyph state={p.glyph} label={p.state} />
            <div className={styles.text}>
              <p className={styles.name}>{p.name}</p>
              <p className={styles.state}>{p.state}</p>
              {p.activity ? <p className={styles.activity}>{p.activity}</p> : null}
              {p.note ? <p className={styles.note}>{p.note}</p> : null}
            </div>
          </li>
        ))}
      </ul>
    </Disclosure>
  );
}
