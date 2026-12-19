import type { SelectedProject } from '@/features/project-selection';
import { errorMessage, type EngineClient } from '@/shared/api';
import { NoProjectState } from '@/features/project-selection';
import {
  Disclosure,
  InlineNotice,
  InputField,
  LoadingState,
  Page,
  PageSection,
  ResourceView,
  StatusChip
} from '@/shared/components';
import { useAsyncResource } from '@/shared/hooks';
import type { CorrectionBrief, ReviewFinding, ReviewSummary, ReviewView } from '@/shared/schema';
import { Button } from '@mariliz/ui-kit';
import { useCallback, useMemo, useState, type FormEvent } from 'react';

import { AuthorizedChecks } from './components/request/authorized-checks';
import { ConformanceRow } from './components/judges/conformance-row';
import { LessonsMetric } from './components/dashboard/lessons-metric';
import { HarnessFollowRow } from './components/judges/harness-follow-row';
import { DeliveryPanel } from './components/delivery/delivery-panel';
import { DimensionCards } from './components/dashboard/dimension-cards';
import { RecommendationsCenter } from './components/findings/recommendations-center';
import { CategoryChart, ChecksChart, SeverityChart } from './components/dashboard/review-charts';
import { ReviewExtras } from './components/judges/review-extras';
import { ReviewHistory } from './components/dashboard/review-history';
import { ReviewKpis } from './components/dashboard/review-kpis';
import { ReviewOptionsForm } from './components/request/review-options';
import { ReviewResult } from './components/delivery/review-result';
import { ReviewSkeleton } from './components/review-skeleton';
import { NO_FILTER, type FindingFilter } from './domain/finding-filter';
import { useTaskEnvironments } from './hooks/use-task-environments';
import {
  categoryCounts,
  checkTotals,
  dimensions,
  historyWith,
  previousComparable,
  reviewChecks,
  severityCounts
} from './domain/review-metrics';
import styles from './quality-page.module.scss';
import dashboard from './review-dashboard.module.scss';
import { revealSection, SECTION } from './domain/reveal-section';
import { createQualityApi, SIMPLE_REVIEW, type QualityApi, type ReviewRequest } from './service/quality-api';
import { VERDICT } from './domain/verdict';

const SKIPPED: Record<string, string> = {
  binary: 'binário',
  generated: 'gerado',
  'third-party': 'de terceiros',
  'too-large': 'grande demais',
  conflict: 'com conflito',
  unreadable: 'ilegível'
};

const shortHash = (hash: string | null) => (hash ?? '?').slice(0, 7);

// O que a tela diz enquanto cada revisão roda; o botão que a disparou mostra o mesmo texto.
const REVIEWING = {
  changes: 'Revisando as alterações…',
  branch: 'Revisando a branch…',
  commit: 'Revisando o commit…'
} as const;

type Run = { status: 'idle' } | { status: 'running'; what: string } | { status: 'failed'; message: string };

export function QualityPage({ client, project }: { client: EngineClient; project: SelectedProject | null }) {
  const api = useMemo(() => createQualityApi(client), [client]);
  if (!project) {
    return (
      <Page title="Revisão de código" meta="Qualidade">
        <NoProjectState />
      </Page>
    );
  }
  return <ProjectQuality key={project.projectId} api={api} project={project} />;
}

