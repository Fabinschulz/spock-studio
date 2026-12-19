import { StatusChip } from '@/shared/components';
import { Button } from '@mariliz/ui-kit';

import { shortHash } from '../../domain/labels';
import styles from './plan.module.scss';
import commonStyles from '../common/common.module.scss';

interface ApprovalStripProps {
  approved: boolean;
  dirty: boolean;
  closed: boolean;
  hash: string;
  version: number | null;
  onGo: () => void;
}

export function ApprovalStrip({ approved, dirty, closed, hash, version, onGo }: ApprovalStripProps) {
  return (
    <div className={styles.approvalStrip} role="region" aria-label="Aprovação do plano">
      {dirty ? (
        <StatusChip tone="warning">Alterações sem salvar</StatusChip>
      ) : approved ? (
        <StatusChip tone="success">Aprovado nesta tela</StatusChip>
      ) : (
        <StatusChip tone="warning">Sem aprovação</StatusChip>
      )}
      <span className={commonStyles.muted}>
        {`Plano salvo, impressão ${shortHash(hash)}${version ? ` · versão ${version} já aprovada antes` : ' · ainda sem versão aprovada'}`}
      </span>
      <span className={commonStyles.stageSpacer} />
      {closed ? null : (
        <Button type="button" variant="outlined" size="small" onClick={onGo}>
          {approved ? 'Ir para Executar' : 'Ir para a aprovação'}
        </Button>
      )}
    </div>
  );
}
