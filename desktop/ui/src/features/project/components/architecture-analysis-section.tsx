import {
  CollapsibleSection,
  CountBadge,
  Disclosure,
  EmptyState,
  FilterChip,
  FilterChipRow,
  FilterToolbar,
  InlineNotice,
  MetricGrid,
  MetricItem,
  PageSection,
  PathList,
  ResourceView,
  SearchField,
  StatusLabel
} from '@/shared/components';
import type { ProjectArchitecture } from '@/shared/schema';
import { cn, formatEngineDate } from '@/shared/utils';
import { ArrowRightIcon, Button, SeverityInfoIcon, SeverityWarningIcon } from '@mariliz/ui-kit';
import { useMemo, useState } from 'react';

import {
  affectedFiles,
  analysedProjects,
  layerLabel,
  matchesFinding,
  rulesOf,
  viewFinding,
  type FindingFlow,
  type FindingView
} from '../domain/architecture-findings';
import { violationsOf } from '../domain/architecture-areas';
import type { ArchitectureResource } from '../hooks/use-architecture';
import styles from './architecture.module.scss';

type Report = ProjectArchitecture['report'];

const plural = (count: number, one: string, many: string) => `${count} ${count === 1 ? one : many}`;

// Com poucos achados no grupo, a evidência já vem aberta: não há o que esconder.
const OPEN_EVIDENCE_UP_TO = 3;

export function AnalysisSection({ architecture }: { architecture: ArchitectureResource }) {
  return (
    <PageSection
      title="Análise do Spock"
      description="Feita sem modelo, direto do código: descreve o que existe, com evidência; não é regra nem recomendação."
      action={
        <Button type="button" variant="outlined" size="small" onClick={architecture.reload}>
          Ler de novo
        </Button>
      }
    >
      <ResourceView
        resource={architecture}
        loading="Lendo a arquitetura do projeto…"
        fallbackError="Não foi possível ler a arquitetura do projeto."
      >
        {(value) => <AnalysisBody report={value.report} />}
      </ResourceView>
    </PageSection>
  );
}

function AnalysisBody({ report }: { report: Report }) {
  const [query, setQuery] = useState('');
  const [rule, setRule] = useState<string>('all');
  const views = useMemo(() => report.findings.map(viewFinding), [report.findings]);
  const warnings = violationsOf(report);
  const rules = rulesOf(report.findings);

  if (analysedProjects(report) === 0 && report.findings.length === 0) {
    return (
      <EmptyState title="Nada para analisar">
        Nenhum projeto .NET nem frontend reconhecido: a análise de arquitetura não se aplica a este projeto.
      </EmptyState>
    );
  }

  const filtering = query.trim() !== '' || rule !== 'all';
  const visible = views.filter((view) => (rule === 'all' || view.finding.code === rule) && matchesFinding(view, query));
  const visibleWarnings = visible.filter((view) => view.finding.severity === 'warning');
  const visibleInfo = visible.filter((view) => view.finding.severity !== 'warning');
  const clear = () => {
    setQuery('');
    setRule('all');
  };

  return (
    <>
      <AnalysisSummary report={report} />

      {report.findings.length > 1 ? (
        <FilterToolbar
          layout="inline"
          className={styles.toolbar}
          search={
            <SearchField
              density="compact"
              label="Buscar nos achados"
              placeholder="Buscar por arquivo, import ou regra"
              value={query}
              onChange={(event) => setQuery(event.target.value)}
            />
          }
        >
          <FilterChipRow aria-label="Filtrar por regra">
            <FilterChip
              label="Todas"
              count={report.findings.length}
              selected={rule === 'all'}
              onClick={() => setRule('all')}
            />
            {rules.map((item) => (
              <FilterChip
                key={item.code}
                label={item.label}
                count={item.count}
                selected={rule === item.code}
                onClick={() => setRule(item.code)}
              />
            ))}
          </FilterChipRow>
        </FilterToolbar>
      ) : null}
      <p role="status" className="visually-hidden">
        {filtering ? plural(visible.length, 'achado neste filtro', 'achados neste filtro') : ''}
      </p>

      {filtering && visible.length === 0 ? (
        <EmptyState
          title="Nenhum achado neste filtro"
          action={
            <Button type="button" variant="outlined" size="small" onClick={clear}>
              Limpar filtros
            </Button>
          }
        >
          Ajuste a busca ou escolha outra regra.
        </EmptyState>
      ) : null}

      {warnings.length === 0 ? (
        <InlineNotice tone="success">Nenhuma violação de direção de dependência encontrada.</InlineNotice>
      ) : visibleWarnings.length > 0 ? (
        <FindingGroup
          title="Violações de direção"
          hint="Ferem a direção das camadas."
          tone="warning"
          views={visibleWarnings}
        />
      ) : null}

      {visibleInfo.length > 0 ? (
        <FindingGroup title="Tamanho e testes" hint="Fatos para ponderar, não erros." tone="info" views={visibleInfo} />
      ) : null}

      <AnalysedProjects report={report} />
    </>
  );
}

