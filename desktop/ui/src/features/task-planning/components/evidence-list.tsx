import { StatusLabel } from '@/shared/components';
import type { PlanItem } from '@/shared/schema';

import { BASIS_HINT, BASIS_LABEL, BASIS_TONE } from '../domain/plan-labels';
import styles from './plan-panel.module.scss';

interface EvidenceListProps {
  evidence: PlanItem['evidence'];
  /** Nome acessível da lista, para o leitor de tela não ler uma lista sem dono. */
  label: string;
}

/** Cada razão do plano com a sua origem: fato do tracker, conferido no projeto ou palpite. A origem é sempre escrita, nunca só cor. */
export function EvidenceList({ evidence, label }: EvidenceListProps) {
  if (evidence.length === 0) return null;
  return (
    <ul className={styles.evidence} aria-label={label}>
      {evidence.map((entry, index) => (
        <li key={`${entry.kind}-${index}`} className={styles.evidenceItem}>
          <span title={BASIS_HINT[entry.basis]}>
            <StatusLabel tone={BASIS_TONE[entry.basis]}>{BASIS_LABEL[entry.basis]}</StatusLabel>
          </span>
          <span>{entry.detail}</span>
        </li>
      ))}
    </ul>
  );
}
