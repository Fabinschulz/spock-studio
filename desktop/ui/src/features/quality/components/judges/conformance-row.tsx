import { StatusChip } from '@/shared/components';
import type { Review, ReviewView } from '@/shared/schema';
import type { Tone } from '@mariliz/ui-kit';

import styles from '../../quality-page.module.scss';

type Presentation = { tone: Tone; label: string };

// Rodar não é aprovar: o tom nunca é de sucesso, e quem não rodou aparece como aviso.
function presentation(state: ReviewView['conformanceLine']['state'], review: Review): Presentation {
  if (state === 'not_run') return { tone: 'warning', label: 'Não rodou' };
  if (state === 'not_checked') return { tone: 'neutral', label: 'Não verificada' };
  return (review.conformance?.findings.length ?? 0) > 0
    ? { tone: 'warning', label: 'Rodou, a conferir' }
    : { tone: 'info', label: 'Rodou' };
}

/** A conformidade com o Harness, junto dos juízes: o estado, os números e o aviso do que ela mede. O texto vem do motor. */
export function ConformanceRow({ view }: { view: ReviewView }) {
  const { conformanceLine: line, review } = view;
  const { tone, label } = presentation(line.state, review);
  return (
    <li className={styles.judge} aria-label="Conformidade com o Harness">
      <div className={styles.findingHead}>
        <StatusChip tone={tone}>{label}</StatusChip>
        <strong>{line.headline}</strong>
      </div>
      {line.details.map((text) => (
        <p key={text} className={styles.advice}>
          {text}
        </p>
      ))}
      <p className={styles.provenance}>{line.notice}</p>
    </li>
  );
}
