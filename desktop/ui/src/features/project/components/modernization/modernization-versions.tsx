import { MetricGrid, MetricItem, StatusBadge } from '@/shared/components';
import type { ProjectModernization } from '@/shared/schema';
import { useState } from 'react';

import {
  scopeLabel,
  supportTone,
  upgradePath,
  versionSummary,
  type VersionFinding
} from '../../domain/modernization-plan';
import { SUPPORT_ICON } from './modernization-labels';
import styles from './modernization.module.scss';

export function VersionsPanel({ versions }: { versions: ProjectModernization['versions'] }) {
  if (versions.length === 0) return null;
  const summary = versionSummary(versions);

  return (
    <div className={styles.group}>
      <div className={styles.groupHead}>
        <h3 className={styles.groupTitle}>Versões atrás da recomendada</h3>
        <span className={styles.groupHint}>Comparação por escopo, situação e caminho de salto</span>
      </div>

      <MetricGrid aria-label="Resumo das versões" density="compact">
        <MetricItem label="Total" value={summary.total} hint="Escopos abaixo da recomendada" />
        <MetricItem
          label="Sem suporte"
          value={summary.unsupported}
          tone={summary.unsupported > 0 ? 'danger' : 'neutral'}
          hint="Legado sem suporte"
        />
        <MetricItem
          label="Legado suportado"
          value={summary.legacySupported}
          tone={summary.legacySupported > 0 ? 'warning' : 'neutral'}
          hint="Ainda recebe correções"
        />
        <MetricItem
          label="Parcialmente validado"
          value={summary.partial}
          tone={summary.partial > 0 ? 'warning' : 'neutral'}
          hint="Versão ou faixa incompleta"
        />
      </MetricGrid>

      <div className={styles.tableWrap}>
        <table className={styles.table}>
          <caption className="visually-hidden">Versões atrás da recomendada</caption>
          <thead>
            <tr>
              <th scope="col">Escopo</th>
              <th scope="col">Tecnologia</th>
              <th scope="col">Versão atual</th>
              <th scope="col">Status</th>
              <th scope="col">Caminho</th>
              <th scope="col">Recomendada</th>
            </tr>
          </thead>
          <tbody>
            {versions.map((finding) => (
              <VersionRows key={finding.id} finding={finding} />
            ))}
          </tbody>
        </table>
      </div>
    </div>
  );
}

function VersionRows({ finding }: { finding: VersionFinding }) {
  const [open, setOpen] = useState(false);
  const tone = supportTone(finding.status);
  const path = upgradePath(finding);
  const scope = scopeLabel(finding.root);

  return (
    <>
      <tr>
        <th scope="row">
          <button
            type="button"
            className={styles.versionSummary}
            aria-expanded={open}
            aria-controls={`version-detail-${finding.id}`}
            onClick={() => setOpen((value) => !value)}
          >
            <span className={styles.versionId}>{finding.id}</span>
            <span>{scope}</span>
          </button>
        </th>
        <td data-label="Tecnologia">{finding.name}</td>
        <td data-label="Versão atual" className={styles.mono}>
          {finding.version ?? finding.cycle}
        </td>
        <td data-label="Status">
          <StatusBadge tone={tone} icon={SUPPORT_ICON[tone]} variant="label">
            {finding.statusLabel}
          </StatusBadge>
        </td>
        <td data-label="Caminho">
          <ul className={styles.hops} aria-label={`Caminho de ${finding.id}`}>
            {path.split(' → ').map((hop) => (
              <li key={hop} className={styles.hop}>
                {hop}
              </li>
            ))}
          </ul>
        </td>
        <td data-label="Recomendada" className={styles.mono}>
          {finding.target}
        </td>
      </tr>
      {open ? (
        <tr className={styles.detailRow}>
          <td colSpan={6}>
            <div id={`version-detail-${finding.id}`} className={styles.detailPanel}>
              <dl className={styles.facts}>
                <div>
                  <dt>Fim do suporte</dt>
                  <dd>{finding.eol ?? 'Não informado'}</dd>
                </div>
                <div>
                  <dt>Caminho completo</dt>
                  <dd className={styles.mono}>{path}</dd>
                </div>
              </dl>
              {finding.hops.length > 0 ? (
                <ul className={styles.guideList} aria-label={`Guias de salto de ${finding.id}`}>
                  {finding.hops.map((hop) => (
                    <li key={`${hop.from}-${hop.to}`}>
                      <span className={styles.mono}>
                        {hop.from} → {hop.to}
                      </span>
                      {hop.guide ? (
                        <>
                          {' · '}
                          <a className={styles.guideLink} href={hop.guide} target="_blank" rel="noreferrer">
                            {hop.guide}
                          </a>
                        </>
                      ) : null}
                    </li>
                  ))}
                </ul>
              ) : null}
            </div>
          </td>
        </tr>
      ) : null}
    </>
  );
}
