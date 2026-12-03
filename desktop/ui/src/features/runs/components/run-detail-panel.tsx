import type { EngineClient } from '@/shared/api';
import { Disclosure, InlineNotice, ResourceView, StatusChip } from '@/shared/components';
import { useAsyncResource } from '@/shared/hooks';
import { executionPath } from '@/shared/routing';
import type { RunDetail, RunItem } from '@/shared/schema';
import {
  actionStatusLabel,
  approvalOriginLabel,
  evalStatusLabel,
  formatEngineDate,
  runEffectLabel,
  runKindLabel
} from '@/shared/utils';
import { Drawer } from '@mariliz/ui-kit';
import { useCallback, type ReactNode } from 'react';
import { Link } from 'react-router';

import { failedStep, isTroubled, retryTarget } from '../domain/run-failure';
import { deliverySummary } from '../domain/run-summary';
import { displayState, hasLiveView, nextStep, stateTone } from '../domain/run-labels';
import { readRunDetail } from '../service/runs-api';
import { CopyRunReport } from './copy-run-report';
import { RunLinks } from './run-links';
import styles from '../runs-page.module.scss';

interface RunDetailPanelProps {
  client: EngineClient;
  /** `null` fecha o painel. */
  run: RunItem | null;
  onClose: () => void;
}

/** Só lê: nada aqui dispara, reverte nem valida; essas ações continuam sendo explícitas nas jornadas que as têm. */
export function RunDetailPanel({ client, run, onClose }: RunDetailPanelProps) {
  return (
    <Drawer
      anchor="right"
      open={run !== null}
      onClose={onClose}
      title={run ? runKindLabel(run.kind) : undefined}
      description={run ? `${run.projectName} · ${formatEngineDate(run.startedAt)}` : undefined}
      closeLabel="Fechar o detalhe"
    >
      {run ? <Content key={run.runId} client={client} run={run} /> : null}
    </Drawer>
  );
}

function Content({ client, run }: { client: EngineClient; run: RunItem }) {
  const load = useCallback(() => readRunDetail(client, run.projectId, run.runId), [client, run.projectId, run.runId]);
  const detail = useAsyncResource(load);
  const guidance = nextStep(run);
  const retry = retryTarget(run);

  return (
    <div className={styles.detail}>
      <p className={styles.detailState}>
        <StatusChip tone={stateTone(run)}>{displayState(run)}</StatusChip>
        {runEffectLabel(run) ? <span className={styles.meta}> {runEffectLabel(run)}</span> : null}
      </p>
      {guidance ? <InlineNotice tone={run.state === 'failed' ? 'danger' : 'warning'}>{guidance}</InlineNotice> : null}
      {run.error ? (
        <DetailBlock title="Motivo">
          <p className={styles.error}>{run.error}</p>
        </DetailBlock>
      ) : null}
      {retry ? (
        <p>
          <Link to={retry.to}>Tentar de novo em {retry.label}</Link>
        </p>
      ) : null}
      {hasLiveView(run) ? (
        <p>
          <Link to={executionPath(run.runId)}>Abrir a execução</Link>
        </p>
      ) : null}
      <ResourceView resource={detail} loading="Lendo o detalhe…" fallbackError="Não foi possível ler o detalhe.">
        {(value) => <Body client={client} run={run} detail={value} />}
      </ResourceView>
    </div>
  );
}

