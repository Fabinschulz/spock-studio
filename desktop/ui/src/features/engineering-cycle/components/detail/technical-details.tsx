import { STEP_STATE_LABEL } from '@/features/pipeline-task';
import { SessionTraces, readTraces } from '@/features/timeline';
import type { EngineClient } from '@/shared/api';
import { ResourceView, SurfaceCard } from '@/shared/components/ui';
import { useAsyncResource } from '@/shared/hooks';
import type { PipelineTask } from '@/shared/schema/pipeline';
import { formatEngineDate } from '@/shared/utils';
import { Button } from '@mariliz/ui-kit';
import { useCallback, useId, useState } from 'react';

import { ACTOR_TEXT } from '../../domain/labels';
import styles from '../engineering-cycle.module.scss';

const HISTORY_LIMIT = 30;
const KIND_TEXT: Record<string, string> = {
  create: 'Criada',
  step: 'Passo',
  artifact: 'Artefato',
  classification: 'Classificação',
  binding: 'Vínculo'
};

interface TechnicalDetailsProps {
  client: EngineClient;
  projectId: string;
  task: PipelineTask;
}

/**
 * A linha do tempo técnica da tarefa: as transições que o motor registrou e as sessões da IDE carimbadas com o `traceId` dela. Fica
 * recolhida e só lê o rastro quando é aberta; o que o rastro declara não saber aparece junto, sem suavizar.
 */
export function TechnicalDetails({ client, projectId, task }: TechnicalDetailsProps) {
  const [open, setOpen] = useState(false);
  const contentId = useId();
  return (
    <SurfaceCard as="section" aria-label="Detalhes técnicos" className={styles.stage}>
      <div className={styles.stageHeader}>
        <h2 className={styles.stageTitle}>Detalhes técnicos</h2>
        <Button
          variant="outlined"
          size="small"
          aria-label={open ? 'Ocultar detalhes técnicos' : 'Mostrar detalhes técnicos'}
          aria-expanded={open}
          aria-controls={contentId}
          onClick={() => setOpen((v) => !v)}
        >
          {open ? 'Ocultar' : 'Mostrar'}
        </Button>
      </div>
      <p className={styles.muted}>
        O histórico de transições e as sessões da IDE desta tarefa. Serve para auditar, não para decidir.
      </p>
      {open ? (
        <div id={contentId} className={styles.content}>
          <History task={task} />
          <Sessions client={client} projectId={projectId} task={task} />
        </div>
      ) : null}
    </SurfaceCard>
  );
}

function History({ task }: { task: PipelineTask }) {
  const recent = task.history.slice(-HISTORY_LIMIT).reverse();
  const nameOf = (id: string | null) => task.steps.find((step) => step.id === id)?.name ?? id;
  return (
    <section className={styles.section} aria-label="Histórico da tarefa">
      <h3 className={styles.subtitle}>Histórico da tarefa</h3>
      {recent.length === 0 ? (
        <p className={styles.muted}>Nenhuma transição registrada.</p>
      ) : (
        <>
          <p className={styles.muted}>
            {task.history.length > HISTORY_LIMIT
              ? `As ${HISTORY_LIMIT} mais recentes de ${task.history.length}.`
              : `${task.history.length} transições.`}{' '}
            Id da tarefa e do rastro: <code>{task.taskId}</code>.
          </p>
          <ol className={styles.plain} aria-label="Transições da tarefa">
            {recent.map((entry) => (
              <li key={`${entry.at}:${entry.kind}:${entry.stepId}:${entry.to}`} className={styles.timelineEvent}>
                <span className={styles.muted}>{formatEngineDate(entry.at)}</span>
                <span>
                  {ACTOR_TEXT[entry.actor] ?? entry.actor}: {KIND_TEXT[entry.kind] ?? entry.kind}
                  {entry.stepId ? ` “${nameOf(entry.stepId)}”` : ''}
                  {entry.to
                    ? entry.kind === 'step'
                      ? ` (${entry.from ? `${STEP_STATE_LABEL[entry.from as keyof typeof STEP_STATE_LABEL] ?? entry.from} → ` : ''}${STEP_STATE_LABEL[entry.to as keyof typeof STEP_STATE_LABEL] ?? entry.to})`
                      : ` (${entry.to})`
                    : ''}
                  {entry.reason ? `. ${entry.reason}` : ''}
                </span>
              </li>
            ))}
          </ol>
        </>
      )}
    </section>
  );
}

function Sessions({ client, projectId, task }: TechnicalDetailsProps) {
  const load = useCallback(() => readTraces(client, projectId), [client, projectId]);
  const traces = useAsyncResource(load);
  return (
    <section className={styles.section} aria-label="Sessões da IDE desta tarefa">
      <h3 className={styles.subtitle}>Sessões da IDE</h3>
      <ResourceView
        resource={traces}
        loading="Lendo as sessões da IDE…"
        fallbackError="Não consegui ler as sessões da IDE."
      >
        {(data) => {
          const mine = data.traces.filter((trace) => trace.traceId === task.taskId);
          const unlinked = data.traces.filter((trace) => !trace.traceId).length;
          return (
            <>
              <SessionTraces
                data={{ ...data, traces: mine }}
                emptyLabel="Nenhuma sessão da IDE tocou esta tarefa pelas ferramentas do ciclo."
              />
              {unlinked > 0 ? (
                <p className={styles.muted}>
                  {unlinked === 1
                    ? '1 sessão do projeto não carrega o identificador da tarefa'
                    : `${unlinked} sessões do projeto não carregam o identificador da tarefa`}
                  : não dá para dizer se tocaram esta.
                </p>
              ) : null}
            </>
          );
        }}
      </ResourceView>
    </section>
  );
}
