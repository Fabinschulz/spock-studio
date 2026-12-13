import type { EngineClient } from '@/shared/api';
import { InlineNotice, ResourceView, SectionCard, StatusChip } from '@/shared/components';
import { useAction } from '@/shared/hooks';
import type {
  AssessmentView,
  PlanDocument,
  PlanProblem,
  PlanProposal,
  AssessmentPlanVersion,
  StoredPlan,
  TestDataView
} from '@/shared/schema';
import { formatEngineDate, plural } from '@/shared/utils';
import { Button, Checkbox, SelectField } from '@mariliz/ui-kit';
import { useRef, useState, type Dispatch, type SetStateAction } from 'react';

import type { PlanApprovalState } from '../domain/approval';
import { dataReady, dataRunApproval, type DataApprovalState } from '../domain/data-approval';
import { shortHash } from '../domain/labels';
import { changeSummary, versionLabel, versionOf } from '../domain/plan-versions';
import { BROWSER_VIEWPORTS, DEFAULT_VIEWPORT, viewportLabel } from '../domain/viewports';
import {
  addScenarioForPage,
  addStep,
  moveStep,
  removeScenario,
  removeStep,
  retitleScenario,
  samePlan,
  setScenarioMeta,
  stepsOf,
  usesSecrets,
  writesOf
} from '../domain/plan-draft';
import { useProposal, useStoredPlan } from '../hooks/use-assessments';
import { useTestData } from '../hooks/use-data';
import { savePlan, startRun } from '../service/assessment-api';
import styles from './assessment.module.scss';
import { DataApproval } from './data-approval';
import { RegressionPanel } from './regression-panel';
import { ScenarioEditor } from './scenario-editor';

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
  // O que a pessoa editou vale só para o plano guardado de que partiu: uma releitura que troca a impressão a descarta.
  const [edited, setEdited] = useState<{ base: string | null; plan: PlanDocument } | null>(null);
  const [problems, setProblems] = useState<PlanProblem[]>([]);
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
  const storedPlan = stored.status === 'ready' ? stored.value.plan : null;
  const versions = stored.status === 'ready' ? stored.value.versions : [];
  const storedHash = storedPlan?.hash ?? null;
  const draft = edited && edited.base === storedHash ? edited.plan : (storedPlan?.plan ?? null);

  const saving = useAction(() => {
    stored.reload();
    onChanged();
  });
  const running = useAction(onChanged);

  const dirty = draft !== null && (storedPlan === null || !samePlan(draft, storedPlan.plan));
  const approved = storedHash !== null && approvedHash === storedHash;
  const environmentReady = view.assessment.stages.some(
    (stage) => stage.name === 'environment' && stage.state === 'done'
  );

  const replaceDraft = (plan: PlanDocument) => {
    setEdited({ base: storedHash, plan });
    setProblems([]);
  };

  const edit = (change: (plan: PlanDocument) => PlanDocument) => {
    if (draft) replaceDraft(change(draft));
  };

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

      <SectionCard
        title="Plano que o agente gravou"
        aside={
          <Button type="button" variant="outlined" size="small" onClick={() => proposal.reload()}>
            Ler de novo
          </Button>
        }
      >
        <ResourceView
          resource={proposal}
          loading="Lendo o plano do projeto…"
          fallbackError="Não foi possível ler o plano do projeto."
        >
          {(found) => <ProposalView proposal={found} disabled={closed} onUse={replaceDraft} />}
        </ResourceView>
      </SectionCard>

      <SectionCard
        title="Plano de testes"
        aside={
          storedPlan ? (
            <span className={styles.muted}>
              {`Salvo ${formatEngineDate(storedPlan.at)} · impressão ${shortHash(storedPlan.hash)}`}
            </span>
          ) : null
        }
      >
        <ResourceView resource={stored} loading="Lendo o plano…" fallbackError="Não foi possível ler o plano.">
          {() =>
            draft === null ? (
              <p className={styles.muted}>
                Esta avaliação ainda não tem plano. Use o plano que o agente gravou, ou peça a ele para preparar um com{' '}
                <span className={styles.mono}>spock_assessment_plan_prepare</span>.
              </p>
            ) : (
              <>
                <p className={styles.muted}>
                  {`${plural(draft.scenarios.length, 'cenário', 'cenários')} e ${plural(stepsOf(draft), 'passo', 'passos')}. O plano só usa o vocabulário fechado do Spock: nenhum comando e nenhum seletor livre.`}
                </p>
                {draft.scenarios.map((scenario) => (
                  <ScenarioEditor
                    key={scenario.id}
                    scenario={scenario}
                    readOnly={closed}
                    onRetitle={(title) => edit((plan) => retitleScenario(plan, scenario.id, title))}
                    onMeta={(patch) => edit((plan) => setScenarioMeta(plan, scenario.id, patch))}
                    onRemove={() => edit((plan) => removeScenario(plan, scenario.id))}
                    onRemoveStep={(index) => edit((plan) => removeStep(plan, scenario.id, index))}
                    onMoveStep={(index, direction) => edit((plan) => moveStep(plan, scenario.id, index, direction))}
                    onAddStep={(step) => edit((plan) => addStep(plan, scenario.id, step))}
                  />
                ))}
                {saving.error ? <InlineNotice tone="danger">{saving.error}</InlineNotice> : null}
                {saving.notice ? <InlineNotice tone="success">{saving.notice.text}</InlineNotice> : null}
                {problems.length > 0 ? <ProblemList problems={problems} /> : null}
                <div className={styles.actions}>
                  <Button
                    type="button"
                    variant="contained"
                    disabled={!dirty || saving.busy || closed}
                    onClick={() => void save()}
                  >
                    {saving.busy ? 'Conferindo o plano…' : 'Salvar plano'}
                  </Button>
                  {dirty ? (
                    <Button
                      type="button"
                      variant="outlined"
                      disabled={saving.busy}
                      onClick={() => {
                        setEdited(null);
                        setProblems([]);
                      }}
                    >
                      Descartar alterações
                    </Button>
                  ) : null}
                </div>
              </>
            )
          }
        </ResourceView>
      </SectionCard>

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
          <SectionCard title="Aprovar e executar">
            {dirty ? (
              <InlineNotice tone="info">
                Há alterações que ainda não foram salvas. A aprovação vale para o plano salvo, então salve antes de
                aprovar.
              </InlineNotice>
            ) : (
              <Approval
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
                    confirmed: value
                      ? [...current.confirmed, scenarioId]
                      : current.confirmed.filter((id) => id !== scenarioId)
                  }))
                }
                onRun={() => void run(storedPlan)}
              />
            )}
          </SectionCard>
          <VersionsCard versions={versions} />
        </div>
      ) : null}
    </div>
  );
}

