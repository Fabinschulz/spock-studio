import type { EngineClient } from '@/shared/api';
import {
  Disclosure,
  EmptyState,
  MetricGrid,
  MetricItem,
  Page,
  ResourceView,
  ScrollRegion,
  StatusChip
} from '@/shared/components/ui';
import { cyclePath, pathTo } from '@/shared/routing';
import { CLASSIFICATION_LABEL } from '@/features/task-planning';
import { taskKindLabel, taskRiskLabel } from '@/features/timeline';
import { Button } from '@mariliz/ui-kit';
import { Link, useNavigate } from 'react-router';

import { STAGE_ORDER, type CycleStage } from '../domain/cycle-stages';
import { cycleOverviewDetails } from '../domain/cycle-journey';
import { STAGE_STATE_LABEL, STAGE_STATE_TONE, STAGE_TITLE } from '../domain/labels';
import type { OverviewRow } from '../domain/overview';
import { OVERVIEW_LIMIT, useCycleOverview } from '../hooks/use-cycle-overview';
import styles from './engineering-cycle.module.scss';

/**
 * Uma linha por tarefa do projeto, com o estado resumido de cada etapa, o que bloqueia e o que o plano aprovado diz. Só lê: não
 * executa nada, nem em paralelo, e cada linha leva ao detalhe da tarefa.
 */
export function CycleOverview({
  client,
  projectId,
  projectName
}: {
  client: EngineClient;
  projectId: string;
  projectName: string;
}) {
  const overview = useCycleOverview(client, projectId);
  const navigate = useNavigate();
  return (
    <Page
      title="Ciclo de engenharia"
      meta={`Engenharia (${projectName})`}
      width="wide"
      description="As tarefas do ciclo, da demanda à entrega."
      details={cycleOverviewDetails()}
      actions={
        <Button variant="outlined" size="small" disabled={overview.refreshing} onClick={() => overview.reload()}>
          {overview.refreshing ? 'Atualizando…' : 'Atualizar'}
        </Button>
      }
    >
      <ResourceView
        resource={overview}
        loading="Lendo as tarefas do ciclo…"
        fallbackError="Não consegui ler as tarefas do ciclo agora."
      >
        {(value) =>
          value.rows.length === 0 ? (
            <EmptyState
              title="Nenhuma tarefa no ciclo"
              action={
                <Button type="button" variant="contained" onClick={() => navigate(pathTo('engineeringRequest'))}>
                  Fazer um pedido
                </Button>
              }
            >
              Uma tarefa entra quando o pedido é aberto a partir dela ou quando um plano de várias tarefas é aprovado.
            </EmptyState>
          ) : (
            <>
              <OverviewMetrics rows={value.rows} total={value.total} unread={value.unread} />
              {value.total > OVERVIEW_LIMIT ? (
                <p className={styles.muted} role="status">
                  Mostrando {value.rows.length} de {value.total} tarefas.
                </p>
              ) : null}
              {value.unread > 0 ? (
                <p className={styles.muted} role="status">
                  {value.unread === 1 ? '1 tarefa não pôde ser lida' : `${value.unread} tarefas não puderam ser lidas`}{' '}
                  agora; a linha dela diz isso.
                </p>
              ) : null}
              <ScrollRegion label="Tarefas do ciclo" className={styles.scroll}>
                <table className={styles.table}>
                  <caption className={styles.muted}>Estado de cada etapa, por tarefa</caption>
                  <thead>
                    <tr>
                      <th scope="col">Tarefa</th>
                      <th scope="col">Etapa atual</th>
                      {STAGE_ORDER.map((id) => (
                        <th key={id} scope="col">
                          {STAGE_TITLE[id]}
                        </th>
                      ))}
                      <th scope="col">Plano e bloqueios</th>
                    </tr>
                  </thead>
                  <tbody>
                    {value.rows.map((row) => (
                      <Row key={row.summary.taskId} row={row} />
                    ))}
                  </tbody>
                </table>
              </ScrollRegion>
            </>
          )
        }
      </ResourceView>
    </Page>
  );
}

