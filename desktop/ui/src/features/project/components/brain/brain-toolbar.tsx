import {
  ActiveFilters,
  FilterChip,
  FilterChipRow,
  FilterToolbar,
  SearchField,
  SegmentedControl,
  type ActiveFilter
} from '@/shared/components';
import {
  BarChartIcon,
  Checkbox,
  FilterIcon,
  ListViewRectangleIcon,
  MenuLineHorizontalIcon,
  SelectField,
  ShareIcon
} from '@mariliz/ui-kit';
import { useState, type ReactNode } from 'react';

import { periodText, type ActivityScope } from '../../domain/brain/brain-activity';
import {
  applyViewMode,
  currentViewMode,
  isFiltering,
  NO_FILTERS,
  VIEW_MODES,
  type BrainFilters,
  type BrainViewMode
} from '../../domain/brain/brain-filters';
import {
  BRAIN_CATEGORIES,
  CODE_RELATIONS,
  type BrainCategory,
  type BrainRelation
} from '../../domain/brain/brain-model';
import { monthLabel, withFrom, withTo, WHOLE_PERIOD, type Period } from '../../domain/brain/brain-series';
import { CATEGORY_PLURAL, RELATION_LABEL } from '../../domain/brain/brain-text';
import { count } from '../../domain/knowledge-text';
import styles from './brain.module.scss';

export type BrainViewKind = 'map' | 'list' | 'table' | 'evolution';

interface ToolbarProps {
  query: string;
  onQuery: (query: string) => void;
  filters: BrainFilters;
  onFilters: (filters: BrainFilters) => void;
  /** Os módulos que o filtro de domínio oferece, na ordem em que o mapa os traz. */
  modules: readonly { id: string; label: string }[];
  /** Há um nó selecionado: só então a profundidade tem de onde contar. */
  hasSelection: boolean;
  matching: number;
  total: number;
  /** Como ver o mesmo mapa: mapa, lista, tabela ou evolução. */
  view: BrainViewKind;
  onView: (view: BrainViewKind) => void;
  /** Sem canvas, o mapa desenhado não entra no seletor. */
  canDraw: boolean;
  activity?: ActivityControl;
  /** A busca no conteúdo dos arquivos, que depende do índice: ligada ou não, e como ligar. */
  content?: {
    enabled: boolean;
    onToggle: () => void;
    /** Trechos achados em arquivos que o mapa não desenha agora: o contador de cima só conta o que está desenhado. */
    outsideMap?: number;
  };
}

/** "Com commit no período": o período do mapa, quando há série para ele. Esmaece módulos; não filtra nem esconde nada. */
export interface ActivityControl {
  /** Nulo: sem período, o mapa inteiro igual. */
  period: Period | null;
  onPeriod: (period: Period | null) => void;
  /** Os meses que a série cobre, para escolher início e fim. */
  months: readonly string[];
  /** O resultado do período atual; nulo sem período. */
  scope: ActivityScope | null;
}

/** O id do campo de busca: a tela leva o foco até ele com `/`. */
export const BRAIN_SEARCH_ID = 'brain-search';

const FILTERABLE: readonly BrainCategory[] = BRAIN_CATEGORIES.filter((category) => category !== 'project');
const DEPTHS = [
  { value: '', label: 'Sem limite' },
  { value: '1', label: '1 salto' },
  { value: '2', label: '2 saltos' },
  { value: '3', label: '3 saltos' }
];

const VIEW_OPTIONS: {
  value: BrainViewKind;
  label: string;
  icon: ReactNode;
  hint: string;
  needsDraw?: boolean;
}[] = [
  { value: 'map', label: 'Mapa', icon: <ShareIcon fontSize="inherit" />, hint: 'Grafo desenhado', needsDraw: true },
  { value: 'list', label: 'Lista', icon: <MenuLineHorizontalIcon fontSize="inherit" />, hint: 'Árvore navegável' },
  {
    value: 'table',
    label: 'Tabela',
    icon: <ListViewRectangleIcon fontSize="inherit" />,
    hint: 'Linhas ordenáveis'
  },
  { value: 'evolution', label: 'Evolução', icon: <BarChartIcon fontSize="inherit" />, hint: 'Commits e marcos no tempo' }
];

