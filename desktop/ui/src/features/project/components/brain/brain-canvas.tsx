import { useEffect, useMemo, useRef, useState } from 'react';

import { startLayout, type Position } from '../../domain/brain/brain-layout';
import type { BrainIndex } from '../../domain/brain/brain-graph';
import { BRAIN_CATEGORIES, type BrainCategory, type BrainGraph } from '../../domain/brain/brain-model';
import {
  categoryCounts,
  legendCounts,
  LINE_STYLES,
  NODE_SHAPE,
  NODE_TONES,
  sceneDepths,
  type LineStyle,
  type NodeShape,
  type NodeTone
} from '../../domain/brain/brain-scene';
import { CATEGORY_PLURAL } from '../../domain/brain/brain-text';
import { readPalette } from '../../render/brain-palette';
import type { BrainRenderer } from '../../render/brain-renderer';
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

// O Vite exporta só os nomes em camelCase (`localsConvention`), então a classe não se monta por texto: cada uma é lida pelo nome.
const classes = (...names: (string | undefined)[]) => names.filter(Boolean).join(' ');

const SHAPE_CLASS: Record<NodeShape, string | undefined> = {
  circle: styles.shapeCircle,
  square: styles.shapeSquare,
  diamond: styles.shapeDiamond,
  hexagon: styles.shapeHexagon,
  triangle: styles.shapeTriangle
};

const TONE_CLASS: Record<NodeTone, string | undefined> = {
  selected: styles.toneSelected,
  danger: styles.toneDanger,
  warning: styles.toneWarning,
  info: styles.toneInfo,
  neutral: styles.toneNeutral
};

const LINE_CLASS: Record<LineStyle, string | undefined> = {
  structure: styles.lineStructure,
  detected: undefined,
  declared: styles.lineDeclared,
  broken: styles.lineBroken
};

const TONE_LABEL: Record<NodeTone, string> = {
  selected: 'Selecionado',
  danger: 'Com violação',
  warning: 'Desatualizado',
  info: 'Fonte externa',
  neutral: 'Sem alerta'
};

const LINE_LABEL: Record<LineStyle, string> = {
  structure: 'Pasta',
  detected: 'Detectada no código',
  declared: 'Declarada por uma pessoa',
  broken: 'Quebrada: o arquivo mudou ou sumiu'
};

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

