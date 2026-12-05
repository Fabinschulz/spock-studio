import { HighlightStyle, syntaxHighlighting } from '@codemirror/language';
import { EditorView } from '@codemirror/view';
import { tags } from '@lezer/highlight';

// As cores vêm dos tokens da interface (`var(--…)`): o editor segue o tema sem uma paleta própria.
const highlight = HighlightStyle.define([
  { tag: [tags.keyword, tags.operatorKeyword], color: 'var(--color-primary-text)', fontWeight: '600' },
  { tag: [tags.string, tags.special(tags.string)], color: 'var(--color-success)' },
  { tag: [tags.number, tags.bool, tags.null], color: 'var(--tone-warning-fg)' },
  { tag: [tags.typeName, tags.standard(tags.name)], color: 'var(--tone-info-fg)' },
  { tag: [tags.lineComment, tags.blockComment], color: 'var(--color-text-subtle)', fontStyle: 'italic' },
  { tag: [tags.operator, tags.punctuation, tags.paren, tags.separator], color: 'var(--color-text-muted)' }
]);

const theme = EditorView.theme(
  {
    '&': {
      minHeight: '8rem',
      maxHeight: '40vh',
      border: 'var(--border-width) solid var(--color-border-field)',
      borderRadius: 'var(--radius-md)',
      background: 'var(--color-surface-sunken)',
      color: 'var(--color-text)',
      fontSize: 'var(--font-size-base)'
    },
    '&.cm-focused': { outline: '1px solid var(--color-focus)', outlineOffset: '1px' },
    '.cm-scroller': { overflow: 'auto', fontFamily: 'var(--font-mono)', lineHeight: '1.55' },
    '.cm-content': { padding: 'var(--space-3) 0', caretColor: 'var(--color-text)' },
    '.cm-line': { padding: '0 var(--space-3)' },
    '.cm-cursor': { borderLeftColor: 'var(--color-text)' },
    '.cm-gutters': {
      border: 'none',
      background: 'transparent',
      color: 'var(--color-text-subtle)'
    },
    '.cm-lineNumbers .cm-gutterElement': { padding: '0 var(--space-2) 0 var(--space-3)' },
    '&.cm-focused .cm-selectionBackground, .cm-selectionBackground, .cm-content ::selection': {
      background: 'var(--color-primary-subtle)'
    },
    '.cm-matchingBracket': { background: 'var(--color-primary-subtle)', outline: 'none' },
    '.cm-tooltip': {
      border: 'var(--border-width) solid var(--color-border)',
      borderRadius: 'var(--radius-md)',
      background: 'var(--color-surface-raised)',
      color: 'var(--color-text)',
      boxShadow: 'var(--shadow-raised)'
    },
    '.cm-tooltip-autocomplete > ul': { fontFamily: 'var(--font-mono)', fontSize: 'var(--font-size-sm)' },
    '.cm-tooltip-autocomplete > ul > li[aria-selected]': {
      background: 'var(--color-primary-subtle)',
      color: 'var(--color-text)'
    },
    '.cm-completionDetail': { color: 'var(--color-text-subtle)' }
  },
  { dark: true }
);

export const sqlEditorTheme = [theme, syntaxHighlighting(highlight)];
