import { ErrorState, PageSection } from '@/shared/components/ui';
import type { WorkflowSnapshot } from '@/shared/schema';
import { Button } from '@mariliz/ui-kit';
import type { ReactNode } from 'react';

import { APPROVAL_ANCHOR, RESULT_ANCHOR } from '../../domain/execution-anchors';
import type { ExecutionGlanceCounts } from '../../domain/execution-readings';
import type { PendingApproval } from '../../domain/run-timeline';
import type { useApproval } from '../../hooks/use-approval';
import type { Undo } from '../../hooks/use-undo';
import { ExecutionGlance } from '../activity/execution-glance';
import { ApproveButton } from '../approval/approve-button';
import { ProposedActions } from '../approval/proposed-actions';
import { UndoActions } from '../approval/undo-actions';
import { ActionOutcomes, FailureNotice, ImpactSection } from './result-sections';
import styles from './result-panels.module.scss';

/** Os gestos de aprovar que o hook de aprovação entrega à tela. */
type Approval = ReturnType<typeof useApproval>;

interface ResultPanelsProps {
  result: WorkflowSnapshot['result'];
  error: string | null;
  onRetry: () => void;
  /** Quantas limitações afetam o resultado; o aviso só aparece quando há aba de Evidências para onde levar. */
  affectingLimitations: number;
  /** As dependências dos arquivos que o impacto cita, já prontas para entrar abaixo do impacto; `null` quando não há o que mapear. */
  impactDependencies: ReactNode;
  hasEvidenceTab: boolean;
  onOpenEvidence: () => void;
  /** Os números de relance; `null` quando a execução ainda não registrou nada que contar. */
  glance: ExecutionGlanceCounts | null;
  awaitingApproval: boolean;
  pending: PendingApproval | null;
  approval: Approval;
  undo: Undo;
  onRevert: () => void;
}

/** O resultado da análise e a decisão de quem aprova: impacto, ações propostas, o que foi executado e como desfazer. */
export function ResultPanels({
  result,
  error,
  onRetry,
  affectingLimitations,
  impactDependencies,
  hasEvidenceTab,
  onOpenEvidence,
  glance,
  awaitingApproval,
  pending,
  approval,
  undo,
  onRevert
}: ResultPanelsProps) {
  const { busy, chosen, toggle, approve, offersRule, ruleEnabled, alwaysAllow, toggleAlwaysAllow } = approval;
  const hasActions = pending !== null && pending.actions.length > 0;

  return (
    <>
      {result?.summary ? <p>{result.summary}</p> : null}
      {affectingLimitations > 0 && hasEvidenceTab ? (
        <p className={styles.limitationsPointer}>
          {affectingLimitations === 1
            ? '1 limitação afeta o resultado.'
            : `${affectingLimitations} limitações afetam o resultado.`}{' '}
          <Button type="button" variant="text" size="small" onClick={onOpenEvidence}>
            Ver em Evidências e avaliação
          </Button>
        </p>
      ) : null}
      {error ? <ErrorState onRetry={onRetry}>{error}</ErrorState> : null}

      {glance ? <ExecutionGlance counts={glance} /> : null}

      {result?.error ? <FailureNotice error={result.error} /> : null}

      {result?.impact || result?.dependencyGraph ? (
        <div id={RESULT_ANCHOR} tabIndex={-1} className={styles.anchor}>
          {result.impact ? (
            <ImpactSection impact={result.impact} dependencies={impactDependencies} />
          ) : (
            // O impacto não vai para o disco: depois de um reinício só as dependências gravadas voltam, e sem título parecem soltas.
            <PageSection title="Impacto técnico">{impactDependencies}</PageSection>
          )}
        </div>
      ) : null}

      {awaitingApproval ? <span id={APPROVAL_ANCHOR} tabIndex={-1} className={styles.anchor} /> : null}
      {pending && hasActions ? (
        <ProposedActions
          pending={pending}
          chosen={chosen}
          busy={busy}
          onToggle={toggle}
          alwaysAllow={
            offersRule ? { enabled: ruleEnabled, checked: alwaysAllow, onToggle: toggleAlwaysAllow } : undefined
          }
        />
      ) : null}
      {result?.actions && result.actions.length > 0 ? <ActionOutcomes actions={result.actions} /> : null}
      <UndoActions undo={undo} onRevert={onRevert} />

      {awaitingApproval ? (
        <ApproveButton
          busy={busy}
          hasActions={hasActions}
          chosenCount={chosen.length}
          alwaysAllow={alwaysAllow}
          onApprove={() => void approve()}
        />
      ) : null}
    </>
  );
}
