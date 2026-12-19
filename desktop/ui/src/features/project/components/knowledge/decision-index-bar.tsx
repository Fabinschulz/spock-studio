import type { KnowledgeMemory } from '@/shared/schema';
import { cn } from '@/shared/utils';

import { decisionSegments } from '../../domain/knowledge-overview';
import styles from './decision-index-bar.module.scss';

/**
 * Como as decisões registradas estão no índice, numa barra e numa legenda com número e nome: a barra só reforça, quem lê a
 * legenda (ou o leitor de tela) tem tudo. Só contagens que o motor já manda; a lista das decisões não vem dele ainda.
 */
export function DecisionIndexBar({ memory }: { memory: KnowledgeMemory }) {
  const segments = decisionSegments(memory);
  if (segments.length === 0) return null;
  return (
    <div className={styles.wrap}>
      <div className={styles.bar} aria-hidden="true">
        {segments.map((segment) => (
          <span
            key={segment.id}
            className={cn(styles.segment, styles[segment.id])}
            style={{ flexGrow: segment.count }}
          />
        ))}
      </div>
      <ul className={styles.legend} aria-label="Decisões por estado no índice">
        {segments.map((segment) => (
          <li key={segment.id} className={styles.item}>
            <span className={cn(styles.swatch, styles[segment.id])} aria-hidden="true" />
            {segment.label}: {segment.count}
          </li>
        ))}
      </ul>
    </div>
  );
}
