import { InlineNotice, ResourceView, StatusChip } from '@/shared/components/ui';
import { useAsyncResource } from '@/shared/hooks';
import { cyclePath, pathTo, returnState } from '@/shared/routing';
import type { DeliveryEvaluation } from '@/shared/schema';
import { Button } from '@mariliz/ui-kit';
import { useCallback } from 'react';
import { useNavigate } from 'react-router';

import {
  gateModeText,
  gateStatus,
  indicatorRows,
  INDICATOR_STATE_TEXT,
  FRESHNESS_TEXT
} from '../../domain/delivery-evaluation';
import { readDeliveryEvaluation } from '../../service/cycle-api';
import styles from '../engineering-cycle.module.scss';
import { StepRows } from '../step-rows';
import type { StageContentProps } from './types';

export function QualityContent({ client, projectId, snapshot, stage }: StageContentProps) {
  const navigate = useNavigate();
  const { task } = snapshot.result;
  const review = task.artifacts.findLast((artifact) => artifact.kind === 'review_report' && !artifact.superseded);
  const noProducer = stage.steps.filter((row) => row.feed === 'no_producer' && row.applicability !== 'dismissed');
  return (
    <>
      <section className={styles.section} aria-label="Passos da qualidade">
        <h3 className={styles.subtitle}>Passos</h3>
        <StepRows steps={stage.steps} label="Passos da qualidade" />
        {noProducer.length > 0 ? (
          <InlineNotice tone="warning" title="Sem produtor no Spock">
            {noProducer.map((row) => row.name).join(' e ')}: nada no Spock produz este passo hoje, então ele fica
            pendente e a avaliação não finge cobri-lo. Os juízes por modelo e os evals só rodam na tela de Qualidade e
            não alimentam o ciclo.
          </InlineNotice>
        ) : null}
        <div className={styles.actions}>
          <Button
            variant="outlined"
            size="small"
            onClick={() =>
              navigate(pathTo('quality'), {
                state: returnState({ to: 'cycle', label: 'o ciclo da tarefa', path: cyclePath(task.key) })
              })
            }
          >
            Abrir a revisão de código
          </Button>
        </div>
      </section>
      <section className={styles.section} aria-label="Avaliação da entrega">
        <h3 className={styles.subtitle}>Avaliação da entrega</h3>
        {review ? (
          <Evaluation client={client} projectId={projectId} reviewId={review.ref} />
        ) : (
          <p className={styles.muted}>
            Ainda não há revisão de código registrada para esta tarefa: sem ela, a avaliação não tem o que medir. Nenhum
            indicador é mostrado como bom por falta de dado.
          </p>
        )}
      </section>
    </>
  );
}

function Evaluation({
  client,
  projectId,
  reviewId
}: {
  client: StageContentProps['client'];
  projectId: string;
  reviewId: string;
}) {
  const load = useCallback(() => readDeliveryEvaluation(client, projectId, reviewId), [client, projectId, reviewId]);
  const resource = useAsyncResource(load);
  return (
    <ResourceView
      resource={resource}
      loading="Lendo a avaliação da entrega…"
      fallbackError="Não consegui ler a avaliação agora."
    >
      {(evaluation) => <EvaluationBody evaluation={evaluation} />}
    </ResourceView>
  );
}

function EvaluationBody({ evaluation }: { evaluation: DeliveryEvaluation }) {
  const rows = indicatorRows(evaluation);
  return (
    <>
      <p className={styles.line}>
        {FRESHNESS_TEXT[evaluation.freshness] ?? `Leitura: ${evaluation.freshness}`} Sem nota única: cada indicador diz
        o seu método.
      </p>
      <ul className={styles.plain} aria-label="Gates da avaliação">
        {evaluation.gates.results.map((gate) => {
          const status = gateStatus(gate.status);
          return (
            <li key={gate.id}>
              <div className={styles.row}>
                <span className={styles.rowName}>{gate.name}</span>
                <StatusChip tone={status.tone}>{status.label}</StatusChip>
                <span className={styles.muted}>{gateModeText(gate.mode)}</span>
              </div>
              <p className={styles.detail}>
                Observado: {gate.observed}. Limite: {gate.limit}. {gate.why}
              </p>
            </li>
          );
        })}
      </ul>
      {evaluation.gates.blocksAutomaticCompletion ? (
        <p className={styles.muted}>
          Os gates impedem a conclusão automática da tarefa pelo Spock; não bloqueiam o PR nem o merge no provedor.
        </p>
      ) : null}
      <ul className={styles.plain} aria-label="Indicadores da avaliação">
        {rows.map((row) => (
          <li key={row.id}>
            <div className={styles.row}>
              <span className={styles.rowName}>{row.name}</span>
              <StatusChip tone={row.state === 'measured' ? 'success' : 'warning'}>
                {INDICATOR_STATE_TEXT[row.state] ?? row.state}
              </StatusChip>
              <span>{row.summary}</span>
            </div>
            {row.reason ? <p className={styles.detail}>{row.reason}</p> : null}
            <p className={styles.detail}>Método: {row.method}</p>
            {row.limitations.map((text) => (
              <p key={text} className={styles.detail}>
                Limite: {text}
              </p>
            ))}
          </li>
        ))}
      </ul>
      {evaluation.opinions.length === 0 ? (
        <p className={styles.muted}>Nenhum juiz deu parecer: nada produz juízes ou evals da tarefa ainda.</p>
      ) : (
        <ul className={styles.plain} aria-label="Pareceres">
          {evaluation.opinions.map((opinion) => (
            <li key={opinion.judgeId}>
              {opinion.judgeId} ({opinion.independence}): {opinion.verdict}. {opinion.reason}
            </li>
          ))}
        </ul>
      )}
      {evaluation.limitations.length > 0 ? (
        <ul className={styles.list} aria-label="Limites da avaliação">
          {evaluation.limitations.map((text) => (
            <li key={text}>{text}</li>
          ))}
        </ul>
      ) : null}
    </>
  );
}
