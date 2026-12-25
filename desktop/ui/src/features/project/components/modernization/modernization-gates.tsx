import { ConfirmGate, InlineNotice, StatusBadge } from '@/shared/components';
import type { ModernizationStepGates } from '@/shared/schema';
import { formatEngineDate } from '@/shared/utils';
import { Button } from '@mariliz/ui-kit';

import { GATE_LABEL, GATE_STATUS, gateTally } from '../../domain/modernization-gates';
import { SUPPORT_ICON, type StepState } from './modernization-labels';
import styles from './modernization.module.scss';

/**
 * Os quatro portões do passo que entrega uma funcionalidade, cada um com o motivo que o motor deu, e a conclusão do passo.
 * Concluir é ação da pessoa e pede confirmação; o motor confere os portões de novo na hora e recusa se algum não passa.
 */
export function StepGates({
  stepId,
  gates,
  state,
  busy,
  completing,
  onComplete
}: {
  stepId: string;
  gates: ModernizationStepGates;
  state: StepState | undefined;
  busy: boolean;
  completing: boolean;
  onComplete: () => void;
}) {
  const completion = state?.completion ?? null;

  return (
    <section className={styles.gates} aria-label={`Portões de ${stepId}`}>
      <div className={styles.groupHead}>
        <h4 className={styles.gatesTitle}>Portões para concluir</h4>
        <span className={styles.groupHint}>{gateTally(gates)}</span>
      </div>
      {gates.linkReason ? <InlineNotice tone="warning">{gates.linkReason}</InlineNotice> : null}
      <ul className={styles.gateList}>
        {gates.gates.map((gate) => {
          const status = GATE_STATUS[gate.status];
          return (
            <li key={gate.id} className={styles.gate}>
              <span className={styles.gateHead}>
                <span className={styles.gateName}>{GATE_LABEL[gate.id]}</span>
                <StatusBadge tone={status.tone} icon={SUPPORT_ICON[status.tone]} variant="label">
                  {status.label}
                </StatusBadge>
              </span>
              {/* Sem a paridade lida, três portões ficam sem dado pelo mesmo motivo: ele já está dito acima, uma vez. */}
              {gate.reason === gates.linkReason ? null : <span className={styles.lead}>{gate.reason}</span>}
            </li>
          );
        })}
      </ul>
      {completion ? (
        <p className={styles.lead}>
          Concluído em {formatEngineDate(completion.completedAt)} e registrado nas decisões do projeto.
        </p>
      ) : gates.completable ? (
        <ConfirmGate
          label={`Concluir ${stepId}`}
          confirmLabel="Concluir"
          cancelLabel="Voltar"
          busy={busy || completing}
          message={`O passo ${stepId} fica concluído e registrado nas decisões do projeto. O agente não volta a executá-lo.`}
          onConfirm={onComplete}
        >
          {(ask) => (
            <div className={styles.decideActions}>
              <Button type="button" variant="contained" size="small" disabled={busy} loading={completing} onClick={ask}>
                {completing ? `Concluindo ${stepId}…` : `Concluir ${stepId}`}
              </Button>
            </div>
          )}
        </ConfirmGate>
      ) : gates.linkReason ? null : (
        <InlineNotice tone="info" title="Ainda não dá para concluir">
          {gates.blocked}
        </InlineNotice>
      )}
    </section>
  );
}