function ApprovalStrip({
  approved,
  dirty,
  closed,
  hash,
  version,
  onGo
}: {
  approved: boolean;
  dirty: boolean;
  closed: boolean;
  hash: string;
  version: number | null;
  onGo: () => void;
}) {
  return (
    <div className={styles.approvalStrip} role="region" aria-label="Aprovação do plano">
      {dirty ? (
        <StatusChip tone="warning">Alterações sem salvar</StatusChip>
      ) : approved ? (
        <StatusChip tone="success">Aprovado nesta tela</StatusChip>
      ) : (
        <StatusChip tone="warning">Sem aprovação</StatusChip>
      )}
      <span className={styles.muted}>
        {`Plano salvo, impressão ${shortHash(hash)}${version ? ` · versão ${version} já aprovada antes` : ' · ainda sem versão aprovada'}`}
      </span>
      <span className={styles.stageSpacer} />
      {closed ? null : (
        <Button type="button" variant="outlined" size="small" onClick={onGo}>
          {approved ? 'Ir para Executar' : 'Ir para a aprovação'}
        </Button>
      )}
    </div>
  );
}

function VersionsCard({ versions }: { versions: AssessmentPlanVersion[] }) {
  return (
    <SectionCard title="Versões aprovadas">
      {versions.length === 0 ? (
        <p className={styles.muted}>
          Nenhuma versão aprovada ainda. A versão nasce quando você aprova e manda executar, e fica guardada como foi
          aprovada.
        </p>
      ) : (
        <ol className={styles.versions} aria-label="Versões aprovadas do plano">
          {[...versions].reverse().map((version) => (
            <li key={version.number} className={styles.versionItem}>
              <strong>{versionLabel(version)}</strong>
              <span className={styles.muted}>
                {`Aprovada ${formatEngineDate(version.approvedAt)}. ${changeSummary(
                  version,
                  versions.find((item) => item.number === version.number - 1)
                )}`}
              </span>
            </li>
          ))}
        </ol>
      )}
    </SectionCard>
  );
}

