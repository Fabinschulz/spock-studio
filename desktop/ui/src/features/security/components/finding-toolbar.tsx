import { ActiveFilters, FilterToolbar, SearchField, SegmentedControl, type ActiveFilter } from '@/shared/components';
import { useSlashFocusSearch } from '@/shared/hooks';
import type { SecurityFinding } from '@/shared/schema';
import { ListViewRectangleIcon, MenuLineHorizontalIcon, SelectField } from '@mariliz/ui-kit';
import type { Ref } from 'react';

import {
  ALL,
  DEFAULT_VIEW,
  directoriesOf,
  directoryLabel,
  facetCounts,
  FILTER_KEYS,
  KIND_LABEL,
  OWNER_LABEL,
  SEVERITY_LABEL,
  type FindingDensity,
  type FindingFilters,
  type FindingGrouping,
  type FindingSort,
  type FindingView
} from '../domain/finding-view';
import styles from '../security-page.module.scss';

const SEARCH_ID = 'security-search';

const SORT_OPTIONS: { value: FindingSort; label: string }[] = [
  { value: 'severity', label: 'Gravidade' },
  { value: 'path', label: 'Arquivo' },
  { value: 'kind', label: 'Categoria' }
];

const GROUP_OPTIONS: { value: FindingGrouping; label: string }[] = [
  { value: 'rule', label: 'Regra' },
  { value: 'severity', label: 'Gravidade' },
  { value: 'path', label: 'Arquivo' },
  { value: 'none', label: 'Sem grupos' }
];

const DENSITY_OPTIONS = [
  {
    value: 'compact',
    label: 'Compacta',
    icon: <MenuLineHorizontalIcon fontSize="inherit" />,
    hint: 'Uma linha por achado'
  },
  {
    value: 'detailed',
    label: 'Detalhada',
    icon: <ListViewRectangleIcon fontSize="inherit" />,
    hint: 'Com a orientação de cada achado'
  }
] as const;

interface FindingToolbarProps {
  findings: readonly SecurityFinding[];
  view: FindingView;
  shown: number;
  onChange: (patch: Partial<FindingView>) => void;
  ref?: Ref<HTMLDivElement>;
}

/** Fica no topo enquanto a lista rola: o que filtra à esquerda, a forma da lista à direita, e o que está valendo embaixo. */
export function FindingToolbar({ findings, view, shown, onChange, ref }: FindingToolbarProps) {
  useSlashFocusSearch(SEARCH_ID);

  const choices = <T extends string>(
    facet: Exclude<keyof FindingFilters, 'query'>,
    all: string,
    values: readonly T[],
    label: (value: T) => string
  ) => {
    const counts = facetCounts(findings, view, facet);
    return [
      { value: ALL, label: all },
      ...values.map((value) => ({ value, label: `${label(value)} (${counts.get(value) ?? 0})` }))
    ];
  };

  const active: ActiveFilter[] = [
    view.query.trim()
      ? { key: 'query', label: `Busca: ${view.query.trim()}`, onRemove: () => onChange({ query: '' }) }
      : null,
    view.severity !== ALL
      ? {
          key: 'severity',
          label: `Gravidade: ${SEVERITY_LABEL[view.severity]}`,
          onRemove: () => onChange({ severity: ALL })
        }
      : null,
    view.kind !== ALL
      ? { key: 'kind', label: `Categoria: ${KIND_LABEL[view.kind]}`, onRemove: () => onChange({ kind: ALL }) }
      : null,
    view.owner !== ALL
      ? { key: 'owner', label: `Quem resolve: ${OWNER_LABEL[view.owner]}`, onRemove: () => onChange({ owner: ALL }) }
      : null,
    view.directory !== ALL
      ? {
          key: 'directory',
          label: `Pasta: ${directoryLabel(view.directory)}`,
          onRemove: () => onChange({ directory: ALL })
        }
      : null
  ].filter((filter) => filter !== null);

  const total = findings.length;
  const count = shown === total ? `${total} achados` : `${shown} de ${total} achados`;
  const clear = () => onChange(Object.fromEntries(FILTER_KEYS.map((key) => [key, DEFAULT_VIEW[key]])));

  return (
    <FilterToolbar
      ref={ref}
      sticky
      layout="inline"
      search={
        <SearchField
          id={SEARCH_ID}
          density="compact"
          label="Buscar nos achados"
          placeholder="Título, arquivo ou regra"
          shortcut="/"
          value={view.query}
          onChange={(event) => onChange({ query: event.target.value })}
        />
      }
      trailing={
        <>
          <SelectField
            label="Ordenar por"
            size="small"
            fullWidth={false}
            value={view.sort}
            onChange={(event) => onChange({ sort: String(event.target.value) as FindingSort })}
            options={SORT_OPTIONS}
          />
          <SelectField
            label="Agrupar por"
            size="small"
            fullWidth={false}
            value={view.group}
            onChange={(event) => onChange({ group: String(event.target.value) as FindingGrouping })}
            options={GROUP_OPTIONS}
          />
          <SegmentedControl<FindingDensity>
            label="Densidade"
            iconOnly
            value={view.density}
            options={DENSITY_OPTIONS}
            onChange={(density) => onChange({ density })}
          />
        </>
      }
      count={count}
      footer={<ActiveFilters filters={active} onClear={clear} />}
    >
      <div className={styles.filters}>
        <SelectField
          label="Gravidade"
          size="small"
          fullWidth={false}
          value={view.severity}
          onChange={(event) => onChange({ severity: String(event.target.value) as FindingView['severity'] })}
          options={choices('severity', 'Todas', ['high', 'medium'] as const, (value) => SEVERITY_LABEL[value])}
        />
        <SelectField
          label="Categoria"
          size="small"
          fullWidth={false}
          value={view.kind}
          onChange={(event) => onChange({ kind: String(event.target.value) as FindingView['kind'] })}
          options={choices(
            'kind',
            'Todas',
            ['secret', 'unprotected-file', 'ai-permission'] as const,
            (value) => KIND_LABEL[value]
          )}
        />
        <SelectField
          label="Quem resolve"
          size="small"
          fullWidth={false}
          value={view.owner}
          onChange={(event) => onChange({ owner: String(event.target.value) as FindingView['owner'] })}
          options={choices('owner', 'Qualquer um', ['spock', 'you'] as const, (value) => OWNER_LABEL[value])}
        />
        <SelectField
          label="Pasta"
          size="small"
          fullWidth={false}
          value={view.directory}
          onChange={(event) => onChange({ directory: String(event.target.value) })}
          options={choices('directory', 'Todas', directoriesOf(findings), directoryLabel)}
        />
      </div>
    </FilterToolbar>
  );
}
