import {
  Disclosure,
  InlineNotice,
  MetricGrid,
  MetricItem,
  RatioMeter,
  StageTimeline,
  StatusChip,
  StatusLabel,
  SurfaceCard,
  type TimelineStage
} from '@/shared/components/ui';
import { changeIn, noticeIn, useArrivals, useChangeMotion } from '@/shared/motion';
import type { PipelineSyncItem, PipelineTask } from '@/shared/schema/pipeline';
import { useMemo, useRef } from 'react';

import type { CycleStage } from '../../domain/cycle-stages';
import {
  deriveExecutionPanel,
  formatAgo,
  formatSpan,
  type ExecutionActor,
  type ExecutionStageRow
} from '../../domain/execution-panel';
import {
  EXECUTION_ACTOR_STATE_LABEL,
  EXECUTION_ACTOR_STATE_TONE,
  EXECUTION_ACTOR_TITLE,
  EXECUTION_STATUS_LABEL,
  EXECUTION_STATUS_TONE,
  EXECUTION_TURN_TEXT,
  STAGE_STATE_LABEL,
  STAGE_STATE_TONE
} from '../../domain/labels';
import { useClock } from '../../hooks/use-clock';
import styles from './execution-panel.module.scss';

interface ExecutionPanelProps {
  task: PipelineTask;
  stages: readonly CycleStage[];
  syncItems?: readonly PipelineSyncItem[];
}

/**
 * O que está acontecendo com a tarefa, de relance: estado, passos concluídos, tempo, quem tem a vez e o que pede atenção. Tudo vem
 * dos registros do motor. Não há percentual de tempo nem previsão: o motor não tem histórico de duração para estimar.
 */
