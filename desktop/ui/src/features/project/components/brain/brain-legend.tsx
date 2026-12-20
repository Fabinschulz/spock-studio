import { useMemo, useState } from 'react';

import { BRAIN_CATEGORIES, type BrainCategory, type BrainGraph } from '../../domain/brain/brain-model';
import {
  categoryCounts,
  legendCounts,
  LINE_STYLES,
  NODE_SHAPE,
  NODE_TONES,
  type LineStyle,
  type NodeShape,
  type NodeTone
} from '../../domain/brain/brain-scene';
import { CATEGORY_PLURAL } from '../../domain/brain/brain-text';
import styles from './brain.module.scss';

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
  selected: 'Selecionado (anel)',
  danger: 'Com violação (exclamação)',
  warning: 'Desatualizado (relógio)',
  info: 'Fonte externa (hexágono)',
  neutral: 'Sem alerta'
};

const LINE_LABEL: Record<LineStyle, string> = {
  structure: 'Pasta (traço fino)',
  detected: 'Detectada no código (traço cheio)',
  declared: 'Declarada por uma pessoa (tracejado)',
  broken: 'Quebrada: o arquivo mudou ou sumiu (pontilhado)'
};

/**
 * A mesma marca de estado que o desenho pinta no nó, em SVG: a cor sozinha não diz o estado (WCAG 1.4.1), então cada um tem forma
 * própria. `currentColor` leva a cor do tom e a cor do sistema em tela de cores forçadas.
 */
export function ToneMark({ tone }: { tone: NodeTone }) {
  return (
    <svg
      viewBox="0 0 12 12"
      width="12"
      height="12"
      className={classes(styles.toneMark, TONE_CLASS[tone])}
      aria-hidden="true"
      focusable="false"
    >
      {tone === 'selected' ? (
        <>
          <circle cx="6" cy="6" r="2.4" fill="currentColor" />
          <circle cx="6" cy="6" r="5" fill="none" stroke="currentColor" strokeWidth="1.2" />
        </>
      ) : tone === 'danger' ? (
        <>
          <circle cx="6" cy="6" r="5.5" fill="currentColor" />
          <path d="M6 2.8v3.4" className={styles.markInk} strokeWidth="1.6" strokeLinecap="round" fill="none" />
          <circle cx="6" cy="8.7" r="0.5" className={styles.markInk} strokeWidth="1" fill="none" />
        </>
      ) : tone === 'warning' ? (
        <>
          <circle cx="6" cy="6" r="4.9" fill="none" stroke="currentColor" strokeWidth="1.5" />
          <path
            d="M6 3v3l2.2 1.4"
            stroke="currentColor"
            strokeWidth="1.4"
            strokeLinecap="round"
            strokeLinejoin="round"
            fill="none"
          />
        </>
      ) : tone === 'info' ? (
        <polygon points="3.2,1.2 8.8,1.2 11.4,6 8.8,10.8 3.2,10.8 0.6,6" fill="currentColor" />
      ) : (
        <circle cx="6" cy="6" r="3.6" fill="currentColor" />
      )}
    </svg>
  );
}

interface LegendProps {
  graph: BrainGraph;
  visible: ReadonlySet<string>;
  selectedId: string | null;
  /** As categorias que o filtro deixa ver; vazio quer dizer todas. */
  shown: ReadonlySet<BrainCategory>;
  onToggleCategory?: (category: BrainCategory) => void;
}

/** A legenda: o que cada forma, marca e traço do desenho quer dizer, com a contagem do que passa pelos filtros. Cada um tem rótulo em texto. */
export function Legend({ graph, visible, selectedId, shown, onToggleCategory }: LegendProps) {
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
                <ToneMark tone={tone} />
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
