/**
 * Os tamanhos de janela que o motor aceita para o navegador da avaliação. A lista é a mesma de `BrowserViewports` no motor: um
 * tamanho que não está lá é recusado antes de a execução começar. O padrão é o laptop (1280×720).
 */
export interface BrowserViewportOption {
  id: string;
  label: string;
  width: number;
  height: number;
}

export const BROWSER_VIEWPORTS: readonly BrowserViewportOption[] = [
  { id: 'desktop', label: 'Desktop', width: 1440, height: 900 },
  { id: 'laptop', label: 'Laptop', width: 1280, height: 720 },
  { id: 'tablet', label: 'Tablet', width: 768, height: 1024 },
  { id: 'mobile', label: 'Celular', width: 390, height: 844 }
];

export const DEFAULT_VIEWPORT = 'laptop';

export function viewportLabel(option: BrowserViewportOption): string {
  return `${option.label} (${option.width}×${option.height})`;
}
