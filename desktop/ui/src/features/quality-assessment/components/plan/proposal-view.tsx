import { InlineNotice, StatusChip } from '@/shared/components';
import type { PlanDocument, PlanProposal } from '@/shared/schema';
import { plural } from '@/shared/utils';
import { Button } from '@mariliz/ui-kit';

import { stepsOf } from '../../domain/plan-draft';
import styles from '../common/common.module.scss';
import { ProblemList } from './problem-list';

interface ProposalViewProps {
  proposal: PlanProposal | null;
  disabled: boolean;
  onUse: (plan: PlanDocument) => void;
}

export function ProposalView({ proposal, disabled, onUse }: ProposalViewProps) {
  if (proposal === null) {
    return (
      <p className={styles.muted}>
        Nenhum plano gravado no projeto. O agente da sua IDE escreve o plano com{' '}
        <span className={styles.mono}>spock_assessment_plan_prepare</span> e confere com{' '}
        <span className={styles.mono}>spock_assessment_plan_check</span>; o arquivo fica em{' '}
        <span className={styles.mono}>.spock/assessment-plan.json</span>. Gravar o plano não executa nada.
      </p>
    );
  }
  if (!proposal.valid || proposal.plan === null) {
    return (
      <>
        <InlineNotice tone="warning">{`O plano em ${proposal.path} não passa na conferência do Spock. Peça ao agente para corrigi-lo.`}</InlineNotice>
        <ProblemList problems={proposal.problems} />
      </>
    );
  }
  const plan = proposal.plan;
  return (
    <>
      <div className={styles.counts}>
        <StatusChip tone="success">Passa na conferência</StatusChip>
        <StatusChip>{plural(plan.scenarios.length, 'cenário', 'cenários')}</StatusChip>
        <StatusChip>{plural(stepsOf(plan), 'passo', 'passos')}</StatusChip>
      </div>
      <p className={styles.muted}>
        {`Gravado em ${proposal.path}. É só uma proposta: usá-lo o coloca no editor abaixo, onde você revisa, edita e salva.`}
      </p>
      <div className={styles.actions}>
        <Button type="button" variant="outlined" size="small" disabled={disabled} onClick={() => onUse(plan)}>
          Usar este plano
        </Button>
      </div>
    </>
  );
}
