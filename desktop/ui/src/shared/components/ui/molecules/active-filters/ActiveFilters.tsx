import { CloseIcon } from '@mariliz/ui-kit';

import { LinkButton } from '../../atoms/link-button';
import styles from './ActiveFilters.module.scss';

export interface ActiveFilter {
  key: string;
  label: string;
  onRemove: () => void;
}

export interface ActiveFiltersProps {
  filters: readonly ActiveFilter[];
  onClear: () => void;
  clearLabel?: string;
}

/** O que está filtrando agora, um chip por filtro, cada um removível, e um jeito de limpar tudo. Sem filtro, não aparece. */
export function ActiveFilters({ filters, onClear, clearLabel = 'Limpar filtros' }: ActiveFiltersProps) {
  if (filters.length === 0) return null;
  return (
    <ul className={styles.list} aria-label="Filtros em vigor">
      {filters.map((filter) => (
        <li key={filter.key}>
          <span className={styles.chip}>
            {filter.label}
            <button type="button" aria-label={`Remover filtro: ${filter.label}`} onClick={filter.onRemove}>
              <CloseIcon fontSize="inherit" aria-hidden="true" />
            </button>
          </span>
        </li>
      ))}
      <li>
        <LinkButton onClick={onClear}>{clearLabel}</LinkButton>
      </li>
    </ul>
  );
}
