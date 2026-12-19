import { engineRunSource, followRun, type EngineClient } from '@/shared/api';
import { Disclosure, InlineNotice, PageSection, ResourceView, StatusChip } from '@/shared/components';
import { useAction } from '@/shared/hooks';
import { assessmentRunSnapshotSchema, type AssessmentExecution } from '@/shared/schema';
import { formatEngineDate, plural } from '@/shared/utils';
import { Button } from '@mariliz/ui-kit';
import { useEffect } from 'react';

import {
  FAILURE_CLASS_ORDER,
  executionStateLabel,
  executionTone,
  failureClassHint,
  failureClassLabel,
  scenarioStateLabel,
  scenarioTone,
  shortHash,
  stepStateLabel,
  a11yStatusLabel
} from '../../domain/labels';
import { STEP_KIND_LABELS, a11yRuleLabel } from '../../domain/plan-draft';
import { useExecution } from '../../hooks/use-assessments';
import { useLiveFrames } from '../../hooks/use-live-frame';
import { failureCounts, timelineRows } from '../../domain/timeline';
import { setRunPaused, stopRun } from '../../service/assessment-api';
import styles from './execution.module.scss';
import commonStyles from '../common/common.module.scss';
import { ExecutionGlance } from './execution-glance';
import { ExecutionMetrics } from './execution-metrics';
import { EvidenceCenter } from '../evidence/evidence-center';
import { LiveBrowser } from './live-browser';

interface ExecutionPanelProps {
  client: EngineClient;
  projectId: string;
  assessmentId: string;
  /** O id da execução que esta tela começou; sem ele (a avaliação foi reaberta), só dá para ler o resultado gravado. */
  runId: string | null;
  /** A pessoa pediu para acompanhar a página ao vivo nesta execução. */
  liveView?: boolean;
  /** A execução terminou: a avaliação também precisa ler as etapas de novo. */
  onFinished: () => void;
}

/** Quanto tempo entre uma releitura e outra enquanto a execução roda e nenhum evento chega. */
const POLL_MS = 3000;

/**
 * O resultado da execução: cada cenário com o estado que o motor decidiu por regra (e não por palavra de modelo), o motivo
 * e os passos. Enquanto roda, a tela relê a cada evento e, na falta dele, a cada poucos segundos.
 */
export function ExecutionPanel({
  client,
  projectId,
  assessmentId,
  runId,
  liveView = false,
  onFinished
}: ExecutionPanelProps) {
  const resource = useExecution(client, projectId, assessmentId);
  const stopping = useAction(resource.reload);
  const pausing = useAction(resource.reload);
  const reload = resource.reload;
  const reading = resource.status === 'ready' ? resource.value : null;
  const running = reading?.execution?.state === 'running';
  const paused = running && reading?.paused === true;
  const frames = useLiveFrames(client, projectId, assessmentId, runId, running);

  useEffect(() => {
    if (!runId) return;
    const follow = followRun(
      engineRunSource(client, assessmentRunSnapshotSchema),
      runId,
      { event: () => reload(), deaf: () => undefined },
      { pollMs: POLL_MS }
    );
    follow.done.then(
      () => {
        reload();
        onFinished();
      },
      () => undefined
    );
    return () => follow.stop();
  }, [client, runId, reload, onFinished]);

  // Uma avaliação reaberta no meio da execução não tem o id: só a releitura mostra o fim.
  useEffect(() => {
    if (runId || !running) return;
    const timer = setInterval(reload, POLL_MS);
    return () => clearInterval(timer);
  }, [runId, running, reload]);

  return (
    <div className={commonStyles.stack}>
      <ResourceView resource={resource} loading="Lendo a execução…" fallbackError="Não foi possível ler a execução.">
        {({ execution }) => {
          // Pausar só precisa da avaliação; parar pede o id da execução, que uma avaliação reaberta no meio dela não tem.
          const controls = running ? (
            <>
              <Button
                type="button"
                variant="outlined"
                size="small"
                disabled={pausing.busy}
                onClick={() =>
                  void pausing.run(
                    () => setRunPaused(client, projectId, assessmentId, !paused),
                    paused ? 'Não foi possível retomar a execução.' : 'Não foi possível pausar a execução.'
                  )
                }
              >
                {paused ? 'Retomar' : 'Pausar'}
              </Button>
              {runId ? (
                <Button
                  type="button"
                  variant="outlined"
                  size="small"
                  disabled={stopping.busy}
                  onClick={() => void stopping.run(() => stopRun(client, runId), 'Não foi possível parar a execução.')}
                >
                  Parar
                </Button>
              ) : null}
            </>
          ) : null;
          const problem = stopping.error ?? pausing.error;
          const showsBrowser = frames.length > 0 || (liveView && running);
          return execution ? (
            <>
              <LiveBrowser frames={frames} requested={liveView} running={running} paused={paused} controls={controls} />
              {!showsBrowser && controls ? <div className={commonStyles.actions}>{controls}</div> : null}
              {paused ? (
                <InlineNotice tone="warning">
                  A execução está pausada. O passo que estava rodando terminou e o seguinte espera; o tempo parado não
                  conta nos prazos.
                </InlineNotice>
              ) : null}
              {problem ? <InlineNotice tone="danger">{problem}</InlineNotice> : null}
              <ExecutionView execution={execution} />
              {running ? null : (
                <EvidenceCenter
                  client={client}
                  projectId={projectId}
                  assessmentId={assessmentId}
                  execution={execution}
                />
              )}
            </>
          ) : (
            <p className={commonStyles.muted}>
              Esta avaliação ainda não foi executada. Aprove um plano na aba Plano para começar.
            </p>
          );
        }}
      </ResourceView>
    </div>
  );
}

