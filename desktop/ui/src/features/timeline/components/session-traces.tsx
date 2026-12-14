import { EmptyState, MetricGrid, MetricItem, StatusChip, SurfaceCard } from '@/shared/components';
import { pathTo } from '@/shared/routing';
import type { ExecutionTrace, ExecutionTraces, TraceStep } from '@/shared/schema';
import { formatEngineDate } from '@/shared/utils';
import { Button, Disclosure } from '@mariliz/ui-kit';
import { Link } from 'react-router';

import {
  gapText,
  LINK_TEXT,
  lessonText,
  notCoveredText,
  planStepLabel,
  itemsText,
  stepKindLabel,
  stepOutcomeText,
  stepTitle,
  taskKindLabel,
  taskRiskLabel,
  traceState,
  UNOBSERVABLE_PLAN_STEPS
} from '../domain/trace-labels';
import styles from '../timeline-page.module.scss';

/** Uma lista de sessões da IDE e, no fim, o que o Spock não enxerga. Só mostra o que o motor devolveu. */
export function SessionTraces({
  data,
  emptyLabel = 'Nenhuma sessão de IDE deixou registro neste projeto.'
}: {
  data: ExecutionTraces;
  /** O que dizer quando não há sessão: quem filtra por tarefa diz que nenhuma tocou a tarefa, não que o projeto está vazio. */
  emptyLabel?: string;
}) {
  const unavailable = data.sources.filter((source) => !source.available);
  const open = data.traces.filter((trace) => trace.state === 'open').length;
  const delivered = data.traces.filter((trace) => trace.state === 'delivered').length;
  return (
    <>
      {data.traces.length > 0 ? (
        <MetricGrid aria-label="Resumo das sessões da IDE" density="compact" className={styles.metrics}>
          <MetricItem label="Sessões" value={data.traces.length} />
          <MetricItem label="Abertas" value={open} tone={open > 0 ? 'info' : 'neutral'} />
          <MetricItem label="Entregues" value={delivered} />
        </MetricGrid>
      ) : null}
      {unavailable.length > 0 ? (
        <p className={styles.warning} role="status">
          Não foi possível ler: {unavailable.map((source) => source.label).join(', ')}. O que aparece abaixo pode estar
          incompleto.
        </p>
      ) : null}
      {data.traces.length === 0 ? (
        <EmptyState
          title="Nenhuma sessão registrada"
          action={
            <Button type="button" variant="contained" component={Link} to={pathTo('engineeringRequest')}>
              Fazer um pedido
            </Button>
          }
        >
          {emptyLabel}
        </EmptyState>
      ) : (
        <ol className={styles.traces} aria-label="Sessões da IDE">
          {data.traces.map((trace) => (
            <li key={trace.connectionId}>
              <TraceCard trace={trace} />
            </li>
          ))}
        </ol>
      )}
      {data.notCovered.length > 0 ? (
        <Disclosure summary="O que o Spock não vê nestas sessões">
          <ul className={styles.plain}>
            {data.notCovered.map((code) => (
              <li key={code}>{notCoveredText(code)}</li>
            ))}
          </ul>
        </Disclosure>
      ) : null}
    </>
  );
}

function TraceCard({ trace }: { trace: ExecutionTrace }) {
  const state = traceState(trace.state);
  const lesson = lessonText(trace.lesson);
  return (
    <SurfaceCard className={styles.trace}>
      <div className={styles.eventHead}>
        <StatusChip tone={state.tone}>{state.label}</StatusChip>
        <span className={styles.title}>{trace.client ?? 'IDE sem nome'}</span>
        <span className={styles.when}>
          aberta {formatEngineDate(trace.openedAt)}, última atividade {formatEngineDate(trace.lastActivityAt)}
        </span>
      </div>

      <p className={styles.meta}>{taskText(trace)}</p>
      {trace.plan ? <PlanText plan={trace.plan} /> : null}

      {trace.gaps.length > 0 ? (
        <div>
          <p className={styles.subtitle}>O que faltou ou ficou incerto</p>
          <ul className={styles.plain}>
            {trace.gaps.map((gap) => (
              <li key={gap}>{gapText(gap)}</li>
            ))}
          </ul>
        </div>
      ) : (
        <p className={styles.meta}>Nenhuma lacuna vista nesta sessão.</p>
      )}

      {lesson ? <p className={styles.meta}>{lesson}</p> : null}

      <Disclosure summary={`Ver os passos (${trace.steps.length})`}>
        <ol className={styles.steps} aria-label="Passos da sessão">
          {trace.steps.map((step) => (
            <StepItem key={step.id} step={step} />
          ))}
        </ol>
      </Disclosure>
    </SurfaceCard>
  );
}

function taskText(trace: ExecutionTrace): string {
  if (!trace.task) return 'Esta sessão não pediu uma tarefa ao Spock, então não há plano para comparar.';
  return `Tarefa: ${taskKindLabel(trace.task.kind)}, risco ${taskRiskLabel(trace.task.risk)}.`;
}

function PlanText({ plan }: { plan: NonNullable<ExecutionTrace['plan']> }) {
  const done = new Set(plan.done);
  const required = new Set(plan.required);
  const notSeen = plan.planned.filter((step) => !done.has(step));
  const name = (step: string) =>
    `${planStepLabel(step)}${required.has(step) ? ' (obrigatório)' : ''}${UNOBSERVABLE_PLAN_STEPS.has(step) ? ' (o Spock não vê)' : ''}`;
  return (
    <p className={styles.meta}>
      Plano do pedido: {plan.done.length} de {plan.planned.length} passos vistos
      {plan.done.length > 0 ? ` (${plan.done.map(planStepLabel).join(', ')})` : ''}.
      {notSeen.length > 0 ? ` Não vistos: ${notSeen.map(name).join(', ')}.` : ''}
    </p>
  );
}

function StepItem({ step }: { step: TraceStep }) {
  const outcome = stepOutcomeText(step);
  const facts = [
    outcome,
    step.ms !== null ? `${step.ms} ms` : null,
    itemsText(step),
    step.tokens !== null ? `${step.tokens} tokens` : null,
    LINK_TEXT[step.link as keyof typeof LINK_TEXT] ?? step.link
  ].filter((fact): fact is string => fact !== null);
  return (
    <li className={styles.step}>
      <span className={styles.when}>{formatEngineDate(step.at)}</span>
      <StatusChip tone="neutral">{stepKindLabel(step.kind)}</StatusChip>
      <span>{stepTitle(step)}</span>
      <span className={styles.when}>{facts.join(' · ')}</span>
    </li>
  );
}
