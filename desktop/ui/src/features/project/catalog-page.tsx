import type { SelectedProject } from '@/features/project-selection';
import type { EngineClient } from '@/shared/api';
import {
  EmptyState,
  FilterChip,
  FilterChipRow,
  FilterToolbar,
  Page,
  PageSection,
  ResourceView,
  SearchField,
  StatusChip,
  SurfaceCard
} from '@/shared/components';
import { useAsyncResource } from '@/shared/hooks';
import { pathTo } from '@/shared/routing';
import type { CatalogEntry, HarnessCatalog } from '@/shared/schema';
import { Button, Drawer } from '@mariliz/ui-kit';
import { useCallback, useMemo, useState } from 'react';
import { Link } from 'react-router';

import { McpSection } from './components/mcp-section';
import { PolicySection } from './components/policy-section';
import { countCatalogByKind, filterCatalogEntries, formatCatalogMeta } from './domain/catalog-filter';
import { HARNESS_STATE } from './domain/harness-state';
import styles from './project-page.module.scss';
import { readCatalog } from './service/project-api';

/** Um tipo novo do motor aparece depois, com o nome que veio. */
const GROUPS: { kind: string; title: string }[] = [
  { kind: 'agent', title: 'Agentes (assistentes de IA)' },
  { kind: 'skill', title: 'Skills (instruções prontas)' },
  { kind: 'rule', title: 'Regras' },
  { kind: 'hook', title: 'Hooks (checagens automáticas)' },
  { kind: 'tool', title: 'Conexões com a IDE' },
  { kind: 'specification', title: 'Ciclo de especificação' },
  { kind: 'config', title: 'Declaração do projeto' }
];

const SEARCH_ID = 'catalog-search';

/** Só leitura: mudar é pela jornada Configurar. */
export function CatalogPage({ client, project }: { client: EngineClient; project: SelectedProject | null }) {
  // A chave remonta a tela ao trocar de projeto: nada de um projeto aparece, nem por um instante, em outro.
  return <CatalogView key={project?.projectId ?? 'sem-projeto'} client={client} project={project} />;
}

function CatalogView({ client, project }: { client: EngineClient; project: SelectedProject | null }) {
  const load = useCallback(() => readCatalog(client, project?.projectId ?? null), [client, project?.projectId]);
  const catalog = useAsyncResource(load);

  return (
    <Page
      title="Biblioteca de capacidades"
      meta={
        catalog.status === 'ready' ? formatCatalogMeta(catalog.value.entries.length, catalog.value.applied) : undefined
      }
      description={
        project
          ? `${project.displayName}: o que o Harness faz neste projeto.`
          : 'O que cada componente do Harness faz, lê e pode alterar.'
      }
      details="Só leitura. O que muda no projeto muda pela jornada Configurar, com diferença, aprovação e reversão."
    >
      <ResourceView resource={catalog} loading="Lendo o catálogo…" fallbackError="Não foi possível ler o catálogo.">
        {(value) => <CatalogBody catalog={value} projectOpen={project !== null} />}
      </ResourceView>
      <PolicySection client={client} />
      {project ? <McpSection client={client} projectId={project.projectId} /> : null}
    </Page>
  );
}

