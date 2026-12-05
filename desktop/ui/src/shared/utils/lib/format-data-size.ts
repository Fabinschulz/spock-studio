const UNITS = ['B', 'KB', 'MB', 'GB', 'TB'] as const;

/** Tamanho de dados (tabelas, arquivos) na unidade que cabe, com uma casa decimal a partir de KB. */
export function formatDataSize(bytes: number): string {
  let value = Math.max(0, bytes);
  let unit = 0;
  while (value >= 1024 && unit < UNITS.length - 1) {
    value /= 1024;
    unit += 1;
  }
  const digits = unit === 0 ? 0 : 1;
  return `${value.toLocaleString('pt-BR', { maximumFractionDigits: digits })} ${UNITS[unit]}`;
}
