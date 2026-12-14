import { componentRequestState } from '@/features/configure-project';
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
  PathList,
  ResourceView,
  SearchField,
  StatusChip
} from '@/shared/components';
import { useAsyncResource } from '@/shared/hooks';
import { pathTo } from '@/shared/routing';
import type { CatalogEntry, HarnessCatalog } from '@/shared/schema';
import {
  AssignmentIcon,
  BoltIcon,
  Button,
  Drawer,
  InfoIcon,
  LayersIcon,
  PlugIcon,
  RobotIcon,
  SettingIcon,
  SparkIcon,
  WorkflowIcon
} from '@mariliz/ui-kit';
import { useCallback, useId, useMemo, useState, type ReactNode } from 'react';
import { useNavigate } from 'react-router';

import {
  countCatalogByKind,
  filterCatalogEntries,
  formatCatalogMeta,
  summarizeCatalog
} from '../domain/catalog-filter';
import { detectedStackIds, stackOptionsOf, type StackChoice } from '../domain/catalog-stacks';
import { HARNESS_STATE } from '../domain/harness-state';
import { readCatalog, readDiscovery } from '../service/project-api';
import styles from './catalog-library.module.scss';
import { StackPicker, type StackPickerEntry } from './stack-picker';

interface KindInfo {
  kind: string;
  /** O título do grupo, com a explicação entre parênteses. */
  title: string;
  icon: ReactNode;
}

/** Um tipo novo do motor aparece depois, com o nome que veio. */
const GROUPS: KindInfo[] = [
  { kind: 'agent', title: 'Agentes (assistentes de IA)', icon: <RobotIcon /> },
  { kind: 'skill', title: 'Skills (instruções prontas)', icon: <SparkIcon /> },
  { kind: 'rule', title: 'Regras', icon: <AssignmentIcon /> },
  { kind: 'hook', title: 'Hooks (checagens automáticas)', icon: <BoltIcon /> },
  { kind: 'tool', title: 'Conexões com a IDE', icon: <PlugIcon /> },
  { kind: 'specification', title: 'Ciclo de especificação', icon: <WorkflowIcon /> },
  { kind: 'config', title: 'Declaração do projeto', icon: <SettingIcon /> }
];

const kindInfo = (kind: string): KindInfo =>
  GROUPS.find((group) => group.kind === kind) ?? { kind, title: kind, icon: <LayersIcon /> };

/** "Agentes (assistentes de IA)" vira o nome curto e a explicação, para pesos diferentes no título. */
function splitTitle(title: string): { name: string; aside: string | null } {
  const match = /^(.+?) \((.+)\)$/.exec(title);
  return match ? { name: match[1] ?? title, aside: match[2] ?? null } : { name: title, aside: null };
}

const plural = (count: number, one: string, many: string) => `${count} ${count === 1 ? one : many}`;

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
              Abrir o Centro
            </Button>
          }
        >
          Nenhum projeto aberto. Abra um no Centro para ver o que está aplicado nele.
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

function Presence({ entry }: { entry: CatalogEntry }) {
  const state =
    entry.state !== null && entry.state in HARNESS_STATE
      ? HARNESS_STATE[entry.state as keyof typeof HARNESS_STATE]
      : null;
  if (entry.presence === 'applied')
    return (
      <>
        <StatusChip tone="success">Aplicado</StatusChip>
        {state && entry.state !== 'intact' ? <StatusChip tone={state.tone}>{state.label}</StatusChip> : null}
      </>
    );
  if (entry.presence === 'excluded')
    return (
      <>
        <StatusChip tone="neutral">Dispensado na declaração</StatusChip>
        {entry.state !== null ? <StatusChip tone="warning">Os arquivos saem na próxima aplicação</StatusChip> : null}
      </>
    );
  if (entry.presence === 'not_applied') return <StatusChip tone="neutral">Não aplicado neste projeto</StatusChip>;
  return null;
}

function facts(entry: CatalogEntry): string {
  const { sheet } = entry;
  return [
    sheet.version ? `v${sheet.version}` : null,
    sheet.files.length > 0 ? plural(sheet.files.length, 'arquivo', 'arquivos') : null,
    sheet.tools.length > 0 ? plural(sheet.tools.length, 'ferramenta', 'ferramentas') : null
  ]
    .filter((fact): fact is string => fact !== null)
    .join(' · ');
}

// O cartão inteiro abre o detalhe: o botão "Ver detalhes" se estende por cima dele, e o título continua fora do botão.
function EntryCard({
  entry,
  kind,
  icon,
  onOpen
}: {
  entry: CatalogEntry;
  kind: string;
  icon: ReactNode;
  onOpen: () => void;
}) {
  const { sheet } = entry;
  const titleId = useId();
  const meta = facts(entry);
  return (
    <li className={styles.card}>
      <div className={styles.cardHead}>
        <span className={styles.cardIcon} data-kind={kind} aria-hidden="true">
          {icon}
        </span>
        <div className={styles.cardTitles}>
          <h4 id={titleId} className={styles.cardTitle}>
            {sheet.title}
          </h4>
          {meta ? <span className={styles.cardMeta}>{meta}</span> : null}
        </div>
      </div>
      <p className={styles.cardBlurb}>{sheet.whatItDoes}</p>
      <div className={styles.cardFooter}>
        <span className={styles.cardStatus}>
          <Presence entry={entry} />
        </span>
        <Button
          type="button"
          variant="text"
          size="small"
          className={styles.open}
          aria-describedby={titleId}
          onClick={onOpen}
        >
          Ver detalhes
        </Button>
      </div>
    </li>
  );
}

