import { RefreshButton } from '@/shared/components/ui/molecules';
import type { EngineClient } from '@/shared/api';
import { InlineNotice, PageSection, ResourceView } from '@/shared/components';
import { useAction } from '@/shared/hooks';
import type { AssessmentView, StoredPlan } from '@/shared/schema';
import { formatEngineDate } from '@/shared/utils';
import { useRef, useState, type Dispatch, type SetStateAction } from 'react';

import { toggleConfirmed, type PlanApprovalState } from '../../domain/approval';
import { dataRunApproval } from '../../domain/data-approval';
import { shortHash } from '../../domain/labels';
import { addScenarioForPage } from '../../domain/plan-draft';
import { versionOf } from '../../domain/plan-versions';
import { environmentReady as isEnvironmentReady } from '../../domain/stages';
import { DEFAULT_VIEWPORT } from '../../domain/viewports';
import { usePlanDraft } from '../../hooks/use-plan-draft';
import { useProposal, useStoredPlan } from '../../hooks/use-assessments';
import { useTestData } from '../../hooks/use-data';
import { savePlan, startRun } from '../../service/assessment-api';
import styles from '../common/common.module.scss';
import { ApprovalForm } from './approval-form';
import { ApprovalStrip } from './approval-strip';
import { PlanEditor } from './plan-editor';
import { ProposalView } from './proposal-view';
import { RegressionPanel } from './regression-panel';
import { VersionsCard } from './versions-card';

interface PlanPanelProps {
  client: EngineClient;
  projectId: string;
  view: AssessmentView;
  /** A execução começou: a tela passa a acompanhá-la. */
  onStarted: (runId: string, liveView: boolean) => void;
  onChanged: () => void;
  /** O que a pessoa já aprovou e confirmou. Mora acima das abas para não sumir quando ela troca de aba. */
  approval: PlanApprovalState;
  onApproval: Dispatch<SetStateAction<PlanApprovalState>>;
}

/**
 * O plano de testes: o que o agente propôs, o que está guardado e a aprovação. A pessoa lê o plano em frases, edita, salva (o
 * motor confere tudo e devolve todos os problemas de uma vez) e só então aprova. A aprovação vale para a impressão do plano
 * salvo: mudar uma vírgula gera outra impressão, a aprovação some, e o motor recusa rodar um plano que não é o aprovado.
 */
