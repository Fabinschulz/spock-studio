import { useEffect, useMemo, useRef, useState, type ReactNode } from 'react';

import { startLayout, type Position } from '../../domain/brain/brain-layout';
import type { BrainIndex } from '../../domain/brain/brain-graph';
import type { BrainGraph } from '../../domain/brain/brain-model';
import {
  legendCounts,
  LINE_STYLES,
  NODE_TONES,
  sceneDepths,
  type LineStyle,
  type NodeTone
} from '../../domain/brain/brain-scene';
import { readPalette } from '../../render/brain-palette';
import type { BrainRenderer } from '../../render/brain-renderer';
import styles from './brain.module.scss';

interface CanvasProps {
  index: BrainIndex;
  visible: ReadonlySet<string>;
  selectedId: string | null;
  onSelect: (id: string) => void;
  reducedMotion: boolean;
  /** Quando o desenho não sobe, quem usa volta para a lista. */
  onFailure: (reason: string) => void;
  /** O resumo em texto que o leitor de tela recebe no lugar do desenho. */
  summary: string;
  /** A gaveta por cima do palco, à direita (o painel do item escolhido). */
  children?: ReactNode;
}

/** Quanto de cada quadro o layout pode ocupar: o custo de uma iteração cresce com o mapa (≈9 ms com 950 itens), então a fatia é de tempo, não de iterações. */
const SLICE_MS = 10;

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
  broken: 'Âncora quebrada'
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
  selectedId
}: {
  graph: BrainGraph;
  visible: ReadonlySet<string>;
  selectedId: string | null;
}) {
  const counts = useMemo(() => legendCounts(graph, visible, selectedId), [graph, visible, selectedId]);
  return (
    <aside className={styles.legend} aria-label="Legenda do mapa">
      <p className={styles.legendHead}>
        {counts.nodes} itens · {counts.edges} ligações
      </p>
      <section>
        <h4 className={styles.legendTitle}>Estado</h4>
        <ul className={styles.legendList}>
          {NODE_TONES.filter((tone) => tone !== 'selected' || counts.tones.selected > 0).map((tone) => (
            <li key={tone}>
              <span className={`${styles.dot} ${styles[`tone_${tone}`]}`} aria-hidden="true" />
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
              <span className={`${styles.stroke} ${styles[`line_${line}`]}`} aria-hidden="true" />
              <span className={styles.legendLabel}>{LINE_LABEL[line]}</span>
              <em>{counts.lines[line]}</em>
            </li>
          ))}
        </ul>
      </section>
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
  selectedId,
  onSelect,
  reducedMotion,
  onFailure,
  summary,
  children
}: CanvasProps) {
  const container = useRef<HTMLDivElement>(null);
  const [renderer, setRenderer] = useState<BrainRenderer | null>(null);
  const positions = useLayout(index.graph);
  const depths = useMemo(() => sceneDepths(index, selectedId), [index, selectedId]);
  // O giro começa ligado, como numa rede em atividade, e a pessoa o pausa quando quer ler; quem pede menos movimento começa parado.
  const [chosenRotation, setChosenRotation] = useState<boolean | null>(null);
  const rotating = chosenRotation ?? !reducedMotion;

  // O mais recente de `onSelect` e `onFailure` sem refazer o renderizador a cada render da tela.
  const handlers = useRef({ onSelect, onFailure });
  useEffect(() => {
    handlers.current = { onSelect, onFailure };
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
          onSelect: (id) => id !== null && handlers.current.onSelect(id)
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
    if (renderer && positions) renderer.setScene({ graph: index.graph, positions, visible, selectedId, depths });
  }, [renderer, positions, index, visible, selectedId, depths]);

  useEffect(() => {
    renderer?.setAutoRotate(rotating);
  }, [renderer, rotating]);

  const ready = renderer !== null && positions !== null;
  return (
    <div className={styles.stage}>
      <div ref={container} className={styles.canvas} role="img" aria-label={summary} />
      <Legend graph={index.graph} visible={visible} selectedId={selectedId} />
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
            title="Restaurar a visão"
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
      {children}
    </div>
  );
}
