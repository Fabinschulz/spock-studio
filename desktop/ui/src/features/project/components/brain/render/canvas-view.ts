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
  /** Um passo dos botões de girar, em radianos (cerca de 11 graus). */
  turnStep: 0.2,
  /** Curvatura das ligações, em fração do comprimento. */
  curve: 0.12,
  hoverScale: 1.2,
  selectScale: 1.35,
  /** Opacidade de quem está a dois saltos e de quem está mais longe do item escolhido. */
  focusSecond: 0.6,
  focusFar: 0.3,
  /**
   * A opacidade mínima de tudo o que está ativo no desenho (nó, ligação, anel): abaixo dela o cinza neutro não chega a 3:1 sobre o fundo
   * (WCAG 1.4.11). O teste de `brain-contrast` mede os dois temas. O que os filtros e o período esmaecem é estado inativo e fica de fora.
   */
  graphicFloor: 0.7,
  /** Com `prefers-contrast: more` ou cores forçadas: nada translúcido. */
  graphicFloorStrong: 1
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

/**
 * A opacidade do nó: profundidade e foco na relação escolhida, nunca abaixo do piso de contraste, e o que os filtros e o período
 * esmaecem (estado inativo, dito na lista e no painel) por cima.
 */
export function nodeAlpha(model: BrainSceneModel, id: string, p: Projected, floor: number = VIEW.graphicFloor): number {
  if (!model.visible.has(id)) return VIEW.dimmed;
  const active = Math.max(floor, depthFade(p) * focusOf(model, id));
  return model.faded?.has(id) ? Math.min(active, VIEW.faded) : active;
}
