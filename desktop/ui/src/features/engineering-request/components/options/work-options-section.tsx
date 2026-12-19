import { useFormContext } from '@mariliz/ui-kit';

import { AppIcon } from '@/shared/components';

import { optionsSummary } from '../../domain/goal-examples';
import { APPROVAL_OPTION, IMPACT_OPTION, WRITE_GUARANTEE } from '../../domain/request-options';
import { RequestSection } from '../request-section';
import { ToggleCard } from './toggle-card';
import styles from './work-options-section.module.scss';

/** As duas escolhas que mudam o comportamento, à vista, e a garantia que não depende de nenhuma delas. */
export function WorkOptionsSection() {
  const { watch } = useFormContext();
  const summary = optionsSummary({
    impact: Boolean(watch('impact')),
    requiresApproval: Boolean(watch('requiresApproval'))
  });

  return (
    <RequestSection icon={<AppIcon name="run" size="inherit" />} title="Como o Spock vai trabalhar">
      <div className={styles.cards}>
        <ToggleCard name="impact" copy={IMPACT_OPTION} />
        <ToggleCard name="requiresApproval" copy={APPROVAL_OPTION} />
      </div>
      <p className={styles.guarantee}>
        <span className={styles.lock} aria-hidden="true">
          <AppIcon name="secure" size="inherit" />
        </span>
        {WRITE_GUARANTEE}
      </p>
      <p className={styles.summary}>Resumo: {summary}.</p>
    </RequestSection>
  );
}
