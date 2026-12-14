import type { SelectedProject } from '@/features/project-selection';
import type { EngineClient } from '@/shared/api';
import { NoProjectState } from '@/features/project-selection';
import { EmptyState, InlineNotice, Page, ResourceView, SkeletonList, SplitView } from '@/shared/components';
import { useAsyncResource, useElementHeight } from '@/shared/hooks';
import type { SecurityReport } from '@/shared/schema';
import { pathTo } from '@/shared/routing';
import { Button, ReloadIcon } from '@mariliz/ui-kit';
import { useCallback, useMemo } from 'react';
import { Link } from 'react-router';

import { FindingDetail } from './components/finding-detail';
import { FindingList, findingRowId } from './components/finding-list';
import { FindingToolbar } from './components/finding-toolbar';
import { FixPanel } from './components/fix-panel';
import { SecuritySummary } from './components/security-summary';
import { DEFAULT_VIEW, filterFindings, FILTER_KEYS, groupFindings, sortFindings } from './domain/finding-view';
import { useFindingView } from './hooks/use-finding-view';
import { useSecurityFix } from './hooks/use-security-fix';
import styles from './security-page.module.scss';
import { createSecurityApi, type SecurityApi } from './service/security-api';

export function SecurityPage({ client, project }: { client: EngineClient; project: SelectedProject | null }) {
  const api = useMemo(() => createSecurityApi(client), [client]);
  if (!project) {
    return (
      <Page title="Segurança" meta="Engenharia">
        <NoProjectState />
      </Page>
    );
  }
  return <ProjectSecurity key={project.projectId} api={api} project={project} />;
}

function ProjectSecurity({ api, project }: { api: SecurityApi; project: SelectedProject }) {
  // A varredura nova não apaga a lista: a pessoa continua lendo enquanto o resultado novo não chega.
  const report = useAsyncResource(
    useCallback(() => api.scan(project.projectId), [api, project.projectId]),
    { keepPrevious: true }
  );
  const rescan = report.reload;
  const { fix, review, apply, revert, close } = useSecurityFix(api, project.projectId, rescan);
  const fixing = fix.status === 'planning' || fix.status === 'applying' || fix.status === 'reverting';
  const scanning = report.status === 'loading' || report.refreshing;
  const fixable = report.status === 'ready' ? report.value.findings.filter((finding) => finding.fixable).length : 0;

  // Uma ação principal: revisar o que o Spock corrige. Sem nada a corrigir, a principal passa a ser varrer de novo.
  const actions = (
    <>
      <Button
        type="button"
        variant={fixable > 0 ? 'outlined' : 'contained'}
        color={fixable > 0 ? 'inherit' : 'primary'}
        startIcon={<ReloadIcon fontSize="small" />}
        loading={scanning}
        disabled={fixing}
        onClick={rescan}
      >
        {scanning ? 'Varrendo…' : 'Varrer de novo'}
      </Button>
      {fixable > 0 ? (
        <Button
          type="button"
          variant="contained"
          loading={fix.status === 'planning'}
          disabled={fixing || scanning || fix.status === 'reviewing'}
          onClick={() => void review()}
        >
          Revisar correção ({fixable})
        </Button>
      ) : null}
    </>
  );

  return (
    <Page
      width="wide"
      title="Segurança"
      meta={`Engenharia (${project.displayName})`}
      description={`Credenciais, arquivos sem proteção e permissões arriscadas em ${project.displayName}.`}
      details="A varredura só lê. Corrigir passa por diferença e aprovação, e pode ser desfeito. O valor de uma credencial nunca aparece."
      actions={actions}
    >
      <FixPanel
        fix={fix}
        onApply={(plan) => void apply(plan)}
        onRevert={(result) => void revert(result)}
        onClose={close}
      />
      <ResourceView
        resource={report}
        loading="Varrendo o projeto…"
        fallbackError="Não foi possível varrer o projeto."
        skeleton={<SkeletonList label="Varrendo o projeto…" metrics={5} rows={8} />}
      >
        {(value) => <Findings report={value} refreshing={report.refreshing} />}
      </ResourceView>
    </Page>
  );
}