function CatalogBody({ catalog, projectOpen }: { catalog: HarnessCatalog; projectOpen: boolean }) {
  const [query, setQuery] = useState('');
  const [kind, setKind] = useState<string | 'all'>('all');
  const [opened, setOpened] = useState<CatalogEntry | null>(null);
  const kindCounts = useMemo(() => countCatalogByKind(catalog.entries, query), [catalog.entries, query]);
  const filtered = useMemo(() => filterCatalogEntries(catalog.entries, query, kind), [catalog.entries, query, kind]);

  const known = new Set(GROUPS.map((group) => group.kind));
  const groups = [
    ...GROUPS,
    ...[...new Set(catalog.entries.map((entry) => entry.sheet.kind))]
      .filter((groupKind) => !known.has(groupKind))
      .map((groupKind) => ({ kind: groupKind, title: groupKind }))
  ]
    .map((group) => ({ ...group, entries: filtered.filter((entry) => entry.sheet.kind === group.kind) }))
    .filter((group) => group.entries.length > 0);

  const chipKinds: { id: string | 'all'; label: string }[] = [
    { id: 'all', label: 'Todos' },
    ...GROUPS.filter((group) => (kindCounts[group.kind] ?? 0) > 0 || kind === group.kind).map((group) => ({
      id: group.kind,
      label: group.title.split(' (')[0] ?? group.title
    }))
  ];

  return (
    <>
      {!projectOpen ? (
        <EmptyState title="Catálogo geral">
          Nenhum projeto aberto. Abra um na <Link to={pathTo('home')}>tela inicial</Link> para ver o que está aplicado
          nele.
        </EmptyState>
      ) : catalog.applied === false ? (
        <EmptyState title="Harness ainda não aplicado">
          Este projeto ainda não tem o Harness aplicado. Use <Link to={pathTo('configure')}>Configurar</Link> para
          escolher e aprovar o que aplicar.
        </EmptyState>
      ) : null}

      <FilterToolbar
        search={
          <SearchField
            id={SEARCH_ID}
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

      {groups.length === 0 ? (
        <EmptyState title="Nenhuma capacidade neste filtro">Ajuste a busca ou o tipo.</EmptyState>
      ) : (
        groups.map((group) => (
          <PageSection key={group.kind} title={group.title}>
            <ul className={styles.catalogGrid} aria-label={group.title}>
              {group.entries.map((entry) => (
                <EntryCard key={entry.sheet.id} entry={entry} onOpen={() => setOpened(entry)} />
              ))}
            </ul>
          </PageSection>
        ))
      )}

      <CatalogEntryDrawer entry={opened} onClose={() => setOpened(null)} />
    </>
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

function EntryCard({ entry, onOpen }: { entry: CatalogEntry; onOpen: () => void }) {
  const { sheet } = entry;
  return (
    <li>
      <SurfaceCard className={styles.catalogSurface}>
        <div className={styles.catalogHead}>
          <h3 className={styles.catalogTitle}>{sheet.title}</h3>
          <span className={styles.catalogChips}>
            <Presence entry={entry} />
          </span>
        </div>
        <p className={styles.catalogBlurb}>{sheet.whatItDoes}</p>
        <div className={styles.catalogActions}>
          <Button type="button" variant="outlined" size="small" onClick={onOpen}>
            Ver detalhes
          </Button>
        </div>
      </SurfaceCard>
    </li>
  );
}

function CatalogEntryDrawer({ entry, onClose }: { entry: CatalogEntry | null; onClose: () => void }) {
  return (
    <Drawer
      anchor="right"
      open={entry !== null}
      onClose={onClose}
      title={entry?.sheet.title}
      description={entry?.sheet.whatItDoes}
      closeLabel="Fechar o detalhe"
    >
      {entry ? <EntryDetail key={entry.sheet.id} entry={entry} /> : null}
    </Drawer>
  );
}

function EntryDetail({ entry }: { entry: CatalogEntry }) {
  const { sheet } = entry;
  return (
    <div className={styles.entryDetail}>
      <div className={styles.entryPresence}>
        <Presence entry={entry} />
      </div>
      <dl className={styles.sheet}>
        <dt>Quando age</dt>
        <dd>{sheet.whenItActs}</dd>
        <dt>O que lê</dt>
        <dd>
          <ul className={styles.plainList}>
            {sheet.reads.map((item) => (
              <li key={item}>{item}</li>
            ))}
          </ul>
        </dd>
        <dt>O que pode alterar</dt>
        <dd>
          <ul className={styles.plainList}>
            {sheet.canChange.map((item) => (
              <li key={item}>{item}</li>
            ))}
          </ul>
        </dd>
        {sheet.tools.length > 0 ? (
          <>
            <dt>Ferramentas</dt>
            <dd>
              <ul className={styles.plainList}>
                {sheet.tools.map((tool) => (
                  <li key={tool.name}>
                    <span className={styles.mono}>{tool.name}</span>: {tool.plain}
                  </li>
                ))}
              </ul>
            </dd>
          </>
        ) : null}
        <dt>De onde veio</dt>
        <dd>{sheet.origin}</dd>
        <dt>Onde fica no projeto</dt>
        <dd>
          <ul className={styles.plainList}>
            {sheet.files.map((file) => (
              <li key={file} className={styles.mono}>
                {file}
              </li>
            ))}
          </ul>
        </dd>
      </dl>
    </div>
  );
}
