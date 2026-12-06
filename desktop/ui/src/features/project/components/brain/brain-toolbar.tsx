import { FilterChip, FilterChipRow, SearchField } from '@/shared/components';
import { Checkbox, CloseIcon, FilterIcon, SelectField } from '@mariliz/ui-kit';
import { useState, type ReactNode } from 'react';

import { periodText, type ActivityScope } from '../../domain/brain/brain-activity';
import {
  applyViewMode,
  currentViewMode,
  isFiltering,
  NO_FILTERS,
  VIEW_MODES,
  type BrainFilters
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
  /** O que fica à direita dos modos: a escolha entre mapa, lista e tabela. */
  trailing?: ReactNode;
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

const toggled = <T,>(set: ReadonlySet<T>, value: T): Set<T> => {
  const next = new Set(set);
  if (next.has(value)) next.delete(value);
  else next.add(value);
  return next;
};

interface ActiveFilter {
  key: string;
  label: string;
  remove: () => void;
}

/**
 * Os filtros em vigor, um chip cada. Com um modo de visão escolhido, as categorias e relações dele já aparecem no chip do modo, e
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
  if (query.trim() !== '') list.push({ key: 'query', label: `Busca: ${query.trim()}`, remove: () => onQuery('') });
  if (mode === null) {
    for (const category of filters.categories) {
      list.push({
        key: `category:${category}`,
        label: CATEGORY_PLURAL[category],
        remove: () => set({ categories: toggled(filters.categories, category) })
      });
    }
    for (const relation of filters.relations) {
      list.push({
        key: `relation:${relation}`,
        label: `Só ${RELATION_LABEL[relation]}`,
        remove: () => set({ relations: toggled(filters.relations, relation) })
      });
    }
  }
  if (filters.module !== null) {
    const module = modules.find((item) => item.id === filters.module);
    list.push({
      key: 'module',
      label: `Módulo: ${module?.label ?? filters.module}`,
      remove: () => set({ module: null })
    });
  }
  if (filters.maxDepth !== null) {
    list.push({
      key: 'depth',
      label: `Até ${count(filters.maxDepth, 'salto', 'saltos')}`,
      remove: () => set({ maxDepth: null })
    });
  }
  if (filters.onlyOutdated)
    list.push({ key: 'outdated', label: 'Só desatualizados', remove: () => set({ onlyOutdated: false }) });
  if (filters.onlyGaps) list.push({ key: 'gaps', label: 'Só com lacuna', remove: () => set({ onlyGaps: false }) });
  if (activity?.period) {
    list.push({
      key: 'activity',
      label: `Com commit ${periodText(activity.period)}`,
      remove: () => activity.onPeriod(null)
    });
  }
  return list;
}

/**
 * Busca, modos de visão e filtros. O que é avançado mora num painel que recolhe, e o que está valendo aparece como chips que se
 * removem um a um. Filtrar esconde, nunca apaga: o contador diz quantos itens passam.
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
  trailing,
  activity,
  content
}: ToolbarProps) {
  const [open, setOpen] = useState(false);
  const narrowed = isFiltering(filters) || query.trim() !== '';
  const scope = activity?.scope ?? null;
  const active = activeFilters(query, onQuery, filters, onFilters, modules, activity);
  const mode = currentViewMode(filters);
  const outsideMap = content?.enabled ? (content.outsideMap ?? 0) : 0;
  const clear = () => {
    onFilters(NO_FILTERS);
    onQuery('');
    activity?.onPeriod(null);
  };

  return (
    <div className={styles.toolbar}>
      <div className={styles.searchRow}>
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

      <div className={styles.modeRow}>
        <FilterChipRow aria-label="Modo de visão do mapa">
          {VIEW_MODES.map(({ id, label, hint }) => (
            <span key={id} title={hint}>
              <FilterChip label={label} selected={mode === id} onClick={() => onFilters(applyViewMode(filters, id))} />
            </span>
          ))}
        </FilterChipRow>
        {trailing}
      </div>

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

      {active.length > 0 ? (
        <ul className={styles.activeChips} aria-label="Filtros em vigor">
          {active.map((filter) => (
            <li key={filter.key}>
              <span className={styles.activeChip}>
                {filter.label}
                <button type="button" aria-label={`Remover filtro: ${filter.label}`} onClick={filter.remove}>
                  <CloseIcon fontSize="inherit" aria-hidden="true" />
                </button>
              </span>
            </li>
          ))}
          <li>
            <button type="button" className={styles.link} onClick={clear}>
              Limpar busca e filtros
            </button>
          </li>
        </ul>
      ) : narrowed ? (
        <button type="button" className={styles.link} onClick={clear}>
          Limpar busca e filtros
        </button>
      ) : null}

      <p className={styles.counter} role="status">
        {narrowed ? `${count(matching, 'item passa', 'itens passam')} de ${total}.` : `${total} itens no mapa.`}
        {scope && activity?.period
          ? ` ${scope.passing} de ${count(scope.total, 'módulo', 'módulos')} ${scope.passing === 1 ? 'teve' : 'tiveram'} commit ${periodText(activity.period)}; os outros ficam esmaecidos no mapa, sem sair dele. Só contam os commits que tocaram arquivos do índice.`
          : ''}
        {scope && scope.unknown > 0
          ? ` ${count(scope.unknown, 'módulo ficou', 'módulos ficaram')} fora da série (ela traz só os de mais commits) e não ${scope.unknown === 1 ? 'foi esmaecido' : 'foram esmaecidos'}.`
          : ''}
        {outsideMap > 0
          ? ` Além disso, a busca no conteúdo achou ${count(outsideMap, 'trecho', 'trechos')} em arquivos que ainda não são itens do mapa (módulo fechado ou fora do recorte), na lista logo abaixo.`
          : ''}
        {content?.enabled
          ? ' A busca por nome olha o que está aberto; a de conteúdo olha todos os arquivos do índice.'
          : ' A busca olha o que está aberto: abra um módulo para buscar nos arquivos dele.'}
      </p>
    </div>
  );
}
