import type { EngineClient } from '@/shared/api';
import {
  Disclosure,
  ErrorState,
  LoadingState,
  Page,
  StatusChip,
  ThinkingIndicator
} from '@/shared/components/ui';
import { pathTo } from '@/shared/routing';
import { runStateLabel } from '@/shared/utils';
import { Link } from 'react-router';

import { ApproveButton } from './components/approve-button';
import { EvaluationSection } from './components/evaluation-section';
import { EvidenceList } from './components/evidence-list';
import { ProposedActions } from './components/proposed-actions';
import {
  ActionOutcomes,
  FailureNotice,
  ImpactSection,
  LimitationsSection,
  Timeline,
  UsageSection
} from './components/result-sections';
import { StageList } from './components/stage-list';
import { UndoActions } from './components/undo-actions';
import { STATE_TONE } from './domain/labels';
import { describeEvent, pendingApproval } from './domain/run-timeline';
import { deriveEvidence, deriveStages } from './domain/run-workspace';
import { useApproval } from './hooks/use-approval';
import { useRunFollow } from './hooks/use-run-follow';
import { useUndo } from './hooks/use-undo';
import styles from './components/workspace.module.scss';

export { workflowSnapshotSchema, type WorkflowSnapshot } from '@/shared/schema';

export function ExecutionPage({ runId, client }: { runId: string; client: EngineClient }) {
  const { view, error, setError, refresh, retry } = useRunFollow(client, runId);
  const { busy, chosen, toggle, approve, offersRule, ruleEnabled, alwaysAllow, toggleAlwaysAllow } = useApproval(
    client,
    runId,
    view,
    refresh,
    setError
  );
  const { undo, revert } = useUndo(client, runId, view);

  if (error && !view) {
    return (
      <Page title="Execução">
        <ErrorState onRetry={retry}>{error}</ErrorState>
        <p>
          <Link to={pathTo('runs')}>Voltar para Execuções</Link>
        </p>
      </Page>
    );
  }
  if (!view) {
    return (
      <Page title="Execução">
        <LoadingState>Lendo a execução…</LoadingState>
      </Page>
    );
  }

  const { snapshot } = view;
  const result = snapshot.result;
  const stateLabel = runStateLabel(snapshot.state);
  const awaitingApproval = snapshot.state === 'awaiting_approval';
  const pending = awaitingApproval ? pendingApproval(view.events) : null;
  const timeline = view.events.flatMap((event) => {
    const text = describeEvent(event);
    return text ? [{ seq: event.seq, text }] : [];
  });
  const stages = deriveStages(view.events, snapshot.state);
  const evidence = deriveEvidence(view.events, result);
  const showEvidence = result !== null || evidence.length > 0;
  const hasActions = pending !== null && pending.actions.length > 0;
  const activeStage = stages.find((stage) => stage.glyph === 'running') ?? null;
  const livePhase =
    snapshot.state === 'awaiting_approval'
      ? ('waiting' as const)
      : snapshot.state === 'running'
        ? ('working' as const)
        : null;

  return (
    <Page title="Execução">
      <p role="status">
        Estado: <StatusChip tone={STATE_TONE[snapshot.state] ?? 'neutral'}>{stateLabel}</StatusChip>
      </p>
      {livePhase ? (
        <div className={styles.presence} data-testid="execution-presence">
          <ThinkingIndicator
            phase={livePhase}
            label={
              livePhase === 'waiting'
                ? 'Aguardando a sua aprovação'
                : activeStage
                  ? `Em ${activeStage.label}`
                  : 'Agente a trabalhar nesta execução'
            }
          />
          {activeStage?.detail ? <p className={styles.presenceDetail}>{activeStage.detail}</p> : null}
        </div>
      ) : null}
      {result?.summary ? <p>{result.summary}</p> : null}
      {error ? <ErrorState onRetry={retry}>{error}</ErrorState> : null}

      {result?.error ? <FailureNotice error={result.error} /> : null}

      {result?.impact ? <ImpactSection impact={result.impact} /> : null}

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
      <UndoActions undo={undo} onRevert={() => void revert()} />

      {awaitingApproval ? (
        <ApproveButton
          busy={busy}
          hasActions={hasActions}
          chosenCount={chosen.length}
          alwaysAllow={alwaysAllow}
          onApprove={() => void approve()}
        />
      ) : null}

      {stages.length > 0 ? (
        <Disclosure summary={`Etapas (${stages.length})`}>
          <StageList stages={stages} outcome={stateLabel} />
        </Disclosure>
      ) : null}

      {timeline.length > 0 ? (
        <Disclosure summary="O que aconteceu">
          <Timeline items={timeline} />
        </Disclosure>
      ) : null}

      {showEvidence ? (
        <Disclosure summary="Evidências">
          {evidence.length > 0 ? (
            <>
              {result === null ? <p>O texto de cada trecho aparece quando a execução termina.</p> : null}
              <EvidenceList items={evidence} />
            </>
          ) : (
            <p>Nenhuma evidência nesta execução.</p>
          )}
        </Disclosure>
      ) : null}

      {result?.evaluation?.judgment ? (
        <Disclosure summary="Avaliação por modelo">
          <EvaluationSection evaluation={result.evaluation} />
        </Disclosure>
      ) : null}
      {result?.usage ? (
        <Disclosure summary="Uso do modelo">
          <UsageSection usage={result.usage} />
        </Disclosure>
      ) : null}
      {result && result.limitations.length > 0 ? (
        <Disclosure summary="Limitações">
          <LimitationsSection limitations={result.limitations} />
        </Disclosure>
      ) : null}
    </Page>
  );
}
