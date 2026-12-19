import { render, screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { describe, expect, it, vi } from 'vitest';

import { AppProviders } from '@/shared/components';
import type { WorkspaceSessionSummary } from '@/shared/schema';
import { expectNoA11yViolations } from '@/test/a11y';

import type { WorkspaceSessionApi } from '../../service/workspace-session-api';
import { ConversationList } from '../../components/conversation-list';

const summary = (
  sessionId: string,
  title: string,
  extra: Partial<WorkspaceSessionSummary> = {}
): WorkspaceSessionSummary => ({
  sessionId,
  title,
  named: false,
  createdAt: '2026-12-16T10:00:00Z',
  updatedAt: '2026-12-16T10:00:00Z',
  archivedAt: null,
  messageCount: 2,
  ...extra
});

function fakeApi(initial: WorkspaceSessionSummary[]) {
  let sessions = [...initial];
  const api = {
    list: vi.fn(async (_projectId: string, options: { query?: string; includeArchived?: boolean } = {}) =>
      sessions.filter(
        (item) =>
          (options.includeArchived || !item.archivedAt) &&
          (!options.query || item.title.toLowerCase().includes(options.query.toLowerCase()))
      )
    ),
    rename: vi.fn(async (_projectId: string, sessionId: string, title: string) => {
      sessions = sessions.map((item) => (item.sessionId === sessionId ? { ...item, title, named: true } : item));
      return {} as never;
    }),
    archive: vi.fn(async (_projectId: string, sessionId: string, archived: boolean) => {
      sessions = sessions.map((item) =>
        item.sessionId === sessionId ? { ...item, archivedAt: archived ? '2026-12-16T11:00:00Z' : null } : item
      );
      return {} as never;
    }),
    remove: vi.fn(async (_projectId: string, sessionId: string) => {
      sessions = sessions.filter((item) => item.sessionId !== sessionId);
      return true;
    })
  };
  return api as typeof api & WorkspaceSessionApi;
}

function renderList(api: WorkspaceSessionApi, handlers: { onSelect?: () => void; onRemoved?: () => void } = {}) {
  const onSelect = vi.fn(handlers.onSelect);
  const onRemoved = vi.fn(handlers.onRemoved);
  render(
    <AppProviders>
      <ConversationList
        api={api}
        projectId="p-1"
        currentSessionId="workspace"
        onSelect={onSelect}
        onRemoved={onRemoved}
      />
    </AppProviders>
  );
  return { onSelect, onRemoved };
}

describe('ConversationList · conversas do projeto', () => {
  it('lista as conversas, marca a aberta e retoma a escolhida', async () => {
    const api = fakeApi([
      summary('ses-000000000001', 'Riscos da migração'),
      summary('workspace', 'Quais tecnologias?')
    ]);
    const { onSelect } = renderList(api);

    const current = await screen.findByRole('button', { name: /^Quais tecnologias\?/ });
    expect(current).toHaveAttribute('aria-current', 'true');

    await userEvent.click(screen.getByRole('button', { name: /^Riscos da migração/ }));
    expect(onSelect).toHaveBeenCalledWith('ses-000000000001');
  });

  it('busca pelo texto e mostra as arquivadas só quando a pessoa pede', async () => {
    const api = fakeApi([
      summary('ses-000000000001', 'Riscos da migração'),
      summary('ses-000000000002', 'Deploy antigo', { archivedAt: '2026-12-10T10:00:00Z' })
    ]);
    renderList(api);
    await screen.findByRole('button', { name: /^Riscos da migração/ });
    expect(screen.queryByRole('button', { name: /^Deploy antigo/ })).not.toBeInTheDocument();

    await userEvent.click(screen.getByRole('checkbox', { name: 'Mostrar arquivadas' }));
    expect(await screen.findByRole('button', { name: /^Deploy antigo/ })).toHaveTextContent('arquivada');

    await userEvent.type(screen.getByRole('searchbox', { name: 'Buscar nas conversas' }), 'riscos');
    await waitFor(() => expect(screen.queryByRole('button', { name: /^Deploy antigo/ })).not.toBeInTheDocument());
    expect(api.list).toHaveBeenLastCalledWith('p-1', { query: 'riscos', includeArchived: true });
  });

  it('renomeia pelo menu de ações', async () => {
    const api = fakeApi([summary('ses-000000000001', 'Riscos da migração')]);
    renderList(api);

    await userEvent.click(await screen.findByRole('button', { name: 'Ações de Riscos da migração' }));
    await userEvent.click(screen.getByRole('menuitem', { name: 'Renomear' }));
    const field = screen.getByRole('textbox', { name: 'Nome da conversa' });
    await userEvent.type(field, 'Plano de migração{Enter}');

    expect(api.rename).toHaveBeenCalledWith('p-1', 'ses-000000000001', 'Plano de migração');
    expect(await screen.findByRole('button', { name: /^Plano de migração/ })).toBeInTheDocument();
  });

  it('arquivar tira da lista sem apagar', async () => {
    const api = fakeApi([summary('ses-000000000001', 'Riscos da migração')]);
    renderList(api);

    await userEvent.click(await screen.findByRole('button', { name: 'Ações de Riscos da migração' }));
    await userEvent.click(screen.getByRole('menuitem', { name: 'Arquivar' }));

    expect(api.archive).toHaveBeenCalledWith('p-1', 'ses-000000000001', true);
    expect(api.remove).not.toHaveBeenCalled();
    expect(await screen.findByText('Ainda não há conversas neste projeto.')).toBeInTheDocument();
  });

  it('excluir pede confirmação, começa na opção segura e só então apaga', async () => {
    const api = fakeApi([summary('ses-000000000001', 'Riscos da migração')]);
    const { onRemoved } = renderList(api);

    await userEvent.click(await screen.findByRole('button', { name: 'Ações de Riscos da migração' }));
    await userEvent.click(screen.getByRole('menuitem', { name: 'Excluir' }));

    const confirm = screen.getByRole('group', { name: 'Excluir Riscos da migração' });
    expect(confirm).toHaveTextContent('não dá para desfazer');
    expect(within(confirm).getByRole('button', { name: 'Manter' })).toHaveFocus();
    expect(api.remove).not.toHaveBeenCalled();

    await userEvent.click(within(confirm).getByRole('button', { name: 'Excluir' }));

    expect(api.remove).toHaveBeenCalledWith('p-1', 'ses-000000000001');
    expect(onRemoved).toHaveBeenCalledWith('ses-000000000001');
  });

  it('não tem violações estruturais de acessibilidade', async () => {
    renderList(fakeApi([summary('ses-000000000001', 'Riscos da migração')]));
    await screen.findByRole('button', { name: /^Riscos da migração/ });

    await expectNoA11yViolations(document.body);
  });
});
