import type { PlanDocument } from '@/shared/schema';
import { Checkbox } from '@mariliz/ui-kit';

import { writesOf } from '../../domain/plan-draft';
import styles from '../common/common.module.scss';

interface WriteConfirmationsProps {
  plan: PlanDocument;
  confirmed: string[];
  onConfirm: (scenarioId: string, value: boolean) => void;
}

/** Os cenários que escrevem na aplicação só rodam com a confirmação da pessoa, um a um. */
export function WriteConfirmations({ plan, confirmed, onConfirm }: WriteConfirmationsProps) {
  const writes = writesOf(plan);
  const scenarioIds = [...new Set(writes.map((write) => write.scenarioId))];
  if (scenarioIds.length === 0) return null;
  return (
    <fieldset className={styles.confirmations}>
      <legend>Cenários que escrevem na aplicação</legend>
      <p className={styles.muted}>
        Estes cenários só rodam se você os confirmar. Os que você não marcar ficam sem executar.
      </p>
      {scenarioIds.map((scenarioId) => {
        const scenario = plan.scenarios.find((item) => item.id === scenarioId);
        const declared = writes.filter((write) => write.scenarioId === scenarioId);
        return (
          <Checkbox
            key={scenarioId}
            label={`Confirmo ${scenario?.title ?? scenarioId}: ${declared.map((write) => `${write.method} ${write.path}`).join(', ')}`}
            checked={confirmed.includes(scenarioId)}
            onChange={(_, checked) => onConfirm(scenarioId, checked)}
          />
        );
      })}
    </fieldset>
  );
}
