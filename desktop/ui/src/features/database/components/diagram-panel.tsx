import { FilterChip, FilterChipRow, InlineNotice } from '@/shared/components';
import type { DatabaseSchemaResult } from '@/shared/schema';
import { cn, plural } from '@/shared/utils';
import { Button } from '@mariliz/ui-kit';
import { useState } from 'react';

import { foreignKeysOf, neighborsOf } from '../domain/database-sql';
import styles from './diagram-panel.module.scss';
import { ErMap } from './er-map';

interface DiagramPanelProps {
  schema: DatabaseSchemaResult;
  busy: boolean;
  /** Uma releitura que falhou: o esquema anterior continua na tela, e o motivo aparece acima dele. */
  error: string | null;
  onRefresh: () => void;
}

/** O esquema como mapa de relações, ou como cartões de tabela com o destino de cada chave estrangeira. */
export function DiagramPanel({ schema, busy, error, onRefresh }: DiagramPanelProps) {
  const [focus, setFocus] = useState<string | null>(null);
  const [view, setView] = useState<'map' | 'cards'>('map');
  const foreignKeys = foreignKeysOf(schema);
  const neighbors = focus ? neighborsOf(schema, focus) : null;

  return (
    <div className={styles.panel}>
      <div className={styles.toolbar}>
        <Button type="button" variant="outlined" size="small" disabled={busy} onClick={onRefresh}>
          {busy ? 'Lendo esquema…' : 'Atualizar diagrama'}
        </Button>
        <FilterChipRow aria-label="Forma do diagrama">
          <FilterChip label="Mapa" selected={view === 'map'} onClick={() => setView('map')} />
          <FilterChip label="Cartões" selected={view === 'cards'} onClick={() => setView('cards')} />
        </FilterChipRow>
        <span className={styles.hint}>
          {plural(schema.tables.length, 'tabela', 'tabelas')} · {plural(schema.relations.length, 'relação', 'relações')}
        </span>
      </div>

      {error ? <InlineNotice tone="danger">{error}</InlineNotice> : null}

      {view === 'map' ? (
        <ErMap schema={schema} />
      ) : (
        <div className={styles.cards}>
          {schema.tables.map((table) => (
            <section
              key={table.name}
              className={cn(
                styles.card,
                focus === table.name && styles.cardFocus,
                neighbors?.has(table.name) && styles.cardNeighbor,
                focus && focus !== table.name && !neighbors?.has(table.name) && styles.cardDim
              )}
              aria-label={`Tabela ${table.name}`}
            >
              <button
                type="button"
                className={styles.cardName}
                aria-pressed={focus === table.name}
                title="Realçar as tabelas ligadas a esta"
                onClick={() => setFocus((current) => (current === table.name ? null : table.name))}
              >
                {table.name}
              </button>
              <ul className={styles.columns}>
                {table.columns.map((column) => {
                  const target = foreignKeys.get(`${table.name}.${column.name}`);
                  return (
                    <li key={column.name}>
                      <span className={styles.colName}>{column.name}</span>
                      <span className={styles.colType}>{column.type}</span>
                      {column.primaryKey ? <span className={styles.tag}>PK</span> : null}
                      {target ? (
                        <span className={styles.tag} title={`Aponta para ${target}`}>
                          FK → {target}
                        </span>
                      ) : null}
                    </li>
                  );
                })}
              </ul>
            </section>
          ))}
        </div>
      )}

      {schema.relations.length > 0 ? (
        <details className={styles.relations}>
          <summary>Relacionamentos ({schema.relations.length})</summary>
          <ul aria-label="Relacionamentos">
            {schema.relations.map((relation) => (
              <li key={`${relation.fromTable}.${relation.fromColumn}-${relation.toTable}.${relation.toColumn}`}>
                {relation.fromTable}.{relation.fromColumn} → {relation.toTable}.{relation.toColumn}
              </li>
            ))}
          </ul>
        </details>
      ) : null}
    </div>
  );
}
