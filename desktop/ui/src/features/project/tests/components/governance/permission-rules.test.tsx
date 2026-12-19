import permissionRuleList from '@contracts/fixtures/permissions/rule-list.json';
import permissionRuleRevoke from '@contracts/fixtures/permissions/rule-revoke.json';
import { render, screen, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { describe, expect, it } from 'vitest';

import { EngineError, type EngineClient } from '@/shared/api';
import { AppProviders } from '@/shared/components';
import { expectNoA11yViolations } from '@/test/a11y';

import { PermissionRulesSection } from '../../../components/governance/permission-rules-section';

const PROJECT = 'p-aaaaaaaaaaaa';
const RULE_ID = permissionRuleList.rules[0]!.id;
const LABEL = 'Registrar a decisão de arquitetura em um arquivo novo do projeto';

type Calls = { method: string; params: Record<string, unknown> }[];

/** A lista só muda quando a revogação passa: é o que o motor faria. */
function clientFor(
  options: { listError?: Error; revokeError?: Error; rules?: unknown[]; coverage?: Record<string, unknown> } = {}
) {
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
        return schema.parse({
          usesSince: permissionRuleList.usesSince,
          usesComplete: permissionRuleList.usesComplete,
          ...options.coverage,
          rules
        });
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

  it('a data de criação fica numa linha própria, sem ponto à frente', async () => {
    const { client } = clientFor();
    renderSection(client);

    const list = await screen.findByRole('list', { name: 'Regras sempre permitir' });
    const created = within(list).getByText(/^Criada /);
    expect(created.textContent).not.toMatch(/^\s*·/);
    expect(within(list).queryByText(/^·/)).not.toBeInTheDocument();
    expect(list.textContent).not.toMatch(/\s·\s*criada/);
  });

  it('sem data de criação, não mostra a linha', async () => {
    const { client } = clientFor({ rules: [{ ...permissionRuleList.rules[0], createdAt: '' }] });
    renderSection(client);

    const list = await screen.findByRole('list', { name: 'Regras sempre permitir' });
    expect(within(list).queryByText(/^Criada/)).not.toBeInTheDocument();
    expect(within(list).getByText(LABEL)).toBeInTheDocument();
  });

  it('um tipo que a tela ainda não conhece aparece como o motor mandou', async () => {
    const { client } = clientFor({
      rules: [{ ...permissionRuleList.rules[0], kind: 'file.write', scope: 'novo-escopo' }]
    });
    renderSection(client);

    expect(await screen.findByText('file.write (novo-escopo)')).toBeInTheDocument();
  });

  it('mostra quantos usos a regra teve e o último, com a nota de que a contagem é desde a primeira leitura', async () => {
    const { client } = clientFor({
      rules: [
        {
          ...permissionRuleList.rules[0],
          uses: { approvals: 3, actions: 4, lastUsedAt: '2026-12-10T10:00:00+00:00', skipped: 0 }
        }
      ]
    });
    renderSection(client);

    const list = await screen.findByRole('list', { name: 'Regras sempre permitir' });
    expect(within(list).getByText(/^3 usos · último em /)).toBeInTheDocument();
    expect(within(list).queryByText(/puladas?/)).not.toBeInTheDocument();
    expect(screen.getByText(/^Usos contados desde .*\.$/)).toBeInTheDocument();
    expect(screen.queryByText(/guarda só os registros mais recentes/)).not.toBeInTheDocument();
    expect(screen.getByText(/Cada uso fica na auditoria/)).toBeInTheDocument();
  });

  it('um uso fica no singular e as ações puladas por revogação aparecem só quando existem', async () => {
    const { client } = clientFor({
      rules: [
        {
          ...permissionRuleList.rules[0],
          uses: { approvals: 1, actions: 1, lastUsedAt: '2026-12-10T10:00:00+00:00', skipped: 2 }
        }
      ]
    });
    renderSection(client);

    expect(await screen.findByText(/^1 uso · último em /)).toBeInTheDocument();
    expect(screen.getByText('2 ações puladas porque a regra foi revogada antes de executar')).toBeInTheDocument();
  });

  it('uma ação pulada fica no singular', async () => {
    const { client } = clientFor({
      rules: [{ ...permissionRuleList.rules[0], uses: { approvals: 2, actions: 2, lastUsedAt: null, skipped: 1 } }]
    });
    renderSection(client);

    expect(await screen.findByText('1 ação pulada porque a regra foi revogada antes de executar')).toBeInTheDocument();
  });

  it('regra ainda não usada diz "Nenhum uso registrado", sem zero nem data', async () => {
    const { client } = clientFor({
      rules: [{ ...permissionRuleList.rules[0], uses: { approvals: 0, actions: 0, lastUsedAt: null, skipped: 0 } }]
    });
    renderSection(client);

    expect(await screen.findByText('Nenhum uso registrado')).toBeInTheDocument();
    expect(screen.queryByText(/último em/)).not.toBeInTheDocument();
  });

  it('auditoria que não pôde ser lida mostra "Sem dado" e nenhuma nota de cobertura', async () => {
    const { client } = clientFor({
      rules: [{ ...permissionRuleList.rules[0], uses: null }],
      coverage: { usesSince: null, usesComplete: true }
    });
    renderSection(client);

    expect(await screen.findByText('Sem dado')).toBeInTheDocument();
    expect(screen.queryByText(/Usos contados desde/)).not.toBeInTheDocument();
  });

  it('com a auditoria cortada, diz que ela guarda só os registros mais recentes em vez de um total', async () => {
    const { client } = clientFor({
      coverage: { usesSince: '2026-12-05T08:00:00+00:00', usesComplete: false }
    });
    const { container } = renderSection(client);

    expect(
      await screen.findByText(/Usos contados desde .*: a auditoria guarda só os registros mais recentes\./)
    ).toBeInTheDocument();
    await expectNoA11yViolations(container);
  });

  it('sem regra explica onde ela nasce, em vez de uma lista vazia', async () => {
    const { client } = clientFor({ rules: [] });
    renderSection(client);

    expect(await screen.findByText('Nenhuma regra ainda')).toBeInTheDocument();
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
    expect(await screen.findByText('Nenhuma regra ainda')).toBeInTheDocument();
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
