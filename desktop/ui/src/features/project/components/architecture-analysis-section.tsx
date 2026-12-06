import { PageSection, ResourceView } from '@/shared/components';
import type { ArchitectureFinding, ProjectArchitecture } from '@/shared/schema';

import { violationsOf } from '../domain/architecture-areas';
import type { ArchitectureResource } from '../hooks/use-architecture';
import styles from '../project-page.module.scss';

export function AnalysisSection({ architecture }: { architecture: ArchitectureResource }) {
  return (
    <PageSection title="Análise do Spock">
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

function AnalysisBody({ report }: { report: ProjectArchitecture['report'] }) {
  const warnings = violationsOf(report);
  const info = report.findings.filter((finding) => finding.severity !== 'warning');
  return (
    <>
      <p className={styles.meta}>
        Feita sem modelo, direto do código: descreve o que existe, com evidência; não é regra nem recomendação.{' '}
        {report.dotnetProjects.length} projeto(s) .NET e {report.frontends.length} frontend(s).
      </p>
      <h3 className={styles.subsection}>Violações de direção</h3>
      {warnings.length === 0 ? (
        <p className={styles.meta}>Nenhuma violação de direção de dependência encontrada.</p>
      ) : (
        <FindingList findings={warnings} label="Violações de direção" />
      )}
      {info.length > 0 ? (
        <>
          <h3 className={styles.subsection}>Tamanho e testes</h3>
          <FindingList findings={info} label="Tamanho e testes" />
        </>
      ) : null}
    </>
  );
}

function FindingList({ findings, label }: { findings: ArchitectureFinding[]; label: string }) {
  return (
    <ul className={styles.plainList} aria-label={label}>
      {findings.map((finding) => (
        <li key={`${finding.code}-${finding.title}`}>
          {finding.title} <span className={styles.mono}>[{finding.code}]</span>
          {finding.evidence.length > 0 ? (
            <span className={styles.meta}>
              {' '}
              · {finding.evidence.map((item) => (item.detail ? `${item.path} (${item.detail})` : item.path)).join('; ')}
            </span>
          ) : null}
        </li>
      ))}
    </ul>
  );
}
