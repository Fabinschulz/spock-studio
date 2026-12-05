import { FilterChip, FilterChipRow } from '@/shared/components';
import { useMediaQuery } from '@/shared/hooks';
import type { KnowledgeMap, ProjectKnowledge } from '@/shared/schema';
import { useEffect, useMemo, useState } from 'react';

import { buildBrainGraph, type MapOverview } from '../../domain/brain/brain-adapter';
import { applyFilters, NO_FILTERS, isFiltering, type BrainFilters } from '../../domain/brain/brain-filters';
import { indexGraph } from '../../domain/brain/brain-graph';
import { brainIndicators, brainSummary } from '../../domain/brain/brain-indicators';
import { overCeiling } from '../../domain/brain/brain-scene';
import { searchBrain } from '../../domain/brain/brain-search';
import type { KnowledgeAreaId } from '../../domain/knowledge-areas';
import type { BrainSourcesState } from '../../hooks/use-brain-sources';
import { canvasSupported } from '../../render/canvas-support';
import type { BrainContext } from '../../service/brain-api';
import styles from './brain.module.scss';
import { BrainCanvas } from './brain-canvas';
import { BrainIndicatorsView } from './brain-indicators-view';
import { BrainOutline } from './brain-outline';
import { BrainPanel } from './brain-panel';
import { BrainToolbar } from './brain-toolbar';

interface WorkspaceProps {
  projectName: string;
  knowledge: ProjectKnowledge;
  map: KnowledgeMap;
  overview: MapOverview;
  /** Nulo enquanto as leituras do registro, da biblioteca e das decisões não terminaram. */
  context: BrainContext | null;
  sources: Pick<BrainSourcesState, 'modules' | 'opening' | 'openError' | 'trimmed' | 'open' | 'close' | 'trim'>;
  onOpenArea: (area: KnowledgeAreaId) => void;
}

const MODULE_PREFIX = 'module:';
const REDUCED_MOTION = '(prefers-reduced-motion: reduce)';

const notes = (context: BrainContext | null): string[] => {
  if (context === null) return ['Lendo o conhecimento aprovado, a biblioteca e as decisões…'];
  return [
    context.registry === null ? 'Não foi possível ler o conhecimento aprovado: ele não aparece no mapa.' : null,
    context.shared === null ? 'Não foi possível ler a biblioteca compartilhada: ela não aparece no mapa.' : null,
    context.decisions === null ? 'Não foi possível ler as decisões registradas: elas não aparecem no mapa.' : null
  ].filter((note): note is string => note !== null);
};

/**
 * A exploração do Brain: indicadores, busca e filtros, o mapa desenhado ou a lista de domínios, módulos e arquivos, e o painel do
 * que foi escolhido. Tudo sai de um só `BrainGraph`, e cada ação do desenho existe também na lista. Quem prefere menos movimento
 * ou não tem canvas abre na lista.
 */
