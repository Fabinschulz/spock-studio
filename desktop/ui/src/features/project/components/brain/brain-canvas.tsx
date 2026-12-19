import { useMediaQuery } from '@/shared/hooks';
import { useEffect, useMemo, useRef, useState } from 'react';

import { startLayout, type Position } from '../../domain/brain/brain-layout';
import type { BrainIndex } from '../../domain/brain/brain-graph';
import type { BrainCategory, BrainGraph } from '../../domain/brain/brain-model';
import { sceneDepths } from '../../domain/brain/brain-scene';
import { BrainCameraControls } from './brain-camera-controls';
import { Legend } from './brain-legend';
import { readPalette } from './render/brain-palette';
import type { BrainRenderer } from './render/brain-renderer';
import styles from './brain.module.scss';

interface CanvasProps {
  index: BrainIndex;
  visible: ReadonlySet<string>;
  /** Os nós sem commit no período: esmaecidos, mas ainda escolhíveis. Nulo sem período. */
  faded?: ReadonlySet<string> | null;
  selectedId: string | null;
  onSelect: (id: string) => void;
  /** Duplo clique num item do desenho. */
  onActivate?: (id: string) => void;
  /** `prefers-reduced-motion`: muda em tempo de execução e o desenho acompanha sem perder a câmera. */
  reducedMotion: boolean;
  /** Quando o desenho não sobe, quem usa volta para a lista. */
  onFailure: (reason: string) => void;
  /** O resumo em texto que o leitor de tela recebe no lugar do desenho. */
  summary: string;
  /** As categorias que o filtro deixa ver (vazio: todas), e como mostrar ou esconder uma pela legenda. */
  categories?: ReadonlySet<BrainCategory>;
  onToggleCategory?: (category: BrainCategory) => void;
  /** Pedido de "ver no mapa": cada pedido novo (`seq`) leva a câmera ao nó, mesmo que seja o mesmo de antes. */
  focusTarget?: { id: string; seq: number } | null;
}

const NO_CATEGORIES: ReadonlySet<BrainCategory> = new Set();

/** Quanto de cada quadro o layout pode ocupar: o custo de uma iteração cresce com o mapa (≈9 ms com 950 itens), então a fatia é de tempo, não de iterações. */
const SLICE_MS = 10;

const HIGH_CONTRAST = '(prefers-contrast: more)';
const FORCED_COLORS = '(forced-colors: active)';

/** O tema muda no `data-theme` da raiz: o desenho relê as cores quando ele muda, sem esperar uma cena nova. */
function useThemeVersion() {
  const [version, setVersion] = useState(0);
  useEffect(() => {
    const observer = new MutationObserver(() => setVersion((value) => value + 1));
    observer.observe(document.documentElement, { attributes: true, attributeFilter: ['data-theme'] });
    return () => observer.disconnect();
  }, []);
  return version;
}

/** O layout fatiado em quadros: devolve as posições só quando termina, para a cena não "andar" enquanto converge. */
function useLayout(graph: BrainGraph) {
  const previous = useRef<ReadonlyMap<string, Position>>(new Map());
  const [done, setDone] = useState<{ graph: BrainGraph; positions: ReadonlyMap<string, Position> } | null>(null);

  useEffect(() => {
    const run = startLayout(graph, previous.current);
    let frame = 0;
    const step = () => {
      const started = performance.now();
      let finished = false;
      while (!finished && performance.now() - started < SLICE_MS) finished = run.tick(1);
      if (finished) {
        const positions = run.positions();
        previous.current = positions;
        setDone({ graph, positions });
      } else {
        frame = requestAnimationFrame(step);
      }
    };
    frame = requestAnimationFrame(step);
    return () => cancelAnimationFrame(frame);
  }, [graph]);

  return done?.graph === graph ? done.positions : null;
}

/**
 * O mapa desenhado. Calcula o layout em fatias de quadro, desenha em canvas 2D sob demanda e solta tudo ao sair. É uma vista do
 * mesmo `BrainGraph` da lista: não decide nada sozinha, e a legenda conta o mesmo que o desenho mostra.
 */
