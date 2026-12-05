import type { KeyboardEvent } from 'react';

import styles from './sql-editor.module.scss';

interface SqlEditorProps {
  value: string;
  onChange: (value: string) => void;
  /** Ctrl/⌘ + Enter, como em qualquer cliente de SQL. */
  onRun: () => void;
  disabled?: boolean;
}

/**
 * O campo onde a consulta é escrita. Fica atrás desta interface (texto, mudança, executar) para o editor poder trocar por
 * um com realce e autocompletar sem mexer em quem o usa.
 */
export function SqlEditor({ value, onChange, onRun, disabled = false }: SqlEditorProps) {
  const onKeyDown = (event: KeyboardEvent<HTMLTextAreaElement>) => {
    if (event.key === 'Enter' && (event.ctrlKey || event.metaKey) && !disabled) {
      event.preventDefault();
      onRun();
    }
  };

  return (
    <textarea
      className={styles.editor}
      aria-label="SQL (somente leitura)"
      value={value}
      rows={6}
      spellCheck={false}
      disabled={disabled}
      onChange={(event) => onChange(event.target.value)}
      onKeyDown={onKeyDown}
    />
  );
}
