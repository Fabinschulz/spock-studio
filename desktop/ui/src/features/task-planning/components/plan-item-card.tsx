import { StatusLabel } from '@/shared/components';
import type { PlanItem } from '@/shared/schema';
import { Button } from '@mariliz/ui-kit';

import {
  CLASSIFICATION_LABEL,
  CLASSIFICATION_TONE,
  RISK_LEVEL_LABEL,
  RISK_LEVEL_TONE,
  isGuessOnly,
  itemReadings
} from '../domain/plan-labels';
import { EvidenceList } from './evidence-list';
import styles from './plan-panel.module.scss';

interface PlanItemCardProps {
  item: PlanItem;
  /** Falso quando é a última tarefa do plano ou há uma operação em curso. */
  removable: boolean;
  onRemove: (key: string) => void;
}

const keysLine = (label: string, keys: readonly string[]) =>
  keys.length > 0 ? (
    <div className={styles.relation}>
      <dt>{label}</dt>
      <dd>{keys.join(', ')}</dd>
    </div>
  ) : null;

function estimateText(estimate: PlanItem['estimate']): string {
  if (estimate.status === 'not_estimated') return `Sem estimativa${estimate.reason ? `: ${estimate.reason}` : ''}`;
  const range = estimate.low !== null && estimate.high !== null ? ` (entre ${estimate.low} e ${estimate.high} h)` : '';
  return `${estimate.hours ?? '?'} h${range}, de ${estimate.samples} tarefas parecidas`;
}

/** Uma tarefa do plano: a classe com a razão e a evidência, as ligações com as outras, o paralelismo, os riscos e a estimativa. */
export function PlanItemCard({ item, removable, onRemove }: PlanItemCardProps) {
  const guess = isGuessOnly(item.evidence);
  const { blockersAsReason, risks } = itemReadings(item);
  const blockers =
    item.blockers.length > 0 ? (
      <ul className={styles.blockers} aria-label={`O que bloqueia ${item.key}`}>
        {item.blockers.map((blocker, index) => (
          <li key={`${blocker.kind}-${index}`}>
            <p className={styles.blockerReason}>{blocker.reason}</p>
            <EvidenceList evidence={blocker.evidence} label={`Evidências do bloqueio de ${item.key}`} />
          </li>
        ))}
      </ul>
    ) : null;
  return (
    <li className={styles.item}>
      <div className={styles.itemHead}>
        <span className={styles.itemKey}>{item.key}</span>
        <StatusLabel tone={CLASSIFICATION_TONE[item.classification]}>
          {CLASSIFICATION_LABEL[item.classification]}
        </StatusLabel>
        <Button
          variant="text"
          size="small"
          className={styles.itemRemove}
          disabled={!removable}
          onClick={() => onRemove(item.key)}
          aria-label={`Tirar ${item.key} do plano`}
        >
          Tirar do plano
        </Button>
      </div>
      <p className={styles.itemTitle}>{item.title}</p>
      {blockersAsReason ? (
        blockers
      ) : (
        <>
          <p className={styles.reason}>
            {item.reason}
            {guess ? ' Só há palpite por trás desta classificação.' : ''}
          </p>
          <EvidenceList evidence={item.evidence} label={`Evidências de ${item.key}`} />
          {blockers}
        </>
      )}

      <dl className={styles.relations}>
        {keysLine('Depende de', item.dependsOn)}
        {keysLine('Libera', item.enables)}
        {keysLine('Conflita com', item.conflictsWith)}
        {keysLine('Relacionada a', item.relatedTo)}
        <div className={styles.relation}>
          <dt>Paralelo</dt>
          <dd>
            {item.parallel.allowed ? 'Pode andar em paralelo' : 'Não vai em paralelo'}: {item.parallel.reason}
          </dd>
        </div>
        <div className={styles.relation}>
          <dt>Estimativa</dt>
          <dd>{estimateText(item.estimate)}</dd>
        </div>
      </dl>

      {risks.length > 0 ? (
        <ul className={styles.risks} aria-label={`Riscos de ${item.key}`}>
          {risks.map((risk, index) => (
            <li key={`${risk.kind}-${index}`}>
              <StatusLabel tone={RISK_LEVEL_TONE[risk.level]}>
                Risco {RISK_LEVEL_LABEL[risk.level].toLowerCase()}
              </StatusLabel>{' '}
              {risk.detail}
              <EvidenceList evidence={risk.evidence} label={`Evidências do risco de ${item.key}`} />
            </li>
          ))}
        </ul>
      ) : null}
    </li>
  );
}
