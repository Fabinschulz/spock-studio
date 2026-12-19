import type { PlanProblem } from '@/shared/schema';
import { plural } from '@/shared/utils';

import styles from '../common/common.module.scss';

export function ProblemList({ problems }: { problems: PlanProblem[] }) {
  return (
    <div role="alert">
      <p className={styles.muted}>{plural(problems.length, 'problema no plano', 'problemas no plano')}:</p>
      <ul className={styles.problems}>
        {problems.map((problem, index) => (
          <li key={`${problem.where}-${problem.code}-${index}`}>
            <span className={styles.mono}>{problem.where}</span>
            {`: ${problem.message}`}
          </li>
        ))}
      </ul>
    </div>
  );
}
