import { ErrorState, InlineNotice, LoadingState, StatusChip, SurfaceCard } from '@/shared/components/ui';
import type { Tone } from '@/shared/components';
import { Button } from '@mariliz/ui-kit';
import { useId } from 'react';

import { FEED_LABEL, STATE_LABEL, summarizeTask, type StepFeedKind } from '../domain/task-summary';
import type { PipelineTaskState } from '../hooks/use-pipeline-task';
import styles from './pipeline-task-summary.module.scss';

interface PipelineTaskSummaryProps {
  state: PipelineTaskState;
  refreshing: boolean;
  onRefresh: () => void;
}

const FEED_TONE: Record<StepFeedKind, Tone> = { observed: 'success', declared: 'info', none: 'neutral' };

/**
 * O estado da tarefa do ciclo, em poucas linhas: quantos passos estão concluídos, pendentes ou dispensados e, em cada um, quem
 * o alimentou (o Spock leu o registro ou o agente declarou). Só leitura: nenhuma decisão passa por aqui.
 */
export function PipelineTaskSummary({ state, refreshing, onRefresh }: PipelineTaskSummaryProps) {
  const titleId = useId();
  if (state.status === 'idle') return null;

  return (
    <SurfaceCard as="section" aria-labelledby={titleId} className={styles.card}>
      <header className={styles.header}>
        <h2 id={titleId} className={styles.title}>
          Ciclo da tarefa
        </h2>
        <Button variant="outlined" size="small" disabled={refreshing} onClick={onRefresh}>
          {refreshing ? 'Atualizando…' : 'Atualizar'}
        </Button>
      </header>
      {state.status === 'loading' ? <LoadingState>Lendo o ciclo da tarefa…</LoadingState> : null}
      {state.status === 'error' ? <ErrorState onRetry={onRefresh}>{state.message}</ErrorState> : null}
      {state.status === 'absent' ? (
        <p className={styles.muted}>
          Esta tarefa ainda não entrou no ciclo do Spock. Ela entra quando o pedido é aberto a partir da tarefa.
        </p>
      ) : null}
      {state.status === 'ready' ? <Steps task={state.result.task} /> : null}
    </SurfaceCard>
  );
}

function Steps({ task }: { task: Parameters<typeof summarizeTask>[0] }) {
  const summary = summarizeTask(task);
  return (
    <>
      <p className={styles.counts} role="status">
        {summary.done} de {summary.total} passos concluídos · {summary.pending} pendentes
        {summary.skipped > 0 ? ` · ${summary.skipped} dispensados` : ''}. {summary.observed} vistos pelo Spock e{' '}
        {summary.declared} declarados pelo agente.
      </p>
      <InlineNotice tone="info">
        “Visto pelo Spock” é o que ele leu do próprio registro. “Declarado pelo agente” é o que o agente afirmou: o
        Spock não o conferiu.
      </InlineNotice>
      <ol className={styles.steps} aria-label="Passos do ciclo">
        {summary.rows
          .filter((row) => row.applicable)
          .map((row) => (
            <li key={row.id} className={styles.step}>
              <span className={styles.stepName}>{row.name}</span>
              <StatusChip tone={row.state === 'done' ? 'success' : row.state === 'failed' ? 'danger' : 'neutral'}>
                {STATE_LABEL[row.state]}
              </StatusChip>
              <StatusChip tone={FEED_TONE[row.feed]}>{FEED_LABEL[row.feed]}</StatusChip>
              {row.noSource ? <span className={styles.muted}>Sem produtor no Spock: {row.noSource}.</span> : null}
            </li>
          ))}
      </ol>
    </>
  );
}
