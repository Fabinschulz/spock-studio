import type { ReactNode } from 'react';

export interface ScrollRegionProps {
  /** Nome da região para leitor de tela; obrigatório porque ela entra na ordem do Tab. */
  label: string;
  className?: string;
  children: ReactNode;
}

/** Moldura que rola (tabela larga, resultado longo); rotulada e com foco, ela também rola pelo teclado. */
export function ScrollRegion({ label, className, children }: ScrollRegionProps) {
  return (
    // eslint-disable-next-line jsx-a11y/no-noninteractive-tabindex -- região rolável e rotulada: o foco é o que deixa rolar pelo teclado.
    <div className={className} role="region" aria-label={label} tabIndex={0}>
      {children}
    </div>
  );
}
