import type { Projected } from './brain-camera';
import type { BrainSceneModel } from './brain-renderer';
import { clamp } from './canvas-color';

/** Os números do desenho, nomeados para a validação medir e corrigir num lugar só. */
export const VIEW = {
  entryMs: 600,
  clickTolerancePx: 4,
  /** Quanto do que os filtros escondem ainda aparece, como sombra. */
  dimmed: 0.14,
  faded: 0.3,
  /** Daqui para cima de aproximação os arquivos ganham rótulo. */
  labelZoom: 2.6,
  maxLabels: 40,
  /** Distância do voo até um nó. */
  focusDistance: 0.35,
  /** Giro automático, em radianos por segundo: devagar o bastante para ler e para clicar. */
  spin: 0.11,
  /** Curvatura das ligações, em fração do comprimento. */
  curve: 0.12,
  hoverScale: 1.2,
  selectScale: 1.35,
  /** Opacidade de quem está a dois saltos e de quem está mais longe do item escolhido. */
  focusSecond: 0.6,
  focusFar: 0.3
} as const;

export const easeOut = (t: number) => 1 - Math.pow(1 - t, 3);

// Mais fundo na vista, mais apagado: dá a profundidade sem névoa.
export const depthFade = (p: Projected) => clamp(0.95 - p.z * 0.9, 0.35, 1);

/** Com algo escolhido, o vizinho direto fica pleno e o resto recua em degraus: o olho vai para a relação. */
export function focusOf(model: BrainSceneModel, id: string): number {
  if (!model.depths) return 1;
  const hops = model.depths.get(id) ?? 99;
  return hops <= 1 ? 1 : hops === 2 ? VIEW.focusSecond : VIEW.focusFar;
}

/** A opacidade do nó: profundidade, foco na relação escolhida e o que os filtros e o período esmaecem. */
export const nodeAlpha = (model: BrainSceneModel, id: string, p: Projected): number =>
  depthFade(p) * focusOf(model, id) * (model.visible.has(id) ? (model.faded?.has(id) ? VIEW.faded : 1) : VIEW.dimmed);
