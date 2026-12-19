import { InlineNotice } from '@/shared/components';
import type { TestDataView } from '@/shared/schema';
import { plural } from '@/shared/utils';
import { Checkbox } from '@mariliz/ui-kit';

import type { DataApprovalState } from '../../domain/data-approval';
import { isolationLabel } from '../../domain/data-labels';
import { shortHash } from '../../domain/labels';
import styles from '../common/common.module.scss';

interface DataApprovalProps {
  data: TestDataView;
  approval: DataApprovalState;
  disabled: boolean;
  onChange: (approval: DataApprovalState) => void;
}

/**
 * Escrever no banco de teste é outra aprovação, presa à impressão do plano de dados: mudar o plano de dados troca a impressão
 * e a aprovação deixa de valer. Aparece só quando a avaliação tem plano de dados.
 */
export function DataApproval({ data, approval, disabled, onChange }: DataApprovalProps) {
  const plan = data.plan;
  if (!plan || !data.target) return null;
  const approved = approval.approvedHash === plan.hash;
  const shared = data.target.isolation === 'shared';

  return (
    <fieldset className={styles.confirmations}>
      <legend>Dados de teste no banco</legend>
      <p className={styles.muted}>
        {`O Spock vai inserir ${plural(plan.plan.operations.length, 'linha', 'linhas')} no banco de teste ${data.target.connectionId}${data.engine ? ` (${data.engine})` : ''} antes dos cenários e apagar só essas linhas depois. ${isolationLabel(data.target.isolation)}.`}
      </p>
      {data.isolationStatement ? (
        <InlineNotice tone={shared ? 'warning' : 'info'}>{data.isolationStatement}</InlineNotice>
      ) : null}
      {data.writeCredentialRequired && !data.writeCredentials.provided ? (
        <InlineNotice tone="warning">
          O banco é de rede e a credencial de escrita não foi informada. Informe-a na aba Dados de teste; sem ela a
          execução não roda.
        </InlineNotice>
      ) : null}
      {data.cleanable > 0 ? (
        <InlineNotice tone="warning">
          Há linhas de uma execução anterior que ainda não foram apagadas. Apague-as na aba Dados de teste antes de
          executar de novo.
        </InlineNotice>
      ) : null}
      <Checkbox
        label={`Li o plano de dados e aprovo que o Spock escreva no banco de teste (impressão ${shortHash(plan.hash)})`}
        checked={approved}
        disabled={disabled}
        onChange={(_, checked) =>
          onChange({ approvedHash: checked ? plan.hash : null, acceptShared: approval.acceptShared })
        }
      />
      {shared ? (
        <Checkbox
          label="Sei que nada separa os dados de teste dos demais neste banco"
          checked={approval.acceptShared}
          disabled={disabled}
          onChange={(_, checked) => onChange({ approvedHash: approval.approvedHash, acceptShared: checked })}
        />
      ) : null}
    </fieldset>
  );
}