function ProposalView({
  proposal,
  disabled,
  onUse
}: {
  proposal: PlanProposal | null;
  disabled: boolean;
  onUse: (plan: PlanDocument) => void;
}) {
  if (proposal === null) {
    return (
      <p className={styles.muted}>
        Nenhum plano gravado no projeto. O agente da sua IDE escreve o plano com{' '}
        <span className={styles.mono}>spock_assessment_plan_prepare</span> e confere com{' '}
        <span className={styles.mono}>spock_assessment_plan_check</span>; o arquivo fica em{' '}
        <span className={styles.mono}>.spock/assessment-plan.json</span>. Gravar o plano não executa nada.
      </p>
    );
  }
  if (!proposal.valid || proposal.plan === null) {
    return (
      <>
        <InlineNotice tone="warning">{`O plano em ${proposal.path} não passa na conferência do Spock. Peça ao agente para corrigi-lo.`}</InlineNotice>
        <ProblemList problems={proposal.problems} />
      </>
    );
  }
  const plan = proposal.plan;
  return (
    <>
      <div className={styles.counts}>
        <StatusChip tone="success">Passa na conferência</StatusChip>
        <StatusChip>{plural(plan.scenarios.length, 'cenário', 'cenários')}</StatusChip>
        <StatusChip>{plural(stepsOf(plan), 'passo', 'passos')}</StatusChip>
      </div>
      <p className={styles.muted}>
        {`Gravado em ${proposal.path}. É só uma proposta: usá-lo o coloca no editor abaixo, onde você revisa, edita e salva.`}
      </p>
      <div className={styles.actions}>
        <Button type="button" variant="outlined" size="small" disabled={disabled} onClick={() => onUse(plan)}>
          Usar este plano
        </Button>
      </div>
    </>
  );
}

function ProblemList({ problems }: { problems: PlanProblem[] }) {
  return (
    <div role="alert">
      <p className={styles.muted}>{plural(problems.length, 'problema no plano', 'problemas no plano')}:</p>
      <ul className={styles.problems}>
        {problems.map((problem, index) => (
          <li key={`${problem.where}-${problem.code}-${index}`}>
            <span className={styles.mono}>{problem.where}</span>
            {`: ${problem.message}`}
          </li>
        ))}
      </ul>
    </div>
  );
}

interface ApprovalProps {
  plan: StoredPlan;
  view: AssessmentView;
  closed: boolean;
  environmentReady: boolean;
  approved: boolean;
  confirmed: string[];
  liveView: boolean;
  onLiveView: (value: boolean) => void;
  viewport: string;
  onViewport: (value: string) => void;
  busy: boolean;
  error: string | null;
  dataView: TestDataView | null;
  dataApproval: DataApprovalState;
  onDataApproval: (approval: DataApprovalState) => void;
  onApprove: (value: boolean) => void;
  onConfirm: (scenarioId: string, value: boolean) => void;
  onRun: () => void;
}

