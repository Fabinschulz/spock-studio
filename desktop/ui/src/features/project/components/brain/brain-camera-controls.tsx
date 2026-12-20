import type { BrainRenderer } from './render/brain-renderer';
import styles from './brain.module.scss';

type Direction = 'left' | 'right' | 'up' | 'down';

/** O vetor de cada direção (lados, cima e baixo). O eixo vertical segue a tela: cima é -1 no giro e +1 no deslocamento. */
const STEP: Record<Direction, readonly [number, number]> = {
  left: [-1, 0],
  right: [1, 0],
  up: [0, 1],
  down: [0, -1]
};

const ROTATION: Record<Direction, number> = { right: 0, down: 90, left: 180, up: 270 };

const NAME: Record<Direction, string> = {
  left: 'para a esquerda',
  right: 'para a direita',
  up: 'para cima',
  down: 'para baixo'
};

function Arrow({ direction }: { direction: Direction }) {
  return (
    <svg
      viewBox="0 0 16 16"
      width="14"
      height="14"
      fill="none"
      stroke="currentColor"
      strokeWidth="1.6"
      strokeLinecap="round"
      strokeLinejoin="round"
      aria-hidden="true"
      focusable="false"
      style={{ transform: `rotate(${ROTATION[direction]}deg)` }}
    >
      <path d="M3 8h10M9 4l4 4-4 4" />
    </svg>
  );
}

interface ControlsProps {
  renderer: BrainRenderer | null;
  rotating: boolean;
  onToggleRotation: () => void;
  labels: boolean;
  onToggleLabels: () => void;
}

/**
 * Os controles do mapa: giro automático, rótulos e a câmera. Girar e deslocar têm botão de clique único, a alternativa a arrastar
 * (WCAG 2.5.7), e todos são botões comuns: alcançam-se com Tab e acionam-se com Enter ou Espaço.
 */
export function BrainCameraControls({ renderer, rotating, onToggleRotation, labels, onToggleLabels }: ControlsProps) {
  const off = !renderer;
  return (
    <div className={styles.controls}>
      <button
        type="button"
        className={styles.rotation}
        aria-pressed={rotating}
        disabled={off}
        onClick={onToggleRotation}
      >
        {rotating ? 'Pausar rotação' : 'Retomar rotação'}
      </button>
      <button
        type="button"
        className={styles.rotation}
        aria-pressed={labels}
        title="Os rótulos de módulos e arquivos; o item escolhido e o que está sob o cursor sempre têm rótulo"
        disabled={off}
        onClick={onToggleLabels}
      >
        {labels ? 'Esconder rótulos' : 'Mostrar rótulos'}
      </button>
      <div className={styles.zoom} role="group" aria-label="Câmera do mapa">
        <button type="button" aria-label="Aproximar" disabled={off} onClick={() => renderer?.zoom(0.7)}>
          +
        </button>
        <button type="button" aria-label="Afastar" disabled={off} onClick={() => renderer?.zoom(1.4)}>
          −
        </button>
        <button
          type="button"
          aria-label="Restaurar a visão"
          title="Ajustar à tela e restaurar a visão"
          disabled={off}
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
            focusable="false"
          >
            <circle cx="8" cy="8" r="2.4" />
            <path d="M8 1.5v3M8 11.5v3M1.5 8h3M11.5 8h3" />
          </svg>
        </button>
      </div>
      <div className={styles.zoom} role="group" aria-label="Girar o mapa">
        {(Object.keys(STEP) as Direction[]).map((direction) => (
          <button
            key={direction}
            type="button"
            aria-label={`Girar ${NAME[direction]}`}
            disabled={off}
            onClick={() => renderer?.turn(STEP[direction][0], -STEP[direction][1])}
          >
            <Arrow direction={direction} />
          </button>
        ))}
      </div>
      <div className={styles.zoom} role="group" aria-label="Deslocar o mapa">
        {(Object.keys(STEP) as Direction[]).map((direction) => (
          <button
            key={direction}
            type="button"
            aria-label={`Deslocar ${NAME[direction]}`}
            disabled={off}
            onClick={() => renderer?.pan(STEP[direction][0], STEP[direction][1])}
          >
            <Arrow direction={direction} />
          </button>
        ))}
      </div>
    </div>
  );
}