const toggled = <T,>(set: ReadonlySet<T>, value: T): Set<T> => {
  const next = new Set(set);
  if (next.has(value)) next.delete(value);
  else next.add(value);
  return next;
};

/**
 * Os filtros em vigor, um chip cada. Com um recorte escolhido, as categorias e relações dele já aparecem no seletor, e
 * repeti-las aqui só faria barulho.
 */
function activeFilters(
  query: string,
  onQuery: (query: string) => void,
  filters: BrainFilters,
  onFilters: (filters: BrainFilters) => void,
  modules: ToolbarProps['modules'],
  activity: ActivityControl | undefined
): ActiveFilter[] {
  const list: ActiveFilter[] = [];
  const set = (patch: Partial<BrainFilters>) => onFilters({ ...filters, ...patch });
  const mode = currentViewMode(filters);
  if (query.trim() !== '') list.push({ key: 'query', label: `Busca: ${query.trim()}`, onRemove: () => onQuery('') });
  if (mode === null) {
    for (const category of filters.categories) {
      list.push({
        key: `category:${category}`,
        label: CATEGORY_PLURAL[category],
        onRemove: () => set({ categories: toggled(filters.categories, category) })
      });
    }
    for (const relation of filters.relations) {
      list.push({
        key: `relation:${relation}`,
        label: `Só ${RELATION_LABEL[relation]}`,
        onRemove: () => set({ relations: toggled(filters.relations, relation) })
      });
    }
  }
  if (filters.module !== null) {
    const module = modules.find((item) => item.id === filters.module);
    list.push({
      key: 'module',
      label: `Módulo: ${module?.label ?? filters.module}`,
      onRemove: () => set({ module: null })
    });
  }
  if (filters.maxDepth !== null) {
    list.push({
      key: 'depth',
      label: `Até ${count(filters.maxDepth, 'salto', 'saltos')}`,
      onRemove: () => set({ maxDepth: null })
    });
  }
  if (filters.onlyOutdated)
    list.push({ key: 'outdated', label: 'Só desatualizados', onRemove: () => set({ onlyOutdated: false }) });
  if (filters.onlyGaps) list.push({ key: 'gaps', label: 'Só com lacuna', onRemove: () => set({ onlyGaps: false }) });
  if (activity?.period) {
    list.push({
      key: 'activity',
      label: `Com commit ${periodText(activity.period)}`,
      onRemove: () => activity.onPeriod(null)
    });
  }
  return list;
}

/** Contador curto na barra; o detalhe longo vai na dica, para não empurrar o mapa. */
export function brainCounterText(
  matching: number,
  total: number,
  narrowed: boolean,
  extras: { scope: ActivityScope | null; period: Period | null; outsideMap: number; contentEnabled: boolean }
): { count: string; tip: string } {
  const countLabel = narrowed
    ? `${matching.toLocaleString('pt-BR')} de ${total.toLocaleString('pt-BR')} itens`
    : `${total.toLocaleString('pt-BR')} itens no mapa`;
  const tips: string[] = [];
  const { scope, period, outsideMap, contentEnabled } = extras;
  if (scope && period) {
    tips.push(
      `${scope.passing} de ${count(scope.total, 'módulo', 'módulos')} ${scope.passing === 1 ? 'teve' : 'tiveram'} commit ${periodText(period)}; os outros ficam esmaecidos no mapa, sem sair dele. Só contam os commits que tocaram arquivos do índice.`
    );
  }
  if (scope && scope.unknown > 0) {
    tips.push(
      `${count(scope.unknown, 'módulo ficou', 'módulos ficaram')} fora da série (ela traz só os de mais commits) e não ${scope.unknown === 1 ? 'foi esmaecido' : 'foram esmaecidos'}.`
    );
  }
  if (outsideMap > 0) {
    tips.push(
      `Além disso, a busca no conteúdo achou ${count(outsideMap, 'trecho', 'trechos')} em arquivos que ainda não são itens do mapa (módulo fechado ou fora do recorte), na lista logo abaixo.`
    );
  }
  tips.push(
    contentEnabled
      ? 'A busca por nome olha o que está aberto; a de conteúdo olha todos os arquivos do índice.'
      : 'A busca olha o que está aberto: abra um módulo para buscar nos arquivos dele.'
  );
  return { count: countLabel, tip: tips.join(' ') };
}