function AnalysisSummary({ report }: { report: Report }) {
  const warnings = violationsOf(report);
  const info = report.findings.length - warnings.length;
  const files = affectedFiles(warnings);
  const rules = rulesOf(warnings).length;

  return (
    <div className={styles.summary}>
      <p className={styles.stamp}>Última análise: {formatEngineDate(report.analyzedAt)}</p>
      <MetricGrid aria-label="Resumo da análise">
        <MetricItem
          label="Projetos analisados"
          value={analysedProjects(report)}
          hint={`${report.dotnetProjects.length} .NET · ${plural(report.frontends.length, 'frontend', 'frontends')}`}
        />
        <MetricItem
          label="Violações de direção"
          value={warnings.length}
          tone={warnings.length > 0 ? 'warning' : 'neutral'}
          hint={
            warnings.length > 0
              ? `${plural(rules, 'regra', 'regras')} · ${plural(files, 'arquivo', 'arquivos')}`
              : 'Nenhuma encontrada'
          }
        />
        <MetricItem label="Tamanho e testes" value={info} hint="Fatos para ponderar, não erros" />
      </MetricGrid>
    </div>
  );
}

function FindingGroup({
  title,
  hint,
  tone,
  views
}: {
  title: string;
  hint: string;
  tone: 'warning' | 'info';
  views: FindingView[];
}) {
  return (
    <div className={styles.group}>
      <div className={styles.groupHead}>
        <h3 className={styles.groupTitle}>{title}</h3>
        <CountBadge
          count={views.length}
          label={plural(views.length, 'achado', 'achados')}
          tone={tone === 'warning' ? 'warning' : 'neutral'}
        />
        <span className={styles.groupHint}>{hint}</span>
      </div>
      <ul className={styles.findings} aria-label={title}>
        {views.map((view) => (
          <FindingCard
            key={`${view.finding.code}-${view.finding.title}`}
            view={view}
            tone={tone}
            open={views.length <= OPEN_EVIDENCE_UP_TO}
          />
        ))}
      </ul>
    </div>
  );
}

function FindingCard({ view, tone, open }: { view: FindingView; tone: 'warning' | 'info'; open: boolean }) {
  const { finding, flow, imports, files } = view;
  const listed = finding.evidence.filter((item) => item.detail?.startsWith('import ')).length;
  const facts = [
    imports !== null ? plural(imports, 'import', 'imports') : null,
    imports !== null && listed > 0 && listed < imports ? `${listed} na evidência` : null,
    files.length > 0 ? plural(files.length, 'arquivo', 'arquivos') : null
  ].filter((fact): fact is string => fact !== null);

  return (
    <li className={cn(styles.finding, tone === 'warning' && styles.findingWarning)}>
      <div className={styles.findingHead}>
        <span className={cn(styles.rule, tone === 'warning' && styles.ruleWarning)}>
          {tone === 'warning' ? (
            <SeverityWarningIcon sx={{ fontSize: 16 }} aria-hidden="true" />
          ) : (
            <SeverityInfoIcon sx={{ fontSize: 16 }} aria-hidden="true" />
          )}
          {view.rule}
        </span>
        <code className={styles.code}>
          <span className="visually-hidden">Regra </span>
          {finding.code}
        </code>
      </div>
      <h4 className={styles.findingTitle}>{finding.title}</h4>
      {flow ? <Flow flow={flow} /> : null}
      {facts.length > 0 ? <p className={styles.facts}>{facts.join(' · ')}</p> : null}
      {files.length > 0 ? (
        <Disclosure summary={`Arquivos envolvidos (${files.length})`} defaultOpen={open}>
          <div className={styles.evidence}>
            <PathList
              aria-label={`Arquivos envolvidos: ${finding.title}`}
              initialCount={6}
              items={files.map((file) => ({
                path: file.path,
                detail:
                  file.details.length > 0 ? (
                    <>
                      {file.details.map((detail, index) => (
                        <span key={`${index}:${detail}`} className={styles.detailLine}>
                          {detail}
                        </span>
                      ))}
                    </>
                  ) : undefined
              }))}
            />
          </div>
        </Disclosure>
      ) : null}
    </li>
  );
}

