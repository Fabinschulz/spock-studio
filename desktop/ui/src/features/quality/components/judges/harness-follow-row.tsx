import { StatusChip } from '@/shared/components';
import type { ReviewView } from '@/shared/schema';
import type { Tone } from '@mariliz/ui-kit';

import styles from '../../quality-page.module.scss';

type Presentation = { tone: Tone; label: string };

// Não existe "seguido": só o lint do harness e o validate_spec, rodados com autorização, são medidos. O rótulo diz o que passou, nunca que o harness foi seguido.
function presentation(state: ReviewView['harnessFollow']['state']): Presentation {
  if (state === 'not_followed') return { tone: 'danger', label: 'Não seguido' };
  if (state === 'gates_passed') return { tone: 'info', label: 'Gates do harness passaram' };
  if (state === 'no_harness') return { tone: 'neutral', label: 'Sem harness' };
  return { tone: 'warning', label: 'Não medido' };
}

/** O harness que o projeto já tem, junto dos juízes: o que o Spock mediu e o que ele não mede. O texto vem do motor. */
export function HarnessFollowRow({ view }: { view: ReviewView }) {
  const { harnessFollow: line } = view;
  const { tone, label } = presentation(line.state);
  return (
    <li className={styles.judge} aria-label="Harness do projeto">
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