function CatalogEntryDrawer({
  entry,
  projectOpen,
  onClose
}: {
  entry: CatalogEntry | null;
  projectOpen: boolean;
  onClose: () => void;
}) {
  return (
    <Drawer
      anchor="right"
      open={entry !== null}
      onClose={onClose}
      title={entry?.sheet.title}
      description={entry?.sheet.whatItDoes}
      closeLabel="Fechar o detalhe"
    >
      {entry ? <EntryDetail key={entry.sheet.id} entry={entry} projectOpen={projectOpen} /> : null}
    </Drawer>
  );
}

function EntryDetail({ entry, projectOpen }: { entry: CatalogEntry; projectOpen: boolean }) {
  const { sheet } = entry;
  const info = kindInfo(sheet.kind);
  return (
    <div className={styles.detail}>
      <div className={styles.detailTags}>
        <span className={styles.kindTag}>
          <span className={styles.kindTagIcon} data-kind={info.kind} aria-hidden="true">
            {info.icon}
          </span>
          {splitTitle(info.title).name}
        </span>
        {sheet.version ? <span className={styles.detailVersion}>versão {sheet.version}</span> : null}
      </div>

      {entry.presence !== null ? (
        <div className={styles.detailBlock}>
          <h3 className={styles.detailHeading}>Estado neste projeto</h3>
          <div className={styles.detailPresence}>
            <Presence entry={entry} />
          </div>
        </div>
      ) : null}

      <div className={styles.detailBlock}>
        <h3 className={styles.detailHeading}>Como funciona</h3>
        <dl className={styles.sheet}>
          <dt>Quando age</dt>
          <dd>{sheet.whenItActs}</dd>
          <dt>O que lê</dt>
          <dd>
            <ul className={styles.bullets}>
              {sheet.reads.map((item) => (
                <li key={item}>{item}</li>
              ))}
            </ul>
          </dd>
          <dt>O que pode alterar</dt>
          <dd>
            <ul className={styles.bullets}>
              {sheet.canChange.map((item) => (
                <li key={item}>{item}</li>
              ))}
            </ul>
          </dd>
          {sheet.tools.length > 0 ? (
            <>
              <dt>Ferramentas</dt>
              <dd>
                <ul className={styles.tools}>
                  {sheet.tools.map((tool) => (
                    <li key={tool.name}>
                      <code className={styles.toolName}>{tool.name}</code>: {tool.plain}
                    </li>
                  ))}
                </ul>
              </dd>
            </>
          ) : null}
        </dl>
      </div>

      <div className={styles.detailBlock}>
        <h3 className={styles.detailHeading}>Onde fica</h3>
        <dl className={styles.sheet}>
          <dt>Onde fica no projeto</dt>
          <dd>
            <PathList aria-label={`Arquivos de ${sheet.title}`} items={sheet.files.map((file) => ({ path: file }))} />
          </dd>
          <dt>De onde veio</dt>
          <dd>{sheet.origin}</dd>
        </dl>
      </div>

      {projectOpen ? <EntryActions entry={entry} /> : null}
    </div>
  );
}

/** As mesmas ações de Estado e revisões: cada uma só abre o plano em Configurar, que pede aprovação. */
function EntryActions({ entry }: { entry: CatalogEntry }) {
  const navigate = useNavigate();
  const { sheet } = entry;
  const item = { id: sheet.id, label: sheet.title };
  const request = (kind: 'exclude' | 'include') =>
    void navigate(pathTo('configure'), { state: componentRequestState({ [kind]: [item] }) });

  return (
    <div className={styles.detailBlock}>
      <h3 className={styles.detailHeading}>Ações</h3>
      <div className={styles.actions}>
        {sheet.manageable && entry.presence === 'applied' ? (
          <Button type="button" variant="outlined" size="small" onClick={() => request('exclude')}>
            Dispensar
          </Button>
        ) : null}
        {sheet.manageable && entry.presence === 'excluded' ? (
          <Button type="button" variant="outlined" size="small" onClick={() => request('include')}>
            Voltar a aplicar
          </Button>
        ) : null}
        <Button type="button" variant="text" size="small" onClick={() => void navigate(pathTo('configure'))}>
          Abrir Configurar
        </Button>
      </div>
      <p className={styles.actionsHint}>
        Abre o plano em Configurar: nada muda sem a sua aprovação, e a aplicação pode ser revertida.
      </p>
    </div>
  );
}
