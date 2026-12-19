import { StatusChip } from '@/shared/components';
import type { LiveFrame } from '@/shared/schema';
import { formatEngineDate } from '@/shared/utils';
import { Button } from '@mariliz/ui-kit';
import { useEffect, useRef, useState, type KeyboardEvent, type ReactNode } from 'react';

import { STEP_KIND_LABELS } from '../../domain/plan-draft';
import styles from '../common/browser-stage.module.scss';
import commonStyles from '../common/common.module.scss';

interface LiveBrowserProps {
  /** Do mais antigo ao mais novo. */
  frames: readonly LiveFrame[];
  /** A pessoa pediu para acompanhar a página nesta execução. */
  requested: boolean;
  running: boolean;
  paused: boolean;
  /** Pausar, retomar e parar: o que age na execução fica na mesma barra do navegador. */
  controls?: ReactNode;
}

function canFullscreen(): boolean {
  return typeof document !== 'undefined' && document.fullscreenEnabled === true;
}

/**
 * A página que o Spock está testando, como o navegador a mostra depois de cada passo. É o centro da execução: ocupa a largura toda da
 * área, a barra traz só o que importa (endereço, estado, quadros, expandir, tela cheia) e o resto da execução fica abaixo.
 *
 * O quadro vem da memória do motor, com os campos de texto cobertos por uma tarja lisa (proteção de segredo). Nada mais cobre ou
 * desfoca a imagem, e ela não é redimensionada além de caber na área, sempre com a proporção da janela do navegador.
 * Não entra no relatório nem nas evidências.
 */