function ProjectQuality({ api, project }: { api: QualityApi; project: SelectedProject }) {
  const history = useAsyncResource(
    useCallback(() => api.list(project.projectId), [api, project.projectId]),
    { keepPrevious: true }
  );
  const options = useAsyncResource(useCallback(() => api.gates(project.projectId), [api, project.projectId]));
  const lessons = useAsyncResource(useCallback(() => api.lessons(project.projectId), [api, project.projectId]));
  const environments = useTaskEnvironments(api, project.projectId);
  const [taskId, setTaskId] = useState('');
  const [run, setRun] = useState<Run>({ status: 'idle' });
  const [view, setView] = useState<ReviewView | null>(null);
  const [brief, setBrief] = useState<CorrectionBrief | null>(null);
  const [request, setRequest] = useState<ReviewRequest>(SIMPLE_REVIEW);
  const [base, setBase] = useState('');
  const [commit, setCommit] = useState('');
  const busy = run.status === 'running';
  const doing = run.status === 'running' ? run.what : null;
  const gatesNeedApproval = request.gates.length > 0 && !request.gatesApproved;
  const info = options.status === 'ready' ? options.value : null;

  const execute = useCallback(
    async (what: string, start: () => Promise<ReviewView>) => {
      setRun({ status: 'running', what });
      // O relatório anterior sai da tela: depois de um erro, ele pareceria o resultado deste pedido.
      setView(null);
      setBrief(null);
      try {
        setView(await start());
        setRun({ status: 'idle' });
        history.reload();
      } catch (error) {
        setRun({ status: 'failed', message: errorMessage(error, 'Não foi possível revisar as alterações.') });
      }
    },
    [history]
  );

  const open = useCallback(
    async (id: string) => {
      setRun({ status: 'running', what: 'Abrindo a revisão…' });
      setView(null);
      setBrief(null);
      try {
        setView(await api.detail(project.projectId, id));
        setRun({ status: 'idle' });
      } catch (error) {
        setRun({ status: 'failed', message: errorMessage(error, 'Não foi possível abrir a revisão.') });
      }
    },
    [api, project.projectId]
  );

  // Uma decisão devolve a revisão com o que ainda bloqueia; um erro (justificativa curta, risco crítico) aparece sem tirar o relatório.
  const decide = useCallback(async (change: () => Promise<ReviewView>, fallback: string) => {
    setRun({ status: 'running', what: 'Registrando a decisão…' });
    try {
      setView(await change());
      setRun({ status: 'idle' });
    } catch (error) {
      setRun({ status: 'failed', message: errorMessage(error, fallback) });
    }
  }, []);

  const inTask = environments.some((task) => task.taskId === taskId);

  const submitBranch = (event: FormEvent) => {
    event.preventDefault();
    if (!base.trim() || (inTask && gatesNeedApproval)) return;
    void execute(REVIEWING.branch, () =>
      api.reviewBranch(
        project.projectId,
        base.trim(),
        inTask ? request : { ...request, gates: [], gatesApproved: false },
        inTask ? taskId : undefined
      )
    );
  };

  const submitCommit = (event: FormEvent) => {
    event.preventDefault();
    if (commit.trim())
      void execute(REVIEWING.commit, () =>
        api.reviewCommit(project.projectId, commit.trim(), { ...request, gates: [], gatesApproved: false })
      );
  };

  const historyMeta =
    history.status === 'ready'
      ? `${history.value.length} ${history.value.length === 1 ? 'revisão' : 'revisões'}`
      : undefined;

  return (
    <Page
      title="Revisão de código"
      width="wide"
      meta={historyMeta ? `Qualidade (${historyMeta})` : 'Qualidade'}
      description={`Revise o que mudou em ${project.displayName}.`}
      details="Não altera arquivos nem roda comandos; modelo e verificações só entram se você marcar. O que não foi visto vira limitação."
      actions={
        <Button
          type="button"
          variant="contained"
          disabled={busy || gatesNeedApproval}
          onClick={() => void execute(REVIEWING.changes, () => api.reviewWorkingTree(project.projectId, request))}
        >
          {doing === REVIEWING.changes ? doing : 'Revisar alterações locais'}
        </Button>
      }
    >
      <Disclosure summary="Configurar a revisão: modelo de IA, critérios, verificações e outros alvos">
        <ReviewOptionsForm
          api={api}
          projectId={project.projectId}
          info={info}
          request={request}
          onChange={setRequest}
          disabled={busy}
          advanced={
            <div className={styles.otherReviews}>
              <form className={styles.branchForm} aria-label="Revisar uma branch" onSubmit={submitBranch}>
                <InputField
                  label="Comparar com a base"
                  size="small"
                  value={base}
                  disabled={busy}
                  onChange={(event) => setBase(event.target.value)}
                  helperText={
                    inTask
                      ? 'Branch, tag ou commit. A base não é adivinhada.'
                      : 'Branch, tag ou commit. A base não é adivinhada. Verificações do projeto não rodam numa branch sem o ambiente de uma tarefa.'
                  }
                />
                {environments.length > 0 ? (
                  <InputField
                    select
                    label="Ambiente da tarefa"
                    size="small"
                    value={inTask ? taskId : ''}
                    disabled={busy}
                    onChange={(event) => setTaskId(event.target.value)}
                    slotProps={{ select: { native: true }, inputLabel: { shrink: true } }}
                    helperText="Revisa a branch da tarefa e roda as verificações escolhidas no ambiente dela, que precisa estar limpo e na ponta da branch. A pasta original do projeto não é tocada."
                  >
                    <option value="">Nenhuma (só a leitura da branch)</option>
                    {environments.map((task) => (
                      <option key={task.taskId} value={task.taskId}>
                        {task.key} ({task.branch})
                      </option>
                    ))}
                  </InputField>
                ) : null}
                <Button
                  type="submit"
                  variant="outlined"
                  color="inherit"
                  disabled={busy || !base.trim() || (inTask && gatesNeedApproval)}
                >
                  {doing === REVIEWING.branch ? doing : 'Revisar a branch'}
                </Button>
              </form>

              <form className={styles.branchForm} aria-label="Revisar um commit" onSubmit={submitCommit}>
                <InputField
                  label="Revisar o commit"
                  size="small"
                  value={commit}
                  disabled={busy}
                  onChange={(event) => setCommit(event.target.value)}
                  helperText="Hash ou referência (ex.: HEAD~1). Compara com o commit anterior; o primeiro não tem. Verificações do projeto não rodam num commit."
                />
                <Button type="submit" variant="outlined" color="inherit" disabled={busy || !commit.trim()}>
                  {doing === REVIEWING.commit ? doing : 'Revisar o commit'}
                </Button>
              </form>
            </div>
          }
        />
      </Disclosure>
      <Disclosure summary="Verificações que o agente pode rodar na tarefa">
        <AuthorizedChecks api={api} projectId={project.projectId} />
      </Disclosure>
      {gatesNeedApproval ? (
        <InlineNotice tone="warning">
          Marque a autorização para rodar as verificações escolhidas, ou desmarque-as.
        </InlineNotice>
      ) : null}

      {run.status === 'running' ? (
        <>
          <LoadingState>{run.what}</LoadingState>
          <ReviewSkeleton />
        </>
      ) : null}
      {run.status === 'failed' ? (
        <InlineNotice tone="danger" title="Não foi possível concluir">
          {run.message}
        </InlineNotice>
      ) : null}

      {view ? (
        <ReviewReport
          view={view}
          history={history.status === 'ready' ? history.value : []}
          brief={brief}
          busy={busy}
          onDecideFinding={(finding, decision, justification) =>
            decide(
              () => api.decideFinding(project.projectId, view.review.id, finding.id, decision, justification),
              'Não foi possível registrar a decisão.'
            )
          }
          onDecideDelivery={(decision, justification) =>
            decide(
              () => api.decideDelivery(project.projectId, view.review.id, decision, justification),
              'Não foi possível registrar a decisão sobre a entrega.'
            )
          }
          onBrief={async () => {
            try {
              setBrief(await api.brief(project.projectId, view.review.id));
              // O pedido marca "correção pedida" nos achados: a revisão volta com isso.
              setView(await api.detail(project.projectId, view.review.id));
            } catch (error) {
              setRun({ status: 'failed', message: errorMessage(error, 'Não foi possível montar o pedido.') });
            }
          }}
        />
      ) : null}

      <PageSection title="Lições dos agentes">
        <ResourceView resource={lessons} loading="Lendo as lições…" fallbackError="Não foi possível ler as lições.">
          {(value) => <LessonsMetric lessons={value} />}
        </ResourceView>
      </PageSection>

      <PageSection title="Revisões anteriores">
        <ResourceView resource={history} loading="Lendo o histórico…" fallbackError="Não foi possível ler o histórico.">
          {(list) => (
            <ReviewHistory
              list={list}
              open={view?.review ?? null}
              selected={view?.review.id}
              disabled={busy}
              onOpen={(id) => void open(id)}
            />
          )}
        </ResourceView>
      </PageSection>
    </Page>
  );
}

