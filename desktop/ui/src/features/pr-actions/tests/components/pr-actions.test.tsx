import confirmComment from '@contracts/fixtures/golden/pr-ops-confirm-comment.json';
import confirmCreate from '@contracts/fixtures/golden/pr-ops-confirm-create.json';
import prepareComment from '@contracts/fixtures/golden/pr-ops-prepare-comment.json';
import prepareMerge from '@contracts/fixtures/golden/pr-ops-prepare-merge.json';
import { cleanup, render, screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { afterEach, describe, expect, it } from 'vitest';

import { EngineError, type EngineClient } from '@/shared/api';
import { AppProviders } from '@/shared/components';
import { expectNoA11yViolations } from '@/test/a11y';

import { CreatePullRequestAction, PullRequestActions } from '../../components/pr-actions';

type Params = Record<string, unknown>;
type Responder = (method: string, params: Params) => unknown;

// Responde com o que o motor respondeu de verdade a um provedor FALSO (fixtures geradas pelo motor): nada aqui foi provado contra o GitHub real.
function fakeEngine(respond: Responder) {
  const calls: { method: string; params: Params }[] = [];
  const client = {
    async request(method: string, params: Params, schema: { parse: (value: unknown) => unknown }) {
      calls.push({ method, params });
      return schema.parse(respond(method, params));
    },
    async onEvent() {
      return () => undefined;
    }
  } as unknown as EngineClient;
  return { client, calls };
}

const writes = <T extends { method: string }>(calls: T[]) =>
  calls.filter((call) => call.method === 'management.pullrequest.confirm');

/** O motor devolve o texto que recebeu: a revisão mostra exatamente o que seguirá ao provedor. */
function standard(extra?: Responder): Responder {
  return (method, params) => {
    const custom = extra?.(method, params);
    if (custom !== undefined) return custom;
    if (method === 'management.pullrequest.prepare') {
      const action = params.action as string;
      if (action === 'merge') return prepareMerge;
      return {
        proposal: {
          ...prepareComment.proposal,
          action,
          content: { ...prepareComment.proposal.content, text: (params.body as string | undefined) ?? null },
          distinction:
            action === 'approve'
              ? 'Registra a SUA aprovação do pull request no provedor. Não é aprovar a avaliação do Spock e não faz o merge.'
              : prepareComment.proposal.distinction
        }
      };
    }
    if (method === 'management.pullrequest.confirm')
      return {
        result: {
          ...confirmComment.result,
          action: params.action,
          ...(params.action === 'merge'
            ? { state: 'merged', mergeSha: 'abc123abc123abc123abc123abc123abc123abc1' }
            : {})
        }
      };
    if (method === 'management.pullrequest.cancel') return { revoked: true };
    throw new Error(`Método inesperado: ${method}`);
  };
}

function setup(respond: Responder, onDone?: () => void) {
  const engine = fakeEngine(respond);
  render(
    <AppProviders>
      <PullRequestActions
        client={engine.client}
        projectId="p-000000000000"
        number={7}
        title="Frete com desconto"
        text="Aplica o desconto antes do imposto."
        onDone={onDone}
      />
    </AppProviders>
  );
  return { ...engine, user: userEvent.setup() };
}

afterEach(cleanup);

describe('PullRequestActions', () => {
  it('separa os botões e diz que aprovar o PR não aprova a avaliação do Spock nem mescla', () => {
    setup(standard());

    expect(screen.getByText(/Aprovar o pull request aqui não aprova a avaliação do Spock/)).toBeInTheDocument();
    const onPr = screen.getByRole('group', { name: 'Escrever no pull request' });
    for (const name of [
      'Editar título e descrição',
      'Comentar',
      'Aprovar PR no provedor',
      'Pedir alterações no provedor'
    ]) {
      expect(within(onPr).getByRole('button', { name })).toBeInTheDocument();
    }
    expect(within(onPr).queryByRole('button', { name: 'Mesclar PR' })).not.toBeInTheDocument();
    expect(
      within(screen.getByRole('group', { name: 'Mesclar' })).getByRole('button', { name: 'Mesclar PR' })
    ).toBeInTheDocument();
  });

  it('comentar revisa primeiro (nada é enviado), mostra o texto exato e só então publica', async () => {
    const { user, calls } = setup(standard());

    await user.click(screen.getByRole('button', { name: 'Comentar' }));
    const dialog = await screen.findByRole('dialog', { name: 'Comentar no pull request' });
    expect(within(dialog).queryByRole('button', { name: 'Publicar o comentário no provedor' })).not.toBeInTheDocument();
    expect(within(dialog).getByRole('button', { name: 'Revisar antes de enviar' })).toBeDisabled();

    await user.type(within(dialog).getByRole('textbox', { name: /Comentário/ }), 'Conferi o frete.');
    await user.click(within(dialog).getByRole('button', { name: 'Revisar antes de enviar' }));

    expect(await within(dialog).findByTestId('pr-sent-text')).toHaveTextContent('Conferi o frete.');
    expect(within(dialog).getByRole('list', { name: 'Pré-condições' })).toBeInTheDocument();
    expect(within(dialog).getByText(/vale até .* e só pode ser usada uma vez/)).toBeInTheDocument();
    expect(calls.map((call) => call.method)).toEqual(['management.pullrequest.prepare']);
    expect(calls[0]!.params).toMatchObject({ action: 'comment', number: 7, body: 'Conferi o frete.', actor: 'person' });

    await user.click(within(dialog).getByRole('button', { name: 'Publicar o comentário no provedor' }));

    expect(await within(dialog).findByText(/Comentário publicado no pull request #7/)).toBeInTheDocument();
    const [confirm] = writes(calls);
    expect(confirm!.params).toMatchObject({
      action: 'comment',
      number: 7,
      actor: 'person',
      confirmationId: prepareComment.proposal.confirmationId,
      contentHash: prepareComment.proposal.contentHash
    });
  });

  it('mudar o texto depois da revisão invalida a confirmação até revisar de novo', async () => {
    const { user, calls } = setup(standard());
    await user.click(screen.getByRole('button', { name: 'Comentar' }));
    const dialog = await screen.findByRole('dialog', { name: 'Comentar no pull request' });
    const box = within(dialog).getByRole('textbox', { name: /Comentário/ });
    await user.type(box, 'Primeira versão.');
    await user.click(within(dialog).getByRole('button', { name: 'Revisar antes de enviar' }));
    await within(dialog).findByTestId('pr-sent-text');

    await user.type(box, ' Mais uma frase.');

    expect(within(dialog).getByText(/Você mudou o conteúdo depois da revisão/)).toBeInTheDocument();
    expect(within(dialog).getByRole('button', { name: 'Publicar o comentário no provedor' })).toBeDisabled();
    await user.click(within(dialog).getByRole('button', { name: 'Revisar de novo' }));
    await waitFor(() => expect(within(dialog).getByTestId('pr-sent-text')).toHaveTextContent('Mais uma frase.'));
    expect(within(dialog).getByRole('button', { name: 'Publicar o comentário no provedor' })).toBeEnabled();
    expect(writes(calls)).toHaveLength(0);
  });

  it('aprovar o PR só prepara a aprovação: não mescla e não é a aprovação da avaliação do Spock', async () => {
    const { user, calls } = setup(standard());

    await user.click(screen.getByRole('button', { name: 'Aprovar PR no provedor' }));
    const dialog = await screen.findByRole('dialog', { name: 'Aprovar o pull request no provedor' });
    await within(dialog).findByRole('list', { name: 'Pré-condições' });

    expect(within(dialog).getAllByText(/Não é aprovar a avaliação do Spock e não faz o merge/).length).toBeGreaterThan(
      0
    );
    await user.click(within(dialog).getByRole('button', { name: 'Aprovar o pull request no provedor' }));
    await within(dialog).findByText(/Você aprovou o pull request #7/);

    expect(calls.map((call) => [call.method, call.params.action])).toEqual([
      ['management.pullrequest.prepare', 'approve'],
      ['management.pullrequest.confirm', 'approve']
    ]);
    expect(within(dialog).getByText(/A avaliação do Spock e o merge continuam como estavam/)).toBeInTheDocument();
  });

  it('mesclar tem diálogo próprio, resumo, aviso e uma caixa de ciência antes de liberar o botão', async () => {
    const { user, calls } = setup(standard());

    await user.click(screen.getByRole('button', { name: 'Mesclar PR' }));
    const dialog = await screen.findByRole('dialog', { name: 'Mesclar o pull request' });
    const confirm = await within(dialog).findByRole('button', { name: 'Mesclar agora' });

    expect(within(dialog).getByLabelText('Resumo do merge')).toHaveTextContent('squash');
    expect(within(dialog).getByLabelText('Resumo do merge')).toHaveTextContent('dev-bia');
    expect(
      within(dialog).getAllByText(/diferente de aprovar o pull request e de aprovar a avaliação do Spock/).length
    ).toBeGreaterThan(0);
    expect(confirm).toBeDisabled();
    expect(writes(calls)).toHaveLength(0);

    await user.click(within(dialog).getByRole('checkbox', { name: /Spock não desfaz o merge/ }));
    expect(confirm).toBeEnabled();
    await user.click(confirm);

    await within(dialog).findByText(/Pull request #7 em acme\/app mesclado/);
    expect(calls.map((call) => [call.method, call.params.action])).toEqual([
      ['management.pullrequest.prepare', 'merge'],
      ['management.pullrequest.confirm', 'merge']
    ]);
  });

  it('pré-condição bloqueada mostra o motivo e não deixa confirmar', async () => {
    const blocked = structuredClone(prepareMerge);
    blocked.proposal.canConfirm = false;
    (blocked.proposal as { confirmationId: string | null }).confirmationId = null;
    blocked.proposal.preconditions[6] = {
      id: 'checks',
      label: 'Checks passaram',
      status: 'pending',
      detail: '1 check(s) ainda rodando: ci.'
    };
    const { user, calls } = setup(
      standard((method) => (method === 'management.pullrequest.prepare' ? blocked : undefined))
    );

    await user.click(screen.getByRole('button', { name: 'Mesclar PR' }));
    const dialog = await screen.findByRole('dialog', { name: 'Mesclar o pull request' });

    expect(await within(dialog).findByText('Pendente')).toBeInTheDocument();
    expect(within(dialog).getByText(/1 check\(s\) ainda rodando: ci\./)).toBeInTheDocument();
    expect(within(dialog).getByText(/não é possível confirmar/)).toBeInTheDocument();
    expect(within(dialog).getByRole('button', { name: 'Mesclar agora' })).toBeDisabled();
    expect(writes(calls)).toHaveLength(0);
  });

  it('se o provedor recusar, mostra o motivo, não repete sozinho e exige nova revisão', async () => {
    const { user, calls } = setup(
      standard((method) => {
        if (method === 'management.pullrequest.confirm')
          throw new EngineError('PR_CONFIRMATION_EXPIRED', 'A confirmação expirou. Revise de novo para continuar.');
        return undefined;
      })
    );
    await user.click(screen.getByRole('button', { name: 'Aprovar PR no provedor' }));
    const dialog = await screen.findByRole('dialog', { name: 'Aprovar o pull request no provedor' });
    await user.click(await within(dialog).findByRole('button', { name: 'Aprovar o pull request no provedor' }));

    expect(await within(dialog).findByRole('alert')).toHaveTextContent('A confirmação expirou');
    expect(within(dialog).getByText(/a confirmação desta revisão não vale mais/)).toBeInTheDocument();
    expect(
      within(dialog).queryByRole('button', { name: 'Aprovar o pull request no provedor' })
    ).not.toBeInTheDocument();
    expect(writes(calls)).toHaveLength(1);

    await user.click(within(dialog).getByRole('button', { name: 'Revisar de novo' }));
    expect(await within(dialog).findByRole('button', { name: 'Aprovar o pull request no provedor' })).toBeEnabled();
    expect(calls.filter((call) => call.method === 'management.pullrequest.prepare')).toHaveLength(2);
  });

  it('cancelar descarta a confirmação aberta e não escreve nada', async () => {
    const { user, calls } = setup(standard());
    await user.click(screen.getByRole('button', { name: 'Aprovar PR no provedor' }));
    const dialog = await screen.findByRole('dialog', { name: 'Aprovar o pull request no provedor' });
    await within(dialog).findByRole('list', { name: 'Pré-condições' });

    await user.click(within(dialog).getByRole('button', { name: 'Cancelar' }));

    await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument());
    expect(calls.map((call) => call.method)).toEqual([
      'management.pullrequest.prepare',
      'management.pullrequest.cancel'
    ]);
    expect(calls[1]!.params).toMatchObject({ confirmationId: prepareComment.proposal.confirmationId });
    expect(writes(calls)).toHaveLength(0);
  });

  it('o diálogo não tem violações de acessibilidade e mantém o foco dentro dele', async () => {
    const { user } = setup(standard());
    await user.click(screen.getByRole('button', { name: 'Comentar' }));
    const dialog = await screen.findByRole('dialog', { name: 'Comentar no pull request' });

    await expectNoA11yViolations(dialog);
    await user.tab();
    expect(dialog.contains(document.activeElement)).toBe(true);
    await user.keyboard('{Escape}');
    await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument());
  });
});

describe('CreatePullRequestAction', () => {
  it('cria a partir de um rascunho do Spock, editável, e só envia depois da confirmação', async () => {
    const proposal = {
      ...prepareComment.proposal,
      action: 'create',
      generated: true,
      taskId: 'tsk-000000000000',
      target: { number: null, url: null, head: 'feat/frete', base: 'main', title: null, state: null },
      content: {
        title: 'ABC-1: frete com desconto',
        text: 'Aplica o desconto antes do imposto.',
        draft: false,
        mergeMethod: null
      }
    };
    const engine = fakeEngine((method) => {
      if (method === 'management.pullrequest.prepare') return { proposal };
      if (method === 'management.pullrequest.confirm') return confirmCreate;
      throw new Error(`Método inesperado: ${method}`);
    });
    const done: string[] = [];
    render(
      <AppProviders>
        <CreatePullRequestAction
          client={engine.client}
          projectId="p-000000000000"
          taskId="tsk-000000000000"
          head="feat/frete"
          onDone={() => done.push('ok')}
        />
      </AppProviders>
    );
    const user = userEvent.setup();

    await user.click(screen.getByRole('button', { name: 'Criar PR' }));
    const dialog = await screen.findByRole('dialog', { name: 'Criar pull request no provedor' });

    expect(await within(dialog).findByText(/Rascunho montado pelo Spock/)).toBeInTheDocument();
    expect(within(dialog).getByRole('textbox', { name: 'Título' })).toHaveValue('ABC-1: frete com desconto');
    expect(engine.calls[0]!.params).toMatchObject({
      action: 'create',
      head: 'feat/frete',
      taskId: 'tsk-000000000000',
      draft: false
    });
    expect(engine.calls[0]!.params).not.toHaveProperty('title');
    expect(writes(engine.calls)).toHaveLength(0);

    await user.click(within(dialog).getByRole('button', { name: 'Criar o pull request no provedor' }));

    expect(await within(dialog).findByText(/Pull request #1 em acme\/app criado no provedor/)).toBeInTheDocument();
    expect(within(dialog).getByText(/passo do pull request no ciclo da tarefa foi concluído/)).toBeInTheDocument();
    expect(done).toEqual(['ok']);
  });
  // Defeito #4 da prova real: o botão só mandava a branch da tarefa e a pessoa não escolhia a base.
  describe('branch de destino (base)', () => {
    const createProposal = (base: string) => ({
      ...prepareComment.proposal,
      action: 'create',
      generated: false,
      taskId: 'tsk-000000000000',
      contentHash: `hash-para-${base}`,
      confirmationId: `prc-para-${base}`,
      target: { number: null, url: null, head: 'feat/frete', base, title: null, state: null },
      content: { title: 'ABC-1: frete', text: 'Corpo.', draft: false, mergeMethod: null }
    });

    function setupCreate(base?: string) {
      const engine = fakeEngine((method, params) => {
        if (method === 'management.pullrequest.prepare')
          return { proposal: createProposal((params.base as string) ?? 'main') };
        if (method === 'management.pullrequest.confirm') return confirmCreate;
        if (method === 'management.pullrequest.cancel') return { revoked: true };
        throw new Error(`Método inesperado: ${method}`);
      });
      render(
        <AppProviders>
          <CreatePullRequestAction
            client={engine.client}
            projectId="p-000000000000"
            taskId="tsk-000000000000"
            head="feat/frete"
            base={base}
          />
        </AppProviders>
      );
      return { ...engine, user: userEvent.setup() };
    }

    const prepares = (calls: { method: string; params: Params }[]) =>
      calls.filter((call) => call.method === 'management.pullrequest.prepare');

    it('abre com a base que o Spock conhece e a manda na revisão', async () => {
      const { user, calls } = setupCreate('develop');

      expect(screen.getByText(/para/)).toHaveTextContent('develop');
      await user.click(screen.getByRole('button', { name: 'Criar PR' }));
      const dialog = await screen.findByRole('dialog', { name: 'Criar pull request no provedor' });

      expect(within(dialog).getByRole('textbox', { name: /Branch de destino/ })).toHaveValue('develop');
      await waitFor(() => expect(prepares(calls)).toHaveLength(1));
      expect(prepares(calls)[0]!.params).toMatchObject({ action: 'create', head: 'feat/frete', base: 'develop' });
    });

    it('trocar a base invalida a revisão: só confirma depois de revisar de novo, e a confirmação segue o hash da base nova', async () => {
      const { user, calls } = setupCreate('main');
      await user.click(screen.getByRole('button', { name: 'Criar PR' }));
      const dialog = await screen.findByRole('dialog', { name: 'Criar pull request no provedor' });
      await within(dialog).findByRole('button', { name: 'Criar o pull request no provedor' });

      const field = within(dialog).getByRole('textbox', { name: /Branch de destino/ });
      await user.clear(field);
      await user.type(field, 'release/2026');

      expect(within(dialog).getByText(/Você mudou o conteúdo depois da revisão/)).toBeInTheDocument();
      expect(within(dialog).getByRole('button', { name: 'Criar o pull request no provedor' })).toBeDisabled();
      expect(writes(calls)).toHaveLength(0);

      await user.click(within(dialog).getByRole('button', { name: 'Revisar de novo' }));
      await waitFor(() => expect(prepares(calls)).toHaveLength(2));
      expect(prepares(calls)[1]!.params).toMatchObject({ base: 'release/2026' });
      await waitFor(() =>
        expect(within(dialog).getByRole('button', { name: 'Criar o pull request no provedor' })).toBeEnabled()
      );

      await user.click(within(dialog).getByRole('button', { name: 'Criar o pull request no provedor' }));
      await waitFor(() => expect(writes(calls)).toHaveLength(1));
      expect(writes(calls)[0]!.params).toMatchObject({
        action: 'create',
        confirmationId: 'prc-para-release/2026',
        contentHash: 'hash-para-release/2026'
      });
    });

    it('base em branco não é enviada: o motor usa a branch padrão do repositório', async () => {
      const { user, calls } = setupCreate(undefined);
      await user.click(screen.getByRole('button', { name: 'Criar PR' }));
      const dialog = await screen.findByRole('dialog', { name: 'Criar pull request no provedor' });
      await within(dialog).findByRole('button', { name: 'Criar o pull request no provedor' });

      expect(within(dialog).getByRole('textbox', { name: /Branch de destino/ })).toHaveValue('');
      expect(prepares(calls)[0]!.params).not.toHaveProperty('base');
    });
  });
});
