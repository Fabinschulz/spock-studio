import { Disclosure, ErrorState, PageSection, SkeletonList, StatusChip } from '@/shared/components';
import { CheckRectangleIcon } from '@mariliz/ui-kit';
import { Link } from 'react-router';

import type { ReviewItem, ReviewSource } from '../domain/review-item';
import { ageLabel, GROUP_TITLE } from '../domain/review-summary';
import type { ReviewSourceView } from '../hooks/use-review-center';
import styles from './review-group.module.scss';

interface ReviewGroupProps {
  source: ReviewSource;
  view: ReviewSourceView;
  /** O que o Spock lê para montar o grupo, quando custa: quem abre a tela precisa saber por que ela demora. */
  description?: string;
}

/** Uma origem de pendências com o que ela tem, ou o que deu errado ao ler. Grupo vazio some: o caminho principal é o que espera decisão. */
export function ReviewGroup({ source, view, description }: ReviewGroupProps) {
  const title = GROUP_TITLE[source];
  const { state } = view;

  if (state.status === 'ready' && state.items.length === 0) return null;

  return (
    <PageSection title={title}>
      {description && state.status === 'ready' && state.items.length > 0 ? (
        <Disclosure summary="Como esta leitura funciona">{description}</Disclosure>
      ) : null}
      {state.status === 'loading' ? <SkeletonList label={`Lendo ${title.toLowerCase()}…`} rows={4} /> : null}
      {state.status === 'error' ? <ErrorState onRetry={view.reload}>{state.message}</ErrorState> : null}
      {state.status === 'ready' && state.items.length > 0 ? (
        <ul className={styles.list} role="list" aria-label={title}>
          {state.items.map((item) => (
            <ReviewRow key={item.id} item={item} />
          ))}
        </ul>
      ) : null}
    </PageSection>
  );
}

function ReviewRow({ item }: { item: ReviewItem }) {
  const meta = [item.projectName, item.note, ageLabel(item.since)].filter(Boolean).join(' · ');

  return (
    <li className={styles.item}>
      <Link to={item.href} className={styles.row} aria-label={`Abrir ${item.title}`}>
        <span className={styles.icon} aria-hidden="true">
          <CheckRectangleIcon fontSize="inherit" />
        </span>
        <span className={styles.text}>
          <span className={styles.title}>{item.title}</span>
          <span className={styles.meta}>{meta}</span>
        </span>
        {item.urgent ? <StatusChip tone="warning">Urgente</StatusChip> : null}
      </Link>
    </li>
  );
}
