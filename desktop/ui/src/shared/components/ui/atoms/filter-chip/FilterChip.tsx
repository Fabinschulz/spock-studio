import { FilterChip as UiKitFilterChip, type FilterChipProps } from '@mariliz/ui-kit';

/**
 * O chip do ui-kit nomeia "Rótulo (N)", com parênteses que a tela não mostra, e junta rótulo e número sem espaço no
 * texto visível. O nome acessível deve conter o texto visível (WCAG 2.5.3): aqui os dois dizem "Rótulo N".
 */
export function FilterChip({ label, count, ...rest }: FilterChipProps) {
  if (count === undefined || typeof label !== 'string')
    return <UiKitFilterChip label={label} count={count} {...rest} />;
  return <UiKitFilterChip label={<>{label} </>} count={count} aria-label={`${label} ${count}`} {...rest} />;
}

export type { FilterChipProps };
