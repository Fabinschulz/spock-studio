import { IconAction, LinkButton, SeverityBadge } from '@/shared/components';
import { useCopyToClipboard } from '@/shared/hooks';
import type { SecurityFinding } from '@/shared/schema';
import { CopyIcon } from '@mariliz/ui-kit';
import { useId } from 'react';

import { KIND_LABEL, locationOf, ownerOf } from '../domain/finding-view';
import styles from '../security-page.module.scss';
import { OwnerBadge } from './owner-badge';

interface FindingDetailProps {
  finding: SecurityFinding;
  /** Os outros achados da mesma regra, em qualquer arquivo. */
  related: readonly SecurityFinding[];
  onSelect: (id: string) => void;
}

const COPY_MESSAGE = { idle: '', copied: 'Localização copiada.', failed: 'Não foi possível copiar.' } as const;

/** Onde está, o que é e o que fazer. O valor encontrado nunca chega até aqui: o motor só manda a localização. */
export function FindingDetail({ finding, related, onSelect }: FindingDetailProps) {
  const location = locationOf(finding);
  const { state, copy } = useCopyToClipboard({ resetAfterMs: 2000 });
  const owner = ownerOf(finding);
  const ids = useId();

  return (
    <div className={styles.detail}>
      <div className={styles.detailBadges}>
        <SeverityBadge severity={finding.severity} />
        <OwnerBadge owner={owner} variant="chip" />
      </div>
      <h3 className={styles.detailTitle}>{finding.title}</h3>

      <dl className={styles.facts}>
        <div>
          <dt>Onde</dt>
          <dd className={styles.location}>
            <code className={styles.mono}>{location}</code>
            <IconAction label="Copiar a localização" onClick={() => void copy(location)}>
              <CopyIcon fontSize="small" />
            </IconAction>
            <span className="visually-hidden" role="status">
              {COPY_MESSAGE[state]}
            </span>
          </dd>
        </div>
        <div>
          <dt>Categoria</dt>
          <dd>{KIND_LABEL[finding.kind]}</dd>
        </div>
        <div>
          <dt>Regra</dt>
          <dd>
            <code className={styles.mono}>{finding.rule}</code>
          </dd>
        </div>
      </dl>

      <section className={styles.detailSection} aria-labelledby={`${ids}-advice`}>
        <h4 id={`${ids}-advice`} className={styles.detailHeading}>
          Como corrigir
        </h4>
        <p className={styles.detailText}>{finding.advice}</p>
        <p className={styles.detailText}>
          {owner === 'spock'
            ? 'O Spock faz essa mudança com a sua aprovação: use "Revisar correção", no topo da tela, para ver a diferença antes.'
            : 'Fica com você: mexer em código ou fora das pastas do Spock não é com ele.'}
        </p>
      </section>

      {related.length > 0 ? (
        <section className={styles.detailSection} aria-labelledby={`${ids}-related`}>
          <h4 id={`${ids}-related`} className={styles.detailHeading}>
            A mesma regra em outros lugares ({related.length})
          </h4>
          <ul className={styles.related}>
            {related.map((other) => (
              <li key={other.id}>
                <LinkButton className={styles.mono} onClick={() => onSelect(other.id)}>
                  {locationOf(other)}
                </LinkButton>
              </li>
            ))}
          </ul>
        </section>
      ) : null}

      <p className={styles.detailNote}>O valor encontrado nunca aparece no Spock: só onde ele está e o que fazer.</p>
    </div>
  );
}
