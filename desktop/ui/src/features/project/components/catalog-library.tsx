import type { EngineClient } from '@/shared/api';
import {
  CountBadge,
  EmptyState,
  FilterChip,
  FilterChipRow,
  FilterToolbar,
  MetricGrid,
  MetricItem,
  PageSection,
  ResourceView,
  SearchField
} from '@/shared/components';
import { useAsyncResource } from '@/shared/hooks';
import { pathTo } from '@/shared/routing';
import type { CatalogEntry, HarnessCatalog } from '@/shared/schema';
import { plural } from '@/shared/utils';
import { BoltIcon, Button, InfoIcon, LayersIcon, SparkIcon } from '@mariliz/ui-kit';
import { useCallback, useMemo, useState } from 'react';
import { useNavigate } from 'react-router';

import {
  countCatalogByKind,
  filterCatalogEntries,
  formatCatalogMeta,
  summarizeCatalog
} from '../domain/catalog-filter';
import { detectedStackIds, stackOptionsOf, type StackChoice } from '../domain/catalog-stacks';
import { readCatalog, readDiscovery } from '../service/project-api';
import styles from './catalog-library.module.scss';
import { StackPicker, type StackPickerEntry } from './stack-picker';
import { EntryCard, CatalogEntryDrawer } from './catalog-entry';
import { GROUPS, kindInfo, splitTitle, type KindInfo } from './catalog-kinds';

const SEARCH_ID = 'catalog-search';

/** Só leitura: mudar é pela jornada Configurar. Sem projeto, é o catálogo geral. */
export function CatalogLibrary({ client, projectId }: { client: EngineClient; projectId: string | null }) {
  const load = useCallback(() => readCatalog(client, projectId), [client, projectId]);
  const catalog = useAsyncResource(load);
  // A descoberta só marca "No projeto" nas stacks: se demora ou falha, a biblioteca aparece do mesmo jeito.
  const loadDetected = useCallback(
    async () =>
      projectId === null
        ? []
        : detectedStackIds((await readDiscovery(client, projectId)).stacks.map((stack) => stack.id)),
    [client, projectId]
  );
  const detected = useAsyncResource(loadDetected);

  return (
    <PageSection
      title="Biblioteca de capacidades"
      description="O que cada componente do Harness faz, lê e pode alterar."
      action={
        catalog.status === 'ready' ? (
          <span className={styles.total}>{formatCatalogMeta(catalog.value.entries.length, catalog.value.applied)}</span>
        ) : null
      }
    >
      <ResourceView resource={catalog} loading="Lendo o catálogo…" fallbackError="Não foi possível ler o catálogo.">
        {(value) => (
          <CatalogBody
            catalog={value}
            projectOpen={projectId !== null}
            detected={detected.status === 'ready' ? detected.value : []}
          />
        )}
      </ResourceView>
    </PageSection>
  );
}