function Flow({ flow }: { flow: FindingFlow }) {
  return (
    <div className={styles.flow}>
      <FlowEnd label="Origem" name={flow.from.name} kind={flow.from.kind} />
      <span className={styles.relation}>
        <span>{flow.relation}</span>
        <ArrowRightIcon sx={{ fontSize: 16 }} aria-hidden="true" />
      </span>
      <FlowEnd label="Destino" name={flow.to.name} kind={flow.to.kind} />
    </div>
  );
}

function FlowEnd({ label, name, kind }: { label: string; name: string; kind?: string }) {
  return (
    <span className={styles.end}>
      <span className={styles.endLabel}>{label}</span>
      <span className={styles.endName}>{name}</span>
      {kind ? <span className={styles.endKind}>{kind}</span> : null}
    </span>
  );
}

const projectName = (path: string) => (path.split('/').pop() ?? path).replace(/\.csproj$/i, '');

function AnalysedProjects({ report }: { report: Report }) {
  const total = analysedProjects(report);
  if (total === 0) return null;
  return (
    <CollapsibleSection
      title="Projetos analisados"
      count={total}
      countLabel={plural(total, 'projeto analisado', 'projetos analisados')}
      hint="Camadas, referências e testes que a análise encontrou"
    >
      {report.dotnetProjects.length > 0 ? (
        <ul className={styles.projects} aria-label="Projetos .NET">
          {report.dotnetProjects.map((project) => (
            <li key={project.path} className={styles.project}>
              <div className={styles.projectHead}>
                <span className={styles.projectName}>{project.name}</span>
                <span className={styles.layer}>{layerLabel(project.layer)}</span>
                <StatusLabel tone={project.tested ? 'success' : 'neutral'}>
                  {project.tested ? 'Com projeto de teste' : 'Sem projeto de teste'}
                </StatusLabel>
              </div>
              <code className={styles.projectPath}>{project.path}</code>
              {project.references.length > 0 ? (
                <p className={styles.projectMeta}>Referencia {project.references.map(projectName).join(', ')}</p>
              ) : null}
            </li>
          ))}
        </ul>
      ) : null}
      {report.frontends.length > 0 ? (
        <ul className={styles.projects} aria-label="Frontends">
          {report.frontends.map((frontend) => (
            <li key={frontend.root} className={styles.project}>
              <div className={styles.projectHead}>
                <span className={styles.projectName}>{frontend.root === '.' ? 'Frontend na raiz' : frontend.root}</span>
                <span className={styles.layer}>frontend</span>
                <StatusLabel tone={frontend.layerLint ? 'success' : 'neutral'}>
                  {frontend.layerLint ? 'Com lint de camadas' : 'Sem lint de camadas'}
                </StatusLabel>
              </div>
              <code className={styles.projectPath}>{frontend.source}</code>
              <p className={styles.projectMeta}>
                {plural(frontend.features.length, 'feature', 'features')}
                {frontend.featureDependencies.length > 0
                  ? ` · ${plural(frontend.featureDependencies.length, 'dependência entre features', 'dependências entre features')}`
                  : ''}
              </p>
            </li>
          ))}
        </ul>
      ) : null}
    </CollapsibleSection>
  );
}
