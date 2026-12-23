import type { EngineClient } from '@/shared/api';
import { AppIcon, EmptyState, IconAction, LinkButton } from '@/shared/components';
import { useMediaQuery, useNarrowContainer } from '@/shared/hooks';
import type { KnowledgeMap, ProjectKnowledge } from '@/shared/schema';
import { Disclosure } from '@mariliz/ui-kit';
import { useCallback, useEffect, useMemo, useRef, useState, type ReactNode } from 'react';

import { buildBrainGraph, type MapOverview } from '../../domain/brain/brain-adapter';
import {
  contentNodeIds,
  contentOutsideMap,
  locateFile,
  locateHits,
  type LocatedHit
} from '../../domain/brain/brain-content';
import { activityScope } from '../../domain/brain/brain-activity';
import { askRegion } from '../../domain/brain/brain-ask';
import { applyFilters, NO_FILTERS, isFiltering, type BrainFilters } from '../../domain/brain/brain-filters';
import { indexGraph } from '../../domain/brain/brain-graph';
import { inspectorShown, modeAfterSelect, type InspectorMode } from '../../domain/brain/brain-inspector';
import { brainIndicators, brainSummary } from '../../domain/brain/brain-indicators';
import { moduleToOpen, overCeiling, toggleCategory } from '../../domain/brain/brain-scene';
import { searchBrain } from '../../domain/brain/brain-search';
import {
  buildEvolution,
  coverageNotes,
  milestonesOf,
  monthsBetween,
  WHOLE_PERIOD,
  type Period
} from '../../domain/brain/brain-series';
import { brainRows } from '../../domain/brain/brain-table';
import { BRAIN_CATEGORIES, nodeIds, type BrainCategory } from '../../domain/brain/brain-model';
import type { KnowledgeAreaId } from '../../domain/knowledge-areas';
import { count } from '../../domain/knowledge-text';
import type { BrainSourcesState } from '../../hooks/use-brain-sources';
import { useContentSearch } from '../../hooks/use-content-search';
import { canvasSupported } from './render/canvas-support';
import type { BrainContext } from '../../service/brain-api';
import styles from './brain.module.scss';
import { BrainCanvas } from './brain-canvas';
import { BrainContentHits } from './brain-content-hits';
import { BrainEvolution } from './brain-evolution';
import { BrainImpact } from './brain-impact';
import { BrainIndicatorsView } from './brain-indicators-view';
import { BrainOutline } from './brain-outline';
import { BrainAskMenu } from './brain-ask-menu';
import { BrainPanel } from './brain-panel';
import { BrainTable } from './brain-table';
import { BRAIN_SEARCH_ID, BrainToolbar, type BrainViewKind } from './brain-toolbar';

interface WorkspaceProps {
  projectName: string;
  knowledge: ProjectKnowledge;
  map: KnowledgeMap;
  overview: MapOverview;
  /** Nulo enquanto as leituras do registro, da biblioteca e das decisões não terminaram. */
  context: BrainContext | null;
  sources: Pick<BrainSourcesState, 'modules' | 'opening' | 'openError' | 'trimmed' | 'open' | 'close' | 'trim'>;
  onOpenArea: (area: KnowledgeAreaId) => void;
  /** Para a busca por conteúdo: o motor, o projeto e a chave do índice (a resposta de um índice antigo não vale). */
  client: EngineClient;
  projectId: string;
  indexToken: string;
}

const MODULE_PREFIX = 'module:';
const REDUCED_MOTION = '(prefers-reduced-motion: reduce)';
// A largura (em rem) abaixo da qual o painel do mapa flutua sobre ele: a mesma da container query de `.dock` e `.inspector` no SCSS.
const DOCK_NARROW_REM = 58;

const notes = (context: BrainContext | null): string[] => {
  if (context === null) return ['Lendo o conhecimento aprovado, a biblioteca, as decisões e o Harness…'];
  return [
    context.registry === null ? 'Não foi possível ler o conhecimento aprovado: ele não aparece no mapa.' : null,
    context.shared === null ? 'Não foi possível ler a biblioteca compartilhada: ela não aparece no mapa.' : null,
    context.decisions === null ? 'Não foi possível ler as decisões registradas: elas não aparecem no mapa.' : null,
    context.harness === null ? 'Não foi possível ler o Harness: ele não aparece no mapa.' : null,
    context.harness !== null && context.catalog === null
      ? 'Não foi possível ler o catálogo do Harness: os componentes aparecem sem a ficha.'
      : null,
    context.harness !== null && context.revisions === null
      ? 'Não foi possível ler as revisões do Harness: os componentes aparecem sem o histórico.'
      : null
  ].filter((note): note is string => note !== null);
};

