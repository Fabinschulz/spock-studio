import { beforeEach, describe, expect, it } from 'vitest';

import { createConversationStore } from './conversation-store';

const waiting = {
  text: 'Liste as tarefas',
  capabilityId: 'management.open_items',
  bootId: 'b-1',
  blocker: 'integration' as const,
  since: Date.now()
};

describe('createConversationStore', () => {
  beforeEach(() => window.localStorage.clear());

  it('devolve a mesma conversa para o mesmo projeto e uma própria para cada outro', () => {
    const store = createConversationStore();

    expect(store.forProject('p-1')).toBe(store.forProject('p-1'));
    expect(store.forProject('p-1')).not.toBe(store.forProject('p-2'));
    expect(store.forProject(null)).toBe(store.forProject(null));
  });

  it('o rascunho e a seleção de um projeto não vazam para o outro', () => {
    const store = createConversationStore();
    store.forProject('p-1').draft.set('um rascunho');
    store.forProject('p-1').selection.set(new Set(['jira:ESM-1']));

    expect(store.forProject('p-2').draft.get()).toBe('');
    expect([...store.forProject('p-2').selection.get()]).toEqual([]);
  });

  it('o plano aberto e a prévia da tarefa também são de cada projeto', () => {
    const store = createConversationStore();
    store.forProject('p-1').taskView.set({ planOpen: true, previewKey: 'jira:ESM-1' });

    expect(store.forProject('p-1').taskView.get()).toEqual({ planOpen: true, previewKey: 'jira:ESM-1' });
    expect(store.forProject('p-2').taskView.get()).toEqual({ planOpen: false, previewKey: null });
  });

  it('a espera é guardada e uma conversa nova do mesmo projeto a encontra', () => {
    const first = createConversationStore();
    first.forProject('p-1').awaiting.set(waiting);

    const afterRestart = createConversationStore();

    expect(afterRestart.forProject('p-1').awaiting.get()).toEqual(waiting);
  });

  it('sem projeto a espera não é guardada em lugar nenhum', () => {
    createConversationStore().forProject(null).awaiting.set(waiting);

    expect(createConversationStore().forProject(null).awaiting.get()).toBeNull();
  });
});