function Body({ client, run, detail }: { client: EngineClient; run: RunItem; detail: RunDetail }) {
  const nothing =
    detail.operations.length === 0 &&
    detail.steps.length === 0 &&
    detail.evals.length === 0 &&
    detail.actions.length === 0 &&
    detail.notApplied.length === 0 &&
    detail.pending.length === 0;

  const summary = deliverySummary(detail);
  const failed = failedStep(detail);

  return (
    <>
      {failed ? (
        <DetailBlock title="Onde falhou">
          <p>
            <span className={styles.itemTitle}>{failed.title}</span>
            {failed.detail ? <span className={styles.meta}>: {failed.detail}</span> : null}
          </p>
        </DetailBlock>
      ) : null}
      {isTroubled(run) ? <CopyRunReport run={run} detail={detail} /> : null}
      <DetailBlock title="Resumo da entrega">
        <dl className={styles.summary}>
          <dt>Pedido</dt>
          <dd>{summary.request}</dd>
          <dt>Feito</dt>
          <dd>{summary.done.join(' ')}</dd>
          <dt>Validado</dt>
          <dd>{summary.validated}</dd>
          <dt>Ficou de fora</dt>
          <dd>{summary.leftOut.length > 0 ? summary.leftOut.join(' ') : 'Nada ficou de fora.'}</dd>
        </dl>
      </DetailBlock>
      <Disclosure summary="Itens de trabalho">
        <RunLinks client={client} run={run} initial={detail.links} />
      </Disclosure>
      {detail.steps.length > 0 ? (
        <Disclosure summary={`Passos (${detail.steps.length})`}>
          <ul className={styles.plain}>
            {detail.steps.map((step) => (
              <li key={step.id}>
                <span className={styles.itemTitle}>{step.title}</span>
                <span className={styles.meta}> · {stepStatus(step.status)}</span>
                {step.detail ? <span className={styles.meta}>: {step.detail}</span> : null}
              </li>
            ))}
          </ul>
        </Disclosure>
      ) : null}
      {detail.operations.length > 0 ? (
        <Disclosure summary={`O que mudou (${detail.operations.length})`}>
          <ul className={styles.plain}>
            {detail.operations.map((operation) => (
              <li key={`${operation.op}:${operation.path}`}>
                <span className={styles.mono}>{operation.path}</span>
                <span className={styles.meta}>
                  {' '}
                  · {operationText(operation.op)}, {operationStatus(operation.status)}
                  {operation.note ? `: ${operation.note}` : ''}
                </span>
              </li>
            ))}
          </ul>
        </Disclosure>
      ) : null}
      {detail.evals.length > 0 ? (
        <Disclosure summary={`Verificações (${detail.evals.length})`}>
          <ul className={styles.plain}>
            {detail.evals.map((evaluation) => (
              <li key={evaluation.id}>
                <span className={styles.mono}>{evaluation.id}</span>
                <span className={styles.meta}>
                  {' '}
                  · {evalStatusLabel(evaluation.status)}
                  {evaluation.required ? ' (obrigatória)' : ''}
                </span>
              </li>
            ))}
          </ul>
        </Disclosure>
      ) : null}
      {detail.actions.length > 0 ? (
        <Disclosure summary={`Ações propostas por agentes (${detail.actions.length})`}>
          <ul className={styles.plain}>
            {detail.actions.map((action) => {
              const origin = approvalOriginLabel(action.approvedBy, action.ruleId);
              return (
                <li key={action.id}>
                  <span className={styles.itemTitle}>{action.summary}</span>
                  <span className={styles.meta}>
                    {' '}
                    · {action.target} · {actionStatusLabel(action.status)}
                    {origin ? ` · ${origin}` : ''}
                  </span>
                </li>
              );
            })}
          </ul>
        </Disclosure>
      ) : null}
      {detail.notApplied.length > 0 ? (
        <Disclosure summary={`Ficou de fora (${detail.notApplied.length})`} defaultOpen>
          <ul className={styles.plain}>
            {detail.notApplied.map((text) => (
              <li key={text}>{text}</li>
            ))}
          </ul>
        </Disclosure>
      ) : null}
      {detail.pending.length > 0 ? (
        <Disclosure summary={`Pendente (${detail.pending.length})`} defaultOpen>
          <ul className={styles.plain}>
            {detail.pending.map((text) => (
              <li key={text}>{text}</li>
            ))}
          </ul>
        </Disclosure>
      ) : null}
      {detail.model ? (
        <Disclosure summary="Modelo">
          <p className={styles.meta}>
            {detail.model.calls} {detail.model.calls === 1 ? 'chamada' : 'chamadas'} ·{' '}
            {detail.model.inputTokens + detail.model.outputTokens} tokens
          </p>
        </Disclosure>
      ) : null}
      {nothing ? <p className={styles.meta}>Esta execução não registrou passos nem arquivos.</p> : null}
      <p className={styles.meta}>
        {detail.eventCount === 0
          ? 'Nenhum evento registrado.'
          : `${detail.eventCount} ${detail.eventCount === 1 ? 'evento registrado' : 'eventos registrados'}.`}
      </p>
    </>
  );
}

function DetailBlock({ title, children }: { title: string; children: ReactNode }) {
  return (
    <section className={styles.block}>
      <h3 className={styles.blockTitle}>{title}</h3>
      {children}
    </section>
  );
}

const STEP_STATUS: Record<string, string> = {
  pending: 'pendente',
  running: 'em andamento',
  completed: 'concluído',
  completed_with_conflicts: 'concluído com conflitos',
  failed: 'falhou'
};

function stepStatus(status: string): string {
  return STEP_STATUS[status] ?? status;
}

const OPERATION: Record<string, string> = { create: 'criado', update: 'atualizado', delete: 'removido' };

function operationText(op: string): string {
  return OPERATION[op] ?? op;
}

const OPERATION_STATUS: Record<string, string> = {
  pending: 'pendente',
  applied: 'aplicado',
  reverted: 'revertido',
  conflict: 'em conflito'
};

function operationStatus(status: string): string {
  return OPERATION_STATUS[status] ?? status;
}
