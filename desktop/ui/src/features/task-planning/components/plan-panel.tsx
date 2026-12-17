import { RefreshButton } from '@/shared/components/ui/molecules';
import { InlineNotice, SkeletonList, StatusLabel } from '@/shared/components';
import { cyclePath, pathTo } from '@/shared/routing';
import type { OpenWorkItem, PlanVersion } from '@/shared/schema';
import { formatEngineDate } from '@/shared/utils';
import { Button } from '@mariliz/ui-kit';
import { useId } from 'react';

import { firstScheduleKey, firstScheduleWorkItem, followTargets, type PlanFollowTarget } from '../domain/plan-handoff';
import {
  BASIS_HINT,
  BASIS_LABEL,
  BASIS_TONE,
  CLASSIFICATION_LABEL,
  CLASSIFICATION_ORDER,
  CLASSIFICATION_TONE,
  PLAN_STATUS_LABEL,
  PLAN_STATUS_TONE,
  approvalState,
  countByClassification,
  selectionDrift
} from '../domain/plan-labels';
import { useTaskPlan } from '../hooks/use-task-plan';
import type { PlanningApi } from '../service/planning-api';
import { PlanItemCard } from './plan-item-card';
import { PlanOverview } from './plan-overview';
import styles from './plan-panel.module.scss';

interface PlanPanelProps {
  api: PlanningApi;
  projectId: string;
  /** A seleção de agora. O plano parte dela ao abrir; se ela mudar depois, o painel avisa e permite atualizar. */
  selected: readonly OpenWorkItem[];
  /** O plano tirou a tarefa: quem chama a desmarca, para a seleção e o plano seguirem iguais. */
  onDeselect: (key: string) => void;
  onClose: () => void;
  /** Depois de aprovar: abrir o pedido de engenharia com a 1ª etapa do cronograma. */
  onOpenFirstWork?: (item: OpenWorkItem) => void;
  /** Depois de aprovar: acompanhar o ciclo das tarefas do plano ali mesmo, na ordem do cronograma. */
  onFollowCycle?: (targets: readonly PlanFollowTarget[]) => void;
}

const BASES = ['declared', 'observed', 'inferred'] as const;

function Legend() {
  return (
    <ul className={styles.legend} aria-label="Como ler as razões do plano">
      {BASES.map((basis) => (
        <li key={basis}>
          <StatusLabel tone={BASIS_TONE[basis]}>{BASIS_LABEL[basis]}</StatusLabel> {BASIS_HINT[basis]}
        </li>
      ))}
    </ul>
  );
}

function PlanStatusLine({ plan, created }: { plan: PlanVersion; created: boolean }) {
  return (
    <p className={styles.statusLine}>
      <StatusLabel tone={PLAN_STATUS_TONE[plan.status]}>{PLAN_STATUS_LABEL[plan.status]}</StatusLabel>
      <span>
        Versão {plan.version}
        {plan.parentVersion ? `, a partir da ${plan.parentVersion}` : ''}
      </span>
      <span>{plan.content.selection.length === 1 ? '1 tarefa' : `${plan.content.selection.length} tarefas`}</span>
      {plan.approvedAt ? <span>Aprovado em {formatEngineDate(plan.approvedAt)}</span> : null}
      {!created && plan.version === 1 ? <span>Esta análise já existia: nada mudou.</span> : null}
    </p>
  );
}

/**
 * O plano de execução das tarefas selecionadas, calculado pelo motor sem modelo: o que depende de quê, o que está bloqueado, as fases e o que
 * pode andar junto. Aprovar registra a versão que a pessoa viu; nada aqui inicia execução, cria ambiente ou escreve no Jira.
 * Depois de aprovar, o painel aponta o ciclo e o pedido da 1ª etapa do cronograma.
 */
