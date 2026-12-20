import type { BrainGraph } from '../../../domain/brain/brain-model';
import type { Position } from '../../../domain/brain/brain-layout';

/** As cores da cena, lidas dos tokens do produto em tempo de execução: a cena não guarda cor própria. */
export interface BrainPalette {
  background: number;
  /** O texto dos rótulos. */
  text: number;
  neutral: number;
  accent: number;
  warning: number;
  danger: number;
  info: number;
}

/** Tudo o que a cena precisa para se desenhar. É dado, sem tipo de biblioteca: trocar o desenho é trocar quem lê isto. */
export interface BrainSceneModel {
  graph: BrainGraph;
  positions: ReadonlyMap<string, Position>;
  /** Os nós que a busca e os filtros deixam ver; o resto aparece esmaecido. */
  visible: ReadonlySet<string>;
  /** Esmaecidos mas inteiros: continuam no mapa e podem ser escolhidos (o período do mapa); `visible` é o que some do alcance. */
  faded?: ReadonlySet<string>;
  selectedId: string | null;
  /** Saltos até o selecionado (vira profundidade); nulo sem seleção. */
  depths: ReadonlyMap<string, number> | null;
}

/** Como o desenho se adapta ao que a pessoa pediu ao sistema; muda em tempo de execução sem refazer o desenho. */
export interface BrainAppearance {
  /** Liga: sem entrada animada, sem voo de câmera, sem giro sozinho. */
  reducedMotion: boolean;
  /** `prefers-contrast: more` ou cores forçadas: nada translúcido no desenho. */
  highContrast: boolean;
}

export interface BrainRendererOptions {
  container: HTMLElement;
  appearance: BrainAppearance;
  palette: () => BrainPalette;
  onSelect: (id: string | null) => void;
  /** Duplo clique num item: a câmera já voou até ele; o que mais fazer (abrir um módulo, por exemplo) é de quem usa a cena. */
  onActivate?: (id: string) => void;
}

/**
 * A porta do desenho. A implementação é um canvas 2D com câmera própria, sem biblioteca gráfica e sem WebGL. O mapa em HTML
 * (`BrainOutline`) faz tudo o que a porta faz, então nenhuma ação depende dela.
 */
export interface BrainRenderer {
  setScene(model: BrainSceneModel): void;
  resetCamera(): void;
  /** Liga ou desliga o giro automático (devagar, e só enquanto ninguém mexe no mapa). Começa desligado. */
  setAutoRotate(on: boolean): void;
  /** Aproxima (fator abaixo de 1) ou afasta (acima de 1) em torno do centro do palco. */
  zoom(factor: number): void;
  /** Gira um passo: `horizontal` e `vertical` valem -1, 0 ou 1. A alternativa de clique a arrastar (WCAG 2.5.7). */
  turn(horizontal: number, vertical: number): void;
  /** Desloca a câmera um passo no plano da vista: `right` e `up` valem -1, 0 ou 1. */
  pan(right: number, up: number): void;
  /** Troca o que a pessoa pediu ao sistema (movimento, contraste) sem perder a câmera. */
  setAppearance(appearance: BrainAppearance): void;
  /** Leva a câmera até o nó, se ele estiver na cena. */
  focus(id: string): void;
  /** Liga ou desliga os rótulos de módulos e arquivos; o item sob o cursor e o escolhido sempre têm rótulo. Começa ligado. */
  setLabels(on: boolean): void;
  /** Solta os ouvintes, o laço de quadros e o canvas. Chamar duas vezes é inofensivo. */
  dispose(): void;
}

export type CreateBrainRenderer = (options: BrainRendererOptions) => BrainRenderer;
