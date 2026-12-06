/**
 * O painel do item: `auto` abre acoplado e, quando ele flutuaria sobre o desenho (mapa estreito), fica recolhido para o item escolhido
 * continuar à vista; `open` e `closed` são a escolha explícita da pessoa.
 */
export type InspectorMode = 'auto' | 'open' | 'closed';

/** Se o painel aparece, dado o modo e se ele flutuaria sobre o mapa. */
export const inspectorShown = (mode: InspectorMode, floating: boolean): boolean =>
  mode === 'open' || (mode === 'auto' && !floating);

/**
 * O modo depois de escolher (ou soltar) um item. Sem escolha, ou escolhendo depois de recolher, volta a decidir sozinho; escolher com
 * o painel aberto não o fecha, para seguir uma relação dentro dele não o recolher.
 */
export const modeAfterSelect = (mode: InspectorMode, id: string | null): InspectorMode =>
  id === null || mode === 'closed' ? 'auto' : mode;
