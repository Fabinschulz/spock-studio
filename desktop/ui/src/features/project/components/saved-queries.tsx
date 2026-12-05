import { Button } from '@mariliz/ui-kit';
import { useState } from 'react';

import type { SavedQuery } from '../domain/saved-queries';
import styles from './database-studio.module.scss';

interface SavedQueriesProps {
  saved: readonly SavedQuery[];
  /** O SQL que está no editor: é o que "Salvar" guarda. */
  sql: string;
  onLoad: (sql: string) => void;
  onSave: (name: string, sql: string) => void;
  onRemove: (name: string) => void;
}

/** Consultas guardadas por nome neste projeto: o que se repete toda semana deixa de ser digitado. */
export function SavedQueries({ saved, sql, onLoad, onSave, onRemove }: SavedQueriesProps) {
  const [name, setName] = useState('');
  const canSave = name.trim().length > 0 && sql.trim().length > 0;

  return (
    <details className={styles.history}>
      <summary>Consultas salvas ({saved.length})</summary>
      <form
        className={styles.saveForm}
        onSubmit={(event) => {
          event.preventDefault();
          if (!canSave) return;
          onSave(name, sql);
          setName('');
        }}
      >
        <input
          type="text"
          className={styles.tablesFilter}
          aria-label="Nome da consulta"
          placeholder="Nome para a consulta do editor"
          value={name}
          onChange={(event) => setName(event.target.value)}
        />
        <Button type="submit" variant="outlined" size="small" disabled={!canSave}>
          Salvar
        </Button>
      </form>
      {saved.length === 0 ? (
        <p className={styles.hint}>Nada salvo ainda. A lista é só deste projeto e deste computador.</p>
      ) : (
        <ul>
          {saved.map((query) => (
            <li key={query.name} className={styles.savedRow}>
              <button type="button" className={styles.historyItem} title={query.sql} onClick={() => onLoad(query.sql)}>
                {query.name}
              </button>
              <button
                type="button"
                className={styles.savedRemove}
                aria-label={`Remover ${query.name}`}
                onClick={() => onRemove(query.name)}
              >
                ×
              </button>
            </li>
          ))}
        </ul>
      )}
    </details>
  );
}
