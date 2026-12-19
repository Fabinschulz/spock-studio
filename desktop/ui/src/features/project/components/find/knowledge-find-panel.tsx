import type { EngineClient } from '@/shared/api';
import { FilterChip, FilterChipRow, PageSection, SearchField } from '@/shared/components';
import type { KnowledgeSearchHit } from '@/shared/schema';
import { Button } from '@mariliz/ui-kit';
import { useMemo, useState } from 'react';

import {
  FIND_AREA_KINDS,
  findAreaCounts,
  findAreaLabel,
  findAreaOpensIn,
  findCountsNote,
  findCountText,
  findHitTitle,
  findResultsNote
} from '../../domain/find-areas';
import type { KnowledgeAreaId } from '../../domain/knowledge-areas';
import { count } from '../../domain/knowledge-text';
import {
  CONTENT_HIT_LIMIT,
  CONTENT_MIN_LENGTH,
  useContentSearch,
  type ContentSearchState
} from '../../hooks/use-content-search';
import styles from './knowledge-find-panel.module.scss';

interface KnowledgeFindPanelProps {
  client: EngineClient;
  projectId: string;
  onOpenArea: (area: KnowledgeAreaId) => void;
}

type ReadySearch = Extract<ContentSearchState, { status: 'ready' }>;

/**
 * A busca no índice por todas as áreas de uma vez: arquivos, decisões, conhecimento aprovado e o resto. É a mesma busca do mapa e da IDE,
 * com a mesma conferência de cada trecho contra as regras de agora; cada resultado diz de que área veio e, quando há tela dela, leva até lá.
 * Os números dos chips vêm do índice. Escolher uma área refaz a busca só nela, antes do corte dos melhores: ela recebe os melhores dela, não o que
 * sobrou do topo das outras. Só caminho, título e linha: o texto do trecho não sai do motor.
 */
export function KnowledgeFindPanel({ client, projectId, onOpenArea }: KnowledgeFindPanelProps) {
  const [query, setQuery] = useState('');
  const [area, setArea] = useState<string | null>(null);
  const chosenAreas = useMemo(() => (area === null ? FIND_AREA_KINDS : [area]), [area]);
  const search = useContentSearch(client, projectId, query, true, projectId, FIND_AREA_KINDS);
  const inArea = useContentSearch(client, projectId, query, area !== null, projectId, chosenAreas);

  return (
    <PageSection
      title="Buscar no conhecimento"
      description="Procura nos arquivos, nas decisões, no conhecimento aprovado e nas outras fontes que o Spock indexou."
    >
      <SearchField
        id="knowledge-find"
        density="compact"
        label="Buscar no conhecimento do projeto"
        placeholder="Um assunto, um nome de função, uma regra"
        value={query}
        onChange={(event) => {
          setQuery(event.target.value);
          setArea(null);
        }}
      />
      {search.status === 'idle' ? (
        <p className={styles.note}>Digite pelo menos {CONTENT_MIN_LENGTH} letras para buscar.</p>
      ) : null}
      {search.status === 'loading' ? (
        <p className={styles.note} role="status">
          Buscando no conhecimento…
        </p>
      ) : null}
      {search.status === 'unavailable' ? (
        <p className={styles.note} role="status">
          A inteligência local não está ligada, então a busca não rodou.
        </p>
      ) : null}
      {search.status === 'notIndexed' ? (
        <p className={styles.note} role="status">
          O projeto ainda não tem índice, então não há o que buscar. Atualize o índice em Arquivos e índice.
        </p>
      ) : null}
      {search.status === 'error' ? (
        <p className={styles.note} role="alert">
          {search.message}
        </p>
      ) : null}
      {search.status === 'ready' ? (
        <FindResults
          overview={search}
          inArea={area === null ? null : inArea}
          area={area}
          onArea={setArea}
          onOpenArea={onOpenArea}
        />
      ) : null}
    </PageSection>
  );
}

