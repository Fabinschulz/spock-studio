export const SECTION = {
  dimensions: 'revisao-dimensoes',
  center: 'revisao-central',
  recommendations: 'revisao-recomendacoes',
  history: 'revisao-historico'
} as const;

/** Leva a pessoa e o foco do teclado até a seção que o indicador resume. A rolagem é imediata, sem animação. */
export function revealSection(id: string): void {
  const target = document.getElementById(id);
  if (!target) return;
  target.scrollIntoView?.({ block: 'start' });
  target.focus({ preventScroll: true });
}