/** Contagens reais do overview: tarefas, o que pede atenção e o que está bloqueado, sem métricas inventadas. */
function OverviewMetrics({ rows, total, unread }: { rows: readonly OverviewRow[]; total: number; unread: number }) {
  let needing = 0;
  let blocked = 0;
  for (const row of rows) {
    if (row.current) needing += 1;
    if (row.stages?.some((stage) => stage.state === 'blocked' || stage.state === 'failed')) blocked += 1;
  }
  return (
    <div className={styles.glance}>
      <MetricGrid aria-label="Resumo do ciclo" density="compact" className={styles.metrics}>
        <MetricItem label="Tarefas" value={total} />
        <MetricItem label="Pedem algo" value={needing} tone={needing > 0 ? 'info' : 'neutral'} />
        <MetricItem label="Bloqueadas ou falhas" value={blocked} tone={blocked > 0 ? 'warning' : 'neutral'} />
        {unread > 0 ? <MetricItem label="Não lidas" value={unread} tone="danger" /> : null}
      </MetricGrid>
      <Disclosure summary="Como ler este resumo" className={styles.method}>
        <dl className={styles.readings}>
          <div>
            <dt>Tarefas</dt>
            <dd>Total de tarefas no ciclo do projeto (pode haver mais do que a tabela mostra se houver limite).</dd>
          </div>
          <div>
            <dt>Pedem algo</dt>
            <dd>Tarefas com uma etapa atual que ainda pede acao. Nao e uma nota de saude do portfolio.</dd>
          </div>
          <div>
            <dt>Bloqueadas ou falhas</dt>
            <dd>Tarefas com ao menos uma etapa bloqueada ou com falha na ultima leitura.</dd>
          </div>
          <div>
            <dt>Não lidas</dt>
            <dd>Leituras que falharam agora; a linha da tarefa diz isso. Nao entram como zero nas outras contagens.</dd>
          </div>
        </dl>
      </Disclosure>
    </div>
  );
}

function Row({ row }: { row: OverviewRow }) {
  const { summary } = row;
  return (
    <tr>
      <th scope="row">
        <Link to={cyclePath(summary.key)}>{summary.key}</Link>
        <p className={styles.muted}>
          {taskKindLabel(summary.kind)} · risco {taskRiskLabel(summary.risk)}
        </p>
      </th>
      {row.stages ? (
        <>
          <td>{row.current ? row.current.title : 'Nenhuma pede algo'}</td>
          {STAGE_ORDER.map((id) => {
            const stage = row.stages!.find((candidate) => candidate.id === id) as CycleStage;
            return (
              <td key={id} className={styles.cellState}>
                <StatusChip tone={STAGE_STATE_TONE[stage.state]}>{STAGE_STATE_LABEL[stage.state]}</StatusChip>
              </td>
            );
          })}
        </>
      ) : (
        <td colSpan={STAGE_ORDER.length + 1}>
          Não consegui ler esta tarefa agora: o estado das etapas é desconhecido.
        </td>
      )}
      <td>{blockText(row)}</td>
    </tr>
  );
}

/** O que o plano e os estados dizem sobre impedimentos; sem plano, a linha diz que o plano não tem o que dizer. */
function blockText(row: OverviewRow) {
  const lines: string[] = [];
  if (row.plan) {
    lines.push(`Plano v${row.plan.version}: ${CLASSIFICATION_LABEL[row.plan.classification]}.`);
    if (row.plan.dependsOn.length > 0) lines.push(`Depende de ${row.plan.dependsOn.join(', ')}.`);
    if (row.plan.conflictsWith.length > 0) lines.push(`Conflita com ${row.plan.conflictsWith.join(', ')}.`);
    lines.push(...row.plan.blockedBy);
  } else {
    lines.push('Sem plano de várias tarefas.');
  }
  for (const stage of row.stages ?? []) {
    if (stage.state === 'blocked' || stage.state === 'failed')
      lines.push(`${stage.title}: ${STAGE_STATE_LABEL[stage.state].toLowerCase()}. ${stage.headline}`);
  }
  return (
    <ul className={styles.plain}>
      {lines.map((line) => (
        <li key={line}>{line}</li>
      ))}
    </ul>
  );
}