function ExecutionView({ execution }: { execution: AssessmentExecution }) {
  const { totals } = execution;
  const byClass = failureCounts(execution, FAILURE_CLASS_ORDER);
  const timeline = timelineRows(execution);
  return (
    <>
      <ExecutionGlance execution={execution} />
      <PageSection
        title="Resultado"
        action={
          <span className={commonStyles.muted}>
            {`Começou ${formatEngineDate(execution.startedAt)}${execution.finishedAt ? ` · terminou ${formatEngineDate(execution.finishedAt)}` : ''}`}
          </span>
        }
      >
        <div className={commonStyles.counts}>
          <StatusChip tone={executionTone(execution.state)}>{executionStateLabel(execution.state)}</StatusChip>
          <StatusChip tone="success">{plural(totals.passed, 'passou', 'passaram')}</StatusChip>
          {totals.failed > 0 ? (
            <StatusChip tone="danger">{plural(totals.failed, 'falhou', 'falharam')}</StatusChip>
          ) : null}
          {totals.blocked > 0 ? (
            <StatusChip tone="warning">{plural(totals.blocked, 'bloqueado', 'bloqueados')}</StatusChip>
          ) : null}
          {totals.inconclusive > 0 ? (
            <StatusChip tone="warning">{plural(totals.inconclusive, 'sem conclusão', 'sem conclusão')}</StatusChip>
          ) : null}
          {totals.notRun > 0 ? <StatusChip>{plural(totals.notRun, 'não rodou', 'não rodaram')}</StatusChip> : null}
        </div>
        {byClass.length > 0 ? (
          <p className={commonStyles.muted}>
            {`Por tipo de problema: ${byClass.map((item) => `${failureClassLabel(item.failureClass).toLowerCase()} ${item.count}`).join(', ')}.`}
          </p>
        ) : null}
        <p className={commonStyles.muted}>{`Plano de impressão ${shortHash(execution.planHash)}.`}</p>
        {execution.state === 'interrupted' ? (
          <InlineNotice tone="warning">
            O Spock foi fechado no meio da execução. O que já tinha terminado está abaixo; o resto não rodou.
          </InlineNotice>
        ) : null}
        {execution.state === 'failed' && execution.code ? (
          <InlineNotice tone="danger">{`A execução não chegou a rodar cenário (${execution.code}).`}</InlineNotice>
        ) : null}
      </PageSection>

      <ExecutionMetrics execution={execution} />

      {execution.scenarios.map((scenario) => (
        // Cenário que passou fecha: o que pede atenção (falhou, bloqueado, sem conclusão) já vem aberto.
        <details
          key={scenario.scenarioId}
          aria-label={scenario.title}
          className={styles.scenarioDetails}
          open={scenario.state !== 'passed' && scenario.state !== 'not_run' ? true : undefined}
        >
          <summary className={styles.scenarioSummary}>
            <span className={styles.scenarioTitle}>{scenario.title}</span>
            <StatusChip tone={scenarioTone(scenario.state)}>{scenarioStateLabel(scenario.state)}</StatusChip>
            {scenario.failureClass ? <StatusChip>{failureClassLabel(scenario.failureClass)}</StatusChip> : null}
            <span className={commonStyles.muted}>{plural(scenario.steps.length, 'passo', 'passos')}</span>
          </summary>
          <div className={styles.scenarioBody}>
            {scenario.reason ? <p className={commonStyles.muted}>{scenario.reason}</p> : null}
            {scenario.failureClass ? (
              <p
                className={commonStyles.muted}
              >{`${failureClassLabel(scenario.failureClass)}: ${failureClassHint(scenario.failureClass)}`}</p>
            ) : null}
            {scenario.steps.length > 0 ? (
              <div className={commonStyles.tableWrap}>
                <table className={commonStyles.table}>
                  <thead>
                    <tr>
                      <th scope="col">#</th>
                      <th scope="col">Passo</th>
                      <th scope="col">Estado</th>
                      <th scope="col">Detalhe</th>
                    </tr>
                  </thead>
                  <tbody>
                    {scenario.steps.map((step) => (
                      <tr key={step.index}>
                        <td>{step.index + 1}</td>
                        <td>{STEP_KIND_LABELS[step.kind] ?? step.kind}</td>
                        <td>{stepStateLabel(step.state)}</td>
                        <td className={commonStyles.mono}>{step.detail ?? step.code ?? ''}</td>
                      </tr>
                    ))}
                  </tbody>
                </table>
              </div>
            ) : null}
            {scenario.steps
              .filter((step) => step.accessibility && step.accessibility.length > 0)
              .map((step) => (
                <section key={step.index} aria-label={`Acessibilidade do passo ${step.index + 1}`}>
                  <p
                    className={commonStyles.muted}
                  >{`Acessibilidade, passo ${step.index + 1}: regras decididas pelo Spock sobre o retrato de acessibilidade da página.`}</p>
                  <div className={commonStyles.tableWrap}>
                    <table className={commonStyles.table}>
                      <thead>
                        <tr>
                          <th scope="col">Regra</th>
                          <th scope="col">Resultado</th>
                          <th scope="col">Verificados</th>
                          <th scope="col">Violações</th>
                        </tr>
                      </thead>
                      <tbody>
                        {step.accessibility?.map((rule) => (
                          <tr key={rule.rule}>
                            <td>{a11yRuleLabel(rule.rule)}</td>
                            <td>{a11yStatusLabel(rule.status)}</td>
                            <td>{rule.checked}</td>
                            <td>{rule.violations}</td>
                          </tr>
                        ))}
                      </tbody>
                    </table>
                  </div>
                  <ul className={commonStyles.list}>
                    {step.accessibility?.flatMap((rule) =>
                      rule.findings.map((finding) => (
                        <li key={`${rule.rule}:${finding}`} className={commonStyles.muted}>
                          {`${a11yRuleLabel(rule.rule)}: ${finding}`}
                        </li>
                      ))
                    )}
                  </ul>
                </section>
              ))}
            {scenario.evidence.length > 0 ? (
              <p className={commonStyles.muted}>
                {`${plural(scenario.evidence.length, 'evidência guardada', 'evidências guardadas')} na pasta da avaliação, sem a senha de teste${scenario.evidence.some((item) => item.kind === 'screenshot') ? ' (as imagens estão em Evidências, abaixo)' : ''}.`}
              </p>
            ) : null}
            {scenario.notes.length > 0 ? (
              <ul className={commonStyles.list}>
                {scenario.notes.map((note) => (
                  <li key={note} className={commonStyles.muted}>
                    {note}
                  </li>
                ))}
              </ul>
            ) : null}
          </div>
        </details>
      ))}

      {timeline.length > 0 ? (
        <Disclosure summary="Linha do tempo">
          <p className={commonStyles.muted}>
            O que aconteceu na execução, com o horário em que o Spock viu cada coisa. Os passos que deram certo ficam só
            na tabela de cada cenário.
          </p>
          <ol className={styles.timeline} aria-label="Linha do tempo da execução">
            {timeline.map((row) => (
              <li key={row.key} className={styles.timelineItem} data-tone={row.tone}>
                <time className={styles.timelineAt} dateTime={row.at}>
                  {formatEngineDate(row.at)}
                </time>
                <span>{row.text}</span>
              </li>
            ))}
          </ol>
        </Disclosure>
      ) : null}

      {execution.limitations.length > 0 ? (
        <Disclosure summary="Limites desta execução">
          <ul className={commonStyles.list}>
            {execution.limitations.map((limit) => (
              <li key={limit} className={commonStyles.muted}>
                {limit}
              </li>
            ))}
          </ul>
        </Disclosure>
      ) : null}
    </>
  );
}