export function PlanPanel({
  api,
  projectId,
  selected,
  onDeselect,
  onClose,
  onOpenFirstWork,
  onFollowCycle
}: PlanPanelProps) {
  const titleId = useId();
  const { state, approval, adjust, approve, retry } = useTaskPlan(api, projectId, selected);

  const shown = state.status === 'ready' ? state.plan : state.status === 'loading' ? state.previous : state.previous;
  const busy = state.status === 'loading';

  const remove = async (key: string) => {
    if (await adjust({ remove: [key] })) onDeselect(key);
  };

  const drift = shown
    ? selectionDrift(
        shown.content,
        selected.map((item) => item.key)
      )
    : { added: [], removed: [] };
  const drifted = drift.added.length + drift.removed.length > 0;
  const update = () =>
    void adjust({ add: selected.filter((item) => drift.added.includes(item.key)), remove: drift.removed });

  const approvable = shown ? approvalState(shown) : { canApprove: false, reason: null };
  const items = shown
    ? CLASSIFICATION_ORDER.flatMap((classification) =>
        shown.content.items.filter((item) => item.classification === classification)
      )
    : [];
  const firstKey = shown ? firstScheduleKey(shown.content) : null;
  const firstWork = shown ? firstScheduleWorkItem(shown.content, selected) : null;

  return (
    <section className={styles.panel} aria-labelledby={titleId} aria-busy={busy}>
      <header className={styles.header}>
        <div>
          <h3 id={titleId} className={styles.title}>
            Plano das tarefas selecionadas
          </h3>
          <p className={styles.muted}>
            Calculado pelo Spock a partir do que o Jira e o projeto mostram. Nenhuma tarefa é iniciada por aqui.
          </p>
        </div>
        <Button variant="text" size="small" onClick={onClose}>
          Fechar o plano
        </Button>
      </header>

      {state.status === 'loading' && !shown ? (
        <SkeletonList label="Analisando as tarefas selecionadas…" rows={3} />
      ) : null}
      {state.status === 'loading' && shown ? (
        <p className={styles.muted} role="status">
          Atualizando o plano…
        </p>
      ) : null}

      {state.status === 'error' ? (
        <InlineNotice tone="danger">
          <p>{state.message}</p>
          <Button variant="text" size="small" onClick={retry}>
            {state.previous ? 'Voltar ao plano anterior' : 'Tentar de novo'}
          </Button>
        </InlineNotice>
      ) : null}

      {shown ? (
        <>
          <PlanStatusLine plan={shown} created={state.status === 'ready' ? state.created : true} />
          {shown.version > 1 && shown.status === 'proposed' ? (
            <p className={styles.muted}>
              As versões anteriores ficam guardadas. Só a aprovação desta versão vale para o que será executado.
            </p>
          ) : null}

          {drifted ? (
            <InlineNotice tone="warning">
              <p>
                A seleção mudou depois desta análise
                {drift.added.length > 0 ? `: entram ${drift.added.join(', ')}` : ''}
                {drift.removed.length > 0
                  ? `${drift.added.length > 0 ? ';' : ':'} saem ${drift.removed.join(', ')}`
                  : ''}
                .
              </p>
              <RefreshButton label="Atualizar o plano" disabled={busy} onClick={update} />
            </InlineNotice>
          ) : null}

          <Legend />

          <ul className={styles.counts} aria-label="Resumo por classificação">
            {countByClassification(shown.content.items).map(({ classification, count }) => (
              <li key={classification}>
                <StatusLabel tone={CLASSIFICATION_TONE[classification]}>
                  {CLASSIFICATION_LABEL[classification]}: {count}
                </StatusLabel>
              </li>
            ))}
          </ul>

          <ul className={styles.items} aria-label="Tarefas do plano">
            {items.map((item) => (
              <PlanItemCard
                key={item.key}
                item={item}
                removable={!busy && shown.content.items.length > 1}
                onRemove={(key) => void remove(key)}
              />
            ))}
          </ul>

          <PlanOverview content={shown.content} />

          <footer className={styles.footer}>
            {shown.status === 'approved' ? (
              <>
                <p className={styles.muted}>
                  Plano aprovado. O Spock registrou a versão; a execução segue no ciclo de cada tarefa.
                </p>
                <div className={styles.nextActions} aria-label="Próximos passos do plano">
                  {onFollowCycle ? (
                    <Button variant="contained" onClick={() => onFollowCycle(followTargets(shown.content))}>
                      Acompanhar aqui
                    </Button>
                  ) : null}
                  <Button
                    variant={onFollowCycle ? 'text' : 'contained'}
                    href={firstKey ? cyclePath(firstKey) : pathTo('cycle')}
                  >
                    {firstKey ? `Abrir ciclo de ${firstKey}` : 'Abrir ciclo'}
                  </Button>
                  {firstWork && onOpenFirstWork ? (
                    <Button variant="outlined" color="inherit" onClick={() => onOpenFirstWork(firstWork)}>
                      Abrir pedido da 1ª etapa ({firstWork.key})
                    </Button>
                  ) : null}
                </div>
              </>
            ) : (
              <>
                {approvable.reason ? <p className={styles.muted}>{approvable.reason}</p> : null}
                {approval.error ? (
                  <InlineNotice tone="danger">
                    <p>{approval.error}</p>
                  </InlineNotice>
                ) : null}
                <Button
                  variant="contained"
                  disabled={!approvable.canApprove || busy || approval.busy || drifted}
                  onClick={() => void approve()}
                >
                  {approval.busy ? 'Aprovando…' : `Aprovar a versão ${shown.version}`}
                </Button>
                {drifted ? (
                  <p className={styles.muted}>Atualize o plano com a seleção atual antes de aprovar.</p>
                ) : null}
              </>
            )}
          </footer>
        </>
      ) : null}
    </section>
  );
}