function Legend({
  graph,
  visible,
  selectedId,
  shown,
  onToggleCategory
}: {
  graph: BrainGraph;
  visible: ReadonlySet<string>;
  selectedId: string | null;
  /** As categorias que o filtro deixa ver; vazio quer dizer todas. */
  shown: ReadonlySet<BrainCategory>;
  onToggleCategory?: (category: BrainCategory) => void;
}) {
  const counts = useMemo(() => legendCounts(graph, visible, selectedId), [graph, visible, selectedId]);
  const perCategory = useMemo(() => categoryCounts(graph), [graph]);
  // Fechada por padrão: aberta ela cobre metade do mapa numa janela de laptop, e a contagem já fica à vista.
  const [open, setOpen] = useState(false);
  return (
    <aside className={styles.legend} aria-label="Legenda do mapa" data-open={open}>
      <button
        type="button"
        className={styles.legendToggle}
        aria-expanded={open}
        aria-controls="brain-legend-body"
        onClick={() => setOpen(!open)}
      >
        <span className={styles.legendHead}>
          {counts.nodes} itens · {counts.edges} ligações
        </span>
        <span className={styles.chevron} aria-hidden="true" />
        <span className="visually-hidden">{open ? 'Recolher a legenda' : 'Abrir a legenda'}</span>
      </button>
      <div id="brain-legend-body" hidden={!open}>
        {onToggleCategory ? (
          <section>
            <h4 className={styles.legendTitle}>Categorias</h4>
            <ul className={styles.legendList}>
              {BRAIN_CATEGORIES.filter((category) => category !== 'project' && perCategory.has(category)).map(
                (category) => {
                  const on = shown.size === 0 || shown.has(category);
                  return (
                    <li key={category}>
                      <button
                        type="button"
                        className={styles.legendCategory}
                        aria-pressed={on}
                        title={on ? `Esconder ${CATEGORY_PLURAL[category]}` : `Mostrar ${CATEGORY_PLURAL[category]}`}
                        onClick={() => onToggleCategory(category)}
                      >
                        <span className={classes(styles.glyph, SHAPE_CLASS[NODE_SHAPE[category]])} aria-hidden="true" />
                        <span className={styles.legendLabel}>{CATEGORY_PLURAL[category]}</span>
                        <em>{perCategory.get(category)}</em>
                      </button>
                    </li>
                  );
                }
              )}
            </ul>
          </section>
        ) : null}
        <section>
          <h4 className={styles.legendTitle}>Estado</h4>
          <ul className={styles.legendList}>
            {NODE_TONES.filter((tone) => tone !== 'selected' || counts.tones.selected > 0).map((tone) => (
              <li key={tone}>
                <span className={classes(styles.dot, TONE_CLASS[tone])} aria-hidden="true" />
                <span className={styles.legendLabel}>{TONE_LABEL[tone]}</span>
                <em>{counts.tones[tone]}</em>
              </li>
            ))}
          </ul>
        </section>
        <section>
          <h4 className={styles.legendTitle}>Ligação</h4>
          <ul className={styles.legendList}>
            {LINE_STYLES.map((line) => (
              <li key={line}>
                <span className={classes(styles.stroke, LINE_CLASS[line])} aria-hidden="true" />
                <span className={styles.legendLabel}>{LINE_LABEL[line]}</span>
                <em>{counts.lines[line]}</em>
              </li>
            ))}
          </ul>
        </section>
      </div>
    </aside>
  );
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
  // O giro começa ligado, como numa rede em atividade, e a pessoa o pausa quando quer ler; quem pede menos movimento começa parado.
  const [chosenRotation, setChosenRotation] = useState<boolean | null>(null);
  const rotating = chosenRotation ?? !reducedMotion;

  // O mais recente dos ouvintes sem refazer o renderizador a cada render da tela.
  const handlers = useRef({ onSelect, onActivate, onFailure });
  useEffect(() => {
    handlers.current = { onSelect, onActivate, onFailure };
  });

  useEffect(() => {
    const element = container.current;
    if (!element) return;
    let cancelled = false;
    let created: BrainRenderer | null = null;
    import('../../render/canvas-renderer')
      .then(({ createCanvasRenderer }) => {
        if (cancelled) return;
        created = createCanvasRenderer({
          container: element,
          reducedMotion,
          palette: () => readPalette(element),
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
  }, [reducedMotion]);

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
      <div className={styles.controls}>
        <button
          type="button"
          className={styles.rotation}
          aria-pressed={rotating}
          disabled={!renderer}
          onClick={() => setChosenRotation(!rotating)}
        >
          {rotating ? 'Pausar rotação' : 'Retomar rotação'}
        </button>
        <button
          type="button"
          className={styles.rotation}
          aria-pressed={labels}
          title="Os rótulos de módulos e arquivos; o item escolhido e o que está sob o cursor sempre têm rótulo"
          disabled={!renderer}
          onClick={() => setLabels(!labels)}
        >
          {labels ? 'Esconder rótulos' : 'Mostrar rótulos'}
        </button>
        <div className={styles.zoom} role="group" aria-label="Câmera do mapa">
          <button type="button" aria-label="Aproximar" disabled={!renderer} onClick={() => renderer?.zoom(0.7)}>
            +
          </button>
          <button type="button" aria-label="Afastar" disabled={!renderer} onClick={() => renderer?.zoom(1.4)}>
            −
          </button>
          <button
            type="button"
            aria-label="Restaurar a visão"
            title="Ajustar à tela e restaurar a visão (Esc)"
            disabled={!renderer}
            onClick={() => renderer?.resetCamera()}
          >
            <svg
              viewBox="0 0 16 16"
              width="14"
              height="14"
              fill="none"
              stroke="currentColor"
              strokeWidth="1.4"
              aria-hidden="true"
            >
              <circle cx="8" cy="8" r="2.4" />
              <path d="M8 1.5v3M8 11.5v3M1.5 8h3M11.5 8h3" />
            </svg>
          </button>
        </div>
      </div>
      <p className={styles.hint} aria-hidden="true">
        <span>
          <kbd>clique</kbd>escolhe
        </span>
        <span>
          <kbd>arrastar</kbd>gira
        </span>
        <span>
          <kbd>roda</kbd>aproxima
        </span>
        <span>
          <kbd>duplo clique</kbd>vai até o item
        </span>
        <span>
          <kbd>Esc</kbd>restaura
        </span>
      </p>
    </div>
  );
}
