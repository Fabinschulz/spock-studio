import { count } from '../../domain/knowledge-text';
import type { LocatedHit } from '../../domain/brain/brain-content';
import { CONTENT_HIT_LIMIT, type ContentSearchState } from '../../hooks/use-content-search';
import styles from './brain.module.scss';

interface HitsProps {
  state: ContentSearchState;
  hits: readonly LocatedHit[];
  /** Módulos que estão sendo abertos agora: o trecho espera o arquivo virar nó. */
  opening: ReadonlySet<string>;
  onChoose: (hit: LocatedHit) => void;
}

const PLACE_TEXT = {
  inMap: 'no mapa',
  closedModule: 'abre o módulo para ver',
  outsideCut: 'fora do recorte do módulo'
} as const;

/**
 * O que a busca por conteúdo achou: os melhores trechos de arquivo do índice, cada um com o lugar no mapa. O que já é nó se escolhe
 * e acende no desenho; o que está num módulo fechado abre o módulo. Só caminho, linha e título: o texto do arquivo não passa por aqui.
 */
export function BrainContentHits({ state, hits, opening, onChoose }: HitsProps) {
  if (state.status === 'idle') return null;
  const message =
    state.status === 'loading'
      ? 'Buscando no conteúdo dos arquivos…'
      : state.status === 'unavailable'
        ? 'A inteligência local não está ligada, então a busca no conteúdo não rodou. A busca por nome continua valendo.'
        : state.status === 'notIndexed'
          ? 'O projeto ainda não tem índice, então não há conteúdo para buscar.'
          : state.status === 'error'
            ? state.message
            : hits.length === 0
              ? 'Nenhum trecho de arquivo tem esse texto.'
              : hits.length >= CONTENT_HIT_LIMIT
                ? `Mostrando os ${CONTENT_HIT_LIMIT} melhores trechos de arquivo com esse texto; pode haver mais. Um texto mais específico mostra outros.`
                : `${count(hits.length, 'trecho de arquivo', 'trechos de arquivo')} com esse texto.`;
  const withheld = state.status === 'ready' && state.withheld > 0 ? state.withheld : 0;
  const languageNote = state.status === 'ready' ? state.languageNote : null;

  return (
    <section className={styles.contentHits} aria-label="Busca no conteúdo dos arquivos">
      <p className={state.status === 'error' ? styles.warning : styles.counter} role="status">
        {message}
        {withheld > 0
          ? ` ${count(withheld, 'trecho ficou', 'trechos ficaram')} de fora: o arquivo saiu das regras de conhecimento ou não existe mais.`
          : ''}
      </p>
      {languageNote ? (
        <p className={styles.counter} role="status">
          {languageNote}
        </p>
      ) : null}
      {hits.length > 0 ? (
        <ul className={styles.hitList}>
          {hits.map((hit) => {
            const waiting = hit.moduleId !== null && opening.has(hit.moduleId);
            const actionable = hit.place === 'inMap' || (hit.place === 'closedModule' && hit.moduleId !== null);
            return (
              <li key={`${hit.path}:${hit.startLine}`}>
                <button
                  type="button"
                  className={styles.hitButton}
                  disabled={!actionable || waiting}
                  onClick={() => onChoose(hit)}
                >
                  <span className={styles.hitPath}>{hit.path}</span>
                  <span className={styles.hitMeta}>
                    {hit.heading ? `${hit.heading} · ` : ''}linha {hit.startLine}
                  </span>
                  <span className={styles.hitTags}>
                    <span>{waiting ? 'abrindo o módulo…' : PLACE_TEXT[hit.place]}</span>
                    {hit.stale ? <span>mudou depois de indexado</span> : null}
                  </span>
                </button>
              </li>
            );
          })}
        </ul>
      ) : null}
    </section>
  );
}