function CatalogBody({
  catalog,
  projectOpen,
  detected
}: {
  catalog: HarnessCatalog;
  projectOpen: boolean;
  detected: readonly string[];
}) {
  const navigate = useNavigate();
  const [query, setQuery] = useState('');
  const [kind, setKind] = useState<string | 'all'>('all');
  const [stack, setStack] = useState<StackChoice>('all');
  const [opened, setOpened] = useState<CatalogEntry | null>(null);
  const kindCounts = useMemo(() => countCatalogByKind(catalog.entries, query, stack), [catalog.entries, query, stack]);
  const filtered = useMemo(
    () => filterCatalogEntries(catalog.entries, query, kind, stack),
    [catalog.entries, query, kind, stack]
  );
  // Com uma stack escolhida, o que vale para qualquer projeto fica à parte, recolhido: não some, mas não disputa a tela.
  const general = useMemo(
    () => (stack === 'all' || stack === 'general' ? [] : filterCatalogEntries(catalog.entries, query, kind, 'general')),
    [catalog.entries, query, kind, stack]
  );
  const filtering = query.trim() !== '' || kind !== 'all' || stack !== 'all';

  const stackOptions = useMemo(() => stackOptionsOf(catalog.entries), [catalog.entries]);
  const pickerOptions = useMemo<StackPickerEntry[]>(() => {
    const count = (id: StackChoice) => filterCatalogEntries(catalog.entries, query, 'all', id).length;
    const withCount = (id: StackChoice, label: string, isDetected = false): StackPickerEntry => ({
      id,
      label,
      count: count(id),
      detected: isDetected
    });
    return [
      withCount('all', 'Todas'),
      withCount('general', 'Geral'),
      ...stackOptions.map((option) => withCount(option.id, option.label, detected.includes(option.id)))
    ];
  }, [catalog.entries, query, stackOptions, detected]);

  const groups = groupByKind(filtered);
  const generalGroups = groupByKind(general);

  const chipKinds: { id: string | 'all'; label: string }[] = [
    { id: 'all', label: 'Todos' },
    ...GROUPS.filter((group) => (kindCounts[group.kind] ?? 0) > 0 || kind === group.kind).map((group) => ({
      id: group.kind,
      label: splitTitle(group.title).name
    }))
  ];

  const clear = () => {
    setQuery('');
    setKind('all');
    setStack('all');
  };

  return (
    <>
      {!projectOpen ? (
        <EmptyState
          title="Catálogo geral"
          action={
            <Button type="button" variant="outlined" size="small" href={pathTo('home')}>
              Abrir a Home
            </Button>
          }
        >
          Nenhum projeto aberto. Abra um na Home para ver o que está aplicado nele.
        </EmptyState>
      ) : catalog.applied === false ? (
        <EmptyState
          title="Harness ainda não aplicado"
          action={
            <Button type="button" variant="contained" onClick={() => void navigate(pathTo('configure'))}>
              Abrir Configurar
            </Button>
          }
        >
          Este projeto ainda não tem o Harness aplicado. Use Configurar para escolher e aprovar o que aplicar.
        </EmptyState>
      ) : null}

      {projectOpen && catalog.applied === true ? <CatalogSummary entries={catalog.entries} /> : null}

      <p className={styles.readOnly}>
        <InfoIcon sx={{ fontSize: 16 }} aria-hidden="true" />
        <span>
          Só leitura: o que muda no projeto muda pela jornada Configurar, com diferença, aprovação e reversão.
        </span>
      </p>

      {stackOptions.length > 0 ? <StackPicker options={pickerOptions} value={stack} onChange={setStack} /> : null}

      <FilterToolbar
        layout="inline"
        className={styles.toolbar}
        search={
          <SearchField
            id={SEARCH_ID}
            density="compact"
            label="Buscar capacidades"
            placeholder="Buscar por nome ou descrição"
            value={query}
            onChange={(event) => setQuery(event.target.value)}
          />
        }
      >
        <FilterChipRow aria-label="Filtrar por tipo">
          {chipKinds.map((chip) => (
            <FilterChip
              key={chip.id}
              label={chip.label}
              count={kindCounts[chip.id] ?? 0}
              selected={kind === chip.id}
              onClick={() => setKind(chip.id)}
            />
          ))}
        </FilterChipRow>
      </FilterToolbar>
      <p role="status" className="visually-hidden">
        {filtering ? plural(filtered.length, 'capacidade encontrada', 'capacidades encontradas') : ''}
      </p>

      {groups.length === 0 && generalGroups.length === 0 ? (
        <EmptyState
          title="Nenhuma capacidade neste filtro"
          action={
            <Button type="button" variant="outlined" size="small" onClick={clear}>
              Limpar filtros
            </Button>
          }
        >
          Ajuste a busca, o tipo ou a stack.
        </EmptyState>
      ) : (
        <>
          <GroupList groups={groups} onOpen={setOpened} />
          {generalGroups.length > 0 ? (
            <details className={styles.general} open={groups.length === 0}>
              <summary className={styles.generalSummary}>
                Vale para qualquer stack
                <CountBadge count={general.length} label={plural(general.length, 'capacidade', 'capacidades')} />
              </summary>
              <GroupList groups={generalGroups} onOpen={setOpened} />
            </details>
          ) : null}
        </>
      )}

      <CatalogEntryDrawer entry={opened} projectOpen={projectOpen} onClose={() => setOpened(null)} />
    </>
  );
}

