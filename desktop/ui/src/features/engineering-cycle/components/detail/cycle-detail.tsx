import { RefreshButton } from '@/shared/components/ui/molecules';
import type { EngineClient } from '@/shared/api';
import {
  Disclosure,
  EmptyState,
  Page,
  ResourceView,
  StageTimeline,
  StatusChip,
  SurfaceCard,
  type TimelineStage
} from '@/shared/components/ui';
import { DeliveryEndActions } from '@/features/delivery-decision';
import { TaskReadinessPanel } from '@/features/task-readiness';
import { pathTo } from '@/shared/routing';
import { taskKindLabel, taskRiskLabel } from '@/features/timeline';
import { Button } from '@mariliz/ui-kit';
import { useMemo, useState, type ReactNode } from 'react';
import { useNavigate } from 'react-router';

import {
  currentStage,
  deriveCycle,
  emptyCycle,
  STAGE_ORDER,
  type CycleStage,
  type StageId
} from '../../domain/cycle-stages';
import { cycleTaskDetails } from '../cycle-journey';
import { STAGE_STATE_LABEL, STAGE_STATE_TONE } from '../../domain/labels';
import { useCycle, type CycleResource } from '../../hooks/use-cycle';
import type { CycleSnapshot } from '../../service/cycle-api';
import { CycleDetailGlance } from './cycle-detail-glance';
import { deriveDeliveryEnd } from '../../domain/delivery-end';
import { DeliveryResult } from '../delivery-result/delivery-result';
import { ExecutionPanel } from './execution-panel';
import styles from '../engineering-cycle.module.scss';
import { StageSection } from '../stages/stage-section';
import { DemandContent } from '../stages/demand-content';
import { DeliveryContent } from '../stages/delivery-content';
import { EngineeringContent } from '../stages/engineering-content';
import { PlanningContent } from '../stages/planning-content';
import { PullRequestContent } from '../stages/pull-request-content';
import { QaContent } from '../stages/qa-content';
import { QualityContent } from '../stages/quality-content';
import type { StageContentProps } from '../stages/types';
import { TechnicalDetails } from './technical-details';

const CONTENT: Record<StageId, (props: StageContentProps) => ReactNode> = {
  demand: (props) => <DemandContent {...props} />,
  planning: (props) => <PlanningContent {...props} />,
  engineering: (props) => <EngineeringContent {...props} />,
  quality: (props) => <QualityContent {...props} />,
  pullRequest: (props) => <PullRequestContent {...props} />,
  qa: (props) => <QaContent {...props} />,
  delivery: (props) => <DeliveryContent {...props} />
};

const ABSENT = 'Esta tarefa ainda não entrou no ciclo do Spock.';

interface CycleDetailProps {
  client: EngineClient;
  projectId: string;
  projectName: string;
  taskKey: string;
}

/** A tarefa do começo ao fim: sete etapas na ordem do ciclo, com o painel que já existia para cada uma por dentro. Só lê: nenhuma decisão passa por aqui, a não ser as que o painel de Entrega já oferecia. */
export function CycleDetail({ client, projectId, projectName, taskKey }: CycleDetailProps) {
  const cycle = useCycle(client, projectId, taskKey);
  return (
    <Page
      title={`Ciclo de ${taskKey}`}
      meta={`Projetos (${projectName})`}
      width="wide"
      description="Da demanda à entrega, na ordem em que o Spock enxerga a tarefa."
      details={cycleTaskDetails()}
      actions={
        <>
          <RefreshButton busy={cycle.refreshing} busyLabel="Atualizando…" onClick={() => cycle.reload()} />
          <Button type="button" variant="text" size="small" href={pathTo('cycle')}>
            Todas as tarefas
          </Button>
        </>
      }
    >
      <CycleView client={client} projectId={projectId} cycle={cycle} />
    </Page>
  );
}

/** `full`: a tela cheia, com resumo, faixa e cada etapa à vista. `panel`: a Home, com o painel de execução e o detalhe das etapas recolhido. */
export type CycleLayout = 'full' | 'panel';

/** O ciclo lido, do jeito que a tela cheia e a Home mostram: faixa de etapas, resumo e cada etapa por dentro. */
export function CycleView({
  client,
  projectId,
  cycle,
  layout = 'full'
}: {
  client: EngineClient;
  projectId: string;
  cycle: CycleResource;
  layout?: CycleLayout;
}) {
  return (
    <ResourceView
      resource={cycle}
      loading="Lendo o ciclo da tarefa…"
      fallbackError="Não consegui ler o ciclo da tarefa agora."
    >
      {(snapshot) =>
        snapshot ? (
          <Ready
            client={client}
            projectId={projectId}
            snapshot={snapshot}
            layout={layout}
            onChanged={() => cycle.reload()}
          />
        ) : (
          <Absent />
        )
      }
    </ResourceView>
  );
}

