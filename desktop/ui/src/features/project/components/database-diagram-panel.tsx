import { EmptyState, FilterChip, FilterChipRow, InlineNotice, SurfaceCard } from '@/shared/components';
import type { DatabaseSchemaResult, DatabaseView } from '@/shared/schema';
import { cn } from '@/shared/utils';
import { Button } from '@mariliz/ui-kit';
import { useState } from 'react';

import { foreignKeysOf, neighborsOf } from '../domain/database-sql';
import { ErMap } from './er-map';
import { NoDatabase } from './no-database';
import styles from './database-studio.module.scss';

interface DatabaseDiagramPanelProps {
  selected: DatabaseView | null;
  /** Sem banco nenhum, o painel leva a quem cadastra. */
  onConfigure: () => void;
  schema: DatabaseSchemaResult | null;
  schemaError: string | null;
  schemaBusy: boolean;
  onRefresh: () => void;
}

/** O esquema como cartões de tabela. Escolher uma tabela realça as ligadas a ela, e cada chave estrangeira diz o destino. */
export function DatabaseDiagramPanel({
  selected,
  onConfigure,
  schema,
  schemaError,
  schemaBusy,
  onRefresh
}: DatabaseDiagramPanelProps) {
  const [focus, setFocus] = useState<string | null>(null);
  const [view, setView] = useState<'map' | 'cards'>('map');

  if (!selected) return <NoDatabase onConfigure={onConfigure} />;
  if (!selected.configured) {
    return <InlineNotice tone="warning">Complete a configuração deste banco para gerar o diagrama.</InlineNotice>;
  }

  const tables = schema?.tables ?? [];
  const foreignKeys = foreignKeysOf(schema);
  const neighbors = focus ? neighborsOf(schema, focus) : null;

  return (
    <div className={styles.panel}>
      <div className={styles.toolbar}>
        <Button type="button" variant="contained" disabled={schemaBusy} onClick={onRefresh}>
          {schemaBusy ? 'Lendo esquema…' : 'Atualizar diagrama'}
        </Button>
        {tables.length > 0 ? (
          <FilterChipRow aria-label="Forma do diagrama">
            <FilterChip label="Mapa" selected={view === 'map'} onClick={() => setView('map')} />
            <FilterChip label="Cartões" selected={view === 'cards'} onClick={() => setView('cards')} />
          </FilterChipRow>
        ) : null}
        {schema ? (
          <span className={styles.hint}>
            {tables.length} tabelas · {schema.relations.length} relações
          </span>
        ) : null}
      </div>
      {schemaError ? <InlineNotice tone="danger">{schemaError}</InlineNotice> : null}
      {tables.length === 0 && !schemaBusy ? <EmptyState>Nenhuma tabela encontrada neste banco.</EmptyState> : null}
      {schema && tables.length > 0 && view === 'map' ? <ErMap schema={schema} /> : null}
      {tables.length > 0 && view === 'cards' ? (
        <div className={styles.erGrid}>
          {tables.map((table) => (
            <SurfaceCard
              key={table.name}
              tone="flush"
              className={cn(
                styles.erTable,
                focus === table.name && styles.erTableFocus,
                neighbors?.has(table.name) && styles.erTableNeighbor,
                focus && focus !== table.name && !neighbors?.has(table.name) && styles.erTableDim
              )}
            >
              <button
                type="button"
                className={styles.erTableName}
                aria-pressed={focus === table.name}
                title="Realçar as tabelas ligadas a esta"
                onClick={() => setFocus((current) => (current === table.name ? null : table.name))}
              >
                {table.name}
              </button>
              <ul className={styles.erColumns}>
                {table.columns.map((column) => {
                  const target = foreignKeys.get(`${table.name}.${column.name}`);
                  return (
                    <li key={column.name}>
                      <span className={styles.erColName}>{column.name}</span>
                      <span className={styles.erColType}>{column.type}</span>
                      {column.primaryKey ? <span className={styles.erPk}>PK</span> : null}
                      {target ? (
                        <span className={styles.erPk} title={`Aponta para ${target}`}>
                          FK → {target}
                        </span>
                      ) : null}
                    </li>
                  );
                })}
              </ul>
            </SurfaceCard>
          ))}
        </div>
      ) : null}
      {schema && schema.relations.length > 0 ? (
        <section className={styles.relations} aria-label="Relacionamentos">
          <h3>Relacionamentos</h3>
          <ul>
            {schema.relations.map((relation) => (
              <li key={`${relation.fromTable}.${relation.fromColumn}-${relation.toTable}.${relation.toColumn}`}>
                {relation.fromTable}.{relation.fromColumn} → {relation.toTable}.{relation.toColumn}
              </li>
            ))}
          </ul>
        </section>
      ) : null}
    </div>
  );
}