const readingNotes = (context: BrainContext | null, trimmed: string | null, drawNote: string | null): string[] => {
  const list = notes(context);
  if (trimmed)
    list.push(`A cena passou do limite de itens, então recolhi ${trimmed}. Recolha módulos para ver outros.`);
  if (drawNote) list.push(`${drawNote} A lista mostra o mesmo mapa.`);
  return list;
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
  onOpenArea,
  client,
  projectId,
  indexToken
}: WorkspaceProps) {
  const [query, setQuery] = useState('');
  const [inContent, setInContent] = useState(false);
  // O arquivo de um trecho que estava num módulo fechado: escolhido assim que o módulo abre e o arquivo vira nó.
  const [pending, setPending] = useState<string | null>(null);
  const [filters, setFilters] = useState<BrainFilters>(NO_FILTERS);
  const [selectedId, setSelectedId] = useState<string | null>(null);
  const [inspector, setInspector] = useState<InspectorMode>('auto');
  const [explorerRef, narrow] = useNarrowContainer(DOCK_NARROW_REM);
  // Abrir o painel pela aba desmonta a aba que tinha o foco: o foco vai para o painel em vez de cair no início da página.
  const focusPanelOnMount = useRef(false);
  const [focusTarget, setFocusTarget] = useState<{ id: string; seq: number } | null>(null);
  const reducedMotion = useMediaQuery(REDUCED_MOTION);
  const canDraw = useMemo(() => canvasSupported(), []);
  const [view, setView] = useState<BrainViewKind>(() => (canDraw && !reducedMotion ? 'map' : 'list'));
  // A preferência pode mudar com a tela aberta: quem passa a pedir menos movimento sai do mapa para a lista, como se tivesse aberto assim.
  const [seenMotion, setSeenMotion] = useState(reducedMotion);
  if (seenMotion !== reducedMotion) {
    setSeenMotion(reducedMotion);
    if (reducedMotion && view === 'map') setView('list');
  }
  const [drawNote, setDrawNote] = useState<string | null>(null);
  const [period, setPeriod] = useState<Period>(WHOLE_PERIOD);
  // O período do mapa é só um realce: esmaece módulos sem commit, nunca esconde nem altera o grafo.
  const [activityPeriod, setActivityPeriod] = useState<Period | null>(null);

  const graph = useMemo(
    () =>
      buildBrainGraph({
        projectName,
        knowledge,
        overview,
        modules: sources.modules,
        registry: context?.registry ?? [],
        shared: context?.shared ?? [],
        decisions: context?.decisions ?? [],
        harness: context?.harness
          ? { status: context.harness, catalog: context.catalog, revisions: context.revisions }
          : null
      }),
    [projectName, knowledge, overview, sources.modules, context]
  );
  const index = useMemo(() => indexGraph(graph), [graph]);
  const indicators = useMemo(
    () => brainIndicators({ knowledge, map, registry: context?.registry ?? [], graph }),
    [knowledge, map, context, graph]
  );

  const content = useContentSearch(client, projectId, query, inContent, indexToken);
  const located = useMemo(() => (content.status === 'ready' ? locateHits(index, content.hits) : []), [content, index]);
  // Por nome e por conteúdo somam: o arquivo que o texto achou por dentro acende no mapa junto com o que o nome achou.
  const hits = useMemo(() => {
    if (query.trim() === '') return null;
    const found = new Set(searchBrain(graph, query).map((node) => node.id));
    for (const id of contentNodeIds(located)) found.add(id);
    return found;
  }, [graph, query, located]);
  const selected = selectedId === null ? null : (index.byId.get(selectedId) ?? null);
  const result = useMemo(
    () => applyFilters(index, filters, selected?.id ?? null, hits),
    [index, filters, selected, hits]
  );
  const series = context?.series ?? null;
  const activity = useMemo(
    () => (activityPeriod === null ? null : activityScope(index, series, activityPeriod)),
    [index, series, activityPeriod]
  );
  const seriesMonths = useMemo(
    () => (series?.state === 'read' && series.from && series.to ? monthsBetween(series.from, series.to) : []),
    [series]
  );
  const rows = useMemo(() => (view === 'table' ? brainRows(index, result.matching) : []), [view, index, result]);
  const milestones = useMemo(
    () =>
      milestonesOf({
        registry: context?.registry ?? [],
        shared: context?.shared ?? [],
        decisions: context?.decisions ?? [],
        revisions: context?.revisions ?? null
      }),
    [context]
  );
  const evolution = useMemo(
    () =>
      view === 'evolution'
        ? buildEvolution({
            series: context?.series ?? null,
            milestones,
            period,
            // Os mesmos filtros do mapa: um módulo que ele esconde não entra, e a categoria vale para os marcos.
            moduleAllowed: (id) => result.visible.has(nodeIds.module(id)),
            categoryAllowed: filters.categories.size === 0 ? null : (category) => filters.categories.has(category),
            labelOf: (id) => index.byId.get(nodeIds.module(id))?.label ?? id
          })
        : null,
    [view, context, milestones, period, result, filters.categories, index]
  );
  const { trim } = sources;
  const tooBig = overCeiling(graph.nodes.length, graph.edges.length);
  useEffect(() => {
    if (tooBig) trim();
  }, [tooBig, trim]);

  const select = useCallback((id: string | null) => {
    setSelectedId(id);
    setInspector((mode) => modeAfterSelect(mode, id));
  }, []);

  const viewInMap = useCallback(
    (id: string) => {
      select(id);
      setView('map');
      setFocusTarget((previous) => ({ id, seq: (previous?.seq ?? 0) + 1 }));
    },
    [select]
  );

  const viewPeriodInMap = () => {
    setActivityPeriod(period);
    setView('map');
  };

  const showNode = (id: string) => {
    if (view === 'map') viewInMap(id);
    else select(id);
  };

  // O trecho de um módulo fechado: o módulo abre e, quando o arquivo vira nó, ele é escolhido (no desenho, com a câmera nele).
  // Ajuste durante a renderização, não num efeito: o estado é daqui e depende só do que já foi lido.
  if (pending !== null && index.byId.has(pending)) {
    setPending(null);
    showNode(pending);
  }

  const chooseHit = (hit: LocatedHit) => {
    if (hit.place === 'inMap' && hit.nodeId !== null) {
      showNode(hit.nodeId);
    } else if (hit.place === 'closedModule' && hit.moduleId !== null && !sources.opening.has(hit.moduleId)) {
      void sources.open(hit.moduleId);
      // O nó do arquivo ainda não existe: guarda o id que ele terá quando o módulo abrir.
      setPending(nodeIds.file(hit.path));
    }
  };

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
        select(null);
      }
    };
    document.addEventListener('keydown', onKey);
    return () => document.removeEventListener('keydown', onKey);
  }, [select]);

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
  const region = selected ? askRegion(index, selected) : null;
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
      impact={
        selected.category === 'file' && selected.detail ? (
          <BrainImpact
            key={selected.id}
            client={client}
            projectId={projectId}
            path={selected.detail}
            indexToken={indexToken}
            locate={(path) => locateFile(index, path)}
            onChoose={chooseHit}
          />
        ) : null
      }
      ask={
        region ? (
          <BrainAskMenu
            key={selected.id}
            client={client}
            projectId={projectId}
            region={region}
            indexToken={indexToken}
          />
        ) : null
      }
    />
  ) : null;

  const floating = view === 'map' && narrow;
  const inspectorOpen = inspectorShown(inspector, floating);

  const dock = (main: ReactNode) => (
    <div className={styles.dock} data-view={view} data-inspector={selected && inspectorOpen ? 'open' : 'closed'}>
      <div className={styles.dockMain}>{main}</div>
      {selected && inspectorOpen ? (
        <aside
          className={styles.inspector}
          aria-label="Painel do item escolhido"
          tabIndex={-1}
          ref={(element) => {
            if (element && focusPanelOnMount.current) {
              focusPanelOnMount.current = false;
              element.focus();
            }
          }}
        >
          <div className={styles.inspectorBar}>
            <IconAction label="Recolher o painel" onClick={() => setInspector('closed')}>
              <AppIcon name="next" size="lg" />
            </IconAction>
            <IconAction label="Fechar o painel" shortcut="Esc" onClick={() => select(null)}>
              <AppIcon name="close" size="lg" />
            </IconAction>
          </div>
          {panel}
        </aside>
      ) : selected ? (
        <button
          type="button"
          className={styles.inspectorTab}
          title={`Mostrar o painel de ${selected.label}`}
          onClick={() => {
            focusPanelOnMount.current = true;
            setInspector('open');
          }}
        >
          Mostrar o painel de {selected.label}
        </button>
      ) : view !== 'map' ? (
        <p className={styles.counter}>Escolha um item para ver o que o Spock sabe dele.</p>
      ) : null}
    </div>
  );

  const narrowed = isFiltering(filters) || hits !== null;
  const emptyByFilter = result.matching.size === 0 && narrowed;
  const clearFilters = () => {
    setFilters(NO_FILTERS);
    setQuery('');
    setActivityPeriod(null);
  };
  const readNotes = readingNotes(context, sources.trimmed, drawNote);

  const viewMain = emptyByFilter ? (
    <EmptyState title="Nenhum item com este filtro">
      A busca e os filtros não deixaram passar nenhum item do mapa.{' '}
      <LinkButton onClick={clearFilters}>Limpar filtros</LinkButton>
    </EmptyState>
  ) : view === 'map' ? (
    <BrainCanvas
      index={index}
      visible={result.visible}
      faded={activity?.faded ?? null}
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
  ) : view === 'table' ? (
    <BrainTable
      rows={rows}
      selectedId={selected?.id ?? null}
      onSelect={select}
      onViewInMap={canDraw ? viewInMap : undefined}
    />
  ) : view === 'evolution' ? (
    context === null || evolution === null ? (
      <p className={styles.counter}>Lendo os commits e os marcos do projeto…</p>
    ) : (
      <BrainEvolution
        evolution={evolution}
        notes={coverageNotes(context.series)}
        period={period}
        onPeriod={setPeriod}
        selectable={(id) => index.byId.has(nodeIds.module(id))}
        selectedModuleId={selected?.id.startsWith(MODULE_PREFIX) ? selected.id.slice(MODULE_PREFIX.length) : null}
        onSelectModule={(id) => select(nodeIds.module(id))}
        onViewInMap={canDraw ? viewPeriodInMap : undefined}
      />
    )
  ) : (
    <div className={styles.outline}>
      <BrainOutline
        index={index}
        visible={result.visible}
        faded={activity?.faded ?? null}
        selectedId={selected?.id ?? null}
        narrowed={narrowed}
        opening={new Set([...sources.opening].map((id) => `${MODULE_PREFIX}${id}`))}
        select={select}
        open={(id) => void sources.open(id)}
        close={sources.close}
      />
    </div>
  );

  return (
    <div ref={explorerRef} className={styles.explorer}>
      <BrainIndicatorsView
        indicators={indicators}
        onShowOutdated={() => setFilters({ ...filters, onlyOutdated: true })}
        onShowGaps={() => setFilters({ ...filters, onlyGaps: true })}
        onOpenArea={onOpenArea}
        outdatedSelected={filters.onlyOutdated}
      />
      {readNotes.length > 0 ? (
        <Disclosure summary={`Notas de leitura (${count(readNotes.length, 'nota', 'notas')})`}>
          <ul className={styles.notes}>
            {readNotes.map((note) => (
              <li key={note}>{note}</li>
            ))}
          </ul>
        </Disclosure>
      ) : null}
      {sources.openError ? (
        <p className={styles.warning} role="alert">
          {sources.openError}
        </p>
      ) : null}
      <BrainToolbar
        query={query}
        onQuery={(next) => {
          setQuery(next);
          setPending(null);
        }}
        filters={filters}
        onFilters={setFilters}
        modules={modules}
        hasSelection={selected !== null}
        matching={result.matching.size}
        total={result.total}
        view={view}
        onView={setView}
        canDraw={canDraw}
        activity={{ period: activityPeriod, onPeriod: setActivityPeriod, months: seriesMonths, scope: activity }}
        content={{
          enabled: inContent,
          onToggle: () => setInContent(!inContent),
          outsideMap: contentOutsideMap(located)
        }}
      />
      <BrainContentHits state={content} hits={located} opening={sources.opening} onChoose={chooseHit} />
      {dock(viewMain)}
    </div>
  );
}
