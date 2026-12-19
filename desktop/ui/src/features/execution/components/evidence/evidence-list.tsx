import { plural } from '@/shared/utils';

import { freshnessLabel } from '../../domain/evidence-freshness';
import {
  evidenceCaption,
  overviewOfEvidence,
  type EvidenceView,
  type RankedEvidence
} from '../../domain/run-workspace';
import styles from './evidence-list.module.scss';

/** O texto do trecho só existe no resultado final; antes dele a lista mostra a origem sem o texto. */
export function EvidenceList({ items }: { items: readonly EvidenceView[] }) {
  const overview = overviewOfEvidence(items);

  return (
    <div className={styles.root}>
      <p className={styles.summary} data-testid="evidence-summary">
        {summaryOf(overview)}
      </p>
      {overview.ranked ? (
        <p className={styles.note}>
          A relevância é a ordem em que a busca classificou os trechos nesta execução. Não é porcentagem de acerto.
        </p>
      ) : null}
      {overview.toReview.length > 0 ? (
        <section
          className={styles.review}
          aria-label={`Pedem conferência (${overview.toReview.length})`}
          data-testid="evidence-review"
        >
          <h3 className={styles.groupTitle}>Pedem conferência ({overview.toReview.length})</h3>
          <p className={styles.note}>
            Estes arquivos mudaram ou sumiram depois de indexados. O trecho citado pode já não bater com o que está no
            projeto.
          </p>
          <ul className={styles.reviewList}>
            {overview.toReview.map((entry) => (
              <li key={entry.filePath}>
                <span className={styles.path}>{entry.filePath}</span>
                {` · ${entry.label}`}
              </li>
            ))}
          </ul>
        </section>
      ) : null}
      {overview.groups.map((group) => (
        <section key={group.origin} className={styles.group} aria-label={`${group.label} (${group.items.length})`}>
          <h3 className={styles.groupTitle}>
            {group.label} ({group.items.length})
          </h3>
          <ul className={styles.list}>
            {group.items.map((item) => (
              <EvidenceRow key={item.chunkId} item={item} total={overview.total} />
            ))}
          </ul>
        </section>
      ))}
    </div>
  );
}

function summaryOf(overview: ReturnType<typeof overviewOfEvidence>): string {
  const origins = [
    overview.project > 0 ? `${overview.project} do projeto` : null,
    overview.reference > 0 ? plural(overview.reference, 'referência', 'referências') : null
  ].filter(Boolean);
  const parts = [
    `${plural(overview.total, 'evidência', 'evidências')}${origins.length > 0 ? `: ${origins.join(', ')}` : ''}`
  ];
  if (overview.cited > 0) parts.push(plural(overview.cited, 'citada no impacto técnico', 'citadas no impacto técnico'));
  return `${parts.join('. ')}.`;
}

function EvidenceRow({ item, total }: { item: RankedEvidence; total: number }) {
  const freshness = freshnessLabel(item.freshness, item.filePath);
  const needsReview = item.freshness === 'changed' || item.freshness === 'missing';
  return (
    <li className={styles.row}>
      <span className={styles.path}>{item.filePath}</span>
      {freshness ? (
        <p className={needsReview ? `${styles.freshness} ${styles.alert}` : styles.freshness}>{freshness}</p>
      ) : null}
      <p className={styles.meta}>
        {evidenceCaption(item.chunkId)}
        {item.hash ? (
          <>
            {' · versão '}
            <span className={styles.mono}>{item.hash}</span>
          </>
        ) : null}
        {item.citedByImpact ? ' · citado no impacto técnico' : ''}
      </p>
      {item.rank !== null && item.share !== null ? (
        <div className={styles.relevance} title={item.score !== null ? `Pontuação da busca: ${item.score}` : undefined}>
          <span className={styles.rank}>{`Relevância: ${item.rank}ª de ${total}`}</span>
          <span className={styles.bar} aria-hidden="true">
            <span className={styles.barFill} style={{ inlineSize: `${Math.round(item.share * 100)}%` }} />
          </span>
        </div>
      ) : null}
      {item.excerpt ? (
        <details className={styles.excerptBox}>
          <summary>Ver o trecho</summary>
          <p className={styles.excerpt}>{item.excerpt}</p>
        </details>
      ) : null}
    </li>
  );
}
