import { InputField } from '@/shared/components';
import { Button } from '@mariliz/ui-kit';
import { useState } from 'react';

import type { SavedQuery } from '../../domain/saved-queries';
import styles from './query-library.module.scss';

interface QueryLibraryProps {
  saved: readonly SavedQuery[];
  history: readonly string[];
  /** O SQL que está no editor: é o que "Salvar" guarda. */
  sql: string;
  onLoad: (sql: string) => void;
  onSave: (name: string, sql: string) => void;
  onRemove: (name: string) => void;
}

/**
 * Consultas guardadas por nome neste projeto e as que rodaram nesta sessão: o que se repete toda semana deixa de ser
 * digitado.
 */
export function QueryLibrary({ saved, history, sql, onLoad, onSave, onRemove }: QueryLibraryProps) {
  const [name, setName] = useState('');
  const canSave = name.trim().length > 0 && sql.trim().length > 0;

  return (
    <div className={styles.library}>
      <section className={styles.group} aria-label="Consultas salvas">
        <h3 className={styles.title}>Salvas ({saved.length})</h3>
        <form
          className={styles.saveForm}
          onSubmit={(event) => {
            event.preventDefault();
            if (!canSave) return;
            onSave(name, sql);
            setName('');
          }}
        >
          <InputField
            className={styles.input}
            placeholder="Nome para a consulta do editor"
            value={name}
            onChange={(event) => setName(event.target.value)}
            slotProps={{ htmlInput: { 'aria-label': 'Nome da consulta' } }}
          />
          <Button type="submit" variant="outlined" size="small" disabled={!canSave}>
            Salvar
          </Button>
        </form>
        {saved.length === 0 ? (
          <p className={styles.hint}>Nada salvo ainda. A lista é só deste projeto e deste computador.</p>
        ) : (
          <ul className={styles.list}>
            {saved.map((query) => (
              <li key={query.name} className={styles.row}>
                <button type="button" className={styles.entry} title={query.sql} onClick={() => onLoad(query.sql)}>
                  {query.name}
                </button>
                <button
                  type="button"
                  className={styles.remove}
                  aria-label={`Remover ${query.name}`}
                  onClick={() => onRemove(query.name)}
                >
                  ×
                </button>
              </li>
            ))}
          </ul>
        )}
      </section>

      <section className={styles.group} aria-label="Consultas recentes">
        <h3 className={styles.title}>Recentes ({history.length})</h3>
        {history.length === 0 ? (
          <p className={styles.hint}>As consultas executadas nesta sessão aparecem aqui.</p>
        ) : (
          <ul className={styles.list}>
            {history.map((entry) => (
              <li key={entry}>
                <button
                  type="button"
                  className={styles.entry}
                  title="Voltar para o editor"
                  onClick={() => onLoad(entry)}
                >
                  {entry}
                </button>
              </li>
            ))}
          </ul>
        )}
      </section>
    </div>
  );
}