function Findings({ report, refreshing }: { report: SecurityReport; refreshing: boolean }) {
  const [view, update] = useFindingView();
  const [toolbarRef, toolbarHeight] = useElementHeight();

  const filtered = useMemo(
    () => sortFindings(filterFindings(report.findings, view), view.sort),
    [report.findings, view]
  );
  const groups = useMemo(() => groupFindings(filtered, view.group), [filtered, view.group]);
  const ordered = useMemo(() => groups.flatMap((group) => group.findings), [groups]);
  const resetKey = [...FILTER_KEYS.map((key) => view[key]), view.sort, view.group].join('|');

  const truncated = report.truncated ? (
    <InlineNotice tone="warning" title="Parte do projeto ficou de fora">
      O projeto passou do limite de {report.filesScanned} arquivos lidos. O que não foi lido não entra nesta lista.
    </InlineNotice>
  ) : null;

  if (report.findings.length === 0) {
    return (
      <>
        {truncated}
        <EmptyState
          title="Nenhum problema encontrado"
          action={
            <Button type="button" variant="outlined" component={Link} to={pathTo('project')}>
              Voltar ao resumo do projeto
            </Button>
          }
        >
          Nada encontrado em {report.filesScanned} arquivos lidos. O Spock procura os formatos de credencial e as
          configurações que conhece; isso não substitui uma revisão de segurança completa.
        </EmptyState>
      </>
    );
  }

  const selected = view.selected ? (report.findings.find((finding) => finding.id === view.selected) ?? null) : null;
  const index = selected ? ordered.indexOf(selected) : -1;
  // Fora dos filtros (índice -1), "próximo" leva ao primeiro da lista.
  const previous = index > 0 ? ordered[index - 1] : undefined;
  const next = ordered[index + 1];
  const select = (id: string) => update({ selected: id });
  const closeDetail = () => {
    // O foco volta para a linha que abriu o painel, antes que ele saia da tela.
    if (view.selected) document.getElementById(findingRowId(view.selected))?.focus();
    update({ selected: null });
  };
  const clearFilters = () => update(Object.fromEntries(FILTER_KEYS.map((key) => [key, DEFAULT_VIEW[key]])));

  return (
    <div className={styles.findings} aria-busy={refreshing}>
      {truncated}
      <SecuritySummary report={report} severity={view.severity} onSeverity={(severity) => update({ severity })} />
      <FindingToolbar
        ref={toolbarRef}
        findings={report.findings}
        view={view}
        shown={filtered.length}
        onChange={update}
      />
      <SplitView
        title="Detalhes do achado"
        stickyTop={`${toolbarHeight}px`}
        onClose={closeDetail}
        detail={
          selected ? (
            <FindingDetail
              key={selected.id}
              finding={selected}
              related={report.findings.filter((other) => other.rule === selected.rule && other.id !== selected.id)}
              onSelect={select}
            />
          ) : null
        }
        navigation={
          selected
            ? {
                position: index >= 0 ? `${index + 1} de ${ordered.length}` : 'Fora dos filtros',
                onPrevious: previous ? () => select(previous.id) : undefined,
                onNext: next ? () => select(next.id) : undefined
              }
            : undefined
        }
      >
        {groups.length === 0 ? (
          <EmptyState
            title="Nenhum achado com esses filtros"
            action={
              <Button type="button" variant="outlined" color="inherit" onClick={clearFilters}>
                Limpar filtros
              </Button>
            }
          >
            Os {report.findings.length} achados da varredura continuam aqui; os filtros é que escondem todos.
          </EmptyState>
        ) : (
          <FindingList
            groups={groups}
            grouping={view.group}
            density={view.density}
            selected={view.selected}
            onSelect={select}
            resetKey={resetKey}
          />
        )}
      </SplitView>
    </div>
  );
}