export function BrainWorkspace({
  projectName,
  knowledge,
  map,
  overview,
  context,
  sources,
  onOpenArea
}: WorkspaceProps) {
  const [query, setQuery] = useState('');
  const [filters, setFilters] = useState<BrainFilters>(NO_FILTERS);
  const [selectedId, setSelectedId] = useState<string | null>(null);
  const reducedMotion = useMediaQuery(REDUCED_MOTION);
  const canDraw = useMemo(() => canvasSupported(), []);
  const [mode, setMode] = useState<'map' | 'list'>(() => (canDraw && !reducedMotion ? 'map' : 'list'));
  const [drawNote, setDrawNote] = useState<string | null>(null);

  const graph = useMemo(
    () =>
      buildBrainGraph({
        projectName,
        knowledge,
        overview,
        modules: sources.modules,
        registry: context?.registry ?? [],
        shared: context?.shared ?? [],
        decisions: context?.decisions ?? []
      }),
    [projectName, knowledge, overview, sources.modules, context]
  );
  const index = useMemo(() => indexGraph(graph), [graph]);
  const indicators = useMemo(
    () => brainIndicators({ knowledge, map, registry: context?.registry ?? [], graph }),
    [knowledge, map, context, graph]
  );

  const hits = useMemo(
    () => (query.trim() === '' ? null : new Set(searchBrain(graph, query).map((node) => node.id))),
    [graph, query]
  );
  const selected = selectedId === null ? null : (index.byId.get(selectedId) ?? null);
  const view = useMemo(
    () => applyFilters(index, filters, selected?.id ?? null, hits),
    [index, filters, selected, hits]
  );
  const { trim } = sources;
  const tooBig = overCeiling(graph.nodes.length, graph.edges.length);
  useEffect(() => {
    if (tooBig) trim();
  }, [tooBig, trim]);

  const modules = graph.nodes
    .filter((node) => node.category === 'module')
    .map((node) => ({ id: node.id.slice(MODULE_PREFIX.length), label: node.label }));

  return (
    <div className={styles.explorer}>
      <BrainIndicatorsView indicators={indicators} />
      {notes(context).map((note) => (
        <p key={note} className={styles.warning} role="status">
          {note}
        </p>
      ))}
      {sources.trimmed ? (
        <p className={styles.warning} role="status">
          A cena passou do limite de itens, então recolhi {sources.trimmed}. Recolha módulos para ver outros.
        </p>
      ) : null}
      {drawNote ? (
        <p className={styles.warning} role="status">
          {drawNote} A lista mostra o mesmo mapa.
        </p>
      ) : null}
      {sources.openError ? (
        <p className={styles.warning} role="alert">
          {sources.openError}
        </p>
      ) : null}
      <BrainToolbar
        query={query}
        onQuery={setQuery}
        filters={filters}
        onFilters={setFilters}
        modules={modules}
        hasSelection={selected !== null}
        matching={view.matching.size}
        total={view.total}
      />
      <FilterChipRow aria-label="Como ver o mapa">
        {canDraw ? <FilterChip label="Mapa" selected={mode === 'map'} onClick={() => setMode('map')} /> : null}
        <FilterChip label="Lista" selected={mode === 'list'} onClick={() => setMode('list')} />
      </FilterChipRow>
      {mode === 'map' ? (
        <BrainCanvas
          index={index}
          visible={view.visible}
          selectedId={selected?.id ?? null}
          onSelect={setSelectedId}
          reducedMotion={reducedMotion}
          summary={brainSummary(graph, indicators.relations?.total ?? null)}
          onFailure={(reason) => {
            setDrawNote(reason);
            setMode('list');
          }}
        >
          {selected ? (
            <div className={styles.drawer}>
              <button
                type="button"
                className={styles.drawerClose}
                aria-label="Fechar o painel"
                onClick={() => setSelectedId(null)}
              >
                ×
              </button>
              <BrainPanel
                index={index}
                node={selected}
                onSelect={setSelectedId}
                onOpenArea={onOpenArea}
                modules={{ open: (id) => void sources.open(id), close: sources.close, opening: sources.opening }}
              />
            </div>
          ) : null}
        </BrainCanvas>
      ) : (
        <div className={styles.layout}>
          <div className={styles.outline}>
            <BrainOutline
              index={index}
              visible={view.visible}
              selectedId={selected?.id ?? null}
              narrowed={isFiltering(filters) || hits !== null}
              opening={new Set([...sources.opening].map((id) => `${MODULE_PREFIX}${id}`))}
              select={setSelectedId}
              open={(id) => void sources.open(id)}
              close={sources.close}
            />
          </div>
          {selected ? (
            <BrainPanel
              index={index}
              node={selected}
              onSelect={setSelectedId}
              onOpenArea={onOpenArea}
              modules={{ open: (id) => void sources.open(id), close: sources.close, opening: sources.opening }}
            />
          ) : (
            <p className={styles.counter}>Escolha um item para ver o que o Spock sabe dele.</p>
          )}
        </div>
      )}
    </div>
  );
}