/**
 * Busca, recorte, visualização e filtros num só lugar. O recorte (presets) e a visualização (mapa/lista/…) têm
 * aparências diferentes de propósito: um filtra o conteúdo, o outro só muda a forma de ver.
 */
export function BrainToolbar({
  query,
  onQuery,
  filters,
  onFilters,
  modules,
  hasSelection,
  matching,
  total,
  view,
  onView,
  canDraw,
  activity,
  content
}: ToolbarProps) {
  const [open, setOpen] = useState(false);
  const narrowed = isFiltering(filters) || query.trim() !== '';
  const scope = activity?.scope ?? null;
  const active = activeFilters(query, onQuery, filters, onFilters, modules, activity);
  const mode = currentViewMode(filters);
  const outsideMap = content?.enabled ? (content.outsideMap ?? 0) : 0;
  const { count: countLabel, tip } = brainCounterText(matching, total, narrowed, {
    scope,
    period: activity?.period ?? null,
    outsideMap,
    contentEnabled: Boolean(content?.enabled)
  });
  const clear = () => {
    onFilters(NO_FILTERS);
    onQuery('');
    activity?.onPeriod(null);
  };
  const viewOptions = VIEW_OPTIONS.filter((option) => canDraw || !option.needsDraw);

  return (
    <FilterToolbar
      layout="inline"
      search={
        <div className={styles.searchCluster}>
          <SearchField
            id={BRAIN_SEARCH_ID}
            density="compact"
            label="Buscar no mapa do projeto"
            placeholder="Buscar por nome, caminho ou categoria"
            shortcut="/"
            value={query}
            onChange={(event) => onQuery(event.target.value)}
          />
          {content ? (
            <span title="Busca também o texto de dentro dos arquivos indexados (precisa da inteligência local ligada)">
              <FilterChip label="No conteúdo" selected={content.enabled} onClick={content.onToggle} />
            </span>
          ) : null}
          <button
            type="button"
            className={styles.filterToggle}
            aria-expanded={open}
            aria-controls="brain-filter-panel"
            onClick={() => setOpen(!open)}
          >
            <FilterIcon fontSize="small" aria-hidden="true" />
            Filtros
            {active.length > 0 ? <span className={styles.filterCount}>{active.length}</span> : null}
          </button>
        </div>
      }
      trailing={
        <>
          <SelectField
            label="Recorte"
            size="small"
            fullWidth={false}
            value={mode ?? ''}
            onChange={(event) => {
              const value = String(event.target.value) as BrainViewMode | '';
              if (value === '') onFilters({ ...filters, categories: new Set(), relations: new Set() });
              else onFilters(applyViewMode(filters, value));
            }}
            options={[
              ...(mode === null ? [{ value: '', label: 'Personalizado' }] : []),
              ...VIEW_MODES.map(({ id, label }) => ({ value: id, label }))
            ]}
          />
          <SegmentedControl<BrainViewKind>
            label="Visualização"
            value={view}
            options={viewOptions}
            onChange={onView}
          />
        </>
      }
      count={<span title={tip}>{countLabel}</span>}
      footer={<ActiveFilters filters={active} onClear={clear} clearLabel="Limpar busca e filtros" />}
    >
      {open ? (
        <div id="brain-filter-panel" className={styles.filterPanel} role="group" aria-label="Filtros do mapa">
          <fieldset className={styles.filterGroup}>
            <legend className={styles.filterLegend}>Categoria</legend>
            <FilterChipRow aria-label="Categorias">
              {FILTERABLE.map((category) => (
                <FilterChip
                  key={category}
                  label={CATEGORY_PLURAL[category]}
                  selected={filters.categories.has(category)}
                  onClick={() => onFilters({ ...filters, categories: toggled(filters.categories, category) })}
                />
              ))}
            </FilterChipRow>
          </fieldset>
          <fieldset className={styles.filterGroup}>
            <legend className={styles.filterLegend}>Relação</legend>
            <FilterChipRow aria-label="Tipos de relação">
              {CODE_RELATIONS.map((relation: BrainRelation) => (
                <FilterChip
                  key={relation}
                  label={`Só ${RELATION_LABEL[relation]}`}
                  selected={filters.relations.has(relation)}
                  onClick={() => onFilters({ ...filters, relations: toggled(filters.relations, relation) })}
                />
              ))}
            </FilterChipRow>
          </fieldset>
          <div className={`${styles.filterGroup} ${styles.filterSelects}`}>
            <SelectField
              label="Módulo"
              size="small"
              value={filters.module ?? ''}
              onChange={(event) => onFilters({ ...filters, module: String(event.target.value) || null })}
              options={[
                { value: '', label: 'Todos' },
                ...modules.map((module) => ({ value: module.id, label: module.label }))
              ]}
            />
            <SelectField
              label="Profundidade"
              size="small"
              disabled={!hasSelection}
              value={filters.maxDepth === null ? '' : String(filters.maxDepth)}
              onChange={(event) => {
                const value = String(event.target.value);
                onFilters({ ...filters, maxDepth: value === '' ? null : Number(value) });
              }}
              options={DEPTHS}
            />
          </div>
          <fieldset className={styles.filterGroup}>
            <legend className={styles.filterLegend}>Informação</legend>
            <Checkbox
              label="Só desatualizados"
              checked={filters.onlyOutdated}
              onChange={(_, checked) => onFilters({ ...filters, onlyOutdated: checked })}
            />
            <Checkbox
              label="Só com lacuna"
              checked={filters.onlyGaps}
              onChange={(_, checked) => onFilters({ ...filters, onlyGaps: checked })}
            />
          </fieldset>
          {activity && activity.months.length > 0 ? (
            <fieldset className={styles.filterGroup}>
              <legend className={styles.filterLegend}>Atividade</legend>
              <Checkbox
                label="Só módulos com commit no período"
                checked={activity.period !== null}
                onChange={(_, checked) => activity.onPeriod(checked ? WHOLE_PERIOD : null)}
              />
              <div className={styles.filterSelects}>
                <SelectField
                  label="De"
                  size="small"
                  disabled={activity.period === null}
                  value={activity.period?.from ?? ''}
                  onChange={(event) =>
                    activity.period && activity.onPeriod(withFrom(activity.period, String(event.target.value) || null))
                  }
                  options={[
                    { value: '', label: 'Desde o início' },
                    ...activity.months.map((month) => ({ value: month, label: monthLabel(month) }))
                  ]}
                />
                <SelectField
                  label="Até"
                  size="small"
                  disabled={activity.period === null}
                  value={activity.period?.to ?? ''}
                  onChange={(event) =>
                    activity.period && activity.onPeriod(withTo(activity.period, String(event.target.value) || null))
                  }
                  options={[
                    { value: '', label: 'Até o fim' },
                    ...activity.months.map((month) => ({ value: month, label: monthLabel(month) }))
                  ]}
                />
              </div>
            </fieldset>
          ) : null}
        </div>
      ) : null}
    </FilterToolbar>
  );
}