function Absent() {
  const navigate = useNavigate();
  const stages = emptyCycle(ABSENT);
  return (
    <>
      <TimelineStrip stages={stages} />
      <EmptyState
        action={
          <Button type="button" variant="contained" onClick={() => navigate(pathTo('engineeringRequest'))}>
            Fazer um pedido
          </Button>
        }
      >
        {ABSENT} Ela entra quando o pedido é aberto a partir da tarefa ou quando um plano de várias tarefas é aprovado.
      </EmptyState>
    </>
  );
}

function TimelineStrip({ stages, currentId = null }: { stages: readonly CycleStage[]; currentId?: string | null }) {
  const items: TimelineStage[] = stages.map((stage) => ({
    id: stage.id,
    label: stage.title,
    tone: STAGE_STATE_TONE[stage.state],
    status: <StatusChip tone={STAGE_STATE_TONE[stage.state]}>{STAGE_STATE_LABEL[stage.state]}</StatusChip>
  }));
  return <StageTimeline aria-label="Etapas do ciclo" stages={items} currentId={currentId} />;
}

function Ready({
  client,
  projectId,
  snapshot,
  layout,
  onChanged
}: {
  client: EngineClient;
  projectId: string;
  snapshot: CycleSnapshot;
  layout: CycleLayout;
  onChanged: () => void;
}) {
  const { task } = snapshot.result;
  const stages = useMemo(
    () =>
      deriveCycle({
        task,
        readiness: snapshot.result.readiness,
        iterations: snapshot.iterations,
        syncItems: snapshot.result.items
      }),
    [task, snapshot.result.readiness, snapshot.result.items, snapshot.iterations]
  );
  const [open, setOpen] = useState<ReadonlySet<StageId>>(new Set());
  const toggle = (id: StageId) =>
    setOpen((current) => {
      const next = new Set(current);
      if (!next.delete(id)) next.add(id);
      return next;
    });
  const current = currentStage(stages);
  // Na Home o cartão do fim da entrega traz as decisões (e só enquanto elas estão em aberto); aí a etapa de Entrega não as repete.
  const decisionsInCard =
    layout === 'panel' && snapshot.iterations !== null && deriveDeliveryEnd(stages)?.canAct === true;

  const stageList = (
    <ol className={styles.stages} aria-label="Detalhe de cada etapa">
      {STAGE_ORDER.map((id, index) => {
        const stage = stages.find((candidate) => candidate.id === id)!;
        return (
          <StageSection key={id} stage={stage} index={index} expanded={open.has(id)} onToggle={() => toggle(id)}>
            {CONTENT[id]({ client, projectId, snapshot, stage, onChanged, decisionsInCard })}
          </StageSection>
        );
      })}
    </ol>
  );
  const technical = <TechnicalDetails client={client} projectId={projectId} task={task} />;

  if (layout === 'panel') {
    const end = deriveDeliveryEnd(stages);
    return (
      <>
        <TaskReadinessPanel client={client} projectId={projectId} taskKey={task.key} onChanged={onChanged} />
        <DeliveryResult
          client={client}
          projectId={projectId}
          task={task}
          stages={stages}
          end={end}
          endActions={
            snapshot.iterations ? (
              <DeliveryEndActions
                client={client}
                projectId={projectId}
                taskId={task.taskId}
                exhausted={snapshot.iterations.exhausted}
                maxIterations={snapshot.iterations.maxIterations}
                onChanged={onChanged}
              />
            ) : null
          }
        />
        <ExecutionPanel task={task} stages={stages} syncItems={snapshot.result.items} />
        <Disclosure summary="Detalhes de cada etapa" className={styles.method}>
          {stageList}
          {technical}
        </Disclosure>
      </>
    );
  }

  return (
    <>
      <TaskReadinessPanel client={client} projectId={projectId} taskKey={task.key} onChanged={onChanged} />
      <CycleDetailGlance stages={stages} task={task} />
      <SurfaceCard as="section" aria-label="Resumo do ciclo" className={styles.summary}>
        <p className={styles.where} role="status">
          {task.key} · {taskKindLabel(task.classification.kind)} · risco {taskRiskLabel(task.classification.risk)}.{' '}
          {current
            ? `Etapa atual: ${current.title} (${STAGE_STATE_LABEL[current.state].toLowerCase()}). ${current.next}`
            : 'Nenhuma etapa pede nada agora.'}
        </p>
        <TimelineStrip stages={stages} currentId={current?.id ?? null} />
        <Disclosure summary="Como ler a faixa de etapas" className={styles.method}>
          <p className={styles.muted}>
            Cada chip e o estado que o motor leu naquela etapa (pendente, em andamento, concluida, bloqueada, falhou,
            dispensada ou sem dado). A etapa destacada e a atual: a primeira que ainda pede algo. Sem dado nao e
            sucesso.
          </p>
        </Disclosure>
      </SurfaceCard>
      {stageList}
      {technical}
    </>
  );
}
