import permissionRuleList from '@contracts/fixtures/permissions/rule-list.json';
import permissionRuleRevoke from '@contracts/fixtures/permissions/rule-revoke.json';
import { render, screen, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { describe, expect, it } from 'vitest';

import { EngineError, type EngineClient } from '@/shared/api';
import { AppProviders } from '@/shared/components';
import { expectNoA11yViolations } from '@/test/a11y';

import { PermissionRulesSection } from './components/permission-rules-section';

const PROJECT = 'p-aaaaaaaaaaaa';
const RULE_ID = permissionRuleList.rules[0]!.id;
const LABEL = 'Registrar a decisão de arquitetura em um arquivo novo do projeto';

type Calls = { method: string; params: Record<string, unknown> }[];

/** A lista só muda quando a revogação passa: é o que o motor faria. */
function clientFor(options: { listError?: Error; revokeError?: Error; rules?: unknown[] } = {}) {
  const calls: Calls = [];
  let rules = options.rules ?? permissionRuleList.rules;
  let listFailures = options.listError ? 1 : 0;
  const client: EngineClient = {
    async request(method, params, schema) {
      calls.push({ method, params });
      if (method === 'permission.rule.list') {
        if (listFailures > 0) {
          listFailures -= 1;
          throw options.listError;
        }
        return schema.parse({ rules });
      }
      if (method === 'permission.rule.revoke') {
        if (options.revokeError) throw options.revokeError;
        rules = [];
        return schema.parse(permissionRuleRevoke);
      }
      throw new Error(method);
    },
    async onEvent() {
      return () => undefined;
    }
  };
  return { client, calls };
}

const renderSection = (client: EngineClient) =>
  render(
    <AppProviders>
      <PermissionRulesSection client={client} projectId={PROJECT} />
    </AppProviders>
  );

describe('Projeto · aprovações automáticas', () => {
  it('lista as regras ativas do projeto com a frase do tipo de ação e passa no axe', async () => {
    const { client, calls } = clientFor();
    const { container } = renderSection(client);

    const list = await screen.findByRole('list', { name: 'Regras sempre permitir' });
    expect(within(list).getByText(LABEL)).toBeInTheDocument();
    expect(within(list).getByRole('button', { name: `Revogar a regra: ${LABEL}` })).toBeEnabled();
    expect(calls).toEqual([{ method: 'permission.rule.list', params: { projectId: PROJECT } }]);
    await expectNoA11yViolations(container);
  });

  it('um tipo que a tela ainda não conhece aparece como o motor mandou', async () => {
    const { client } = clientFor({
      rules: [{ ...permissionRuleList.rules[0], kind: 'file.write', scope: 'novo-escopo' }]
    });
    renderSection(client);

    expect(await screen.findByText('file.write (novo-escopo)')).toBeInTheDocument();
  });

  it('sem regra explica onde ela nasce, em vez de uma lista vazia', async () => {
    const { client } = clientFor({ rules: [] });
    renderSection(client);

    expect(await screen.findByRole('heading', { name: 'Nenhuma regra ainda' })).toBeInTheDocument();
    expect(screen.queryByRole('list', { name: 'Regras sempre permitir' })).not.toBeInTheDocument();
  });

  it('mostra o carregamento e, se a leitura falhar, o erro com nova tentativa que recupera a lista', async () => {
    const { client } = clientFor({ listError: new EngineError('PROJECT_NOT_AUTHORIZED', 'Projeto não autorizado.') });
    renderSection(client);

    expect(screen.getByText('Lendo as regras…')).toBeInTheDocument();
    expect(await screen.findByText('Projeto não autorizado.')).toBeInTheDocument();

    await userEvent.click(screen.getByRole('button', { name: 'Tentar de novo' }));

    expect(await screen.findByText(LABEL)).toBeInTheDocument();
  });

  it('pede confirmação antes de revogar, e manter não chama o motor', async () => {
    const { client, calls } = clientFor();
    renderSection(client);

    await userEvent.click(await screen.findByRole('button', { name: `Revogar a regra: ${LABEL}` }));
    const confirm = screen.getByRole('group', { name: `Revogar a regra: ${LABEL}` });
    expect(confirm).toHaveTextContent('voltam a esperar a sua aprovação');
    await userEvent.click(within(confirm).getByRole('button', { name: 'Manter' }));

    expect(screen.queryByRole('group')).not.toBeInTheDocument();
    expect(calls.some((call) => call.method === 'permission.rule.revoke')).toBe(false);
  });

  it('confirmada a revogação, chama o motor com o projeto e a regra, lê a lista de novo e avisa', async () => {
    const { client, calls } = clientFor();
    renderSection(client);

    await userEvent.click(await screen.findByRole('button', { name: `Revogar a regra: ${LABEL}` }));
    await userEvent.click(within(screen.getByRole('group')).getByRole('button', { name: 'Revogar' }));

    expect(await screen.findByText(/Regra revogada/)).toBeInTheDocument();
    expect(await screen.findByRole('heading', { name: 'Nenhuma regra ainda' })).toBeInTheDocument();
    expect(calls.map((call) => call.method)).toEqual([
      'permission.rule.list',
      'permission.rule.revoke',
      'permission.rule.list'
    ]);
    expect(calls[1]?.params).toEqual({ projectId: PROJECT, ruleId: RULE_ID });
  });

  it('se o motor recusar a revogação mostra o motivo e a regra continua na lista', async () => {
    const { client } = clientFor({
      revokeError: new EngineError('INVALID_PARAMS', 'Não há uma regra ativa com este identificador neste projeto.')
    });
    renderSection(client);

    await userEvent.click(await screen.findByRole('button', { name: `Revogar a regra: ${LABEL}` }));
    await userEvent.click(within(screen.getByRole('group')).getByRole('button', { name: 'Revogar' }));

    expect(await screen.findByText(/Não há uma regra ativa com este identificador/)).toBeInTheDocument();
    expect(screen.getByText(LABEL)).toBeInTheDocument();
    expect(screen.queryByText(/Regra revogada/)).not.toBeInTheDocument();
  });
});
