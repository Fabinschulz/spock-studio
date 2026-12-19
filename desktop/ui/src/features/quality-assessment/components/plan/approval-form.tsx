import { InlineNotice, SelectInput } from '@/shared/components';
import type { AssessmentView, StoredPlan, TestDataView } from '@/shared/schema';
import { plural } from '@/shared/utils';
import { Button, Checkbox } from '@mariliz/ui-kit';

import { dataReady, type DataApprovalState } from '../../domain/data-approval';
import { shortHash } from '../../domain/labels';
import { stepsOf, usesSecrets } from '../../domain/plan-draft';
import { BROWSER_VIEWPORTS, viewportLabel } from '../../domain/viewports';
import styles from '../common/common.module.scss';
import { DataApproval } from '../data/data-approval';
import { WriteConfirmations } from './write-confirmations';

interface ApprovalFormProps {
  plan: StoredPlan;
  view: AssessmentView;
  closed: boolean;
  environmentReady: boolean;
  approved: boolean;
  confirmed: string[];
  liveView: boolean;
  onLiveView: (value: boolean) => void;
  viewport: string;
  onViewport: (value: string) => void;
  busy: boolean;
  error: string | null;
  dataView: TestDataView | null;
  dataApproval: DataApprovalState;
  onDataApproval: (approval: DataApprovalState) => void;
  onApprove: (value: boolean) => void;
  onConfirm: (scenarioId: string, value: boolean) => void;
  onRun: () => void;
}

/** Aprovar o plano salvo e mandar executar: os avisos do que falta, as confirmações, as opções da execução e o botão. */
export function ApprovalForm({
  plan,
  view,
  closed,
  environmentReady,
  approved,
  confirmed,
  liveView,
  onLiveView,
  viewport,
  onViewport,
  busy,
  error,
  dataView,
  dataApproval,
  onDataApproval,
  onApprove,
  onConfirm,
  onRun
}: ApprovalFormProps) {
  const needsCredentials = usesSecrets(plan.plan) && !view.credentials.provided;
  const blocked = closed || !environmentReady;

  return (
    <>
      <p className={styles.muted}>
        {`Plano salvo com ${plural(plan.plan.scenarios.length, 'cenário', 'cenários')} e ${plural(stepsOf(plan.plan), 'passo', 'passos')}. Impressão ${shortHash(plan.hash)}: se o plano mudar depois da sua aprovação, ele não roda.`}
      </p>
      {!environmentReady ? (
        <InlineNotice tone="warning">
          O ambiente ainda não passou na conferência. Confira o endereço na aba Resumo antes de executar.
        </InlineNotice>
      ) : null}
      {needsCredentials ? (
        <InlineNotice tone="warning">
          O plano usa o usuário ou a senha de teste e elas não foram informadas. Informe-as na aba Resumo; sem elas, os
          cenários que as usam ficam bloqueados.
        </InlineNotice>
      ) : null}
      <WriteConfirmations plan={plan.plan} confirmed={confirmed} onConfirm={onConfirm} />
      <Checkbox
        label={`Li o plano acima e aprovo a execução dele (impressão ${shortHash(plan.hash)})`}
        checked={approved}
        disabled={blocked}
        onChange={(_, checked) => onApprove(checked)}
      />
      <Checkbox
        label="Acompanhar a página ao vivo durante a execução"
        description="Mostra um quadro da página a cada passo, com campos de texto cobertos. Só na memória: não entra no relatório."
        checked={liveView}
        disabled={blocked}
        onChange={(_, checked) => onLiveView(checked)}
      />
      <SelectInput
        label="Tamanho da janela do navegador"
        value={viewport}
        disabled={blocked}
        onChange={(event) => onViewport(String(event.target.value))}
        options={BROWSER_VIEWPORTS.map((item) => ({ label: viewportLabel(item), value: item.id }))}
      />
      <p className={styles.muted}>
        Vale para esta execução toda. Um layout que muda com a largura só é visto neste tamanho, e o relatório diz qual
        foi.
      </p>
      {dataView ? (
        <DataApproval data={dataView} approval={dataApproval} disabled={blocked} onChange={onDataApproval} />
      ) : null}
      {error ? <InlineNotice tone="danger">{error}</InlineNotice> : null}
      <div className={styles.actions}>
        <Button
          type="button"
          variant="contained"
          disabled={!approved || !dataReady(dataView, dataApproval) || blocked || busy}
          onClick={onRun}
        >
          {busy ? 'Iniciando…' : 'Executar o plano aprovado'}
        </Button>
      </div>
    </>
  );
}