function Approval({
  plan,
  view,
  closed,
  environmentReady,
  approved,
  confirmed,
  liveView,
  onLiveView,
  viewport,
  onViewport,
  busy,
  error,
  dataView,
  dataApproval,
  onDataApproval,
  onApprove,
  onConfirm,
  onRun
}: ApprovalProps) {
  const writes = writesOf(plan.plan);
  const scenariosWithWrites = [...new Set(writes.map((write) => write.scenarioId))];
  const needsCredentials = usesSecrets(plan.plan) && !view.credentials.provided;
  const blocked = closed || !environmentReady;

  return (
    <>
      <p className={styles.muted}>
        {`Plano salvo com ${plural(plan.plan.scenarios.length, 'cenário', 'cenários')} e ${plural(stepsOf(plan.plan), 'passo', 'passos')}. Impressão ${shortHash(plan.hash)}: se o plano mudar depois da sua aprovação, ele não roda.`}
      </p>
      {!environmentReady ? (
        <InlineNotice tone="warning">
          O ambiente ainda não passou na conferência. Confira o endereço na aba Resumo antes de executar.
        </InlineNotice>
      ) : null}
      {needsCredentials ? (
        <InlineNotice tone="warning">
          O plano usa o usuário ou a senha de teste e elas não foram informadas. Informe-as na aba Resumo; sem elas, os
          cenários que as usam ficam bloqueados.
        </InlineNotice>
      ) : null}
      {scenariosWithWrites.length > 0 ? (
        <fieldset className={styles.confirmations}>
          <legend>Cenários que escrevem na aplicação</legend>
          <p className={styles.muted}>
            Estes cenários só rodam se você os confirmar. Os que você não marcar ficam sem executar.
          </p>
          {scenariosWithWrites.map((scenarioId) => {
            const scenario = plan.plan.scenarios.find((item) => item.id === scenarioId);
            const declared = writes.filter((write) => write.scenarioId === scenarioId);
            return (
              <Checkbox
                key={scenarioId}
                label={`Confirmo ${scenario?.title ?? scenarioId}: ${declared.map((write) => `${write.method} ${write.path}`).join(', ')}`}
                checked={confirmed.includes(scenarioId)}
                onChange={(_, checked) => onConfirm(scenarioId, checked)}
              />
            );
          })}
        </fieldset>
      ) : null}
      <Checkbox
        label={`Li o plano acima e aprovo a execução dele (impressão ${shortHash(plan.hash)})`}
        checked={approved}
        disabled={blocked}
        onChange={(_, checked) => onApprove(checked)}
      />
      <Checkbox
        label="Acompanhar a página ao vivo durante a execução"
        description="O Spock mostra um quadro da página depois de cada passo, com os campos de texto cobertos. Os quadros ficam só na memória: não são gravados nem entram no relatório."
        checked={liveView}
        disabled={blocked}
        onChange={(_, checked) => onLiveView(checked)}
      />
      <SelectField
        label="Tamanho da janela do navegador"
        value={viewport}
        disabled={blocked}
        onChange={(event) => onViewport(String(event.target.value))}
        options={BROWSER_VIEWPORTS.map((item) => ({ label: viewportLabel(item), value: item.id }))}
      />
      <p className={styles.muted}>
        Vale para esta execução toda. Um layout que muda com a largura só é visto neste tamanho, e o relatório diz qual
        foi.
      </p>
      {dataView ? (
        <DataApproval data={dataView} approval={dataApproval} disabled={blocked} onChange={onDataApproval} />
      ) : null}
      {error ? <InlineNotice tone="danger">{error}</InlineNotice> : null}
      <div className={styles.actions}>
        <Button
          type="button"
          variant="contained"
          disabled={!approved || !dataReady(dataView, dataApproval) || blocked || busy}
          onClick={onRun}
        >
          {busy ? 'Iniciando…' : 'Executar o plano aprovado'}
        </Button>
      </div>
    </>
  );
}
