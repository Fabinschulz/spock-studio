import { engineRunSource, followRun, type EngineClient } from '@/shared/api';
import { InlineNotice, ResourceView, SectionCard, StatusChip } from '@/shared/components';
import { useAction } from '@/shared/hooks';
import { assessmentRunSnapshotSchema, type AssessmentExecution } from '@/shared/schema';
import { formatEngineDate, plural } from '@/shared/utils';
import { Button } from '@mariliz/ui-kit';
import { useEffect } from 'react';

import {
  executionStateLabel,
  executionTone,
  scenarioStateLabel,
  scenarioTone,
  shortHash,
  stepStateLabel,
  a11yStatusLabel
} from '../domain/labels';
import { STEP_KIND_LABELS, a11yRuleLabel } from '../domain/plan-draft';
import { useExecution } from '../hooks/use-assessments';
import { useLiveFrame } from '../hooks/use-live-frame';
import { stopRun } from '../service/assessment-api';
import styles from './assessment.module.scss';
import { ExecutionMetrics } from './execution-metrics';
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
  const reload = resource.reload;
  const running = resource.status === 'ready' && resource.value?.state === 'running';
  const frame = useLiveFrame(client, projectId, assessmentId, runId, running);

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
    <div className={styles.stack}>
      <ResourceView resource={resource} loading="Lendo a execução…" fallbackError="Não foi possível ler a execução.">
        {(execution) =>
          execution ? (
            <>
              {running && runId ? (
                <div className={styles.actions}>
                  <Button
                    type="button"
                    variant="outlined"
                    size="small"
                    disabled={stopping.busy}
                    onClick={() =>
                      void stopping.run(() => stopRun(client, runId), 'Não foi possível parar a execução.')
                    }
                  >
                    Parar a execução
                  </Button>
                  {stopping.error ? <InlineNotice tone="danger">{stopping.error}</InlineNotice> : null}
                </div>
              ) : null}
              <LiveBrowser frame={frame} requested={liveView} running={running} />
              <ExecutionView execution={execution} />
            </>
          ) : (
            <p className={styles.muted}>
              Esta avaliação ainda não foi executada. Aprove um plano na aba Plano para começar.
            </p>
          )
        }
      </ResourceView>
    </div>
  );
}

function ExecutionView({ execution }: { execution: AssessmentExecution }) {
  const { totals } = execution;
  return (
    <>
      <SectionCard
        title="Resultado"
        aside={
          <span className={styles.muted}>
            {`Começou ${formatEngineDate(execution.startedAt)}${execution.finishedAt ? ` · terminou ${formatEngineDate(execution.finishedAt)}` : ''}`}
          </span>
        }
      >
        <div className={styles.counts}>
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
        <p className={styles.muted}>{`Plano de impressão ${shortHash(execution.planHash)}.`}</p>
        {execution.state === 'interrupted' ? (
          <InlineNotice tone="warning">
            O Spock foi fechado no meio da execução. O que já tinha terminado está abaixo; o resto não rodou.
          </InlineNotice>
        ) : null}
        {execution.state === 'failed' && execution.code ? (
          <InlineNotice tone="danger">{`A execução não chegou a rodar cenário (${execution.code}).`}</InlineNotice>
        ) : null}
      </SectionCard>

      <ExecutionMetrics execution={execution} />

      {execution.scenarios.map((scenario) => (
        <SectionCard
          key={scenario.scenarioId}
          title={scenario.title}
          aside={<StatusChip tone={scenarioTone(scenario.state)}>{scenarioStateLabel(scenario.state)}</StatusChip>}
        >
          {scenario.reason ? <p className={styles.muted}>{scenario.reason}</p> : null}
          {scenario.steps.length > 0 ? (
            <div className={styles.tableWrap}>
              <table className={styles.table}>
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
                      <td className={styles.mono}>{step.detail ?? step.code ?? ''}</td>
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
                  className={styles.muted}
                >{`Acessibilidade, passo ${step.index + 1}: regras decididas pelo Spock sobre o retrato de acessibilidade da página.`}</p>
                <div className={styles.tableWrap}>
                  <table className={styles.table}>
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
                <ul className={styles.list}>
                  {step.accessibility?.flatMap((rule) =>
                    rule.findings.map((finding) => (
                      <li key={`${rule.rule}:${finding}`} className={styles.muted}>
                        {`${a11yRuleLabel(rule.rule)}: ${finding}`}
                      </li>
                    ))
                  )}
                </ul>
              </section>
            ))}
          {scenario.evidence.length > 0 ? (
            <p className={styles.muted}>
              {`${plural(scenario.evidence.length, 'evidência guardada', 'evidências guardadas')} na pasta da avaliação, sem a senha de teste.`}
            </p>
          ) : null}
          {scenario.notes.length > 0 ? (
            <ul className={styles.list}>
              {scenario.notes.map((note) => (
                <li key={note} className={styles.muted}>
                  {note}
                </li>
              ))}
            </ul>
          ) : null}
        </SectionCard>
      ))}

      {execution.limitations.length > 0 ? (
        <SectionCard title="Limites desta execução">
          <ul className={styles.list}>
            {execution.limitations.map((limit) => (
              <li key={limit} className={styles.muted}>
                {limit}
              </li>
            ))}
          </ul>
        </SectionCard>
      ) : null}
    </>
  );
}
