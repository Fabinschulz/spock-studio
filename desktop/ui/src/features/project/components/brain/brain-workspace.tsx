import { FilterChip, FilterChipRow } from '@/shared/components';
import { useMediaQuery } from '@/shared/hooks';
import type { KnowledgeMap, ProjectKnowledge } from '@/shared/schema';
import { useCallback, useEffect, useMemo, useState, type ReactNode } from 'react';

import { buildBrainGraph, type MapOverview } from '../../domain/brain/brain-adapter';
import { applyFilters, NO_FILTERS, isFiltering, type BrainFilters } from '../../domain/brain/brain-filters';
import { indexGraph } from '../../domain/brain/brain-graph';
import { brainIndicators, brainSummary } from '../../domain/brain/brain-indicators';
import { moduleToOpen, overCeiling, toggleCategory } from '../../domain/brain/brain-scene';
import { searchBrain } from '../../domain/brain/brain-search';
import { brainRows } from '../../domain/brain/brain-table';
import { BRAIN_CATEGORIES, type BrainCategory } from '../../domain/brain/brain-model';
import type { KnowledgeAreaId } from '../../domain/knowledge-areas';
import type { BrainSourcesState } from '../../hooks/use-brain-sources';
import { canvasSupported } from '../../render/canvas-support';
import type { BrainContext } from '../../service/brain-api';
import styles from './brain.module.scss';
import { BrainCanvas } from './brain-canvas';
import { BrainIndicatorsView } from './brain-indicators-view';
import { BrainOutline } from './brain-outline';
import { BrainPanel } from './brain-panel';
import { BrainTable } from './brain-table';
import { BRAIN_SEARCH_ID, BrainToolbar } from './brain-toolbar';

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

type ViewKind = 'map' | 'list' | 'table';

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

const editable = (target: EventTarget | null) =>
  target instanceof HTMLElement && (target.isContentEditable || /^(input|textarea|select)$/i.test(target.tagName));

