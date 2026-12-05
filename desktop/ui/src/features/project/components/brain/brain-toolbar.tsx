import { FilterChip, FilterChipRow, SearchField } from '@/shared/components';
import { Checkbox, SelectField } from '@mariliz/ui-kit';

import { isFiltering, NO_FILTERS, type BrainFilters } from '../../domain/brain/brain-filters';
import {
  BRAIN_CATEGORIES,
  CODE_RELATIONS,
  type BrainCategory,
  type BrainRelation
} from '../../domain/brain/brain-model';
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
}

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

/** Busca por nome, caminho e categoria, e os filtros. Filtrar esconde, nunca apaga: o contador diz quantos passam. */
export function BrainToolbar({
  query,
  onQuery,
  filters,
  onFilters,
  modules,
  hasSelection,
  matching,
  total
}: ToolbarProps) {
  const narrowed = isFiltering(filters) || query.trim() !== '';
  return (
    <div className={styles.toolbar}>
      <SearchField
        density="compact"
        label="Buscar no mapa do projeto"
        placeholder="Buscar por nome, caminho ou categoria"
        value={query}
        onChange={(event) => onQuery(event.target.value)}
      />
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
      <div className={styles.filters}>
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
        {narrowed ? (
          <button
            type="button"
            className={styles.link}
            onClick={() => {
              onFilters(NO_FILTERS);
              onQuery('');
            }}
          >
            Limpar busca e filtros
          </button>
        ) : null}
      </div>
      <p className={styles.counter} role="status">
        {narrowed ? `${count(matching, 'item passa', 'itens passam')} de ${total}.` : `${total} itens no mapa.`} A busca
        olha o que está aberto: abra um módulo para buscar nos arquivos dele.
      </p>
    </div>
  );
}
