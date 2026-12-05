import { EditorView } from '@codemirror/view';

/**
 * O CodeMirror guarda o texto no próprio estado, não no DOM: digitar com o user-event não o alcança no jsdom. Estes
 * auxiliares falam com o editor pelo mesmo caminho que o teclado usaria (uma transação).
 */
function viewOf(content: HTMLElement): EditorView {
  const view = EditorView.findFromDOM(content.closest<HTMLElement>('.cm-editor') ?? content);
  if (!view) throw new Error('O elemento não pertence a um editor CodeMirror.');
  return view;
}

export function editorText(content: HTMLElement): string {
  return viewOf(content).state.doc.toString();
}

/** Troca o texto inteiro, como quem seleciona tudo e digita por cima. */
export function writeInEditor(content: HTMLElement, text: string): void {
  const view = viewOf(content);
  view.dispatch({
    changes: { from: 0, to: view.state.doc.length, insert: text },
    selection: { anchor: text.length },
    userEvent: 'input.type'
  });
}