/**
 * A exploração do Brain: indicadores, busca e filtros, o mapa desenhado, a lista ou a tabela, e o painel do que foi escolhido.
 * Tudo sai de um só `BrainGraph`, e cada ação do desenho existe também na lista e na tabela. Busca, filtros e item escolhido são
 * daqui, não de uma visão: trocar de visão não perde nenhum. Quem prefere menos movimento ou não tem canvas abre na lista.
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
  const [inspectorOpen, setInspectorOpen] = useState(true);
  const [focusTarget, setFocusTarget] = useState<{ id: string; seq: number } | null>(null);
  const reducedMotion = useMediaQuery(REDUCED_MOTION);
  const canDraw = useMemo(() => canvasSupported(), []);
  const [view, setView] = useState<ViewKind>(() => (canDraw && !reducedMotion ? 'map' : 'list'));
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
  const result = useMemo(
    () => applyFilters(index, filters, selected?.id ?? null, hits),
    [index, filters, selected, hits]
  );
  const rows = useMemo(() => (view === 'table' ? brainRows(index, result.matching) : []), [view, index, result]);
  const { trim } = sources;
  const tooBig = overCeiling(graph.nodes.length, graph.edges.length);
  useEffect(() => {
    if (tooBig) trim();
  }, [tooBig, trim]);

  const select = useCallback((id: string | null) => {
    setSelectedId(id);
    if (id !== null) setInspectorOpen(true);
  }, []);

  const viewInMap = useCallback(
    (id: string) => {
      select(id);
      setView('map');
      setFocusTarget((previous) => ({ id, seq: (previous?.seq ?? 0) + 1 }));
    },
    [select]
  );

  // `/` leva à busca e Esc limpa a escolha, como em qualquer lista de ferramenta; nunca com o foco num campo de texto, e o Esc que
  // o desenho já tratou (restaurar a câmera) não conta duas vezes.
  useEffect(() => {
    const onKey = (event: KeyboardEvent) => {
      if (event.defaultPrevented || event.metaKey || event.ctrlKey || event.altKey) return;
      if (event.key === '/' && !editable(event.target)) {
        const field = document.getElementById(BRAIN_SEARCH_ID);
        if (field) {
          event.preventDefault();
          field.focus();
        }
      } else if (event.key === 'Escape' && !editable(event.target)) {
        setSelectedId(null);
      }
    };
    document.addEventListener('keydown', onKey);
    return () => document.removeEventListener('keydown', onKey);
  }, []);

  const modules = graph.nodes
    .filter((node) => node.category === 'module')
    .map((node) => ({ id: node.id.slice(MODULE_PREFIX.length), label: node.label }));
  const available = useMemo(
    () =>
      BRAIN_CATEGORIES.filter((category) => category !== 'project' && graph.nodes.some((n) => n.category === category)),
    [graph]
  );

  const moduleActions = { open: (id: string) => void sources.open(id), close: sources.close, opening: sources.opening };
  // Duplo clique num módulo fechado abre os arquivos dele, o mesmo que o botão do painel.
  const activate = (id: string) => {
    const moduleId = moduleToOpen(index, id);
    if (moduleId !== null && !sources.opening.has(moduleId)) moduleActions.open(moduleId);
  };
  const panel = selected ? (
    <BrainPanel
      index={index}
      node={selected}
      onSelect={select}
      onOpenArea={onOpenArea}
      modules={moduleActions}
      onViewInMap={canDraw ? () => viewInMap(selected.id) : undefined}
      neighborhood={{
        isolated: filters.maxDepth === 1,
        toggle: () => setFilters({ ...filters, maxDepth: filters.maxDepth === 1 ? null : 1 })
      }}
    />
  ) : null;

  const dock = (main: ReactNode) => (
    <div className={styles.dock} data-view={view} data-inspector={selected && inspectorOpen ? 'open' : 'closed'}>
      <div className={styles.dockMain}>{main}</div>
      {selected && inspectorOpen ? (
        <aside className={styles.inspector} aria-label="Painel do item escolhido">
          <div className={styles.inspectorBar}>
            <button
              type="button"
              aria-label="Recolher o painel"
              title="Recolher o painel"
              onClick={() => setInspectorOpen(false)}
            >
              ›
            </button>
            <button
              type="button"
              aria-label="Fechar o painel"
              title="Fechar o painel (Esc)"
              onClick={() => select(null)}
            >
              ×
            </button>
          </div>
          {panel}
        </aside>
      ) : selected ? (
        <button type="button" className={styles.inspectorTab} onClick={() => setInspectorOpen(true)}>
          Mostrar o painel de {selected.label}
        </button>
      ) : view !== 'map' ? (
        <p className={styles.counter}>Escolha um item para ver o que o Spock sabe dele.</p>
      ) : null}
    </div>
  );

  const viewSwitch = (
    <FilterChipRow aria-label="Como ver o mapa">
      {canDraw ? <FilterChip label="Mapa" selected={view === 'map'} onClick={() => setView('map')} /> : null}
      <FilterChip label="Lista" selected={view === 'list'} onClick={() => setView('list')} />
      <FilterChip label="Tabela" selected={view === 'table'} onClick={() => setView('table')} />
    </FilterChipRow>
  );

  return (
    <div className={styles.explorer}>
      <BrainIndicatorsView
        indicators={indicators}
        onShowOutdated={() => setFilters({ ...filters, onlyOutdated: true })}
        onShowGaps={() => setFilters({ ...filters, onlyGaps: true })}
        onOpenArea={onOpenArea}
      />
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
        matching={result.matching.size}
        total={result.total}
        trailing={viewSwitch}
      />
      {view === 'map'
        ? dock(
            <BrainCanvas
              index={index}
              visible={result.visible}
              selectedId={selected?.id ?? null}
              onSelect={select}
              onActivate={activate}
              reducedMotion={reducedMotion}
              summary={brainSummary(graph, indicators.relations?.total ?? null)}
              categories={filters.categories}
              onToggleCategory={(category: BrainCategory) =>
                setFilters({ ...filters, categories: toggleCategory(filters.categories, category, available) })
              }
              focusTarget={focusTarget}
              onFailure={(reason) => {
                setDrawNote(reason);
                setView('list');
              }}
            />
          )
        : view === 'table'
          ? dock(
              <BrainTable
                rows={rows}
                selectedId={selected?.id ?? null}
                onSelect={select}
                onViewInMap={canDraw ? viewInMap : undefined}
              />
            )
          : dock(
              <div className={styles.outline}>
                <BrainOutline
                  index={index}
                  visible={result.visible}
                  selectedId={selected?.id ?? null}
                  narrowed={isFiltering(filters) || hits !== null}
                  opening={new Set([...sources.opening].map((id) => `${MODULE_PREFIX}${id}`))}
                  select={select}
                  open={(id) => void sources.open(id)}
                  close={sources.close}
                />
              </div>
            )}
    </div>
  );
}
