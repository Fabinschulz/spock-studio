import type { EngineClient } from '@/shared/api';
import { FilterChip, FilterChipRow, PageSection, SearchField } from '@/shared/components';
import type { KnowledgeSearchHit } from '@/shared/schema';
import { Button } from '@mariliz/ui-kit';
import { useState } from 'react';

import {
  filterByFindArea,
  FIND_AREA_KINDS,
  findAreaCounts,
  findAreaLabel,
  findAreaOpensIn,
  findHitTitle
} from '../../domain/find-areas';
import type { KnowledgeAreaId } from '../../domain/knowledge-areas';
import { count } from '../../domain/knowledge-text';
import { CONTENT_HIT_LIMIT, CONTENT_MIN_LENGTH, useContentSearch } from '../../hooks/use-content-search';
import styles from './knowledge-find-panel.module.scss';

interface KnowledgeFindPanelProps {
  client: EngineClient;
  projectId: string;
  onOpenArea: (area: KnowledgeAreaId) => void;
}

/**
 * A busca no índice por todas as áreas de uma vez: arquivos, decisões, conhecimento aprovado e o resto. É a mesma busca do mapa e da IDE,
 * com a mesma conferência de cada trecho contra as regras de agora; cada resultado diz de que área veio e, quando há tela dela, leva até lá.
 * Só caminho, título e linha: o texto do trecho não sai do motor.
 */
export function KnowledgeFindPanel({ client, projectId, onOpenArea }: KnowledgeFindPanelProps) {
  const [query, setQuery] = useState('');
  const [area, setArea] = useState<string | null>(null);
  const search = useContentSearch(client, projectId, query, true, projectId, FIND_AREA_KINDS);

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
          hits={search.hits}
          withheld={search.withheld}
          languageNote={search.languageNote}
          area={area}
          onArea={setArea}
          onOpenArea={onOpenArea}
        />
      ) : null}
    </PageSection>
  );
}

function FindResults({
  hits,
  withheld,
  languageNote,
  area,
  onArea,
  onOpenArea
}: {
  hits: readonly KnowledgeSearchHit[];
  withheld: number;
  languageNote: string | null;
  area: string | null;
  onArea: (kind: string | null) => void;
  onOpenArea: (area: KnowledgeAreaId) => void;
}) {
  const areas = findAreaCounts(hits);
  const shown = filterByFindArea(hits, area);

  return (
    <>
      <p className={styles.note} role="status">
        {hits.length === 0
          ? 'Nada no índice tem esse texto.'
          : hits.length >= CONTENT_HIT_LIMIT
            ? `Mostrando os ${CONTENT_HIT_LIMIT} melhores trechos de todas as áreas; pode haver mais. Um texto mais específico mostra outros.`
            : `${count(hits.length, 'trecho', 'trechos')} com esse texto.`}
        {withheld > 0
          ? ` ${count(withheld, 'trecho ficou', 'trechos ficaram')} de fora: a fonte saiu das regras de conhecimento ou não existe mais.`
          : ''}
      </p>
      {languageNote ? <p className={styles.note}>{languageNote}</p> : null}
      {areas.length > 1 ? (
        <FilterChipRow aria-label="Filtrar resultados por área">
          {areas.map((item) => (
            <FilterChip
              key={item.kind}
              label={item.label}
              count={item.count}
              selected={area === item.kind}
              onClick={() => onArea(area === item.kind ? null : item.kind)}
            />
          ))}
        </FilterChipRow>
      ) : null}
      {shown.length > 0 ? (
        <ul className={styles.hits} aria-label="Resultados da busca">
          {shown.map((hit) => (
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