function ReviewReport({
  view,
  history,
  brief,
  busy,
  onDecideFinding,
  onDecideDelivery,
  onBrief
}: {
  view: ReviewView;
  history: ReviewSummary[];
  brief: CorrectionBrief | null;
  busy: boolean;
  onDecideFinding: (finding: ReviewFinding, decision: string, justification?: string) => Promise<void>;
  onDecideDelivery: (decision: 'approved' | 'rejected', justification: string) => Promise<void>;
  onBrief: () => Promise<void>;
}) {
  const { review } = view;
  const [filter, setFilter] = useState<FindingFilter>(NO_FILTER);
  const verdict = VERDICT[review.verdict];
  // O resumo do motor começa pelo veredito ("Reprovada: ..."), que já é o título do aviso.
  const reason = review.summary.startsWith(`${verdict.label}: `)
    ? review.summary.slice(verdict.label.length + 2)
    : review.summary;
  const previous = previousComparable(historyWith(history, review), review);
  const totals = checkTotals(reviewChecks(review));

  const show = (next: FindingFilter) => {
    setFilter(next);
    revealSection(SECTION.center);
  };

  return (
    <div className={dashboard.dashboard}>
      <ReviewResult view={view} verdict={verdict} reason={reason} />
      <p className={styles.note}>
        {review.mode === 'branch'
          ? `Branch ${review.head ?? review.branch ?? ''} contra ${review.base ?? ''}.`
          : review.mode === 'commit'
            ? `Commit ${shortHash(review.head)} contra o anterior ${shortHash(review.base)}.`
            : `Alterações locais${review.branch ? ` na branch ${review.branch}` : ''}.`}{' '}
        {review.counts.filesAnalyzed} de {review.counts.files} arquivos analisados linha a linha.
      </p>

      <ReviewKpis
        view={view}
        previous={previous}
        targets={{
          onShowFindings: (partial) => show({ ...NO_FILTER, ...partial }),
          onShowRecommendations: () => revealSection(SECTION.recommendations),
          onShowDimensions: () => revealSection(SECTION.dimensions)
        }}
      />

      <PageSection title="Panorama">
        <div className={dashboard.charts}>
          <ChecksChart totals={totals} />
          <SeverityChart counts={severityCounts(review.findings)} />
          <CategoryChart counts={categoryCounts(review.findings)} />
        </div>
      </PageSection>

      <div id={SECTION.dimensions} tabIndex={-1} className={dashboard.anchor}>
        <PageSection title="Qualidade por dimensão">
          <DimensionCards
            dimensions={dimensions(review)}
            onShowFindings={(dimension) =>
              show({
                ...NO_FILTER,
                dimension: { id: dimension.id, name: dimension.name, findingIds: dimension.findingIds }
              })
            }
          />
        </PageSection>
      </div>

      <RecommendationsCenter view={view} busy={busy} filter={filter} onFilter={setFilter} onDecide={onDecideFinding} />

      <PageSection title="Decisão sobre a entrega">
        <DeliveryPanel view={view} brief={brief} busy={busy} onDecide={onDecideDelivery} onBrief={onBrief} />
      </PageSection>

      <ReviewExtras review={review} />

      <Disclosure summary="Detalhes técnicos (juízes, limites e arquivos)">
        <div className={dashboard.dashboard}>
          <PageSection
            title="Quem avaliou"
            description="Juízes com critérios escritos. A revisão por modelo, se pedida, só propõe hipóteses."
          >
            <ul className={styles.judges}>
              {review.judges.map((judge) => (
                <li key={judge.id} className={styles.judge}>
                  <div className={styles.findingHead}>
                    <StatusChip tone={VERDICT[judge.verdict].tone}>{VERDICT[judge.verdict].label}</StatusChip>
                    <strong>{judge.name}</strong>
                  </div>
                  <p className={styles.advice}>{judge.reason}</p>
                </li>
              ))}
              <ConformanceRow view={view} />
              <HarnessFollowRow view={view} />
            </ul>
          </PageSection>

          <PageSection title="O que não foi verificado">
            <ul className={styles.plain}>
              {review.limitations.map((text) => (
                <li key={text}>{text}</li>
              ))}
            </ul>
          </PageSection>

          {review.nextActions.length > 0 ? (
            <PageSection title="Próximos passos">
              <ul className={styles.plain}>
                {review.nextActions.map((text) => (
                  <li key={text}>{text}</li>
                ))}
              </ul>
            </PageSection>
          ) : null}

          <PageSection title={`Arquivos (${review.files.length})`}>
            <ul className={styles.plain}>
              {review.files.map((file) => (
                <li key={`${file.status}:${file.path}`}>
                  <span className={styles.path}>{file.path}</span>
                  {`: ${file.status}`}
                  {file.analyzed
                    ? `, +${file.added} −${file.removed}`
                    : `, não analisado (${SKIPPED[file.skippedReason ?? ''] ?? 'sem leitura'})`}
                </li>
              ))}
            </ul>
          </PageSection>
        </div>
      </Disclosure>
    </div>
  );
}
