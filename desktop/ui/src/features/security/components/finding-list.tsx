import { LinkButton, SeverityBadge } from '@/shared/components';
import { useIncrementalList } from '@/shared/hooks';
import type { SecurityFinding } from '@/shared/schema';
import { cn } from '@/shared/utils';
import { RightIcon } from '@mariliz/ui-kit';
import { useId } from 'react';

import {
  KIND_LABEL,
  locationOf,
  ownerOf,
  type FindingDensity,
  type FindingGroup,
  type FindingGrouping
} from '../domain/finding-view';
import styles from '../security-page.module.scss';
import { OwnerBadge } from './owner-badge';

/** Quantas linhas cada grupo mostra antes do "Mostrar mais". */
const PAGE = 10;

/** O id da linha do achado: o foco volta para ela quando o painel fecha. */
export const findingRowId = (id: string) => `finding-${id}`;

interface FindingListProps {
  groups: readonly FindingGroup[];
  grouping: FindingGrouping;
  density: FindingDensity;
  selected: string | null;
  onSelect: (id: string) => void;
  /** Muda quando os filtros mudam: cada grupo volta às primeiras linhas. */
  resetKey: string;
}

export function FindingList({ groups, grouping, density, selected, onSelect, resetKey }: FindingListProps) {
  return (
    <div className={styles.groups}>
      <h2 className="visually-hidden">Achados</h2>
      {groups.map((group) => (
        <GroupSection
          key={group.key}
          group={group}
          grouping={grouping}
          density={density}
          selected={selected}
          onSelect={onSelect}
          resetKey={resetKey}
        />
      ))}
    </div>
  );
}

function GroupSection({
  group,
  grouping,
  density,
  selected,
  onSelect,
  resetKey
}: Omit<FindingListProps, 'groups'> & { group: FindingGroup }) {
  const { visible, hidden, showMore } = useIncrementalList(group.findings, { initial: PAGE }, resetKey);
  const headingId = useId();
  // Agrupado por regra, a orientação é a mesma para todas as linhas: aparece uma vez, no cabeçalho.
  const sharedAdvice = grouping === 'rule' ? group.advice : null;
  const occurrences = group.findings.length;

  return (
    <div className={styles.group}>
      {grouping === 'none' ? null : (
        <div className={styles.groupHead}>
          <h3 id={headingId} className={styles.groupTitle}>
            {grouping === 'severity' ? (
              <SeverityBadge severity={group.severity} variant="label" />
            ) : (
              <>
                <SeverityBadge severity={group.severity} variant="label" className={styles.groupSeverity} />
                <span className={grouping === 'path' ? styles.mono : undefined}>{group.title}</span>
              </>
            )}
            <span className={styles.groupCount}>
              {occurrences} {occurrences === 1 ? 'ocorrência' : 'ocorrências'}
            </span>
          </h3>
          {sharedAdvice ? <p className={styles.groupAdvice}>{sharedAdvice}</p> : null}
        </div>
      )}
      <ul
        className={cn(styles.rows, density === 'detailed' && styles.detailed)}
        aria-labelledby={grouping === 'none' ? undefined : headingId}
        aria-label={grouping === 'none' ? 'Achados' : undefined}
      >
        {visible.map((finding) => (
          <FindingRow
            key={finding.id}
            finding={finding}
            byLocation={grouping === 'rule'}
            showAdvice={density === 'detailed' && !sharedAdvice}
            selected={finding.id === selected}
            onSelect={onSelect}
          />
        ))}
      </ul>
      {hidden > 0 ? (
        <LinkButton className={styles.more} onClick={showMore}>
          Mostrar mais {Math.min(hidden, PAGE)} (faltam {hidden})
        </LinkButton>
      ) : null}
    </div>
  );
}

interface FindingRowProps {
  finding: SecurityFinding;
  /** No grupo por regra o título é o do grupo; a linha começa pelo arquivo. */
  byLocation: boolean;
  showAdvice: boolean;
  selected: boolean;
  onSelect: (id: string) => void;
}

function FindingRow({ finding, byLocation, showAdvice, selected, onSelect }: FindingRowProps) {
  const location = locationOf(finding);
  return (
    <li>
      <button
        type="button"
        id={findingRowId(finding.id)}
        className={cn(styles.row, selected && styles.rowSelected)}
        aria-current={selected ? 'true' : undefined}
        onClick={() => onSelect(finding.id)}
      >
        <SeverityBadge severity={finding.severity} variant="label" className={styles.rowSeverity} />
        <span className={styles.rowMain}>
          {byLocation ? (
            <span className={cn(styles.rowTitle, styles.mono)}>{location}</span>
          ) : (
            <>
              <span className={styles.rowTitle}>{finding.title}</span>
              <span className={cn(styles.rowLocation, styles.mono)}>{location}</span>
            </>
          )}
          {showAdvice ? <span className={styles.rowAdvice}>{finding.advice}</span> : null}
        </span>
        <span className={styles.rowKind}>{KIND_LABEL[finding.kind]}</span>
        <span className={styles.rowOwner}>
          <OwnerBadge owner={ownerOf(finding)} />
        </span>
        <RightIcon fontSize="small" className={styles.rowChevron} aria-hidden="true" />
      </button>
    </li>
  );
}
