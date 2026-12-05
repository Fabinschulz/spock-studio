import { autocompletion, closeBrackets, closeBracketsKeymap, completionKeymap } from '@codemirror/autocomplete';
import { defaultKeymap, history, historyKeymap } from '@codemirror/commands';
import { MariaSQL, MSSQL, MySQL, PostgreSQL, SQLite, StandardSQL, sql } from '@codemirror/lang-sql';
import { bracketMatching } from '@codemirror/language';
import { Annotation, Compartment, EditorState, Prec, type Extension } from '@codemirror/state';
import { EditorView, keymap, lineNumbers } from '@codemirror/view';
import { useEffect, useRef } from 'react';

import type { DatabaseSchemaResult } from '@/shared/schema';

import { dialectNameOf, sqlSchemaOf, type SqlDialectName } from '../domain/sql-completion';
import styles from './sql-editor.module.scss';
import { sqlEditorTheme } from './sql-editor-theme';

interface SqlEditorProps {
  value: string;
  onChange: (value: string) => void;
  /** Ctrl/⌘ + Enter, como em qualquer cliente de SQL. */
  onRun: () => void;
  /** O motor do banco escolhe o dialeto (palavras e aspas); o esquema alimenta o autocompletar. */
  engine: string;
  schema: DatabaseSchemaResult | null;
  disabled?: boolean;
}

const DIALECTS = {
  postgresql: PostgreSQL,
  mysql: MySQL,
  mariadb: MariaSQL,
  mssql: MSSQL,
  sqlite: SQLite
} satisfies Record<SqlDialectName, typeof PostgreSQL>;

const language = new Compartment();
const editable = new Compartment();
/** Marca a troca de texto que veio de fora (consulta salva, tabela aberta) para não voltar como se fosse digitada. */
const external = Annotation.define<boolean>();

function languageOf(engine: string, schema: DatabaseSchemaResult | null): Extension {
  const name = dialectNameOf(engine);
  return sql({
    dialect: name ? DIALECTS[name] : StandardSQL,
    schema: sqlSchemaOf(schema),
    upperCaseKeywords: true
  });
}

const editableOf = (disabled: boolean): Extension => [
  EditorView.editable.of(!disabled),
  EditorState.readOnly.of(disabled),
  EditorView.contentAttributes.of({ 'aria-disabled': String(disabled) })
];

/**
 * O campo onde a consulta é escrita: CodeMirror 6 com realce do dialeto do banco, autocompletar com as tabelas e colunas do
 * esquema e Ctrl/⌘ + Enter para executar. O Tab continua saindo do campo, para quem navega pelo teclado.
 */
export function SqlEditor({ value, onChange, onRun, engine, schema, disabled = false }: SqlEditorProps) {
  const host = useRef<HTMLDivElement>(null);
  const view = useRef<EditorView | null>(null);
  // O editor nasce uma vez; o que muda depois chega por estas referências e pelas trocas de configuração abaixo.
  const latest = useRef({ value, onChange, onRun, engine, schema, disabled });
  useEffect(() => {
    latest.current = { value, onChange, onRun, engine, schema, disabled };
  });

  useEffect(() => {
    const parent = host.current;
    if (!parent) return;
    const initial = latest.current;
    const editor = new EditorView({
      parent,
      state: EditorState.create({
        doc: initial.value,
        extensions: [
          Prec.highest(
            keymap.of([
              {
                key: 'Mod-Enter',
                preventDefault: true,
                run: () => {
                  if (latest.current.disabled) return false;
                  latest.current.onRun();
                  return true;
                }
              }
            ])
          ),
          history(),
          lineNumbers(),
          bracketMatching(),
          closeBrackets(),
          autocompletion(),
          keymap.of([...closeBracketsKeymap, ...completionKeymap, ...historyKeymap, ...defaultKeymap]),
          EditorView.contentAttributes.of({ 'aria-label': 'SQL (somente leitura)', 'aria-multiline': 'true' }),
          EditorView.updateListener.of((update) => {
            if (!update.docChanged || update.transactions.some((transaction) => transaction.annotation(external))) {
              return;
            }
            latest.current.onChange(update.state.doc.toString());
          }),
          language.of(languageOf(initial.engine, initial.schema)),
          editable.of(editableOf(initial.disabled)),
          sqlEditorTheme
        ]
      })
    });
    view.current = editor;
    return () => {
      editor.destroy();
      view.current = null;
    };
  }, []);

  useEffect(() => {
    const editor = view.current;
    if (editor && editor.state.doc.toString() !== value) {
      editor.dispatch({
        changes: { from: 0, to: editor.state.doc.length, insert: value },
        annotations: external.of(true)
      });
    }
  }, [value]);

  useEffect(() => {
    view.current?.dispatch({ effects: language.reconfigure(languageOf(engine, schema)) });
  }, [engine, schema]);

  useEffect(() => {
    view.current?.dispatch({ effects: editable.reconfigure(editableOf(disabled)) });
  }, [disabled]);

  return <div ref={host} className={styles.editor} data-disabled={disabled || undefined} />;
}