export function PlanPanel({ client, projectId, view, onStarted, onChanged, approval, onApproval }: PlanPanelProps) {
  const assessmentId = view.assessment.id;
  const stored = useStoredPlan(client, projectId, assessmentId);
  const proposal = useProposal(client, projectId);
  const storedPlan = stored.status === 'ready' ? stored.value.plan : null;
  const versions = stored.status === 'ready' ? stored.value.versions : [];
  const storedHash = storedPlan?.hash ?? null;
  const { draft, dirty, problems, setProblems, replace, edit, discard } = usePlanDraft(storedPlan);
  const { approvedHash, confirmed, data: dataApproval } = approval;
  const approvalRef = useRef<HTMLDivElement>(null);
  // Acompanhar a página ao vivo vem ligado no ambiente local e desligado nos demais: lá a página pode mostrar dados de gente de verdade.
  const [liveChoice, setLiveChoice] = useState<boolean | null>(null);
  const [viewport, setViewport] = useState(DEFAULT_VIEWPORT);
  const liveView = liveChoice ?? view.assessment.environment.kind === 'local';
  // O plano de dados de teste tem aprovação própria, presa à impressão dele. Se a leitura falha, a execução segue como sempre:
  // o motor recusa sozinho uma execução com plano de dados que não foi aprovado.
  const testData = useTestData(client, projectId, assessmentId);
  const dataView = testData.status === 'ready' ? testData.value : null;
  const closed = view.assessment.state !== 'open';

  const saving = useAction(() => {
    stored.reload();
    onChanged();
  });
  const running = useAction(onChanged);

  const approved = storedHash !== null && approvedHash === storedHash;
  const environmentReady = isEnvironmentReady(view.assessment.stages);

  const save = async () => {
    if (!draft) return;
    setProblems([]);
    await saving.run(
      async () => {
        const submission = await savePlan(client, projectId, assessmentId, draft);
        if (!submission.accepted) setProblems(submission.problems);
        // Um plano recusado não é guardado: o rascunho continua como a pessoa o deixou, para ela corrigir.
        return submission;
      },
      'Não foi possível salvar o plano.',
      { success: (submission) => (submission.accepted ? 'Plano salvo. Revise e aprove para executar.' : null) }
    );
  };

  const run = async (plan: StoredPlan) => {
    const outcome: { runId: string | null } = { runId: null };
    const ok = await running.run(async () => {
      outcome.runId = await startRun(
        client,
        projectId,
        assessmentId,
        plan.hash,
        confirmed,
        dataRunApproval(dataView, dataApproval),
        liveView,
        viewport === DEFAULT_VIEWPORT ? null : viewport
      );
    }, 'Não foi possível executar o plano.');
    // O motor recusou: o plano guardado pode não ser mais o que a pessoa viu, então relê.
    if (!ok) {
      stored.reload();
      testData.reload();
    } else if (outcome.runId) {
      // Mandar executar é a aprovação: a versão nasce no motor, e a lista de versões precisa vir de novo.
      stored.reload();
      onStarted(outcome.runId, liveView);
    }
  };

  const goToApproval = () => {
    const region = approvalRef.current;
    if (!region) return;
    region.scrollIntoView({ block: 'start' });
    region.querySelector<HTMLElement>('input[type="checkbox"], button')?.focus();
  };

  return (
    <div className={styles.stack}>
      {storedPlan ? (
        <ApprovalStrip
          approved={approved}
          dirty={dirty}
          closed={closed}
          hash={storedPlan.hash}
          version={versionOf(versions, storedPlan.hash)?.number ?? null}
          onGo={goToApproval}
        />
      ) : null}

      <PageSection
        title="Plano que o agente gravou"
        action={<RefreshButton label="Ler de novo" onClick={() => proposal.reload()} />}
      >
        <ResourceView
          resource={proposal}
          loading="Lendo o plano do projeto…"
          fallbackError="Não foi possível ler o plano do projeto."
        >
          {(found) => <ProposalView proposal={found} disabled={closed} onUse={replace} />}
        </ResourceView>
      </PageSection>

      <PageSection
        title="Plano de testes"
        action={
          storedPlan ? (
            <span className={styles.muted}>
              {`Salvo ${formatEngineDate(storedPlan.at)} · impressão ${shortHash(storedPlan.hash)}`}
            </span>
          ) : null
        }
      >
        <ResourceView resource={stored} loading="Lendo o plano…" fallbackError="Não foi possível ler o plano.">
          {() => (
            <PlanEditor
              draft={draft}
              readOnly={closed}
              dirty={dirty}
              problems={problems}
              saving={saving}
              onEdit={edit}
              onSave={() => void save()}
              onDiscard={discard}
            />
          )}
        </ResourceView>
      </PageSection>

      <RegressionPanel
        client={client}
        projectId={projectId}
        assessmentId={assessmentId}
        scenarios={draft?.scenarios ?? []}
        onCreateScenario={
          closed || draft === null
            ? undefined
            : (path, origin) => edit((plan) => addScenarioForPage(plan, path, origin))
        }
      />

      {storedPlan ? (
        <div ref={approvalRef} className={styles.stack}>
          <PageSection title="Aprovar e executar">
            {dirty ? (
              <InlineNotice tone="info">
                Há alterações que ainda não foram salvas. A aprovação vale para o plano salvo, então salve antes de
                aprovar.
              </InlineNotice>
            ) : (
              <ApprovalForm
                plan={storedPlan}
                view={view}
                closed={closed}
                environmentReady={environmentReady}
                approved={approved}
                confirmed={confirmed}
                liveView={liveView}
                onLiveView={setLiveChoice}
                viewport={viewport}
                onViewport={setViewport}
                busy={running.busy}
                error={running.error}
                dataView={dataView}
                dataApproval={dataApproval}
                onDataApproval={(next) => onApproval((current) => ({ ...current, data: next }))}
                onApprove={(value) =>
                  onApproval((current) => ({ ...current, approvedHash: value ? storedPlan.hash : null }))
                }
                onConfirm={(scenarioId, value) =>
                  onApproval((current) => ({
                    ...current,
                    confirmed: toggleConfirmed(current.confirmed, scenarioId, value)
                  }))
                }
                onRun={() => void run(storedPlan)}
              />
            )}
          </PageSection>
          <VersionsCard versions={versions} />
        </div>
      ) : null}
    </div>
  );
}
