import { beforeEach, describe, expect, it } from 'vitest';

import { createConversationStore } from '../../domain/conversation-store';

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

  it('o ciclo acompanhado, o pedido da tarefa e o rascunho voltam depois de fechar o aplicativo', () => {
    const first = createConversationStore().forProject('p-1');
    first.followedCycle.set({ targets: [{ key: 'APP-1', blockedBy: null }], active: 'APP-1', runId: 'run-1' });
    first.taskRequest.set({ goal: 'Atuar na tarefa APP-2', taskType: 'Story', bootId: 'b-1' });
    first.cycleOwner.set('ses-1');
    first.draft.set('Liste as tarefas');

    const afterRestart = createConversationStore().forProject('p-1');

    expect(afterRestart.followedCycle.get()).toEqual({
      targets: [{ key: 'APP-1', blockedBy: null }],
      active: 'APP-1',
      runId: 'run-1'
    });
    expect(afterRestart.taskRequest.get()).toEqual({ goal: 'Atuar na tarefa APP-2', taskType: 'Story', bootId: 'b-1' });
    expect(afterRestart.cycleOwner.get()).toBe('ses-1');
    expect(afterRestart.draft.get()).toBe('Liste as tarefas');
    expect(createConversationStore().forProject('p-2').followedCycle.get()).toBeNull();
  });

  it('fechar o acompanhamento, enviar o pedido e limpar o campo também limpam o que foi guardado', () => {
    const first = createConversationStore().forProject('p-1');
    first.followedCycle.set({ targets: [{ key: 'APP-1', blockedBy: null }], active: 'APP-1' });
    first.taskRequest.set({ goal: 'Atuar' });
    first.draft.set('texto');

    first.followedCycle.set(null);
    first.taskRequest.set(null);
    first.draft.set('   ');

    const afterRestart = createConversationStore().forProject('p-1');
    expect(afterRestart.followedCycle.get()).toBeNull();
    expect(afterRestart.taskRequest.get()).toBeNull();
    expect(afterRestart.draft.get()).toBe('');
  });

  it('o que está guardado estragado não derruba a conversa: ela abre vazia', () => {
    window.localStorage.setItem('spock.home.cycle', '{"p-1":{"savedAt":1,"value":');
    window.localStorage.setItem('spock.home.draft', '[1]');
    window.localStorage.setItem(
      'spock.home.task-request',
      JSON.stringify({ 'p-1': { savedAt: Date.now(), value: 7 } })
    );

    const conversation = createConversationStore().forProject('p-1');

    expect(conversation.followedCycle.get()).toBeNull();
    expect(conversation.taskRequest.get()).toBeNull();
    expect(conversation.draft.get()).toBe('');
    expect(conversation.closedCycles.get()).toEqual({});
  });

  it('sem projeto nada vai para o armazenamento', () => {
    const none = createConversationStore().forProject(null);
    none.draft.set('texto');
    none.followedCycle.set({ targets: [{ key: 'APP-1', blockedBy: null }], active: 'APP-1' });

    expect(window.localStorage.getItem('spock.home.draft')).toBeNull();
    expect(window.localStorage.getItem('spock.home.cycle')).toBeNull();
  });
});
