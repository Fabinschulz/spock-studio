import type { SelectedProject } from '@/features/project-selection';
import { errorMessage, type EngineClient } from '@/shared/api';
import { NoProjectState } from '@/features/project-selection';
import {
  CollapsibleSection,
  Disclosure,
  InlineNotice,
  LoadingState,
  Page,
  PageSection,
  ResourceView,
  StatusChip
} from '@/shared/components';
import { useAsyncResource } from '@/shared/hooks';
import type { CorrectionBrief, ReviewFinding, ReviewSummary, ReviewView } from '@/shared/schema';
import { Button, TextField } from '@mariliz/ui-kit';
import { useCallback, useMemo, useState, type FormEvent } from 'react';

import { ConformanceRow } from './components/conformance-row';
import { LessonsMetric } from './components/lessons-metric';
import { HarnessFollowRow } from './components/harness-follow-row';
import { DeliveryPanel } from './components/delivery-panel';
import { DimensionCards } from './components/dimension-cards';
import { RecommendationsCenter } from './components/recommendations-center';
import { CategoryChart, ChecksChart, SeverityChart } from './components/review-charts';
import { ReviewExtras } from './components/review-extras';
import { ReviewHistory } from './components/review-history';
import { ReviewKpis } from './components/review-kpis';
import { ReviewOptionsForm } from './components/review-options';
import { ReviewResult } from './components/review-result';
import { ReviewSkeleton } from './components/review-skeleton';
import { NO_FILTER, type FindingFilter } from './domain/finding-filter';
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
import { revealSection, SECTION } from './reveal-section';
import { createQualityApi, SIMPLE_REVIEW, type QualityApi, type ReviewRequest } from './service/quality-api';
import { VERDICT } from './verdict';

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
      <Page title="Revisão de código">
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

  const submitBranch = (event: FormEvent) => {
    event.preventDefault();
    if (base.trim())
      void execute(REVIEWING.branch, () =>
        api.reviewBranch(project.projectId, base.trim(), { ...request, gates: [], gatesApproved: false })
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
      meta={historyMeta}
      description={`Revise o que mudou em ${project.displayName} e veja os defeitos encontrados, cada um com a sua evidência.`}
      details="A revisão simples não altera nenhum arquivo nem roda comandos do projeto; o modelo de IA e as verificações do projeto só entram se você marcar. Cada achado mostra a evidência e o quanto o Spock consegue provar; o que não foi verificado aparece como limitação."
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
                <TextField
                  label="Comparar com a base"
                  size="small"
                  value={base}
                  disabled={busy}
                  onChange={(event) => setBase(event.target.value)}
                  helperText="Uma branch, tag ou commit. O Spock não adivinha a base. As verificações do projeto não rodam numa branch."
                />
                <Button type="submit" variant="outlined" color="inherit" disabled={busy || !base.trim()}>
                  {doing === REVIEWING.branch ? doing : 'Revisar a branch'}
                </Button>
              </form>

              <form className={styles.branchForm} aria-label="Revisar um commit" onSubmit={submitCommit}>
                <TextField
                  label="Revisar o commit"
                  size="small"
                  value={commit}
                  disabled={busy}
                  onChange={(event) => setCommit(event.target.value)}
                  helperText="Um hash ou uma referência (como HEAD~1). Compara com o commit anterior dele; o primeiro commit do repositório não tem anterior. As verificações do projeto não rodam num commit."
                />
                <Button type="submit" variant="outlined" color="inherit" disabled={busy || !commit.trim()}>
                  {doing === REVIEWING.commit ? doing : 'Revisar o commit'}
                </Button>
              </form>
            </div>
          }
        />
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

      <PageSection
        title="Lições dos agentes"
        description="Conhecimento que agentes propuseram ao Spock e o que a pessoa fez com ele. Só conta o que ficou gravado."
      >
        <ResourceView resource={lessons} loading="Lendo as lições…" fallbackError="Não foi possível ler as lições.">
          {(value) => <LessonsMetric lessons={value} />}
        </ResourceView>
      </PageSection>

      <PageSection title="Revisões anteriores" description="O histórico fica só neste computador.">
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

      <PageSection
        title="Panorama"
        description="Os mesmos números dos indicadores, em desenho. Cada gráfico tem a tabela ao lado."
      >
        <div className={dashboard.charts}>
          <ChecksChart totals={totals} />
          <SeverityChart counts={severityCounts(review.findings)} />
          <CategoryChart counts={categoryCounts(review.findings)} />
        </div>
      </PageSection>

      <div id={SECTION.dimensions} tabIndex={-1} className={dashboard.anchor}>
        <PageSection
          title="Qualidade por dimensão"
          description="Cada dimensão é um juiz com critérios escritos. Não há nota por dimensão: vale o estado do juiz."
        >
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

      <PageSection
        title="Decisão sobre a entrega"
        description="O veredito do Spock não muda com as suas decisões. Elas dizem o que ainda bloqueia, e a assinatura da entrega é sua."
      >
        <DeliveryPanel view={view} brief={brief} busy={busy} onDecide={onDecideDelivery} onBrief={onBrief} />
      </PageSection>

      <ReviewExtras review={review} />

      <CollapsibleSection title="Detalhes técnicos" hint="Quem avaliou, o que não foi verificado e os arquivos">
        <div className={dashboard.dashboard}>
          <PageSection
            title="Quem avaliou"
            description="Os juízes aplicam critérios escritos. O de revisão por modelo, quando você o pede, só propõe hipóteses."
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
      </CollapsibleSection>
    </div>
  );
}
