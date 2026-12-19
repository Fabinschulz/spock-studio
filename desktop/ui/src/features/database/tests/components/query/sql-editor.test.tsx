import { currentCompletions } from '@codemirror/autocomplete';
import { EditorView } from '@codemirror/view';
import { render, screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { describe, expect, it, vi } from 'vitest';

import type { DatabaseSchemaResult } from '@/shared/schema';
import { expectNoA11yViolations } from '@/test/a11y';
import { editorText, writeInEditor } from '@/test/code-editor';

import { SqlEditor } from '../../../components/query/sql-editor';

const column = (name: string) => ({ name, type: 'text', nullable: false, primaryKey: false });

const schema: DatabaseSchemaResult = {
  tables: [
    { name: 'clientes', columns: [column('id'), column('nome')], rowEstimate: null, sizeBytes: null },
    { name: 'pedidos', columns: [column('id'), column('cliente_id')], rowEstimate: null, sizeBytes: null }
  ],
  indexes: [],
  relations: []
};

function setup(props: Partial<Parameters<typeof SqlEditor>[0]> = {}) {
  const onChange = vi.fn();
  const onRun = vi.fn();
  const utils = render(
    <SqlEditor value="SELECT 1" onChange={onChange} onRun={onRun} engine="postgres" schema={schema} {...props} />
  );
  const label = props.disabled ? 'SQL (somente leitura)' : 'Consulta SQL';
  return { onChange, onRun, ...utils, editor: screen.getByLabelText(label) };
}

describe('SqlEditor', () => {
  it('mostra o texto recebido num campo com nome acessível', () => {
    const { editor } = setup({ value: 'SELECT nome FROM clientes' });

    expect(editor).toHaveAttribute('role', 'textbox');
    expect(editorText(editor)).toBe('SELECT nome FROM clientes');
  });

  it('avisa cada mudança digitada', () => {
    const { editor, onChange } = setup();

    writeInEditor(editor, 'SELECT 2');

    expect(onChange).toHaveBeenCalledWith('SELECT 2');
  });

  it('acompanha o texto que vem de fora sem devolvê-lo como se fosse digitado', () => {
    const { editor, onChange, rerender, onRun } = setup();

    rerender(
      <SqlEditor value="SELECT * FROM pedidos" onChange={onChange} onRun={onRun} engine="postgres" schema={schema} />
    );

    expect(editorText(editor)).toBe('SELECT * FROM pedidos');
    expect(onChange).not.toHaveBeenCalled();
  });

  it('Ctrl + Enter executa', async () => {
    const user = userEvent.setup();
    const { editor, onRun } = setup();

    await user.click(editor);
    await user.keyboard('{Control>}{Enter}{/Control}');

    expect(onRun).toHaveBeenCalledTimes(1);
  });

  it('desabilitado não edita nem executa', async () => {
    const user = userEvent.setup();
    const { editor, onRun } = setup({ disabled: true });

    expect(editor).toHaveAttribute('contenteditable', 'false');
    expect(editor).toHaveAttribute('aria-disabled', 'true');
    await user.click(editor);
    await user.keyboard('{Control>}{Enter}{/Control}');
    expect(onRun).not.toHaveBeenCalled();
  });

  it('reabilitar devolve a edição', () => {
    const { editor, rerender, onChange, onRun } = setup({ disabled: true });

    rerender(<SqlEditor value="SELECT 1" onChange={onChange} onRun={onRun} engine="postgres" schema={schema} />);

    expect(editor).toHaveAttribute('contenteditable', 'true');
  });

  it('oferece as tabelas do esquema ao autocompletar', async () => {
    const { editor } = setup({ value: '' });

    writeInEditor(editor, 'SELECT * FROM cli');

    const view = EditorView.findFromDOM(editor.closest<HTMLElement>('.cm-editor')!)!;
    await waitFor(() => {
      expect(currentCompletions(view.state).map((completion) => completion.label)).toContain('clientes');
    });
    expect(currentCompletions(view.state).map((completion) => completion.label)).not.toContain('pedidos');
  });

  it('não tem violações de acessibilidade', async () => {
    const { container } = setup();

    await expectNoA11yViolations(container);
  });
});