export function LiveBrowser({ frames, requested, running, paused, controls }: LiveBrowserProps) {
  const stageRef = useRef<HTMLElement>(null);
  // Qual quadro a pessoa escolheu; nulo é acompanhar o mais novo. Pela chave (seq), e não pela posição: a lista só anda para a frente.
  const [chosenSeq, setChosenSeq] = useState<number | null>(null);
  const [expanded, setExpanded] = useState(false);
  const [fullscreen, setFullscreen] = useState(false);
  // O WebView2 do app recusa a API de tela cheia do navegador; então o palco passa a cobrir a janela do app, o que funciona em qualquer lugar.
  const [windowFill, setWindowFill] = useState(false);
  const [natural, setNatural] = useState<{ width: number; height: number } | null>(null);

  useEffect(() => {
    const onChange = () => setFullscreen(document.fullscreenElement === stageRef.current && stageRef.current !== null);
    document.addEventListener('fullscreenchange', onChange);
    return () => document.removeEventListener('fullscreenchange', onChange);
  }, []);

  useEffect(() => {
    if (!windowFill) return undefined;
    const onKey = (event: globalThis.KeyboardEvent) => {
      if (event.key === 'Escape') setWindowFill(false);
    };
    document.addEventListener('keydown', onKey);
    return () => document.removeEventListener('keydown', onKey);
  }, [windowFill]);

  if (frames.length === 0 && !(requested && running)) return null;

  const last = frames.length - 1;
  const found = chosenSeq === null ? -1 : frames.findIndex((item) => item.seq === chosenSeq);
  // Um quadro escolhido que já saiu do que a tela guarda volta a acompanhar o mais novo.
  const index = found >= 0 ? found : last;
  const frame = frames[index] ?? null;
  const following = index === last;
  // `aria-disabled` e não `disabled`: o botão que chega ao fim da lista não pode tirar o foco de quem o estava usando pelo teclado.
  const atStart = frames.length === 0 || index === 0;
  const atEnd = frames.length === 0 || following;

  const go = (target: number) => {
    const next = Math.max(0, Math.min(last, target));
    setChosenSeq(next >= last ? null : (frames[next]?.seq ?? null));
  };

  const onKeyDown = (event: KeyboardEvent<HTMLElement>) => {
    if (frames.length === 0) return;
    const moves: Record<string, number> = {
      ArrowLeft: index - 1,
      ArrowRight: index + 1,
      Home: 0,
      End: last
    };
    const target = moves[event.key];
    if (target === undefined) return;
    event.preventDefault();
    go(target);
  };

  const toggleFullscreen = () => {
    const stage = stageRef.current;
    if (!stage) return;
    if (windowFill) {
      setWindowFill(false);
      return;
    }
    if (document.fullscreenElement === stage) {
      document.exitFullscreen().catch(() => undefined);
      return;
    }
    // Sem a API, ou recusada pelo sistema: cobre a janela do app. Esc e o mesmo botão saem.
    const request = canFullscreen() ? stage.requestFullscreen() : Promise.reject(new Error('sem tela cheia'));
    request.catch(() => setWindowFill(true));
  };

  const stateChip =
    running && paused ? (
      <StatusChip tone="warning">Pausada</StatusChip>
    ) : running ? (
      <StatusChip tone="success">Ao vivo</StatusChip>
    ) : (
      <StatusChip tone="neutral">Último quadro</StatusChip>
    );

  const sizeLabel = natural ? `${natural.width}×${natural.height}` : null;
  const caption = frame
    ? `Cenário ${frame.scenarioId} · passo ${frame.stepIndex + 1} (${STEP_KIND_LABELS[frame.stepKind] ?? frame.stepKind}) · ${formatEngineDate(frame.at)}`
    : null;

  return (
    <section
      ref={stageRef}
      className={`${styles.stage} ${expanded ? styles.stageExpanded : ''} ${fullscreen || windowFill ? styles.stageFullscreen : ''} ${windowFill ? styles.stageWindowFill : ''}`}
      aria-label="Navegador ao vivo"
    >
      <div
        className={styles.stageBar}
        role="toolbar"
        aria-label="Controles do navegador. Com o foco aqui, as setas voltam e avançam os quadros; Home e End vão ao primeiro e ao último."
        onKeyDown={onKeyDown}
      >
        {stateChip}
        <span className={styles.stageUrl} title={frame?.url ?? undefined}>
          {frame?.url ?? 'Aguardando a página…'}
        </span>
        {sizeLabel ? (
          <span className={styles.stageMeta} title="Tamanho da janela do navegador, em pixels">
            {sizeLabel}
          </span>
        ) : null}
        {controls}
        <span className={commonStyles.stageSpacer} />
        <Button
          type="button"
          variant="text"
          size="small"
          aria-disabled={atStart}
          className={atStart ? styles.inertButton : undefined}
          onClick={() => (atStart ? undefined : go(index - 1))}
        >
          Quadro anterior
        </Button>
        <span className={styles.stageMeta}>{frames.length > 0 ? `${index + 1} de ${frames.length}` : '-'}</span>
        <Button
          type="button"
          variant="text"
          size="small"
          aria-disabled={atEnd}
          className={atEnd ? styles.inertButton : undefined}
          onClick={() => (atEnd ? undefined : go(index + 1))}
        >
          Próximo quadro
        </Button>
        <Button
          type="button"
          variant="text"
          size="small"
          aria-disabled={atEnd}
          className={atEnd ? styles.inertButton : undefined}
          onClick={() => (atEnd ? undefined : go(last))}
        >
          {running ? 'Voltar ao vivo' : 'Ir ao último quadro'}
        </Button>
        <Button
          type="button"
          variant="outlined"
          size="small"
          aria-pressed={expanded}
          onClick={() => setExpanded((value) => !value)}
        >
          {expanded ? 'Recolher' : 'Expandir'}
        </Button>
        <Button
          type="button"
          variant="outlined"
          size="small"
          title={windowFill ? 'Esc também sai da tela cheia' : undefined}
          onClick={toggleFullscreen}
        >
          {fullscreen || windowFill ? 'Sair da tela cheia' : 'Tela cheia'}
        </Button>
      </div>

      {frame ? (
        <figure className={styles.frameFigure}>
          <img
            className={styles.frame}
            src={`data:${frame.mime};base64,${frame.data}`}
            alt={`A página depois do passo ${frame.stepIndex + 1} do cenário ${frame.scenarioId}`}
            onLoad={(event) =>
              setNatural({ width: event.currentTarget.naturalWidth, height: event.currentTarget.naturalHeight })
            }
          />
          <figcaption className={styles.stageCaption}>
            {caption}
            {following ? '' : ' · quadro anterior'}
          </figcaption>
        </figure>
      ) : (
        <p className={styles.stageEmpty}>Aguardando o primeiro quadro da página…</p>
      )}

      {/* O leitor de tela ouve o passo em que a execução está e a pausa, sem ler a imagem a cada quadro. */}
      <p className="visually-hidden" role="status" aria-live="polite">
        {paused && running ? 'Execução pausada.' : following && caption ? caption : ''}
      </p>
      <p className={styles.stageNote}>
        Os campos de texto saem cobertos e os quadros ficam só na memória do Spock: nada disso é gravado nem entra no
        relatório.
      </p>
    </section>
  );
}
