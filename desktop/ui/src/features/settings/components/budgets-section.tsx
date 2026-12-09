import { PageSection, Term } from '@/shared/components';
import type { ModelBudget, ModelConnection } from '@/shared/schema';

import type { Feedback } from '../hooks/use-model-settings';
import { BudgetCard } from './budget-card';
import styles from './budgets-section.module.scss';

interface BudgetsSectionProps {
  connection: ModelConnection;
  busy: boolean;
  feedback: Feedback | null;
  onSave: (budget: ModelBudget, tokens: number | null) => Promise<boolean>;
}

/** Um cartão por finalidade, lado a lado enquanto couberem: cada teto se lê e se edita sozinho. */
export function BudgetsSection({ connection, busy, feedback, onSave }: BudgetsSectionProps) {
  return (
    <PageSection
      title="Limite de gasto por execução"
      description={
        <>
          Teto de <Term id="token">tokens</Term> por execução (ida e volta). Se acabar, o resto segue sem o modelo.
        </>
      }
    >
      <ul className={styles.budgets}>
        {connection.budgets.map((budget) => (
          <BudgetCard key={budget.purpose} budget={budget} busy={busy} feedback={feedback} onSave={onSave} />
        ))}
      </ul>
    </PageSection>
  );
}