export function ExecutionPanel({ task, stages, syncItems }: ExecutionPanelProps) {
  const now = useClock(task.status !== 'done');
  const model = useMemo(() => deriveExecutionPanel({ task, stages, syncItems, now }), [task, stages, syncItems, now]);
  const lastSignal = model.lastWorkSignalAt ? formatAgo(model.lastWorkSignalAt, now) : null;
  const pending = model.stepsTotal - model.stepsDone;

  // Movimento só onde diz algo (ver docs/redesign/movimento.md): o estado e o passo que mudaram, a etapa que passou a ser
  // a atual e o aviso que acabou de chegar. A barra de passos anda pela transição do próprio RatioMeter, só quando o valor
  // muda, e nada aqui se mexe na primeira leitura.
  const headRef = useRef<HTMLDivElement>(null);
  const timelineRef = useRef<HTMLDivElement>(null);
  const alertsRef = useRef<HTMLDivElement>(null);
  useChangeMotion(headRef, model.status, () => {
    changeIn(headRef.current?.firstElementChild ?? null);
  });
  useChangeMotion(headRef, `${model.currentStep?.id ?? ''}|${model.finished}`, () => {
    changeIn(headRef.current?.querySelector('[data-where]') ?? null);
  });
  useChangeMotion(timelineRef, model.currentStage?.id ?? null, () => {
    changeIn(timelineRef.current?.querySelector('[aria-current="step"]') ?? null);
  });
  useArrivals(
    alertsRef,
    '[data-alert]',
    model.alerts.map((alert) => alert.id),
    (arrived) => {
      noticeIn(arrived);
    }
  );

  return (
    <SurfaceCard as="section" aria-label="Execução da tarefa" className={styles.panel}>
      <div className={styles.head} ref={headRef}>
        <StatusChip tone={EXECUTION_STATUS_TONE[model.status]}>{EXECUTION_STATUS_LABEL[model.status]}</StatusChip>
        <p className={styles.where} role="status" data-where>
          {model.currentStep
            ? `Passo atual: ${model.currentStep.name}${model.currentStep.stageTitle ? ` (${model.currentStep.stageTitle})` : ''}. ${model.currentStep.waitsForRecord ? 'O Spock só observa este passo: espera o registro' : EXECUTION_TURN_TEXT[model.currentStep.owner]}.`
            : model.finished
              ? 'Todas as etapas estão concluídas.'
              : 'Nenhum passo pede nada agora.'}
        </p>
      </div>

      <RatioMeter
        label="Passos obrigatórios concluídos do ciclo"
        value={model.stepsTotal > 0 ? model.stepsDone / model.stepsTotal : 0}
        valueText={`${model.stepsDone} de ${model.stepsTotal} passos obrigatórios concluídos`}
        startLabel="0"
        endLabel={`${model.stepsTotal} passos`}
      />

      <MetricGrid aria-label="Números da execução" density="compact">
        <MetricItem
          label={model.finished ? 'Duração' : 'No ciclo há'}
          value={model.elapsedMs === null ? 'Sem dado' : formatSpan(model.elapsedMs)}
          hint={model.finished ? 'Da entrada ao último registro' : 'Desde que a tarefa entrou no ciclo'}
        />
        <MetricItem
          label="Último sinal de quem trabalha"
          value={lastSignal ?? 'Nenhum ainda'}
          hint="Do agente ou seu. As leituras do próprio Spock não contam: ele relê e registra sozinho ao abrir"
        />
        <MetricItem
          label="Passos obrigatórios"
          value={`${model.stepsDone} de ${model.stepsTotal}`}
          hint={pending > 0 ? `${pending} pendentes` : 'Nenhum pendente'}
        />
        <MetricItem
          label="Estimativa"
          value="Indisponível"
          hint="O Spock ainda não tem histórico de duração para estimar"
        />
      </MetricGrid>

      <div ref={timelineRef}>
        <StageTimeline
          aria-label="Etapas do ciclo"
          stages={model.stages.map(timelineStage)}
          currentId={model.currentStage?.id}
        />
      </div>

      <ul className={styles.actors} aria-label="Quem trabalha nesta tarefa">
        {model.actors
          .filter((actor) => actor.state !== 'none')
          .map((actor) => (
            <li key={actor.id} className={styles.actor}>
              <span className={styles.actorName}>{EXECUTION_ACTOR_TITLE[actor.id]}</span>
              <StatusLabel tone={EXECUTION_ACTOR_STATE_TONE[actor.state]}>
                {EXECUTION_ACTOR_STATE_LABEL[actor.state]}
              </StatusLabel>
              <span className={styles.actorDetail}>{actorDetail(actor, now)}</span>
            </li>
          ))}
      </ul>

      {model.alerts.length > 0 ? (
        <div className={styles.alerts} ref={alertsRef}>
          {model.alerts.map((alert) => (
            <div key={alert.id} data-alert data-motion-key={alert.id}>
              <InlineNotice tone={alert.tone} title={alert.title}>
                {alert.detail}
              </InlineNotice>
            </div>
          ))}
        </div>
      ) : null}

      <Disclosure summary="Como ler este painel" className={styles.method}>
        <dl className={styles.readings}>
          <div>
            <dt>Passos obrigatórios</dt>
            <dd>
              Quantos passos obrigatórios do ciclo o motor marcou como feitos; os opcionais e os dispensados não entram
              na conta, a mesma dos detalhes de cada etapa. A barra mede passos, não tempo: cada passo leva uma duração
              diferente.
            </dd>
          </div>
          <div>
            <dt>Quem trabalha</dt>
            <dd>
              O Spock sabe de quem é o passo atual e quando cada um registrou algo pela última vez. O último sinal de
              quem trabalha ignora os registros do próprio Spock. Ele não vê o agente trabalhando: &quot;É a vez&quot;
              não prova que ele está ativo.
            </dd>
          </div>
          <div>
            <dt>Estimativa</dt>
            <dd>Só aparece quando houver histórico de tarefas parecidas. Hoje não há, então o painel não chuta.</dd>
          </div>
          <div>
            <dt>Evidências</dt>
            <dd>
              {model.evidence.observed} registradas e conferidas pelo Spock; {model.evidence.declared} declaradas por
              quem executou, sem conferência.
            </dd>
          </div>
        </dl>
      </Disclosure>
    </SurfaceCard>
  );
}

function timelineStage(row: ExecutionStageRow): TimelineStage {
  return {
    id: row.id,
    label: row.title,
    tone: STAGE_STATE_TONE[row.state],
    status: (
      <>
        <StatusChip tone={STAGE_STATE_TONE[row.state]}>{STAGE_STATE_LABEL[row.state]}</StatusChip>
        {row.stepsTotal > 0 ? (
          <span className={styles.stageCount}>
            {row.stepsDone}/{row.stepsTotal} {row.stepsTotal === 1 ? 'passo' : 'passos'}
            {row.durationMs !== null ? ` · ${formatSpan(row.durationMs)}` : ''}
          </span>
        ) : null}
      </>
    )
  };
}

function actorDetail(actor: ExecutionActor, now: number): string {
  const count = `${actor.stepsDone} de ${actor.stepsTotal} passos`;
  const ago = actor.lastSignalAt ? formatAgo(actor.lastSignalAt, now) : null;
  if (ago) return `${count} · último registro ${ago}`;
  return actor.state === 'now' ? `${count} · ainda não registrou nada` : count;
}