function FindResults({
  overview,
  inArea,
  area,
  onArea,
  onOpenArea
}: {
  /** A busca em todas as áreas: de onde vêm os números dos chips. */
  overview: ReadySearch;
  /** A busca só na área escolhida; nula na visão de todas. */
  inArea: ContentSearchState | null;
  area: string | null;
  onArea: (kind: string | null) => void;
  onOpenArea: (area: KnowledgeAreaId) => void;
}) {
  const areas = findAreaCounts(overview.counts ?? undefined);
  const shown = inArea ?? overview;

  return (
    <>
      {areas.length > 0 ? (
        <>
          <FilterChipRow aria-label="Filtrar resultados por área">
            {areas.map((item) =>
              item.atLeast ? (
                <FilterChip
                  key={item.kind}
                  label={`${item.label} ${findCountText(item)}`}
                  selected={area === item.kind}
                  onClick={() => onArea(area === item.kind ? null : item.kind)}
                />
              ) : (
                <FilterChip
                  key={item.kind}
                  label={item.label}
                  count={item.count}
                  selected={area === item.kind}
                  onClick={() => onArea(area === item.kind ? null : item.kind)}
                />
              )
            )}
          </FilterChipRow>
          {overview.counts ? <p className={styles.note}>{findCountsNote(overview.counts.window)}</p> : null}
        </>
      ) : null}
      {overview.languageNote ? <p className={styles.note}>{overview.languageNote}</p> : null}
      <AreaHits
        search={shown}
        area={area}
        areaCount={areas.length}
        hasHistory={areas.some((item) => item.kind === 'activity')}
        onOpenArea={onOpenArea}
      />
    </>
  );
}

function AreaHits({
  search,
  area,
  areaCount,
  hasHistory,
  onOpenArea
}: {
  search: ContentSearchState;
  area: string | null;
  areaCount: number;
  hasHistory: boolean;
  onOpenArea: (area: KnowledgeAreaId) => void;
}) {
  if (search.status === 'loading' || search.status === 'idle')
    return (
      <p className={styles.note} role="status">
        Buscando nesta área…
      </p>
    );
  if (search.status === 'error')
    return (
      <p className={styles.note} role="alert">
        {search.message}
      </p>
    );
  if (search.status !== 'ready')
    return (
      <p className={styles.note} role="status">
        A busca nesta área não rodou: o índice não está disponível agora.
      </p>
    );

  return (
    <>
      <p className={styles.note} role="status">
        {findResultsNote({ shown: search.hits.length, limit: CONTENT_HIT_LIMIT, area, areas: areaCount, hasHistory })}
        {search.withheld > 0
          ? ` ${count(search.withheld, 'trecho ficou', 'trechos ficaram')} de fora: a fonte saiu das regras de conhecimento ou não existe mais.`
          : ''}
      </p>
      {search.hits.length > 0 ? (
        <ul className={styles.hits} aria-label="Resultados da busca">
          {search.hits.map((hit: KnowledgeSearchHit) => (
            <HitRow key={`${hit.path}:${hit.startLine}`} hit={hit} onOpenArea={onOpenArea} />
          ))}
        </ul>
      ) : null}
    </>
  );
}

function HitRow({ hit, onOpenArea }: { hit: KnowledgeSearchHit; onOpenArea: (area: KnowledgeAreaId) => void }) {
  const opensIn = findAreaOpensIn(hit.kind);
  const isFile = hit.kind === 'file';
  return (
    <li className={styles.hit}>
      <div className={styles.hitText}>
        <span className={isFile ? `${styles.hitTitle} ${styles.mono}` : styles.hitTitle}>{findHitTitle(hit)}</span>
        <span className={styles.hitMeta}>
          <span>{findAreaLabel(hit.kind)}</span>
          {isFile ? (
            <span>
              {hit.heading ? `${hit.heading} · ` : ''}linha {hit.startLine}
            </span>
          ) : null}
          {hit.stale ? <span>mudou depois de indexado</span> : null}
        </span>
      </div>
      {opensIn ? (
        <Button type="button" variant="text" onClick={() => onOpenArea(opensIn)}>
          Abrir em {findAreaLabel(hit.kind)}
        </Button>
      ) : null}
    </li>
  );
}