interface KindGroup extends KindInfo {
  entries: CatalogEntry[];
}

/** Os tipos na ordem do produto; um tipo novo do motor vem depois dos conhecidos. */
function groupByKind(entries: readonly CatalogEntry[]): KindGroup[] {
  const known = new Set(GROUPS.map((group) => group.kind));
  return [
    ...GROUPS,
    ...[...new Set(entries.map((entry) => entry.sheet.kind))].filter((kind) => !known.has(kind)).map(kindInfo)
  ]
    .map((group) => ({ ...group, entries: entries.filter((entry) => entry.sheet.kind === group.kind) }))
    .filter((group) => group.entries.length > 0);
}

function GroupList({ groups, onOpen }: { groups: readonly KindGroup[]; onOpen: (entry: CatalogEntry) => void }) {
  if (groups.length === 0) return null;
  return (
    <div className={styles.groups}>
      {groups.map((group) => {
        const { name, aside } = splitTitle(group.title);
        return (
          <section key={group.kind} aria-labelledby={`catalog-group-${group.kind}`} className={styles.group}>
            <div className={styles.groupHead}>
              <span className={styles.kindIcon} data-kind={group.kind} aria-hidden="true">
                {group.icon}
              </span>
              <h3 id={`catalog-group-${group.kind}`} className={styles.groupTitle}>
                {name}
                {aside ? (
                  <>
                    {' '}
                    <span className={styles.groupAside}>({aside})</span>
                  </>
                ) : null}
              </h3>
              <CountBadge
                count={group.entries.length}
                label={plural(group.entries.length, 'capacidade', 'capacidades')}
              />
            </div>
            <ul className={styles.grid} aria-label={group.title}>
              {group.entries.map((entry) => (
                <EntryCard
                  key={entry.sheet.id}
                  entry={entry}
                  kind={group.kind}
                  icon={group.icon}
                  onOpen={() => onOpen(entry)}
                />
              ))}
            </ul>
          </section>
        );
      })}
    </div>
  );
}

function CatalogSummary({ entries }: { entries: readonly CatalogEntry[] }) {
  const summary = summarizeCatalog(entries);
  return (
    <MetricGrid aria-label="Resumo da biblioteca" density="compact">
      <MetricItem
        label="No catálogo"
        icon={<LayersIcon fontSize="inherit" />}
        iconTone="info"
        value={summary.total}
        hint={plural(new Set(entries.map((entry) => entry.sheet.kind)).size, 'tipo', 'tipos')}
      />
      <MetricItem
        label="Aplicadas"
        icon={<SparkIcon fontSize="inherit" />}
        iconTone={summary.applied > 0 ? 'success' : 'info'}
        value={summary.applied}
        hint="Com arquivos neste projeto"
      />
      <MetricItem
        label="Modificadas à mão"
        icon={<BoltIcon fontSize="inherit" />}
        value={summary.modified}
        tone={summary.modified > 0 ? 'warning' : 'neutral'}
        iconTone={summary.modified > 0 ? 'warning' : 'info'}
        hint={summary.modified > 0 ? 'Viram conflito no próximo plano' : 'Nenhuma'}
      />
      <MetricItem
        label="Fora do projeto"
        icon={<InfoIcon fontSize="inherit" />}
        iconTone="info"
        value={summary.notApplied + summary.excluded}
        hint={`${summary.notApplied} não ${summary.notApplied === 1 ? 'aplicada' : 'aplicadas'} · ${summary.excluded} ${summary.excluded === 1 ? 'dispensada' : 'dispensadas'}`}
      />
    </MetricGrid>
  );
}