export function BrainCanvas({
  index,
  visible,
  faded = null,
  selectedId,
  onSelect,
  onActivate,
  reducedMotion,
  onFailure,
  summary,
  categories = NO_CATEGORIES,
  onToggleCategory,
  focusTarget = null
}: CanvasProps) {
  const container = useRef<HTMLDivElement>(null);
  const [labels, setLabels] = useState(true);
  const [renderer, setRenderer] = useState<BrainRenderer | null>(null);
  const positions = useLayout(index.graph);
  const depths = useMemo(() => sceneDepths(index, selectedId), [index, selectedId]);
  const forcedColors = useMediaQuery(FORCED_COLORS);
  const highContrast = useMediaQuery(HIGH_CONTRAST) || forcedColors;
  const theme = useThemeVersion();
  // O giro começa ligado, como numa rede em atividade, e a pessoa o pausa quando quer ler; quem pede menos movimento começa parado.
  const [chosenRotation, setChosenRotation] = useState<boolean | null>(null);
  const [seenMotion, setSeenMotion] = useState(reducedMotion);
  if (seenMotion !== reducedMotion) {
    // A preferência mudou com o mapa aberto: vale o que o sistema pede agora, não a escolha feita com a preferência anterior.
    setSeenMotion(reducedMotion);
    setChosenRotation(null);
  }
  const rotating = chosenRotation ?? !reducedMotion;

  // O mais recente dos ouvintes e da aparência sem refazer o renderizador a cada render da tela.
  const handlers = useRef({ onSelect, onActivate, onFailure });
  const appearance = useRef({ reducedMotion, highContrast, forcedColors });
  useEffect(() => {
    handlers.current = { onSelect, onActivate, onFailure };
    appearance.current = { reducedMotion, highContrast, forcedColors };
  });

  useEffect(() => {
    const element = container.current;
    if (!element) return;
    let cancelled = false;
    let created: BrainRenderer | null = null;
    import('./render/canvas-renderer')
      .then(({ createCanvasRenderer }) => {
        if (cancelled) return;
        created = createCanvasRenderer({
          container: element,
          appearance: appearance.current,
          palette: () => readPalette(element, appearance.current.forcedColors),
          onSelect: (id) => id !== null && handlers.current.onSelect(id),
          onActivate: (id) => handlers.current.onActivate?.(id)
        });
        setRenderer(created);
      })
      .catch(() => {
        if (!cancelled) handlers.current.onFailure('Não foi possível iniciar o desenho do mapa.');
      });
    return () => {
      cancelled = true;
      created?.dispose();
      setRenderer(null);
    };
  }, []);

  // Movimento, contraste e tema mudam em tempo de execução: o desenho se ajusta, e a câmera fica onde está.
  useEffect(() => {
    renderer?.setAppearance({ reducedMotion, highContrast });
  }, [renderer, reducedMotion, highContrast, forcedColors, theme]);

  useEffect(() => {
    if (renderer && positions)
      renderer.setScene({ graph: index.graph, positions, visible, faded: faded ?? undefined, selectedId, depths });
  }, [renderer, positions, index, visible, faded, selectedId, depths]);

  useEffect(() => {
    renderer?.setAutoRotate(rotating);
  }, [renderer, rotating]);

  useEffect(() => {
    renderer?.setLabels(labels);
  }, [renderer, labels]);

  const focusSeq = focusTarget?.seq;
  const focusId = focusTarget?.id;
  useEffect(() => {
    if (renderer && positions && focusId !== undefined) renderer.focus(focusId);
    // Só um pedido novo leva a câmera: refazer a cena (filtro, seleção) não pode puxá-la de volta.
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [renderer, positions, focusSeq]);

  const ready = renderer !== null && positions !== null;
  return (
    <div className={styles.stage}>
      <div ref={container} className={styles.canvas} role="img" aria-label={summary} />
      <Legend
        graph={index.graph}
        visible={visible}
        selectedId={selectedId}
        shown={categories}
        onToggleCategory={onToggleCategory}
      />
      {ready ? null : (
        <p role="status" className={styles.stageStatus}>
          {renderer ? 'Calculando o mapa…' : 'Carregando o desenho…'}
        </p>
      )}
      <BrainCameraControls
        renderer={renderer}
        rotating={rotating}
        onToggleRotation={() => setChosenRotation(!rotating)}
        labels={labels}
        onToggleLabels={() => setLabels(!labels)}
      />
      <ul className={styles.hint} aria-label="Atalhos do mapa">
        <li>
          <kbd>clique</kbd>
          escolhe
        </li>
        <li>
          <kbd>arrastar</kbd>
          gira
        </li>
        <li>
          <kbd>roda</kbd>
          aproxima
        </li>
        <li>
          <kbd>duplo clique</kbd>
          vai até o item
        </li>
        <li>
          <kbd>/</kbd>
          busca
        </li>
        <li>
          <kbd>Esc</kbd>
          limpa a escolha
        </li>
        <li className="visually-hidden">
          Pelo teclado, escolha os itens na Lista ou na Tabela, que fazem tudo o que o mapa faz, e use os botões da
          câmera para girar, deslocar e aproximar.
        </li>
      </ul>
    </div>
  );
}
