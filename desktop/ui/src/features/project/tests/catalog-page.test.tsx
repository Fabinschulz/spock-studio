import catalogFixture from '@contracts/fixtures/engineering/catalog.json';
import mcpFixture from '@contracts/fixtures/engineering/mcp.json';
import policyFixture from '@contracts/fixtures/engineering/policy.json';
import discoveryFixture from '@contracts/fixtures/golden/discovery.json';
import { render, screen, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { MemoryRouter } from 'react-router';
import { describe, expect, it, vi } from 'vitest';

import type { EngineClient } from '@/shared/api';
import { EngineError } from '@/shared/api';
import { AppProviders } from '@/shared/components';
import {
  agentPolicySchema,
  discoverySchema,
  harnessCatalogSchema,
  mcpInventorySchema,
  type AgentPolicy,
  type HarnessCatalog,
  type McpInventory
} from '@/shared/schema';
import { expectNoA11yViolations } from '@/test/a11y';

import { CatalogPage } from '../catalog-page';

const project = { projectId: 'p-000000000001', displayName: 'Loja', displayPath: '~\\Loja' };
const parsed = harnessCatalogSchema.parse(catalogFixture);
const parsedMcp = mcpInventorySchema.parse(mcpFixture);
const parsedPolicy = agentPolicySchema.parse(policyFixture);
const parsedDiscovery = discoverySchema.parse(discoveryFixture);

/** O catálogo, a política e o inventário de MCP são três pedidos: cada um responde (ou falha) por conta própria. */
function clientWith(
  catalog: HarnessCatalog | Error,
  mcp: McpInventory | Error = parsedMcp,
  policy: AgentPolicy | Error = parsedPolicy,
  discovery: typeof parsedDiscovery | Error = new Error('A descoberta não respondeu.')
) {
  const request = vi.fn(async (method: string, _params: unknown, schema: { parse(value: unknown): unknown }) => {
    const answer =
      method === 'engineering.mcp'
        ? mcp
        : method === 'engineering.policy'
          ? policy
          : method === 'project.discover'
            ? discovery
            : catalog;
    if (answer instanceof Error) throw answer;
    return schema.parse(answer);
  });
  return { client: { request, onEvent: vi.fn() } as unknown as EngineClient, request };
}

const renderPage = (client: EngineClient, selected: typeof project | null = project) =>
  render(
    <AppProviders>
      <MemoryRouter>
        <CatalogPage client={client} project={selected} />
      </MemoryRouter>
    </AppProviders>
  );

/** Os grupos da biblioteca, na ordem da tela: cada um é uma região nomeada pelo título. */
const groupTitles = () =>
  within(screen.getByRole('region', { name: 'Biblioteca de capacidades' }))
    .getAllByRole('region')
    .map((region) => region.querySelector('h3')?.textContent);

const card = async (title: string) => (await screen.findByRole('heading', { name: title })).closest('li')!;

/** As áreas são painéis da lista lateral: só a escolhida existe, e só ela lê o que é dela. */
const openArea = (name: string) => userEvent.click(screen.getByRole('button', { name }));

async function openDetails(title: string) {
  const row = await card(title);
  await userEvent.click(within(row).getByRole('button', { name: 'Ver detalhes' }));
  return screen.findByRole('dialog');
}

describe('Catálogo do Harness', () => {
  it('a biblioteca é uma área de Regras e assistentes, aberta pela rota, e diz que é só leitura', async () => {
    renderPage(clientWith(parsed).client);

    expect(await screen.findByRole('heading', { level: 1, name: 'Regras e assistentes' })).toBeInTheDocument();
    expect(screen.getByText('Biblioteca de capacidades · Loja')).toBeVisible();
    expect(await screen.findByRole('heading', { level: 2, name: 'Biblioteca de capacidades' })).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Biblioteca de capacidades' })).toHaveAttribute('aria-current', 'true');
    expect(screen.getByText(/Só leitura: o que muda no projeto muda pela jornada Configurar/)).toBeInTheDocument();
  });

  it('pede o catálogo do projeto aberto e o do geral quando não há projeto', async () => {
    const withProject = clientWith(parsed);
    const { unmount } = renderPage(withProject.client);
    await screen.findByRole('heading', { name: 'Agente verificador' });
    expect(withProject.request).toHaveBeenCalledWith(
      'engineering.catalog',
      { projectId: project.projectId },
      expect.anything()
    );
    unmount();

    const general = clientWith({
      ...parsed,
      projectId: null,
      applied: null,
      entries: parsed.entries.map((entry) => ({ ...entry, presence: null, state: null }))
    });
    renderPage(general.client, null);
    await screen.findByRole('heading', { name: 'Agente verificador' });
    expect(general.request).toHaveBeenCalledWith('engineering.catalog', {}, expect.anything());
    expect(screen.getByText('Projetos')).toBeVisible();
    expect(screen.getByText(/Nenhum projeto aberto/)).toBeInTheDocument();
  });

  it('agrupa os componentes por tipo, na ordem do produto', async () => {
    renderPage(clientWith(parsed).client);

    await screen.findByRole('heading', { name: 'Agentes (assistentes de IA)' });

    expect(groupTitles()).toEqual([
      'Agentes (assistentes de IA)',
      'Skills (instruções prontas)',
      'Regras',
      'Hooks (checagens automáticas)',
      'Conexões com a IDE',
      'Ciclo de especificação',
      'Declaração do projeto'
    ]);
  });

  it('cada componente diz o que faz, e os detalhes no drawer trazem quando age, o que lê, o que altera e de onde veio', async () => {
    renderPage(clientWith(parsed).client);

    const reviewer = await card('Agente revisor de código');
    expect(reviewer).toHaveTextContent('Revisa uma mudança de código');
    expect(within(reviewer).queryByText('Quando age')).toBeNull();

    const detail = await openDetails('Agente revisor de código');
    expect(within(detail).getByText('Quando age').nextElementSibling).toHaveTextContent('Quando você pede uma revisão');
    expect(within(detail).getByText('O que lê').nextElementSibling).toHaveTextContent('A mudança a revisar');
    expect(within(detail).getByText('O que pode alterar').nextElementSibling).toHaveTextContent(
      'Nada no projeto. Só lê o projeto'
    );
    expect(within(detail).getByText('De onde veio').nextElementSibling).toHaveTextContent(
      'Adaptado do exemplo de referência'
    );
    expect(within(detail).getByText('Onde fica no projeto').nextElementSibling).toHaveTextContent(
      '.claude/agents/spock-code-reviewer.md'
    );
  });

  it('mostra as ferramentas do agente no drawer, cada uma com o que quer dizer', async () => {
    renderPage(clientWith(parsed).client);

    const detail = await openDetails('Agente revisor de código');
    const tools = within(detail).getByText('Ferramentas').nextElementSibling!;

    expect(tools).toHaveTextContent('Read: ler arquivos');
    expect(tools).toHaveTextContent('Bash: rodar comandos no terminal');

    await userEvent.click(within(detail).getByRole('button', { name: 'Fechar o detalhe' }));
    const rules = await openDetails('Regras gerais');
    expect(within(rules).queryByText('Ferramentas')).toBeNull();
  });

  it('diz se cada componente está aplicado, dispensado ou não aplicado, e o estado dos arquivos', async () => {
    renderPage(clientWith(parsed).client);

    expect(within(await card('Agente Harness Engineer')).getByText('Aplicado')).toBeInTheDocument();
    const verifier = await card('Agente verificador');
    expect(within(verifier).getByText('Dispensado na declaração')).toBeInTheDocument();
    expect(within(verifier).getByText('Os arquivos saem na próxima aplicação')).toBeInTheDocument();
    expect(
      within(await card('Regras da stack JavaScript e TypeScript')).getByText('Não aplicado neste projeto')
    ).toBeInTheDocument();
  });

  it('um componente modificado à mão mostra o estado ao lado de aplicado', async () => {
    const modified: HarnessCatalog = {
      ...parsed,
      entries: parsed.entries.map((entry) =>
        entry.sheet.id === 'mariliz.agent.code-reviewer' ? { ...entry, presence: 'applied', state: 'modified' } : entry
      )
    };
    renderPage(clientWith(modified).client);

    const reviewer = await card('Agente revisor de código');

    expect(within(reviewer).getByText('Aplicado')).toBeInTheDocument();
    expect(within(reviewer).getByText('Modificado à mão')).toBeInTheDocument();
  });

  it('o resumo conta o que está aplicado, modificado e fora do projeto', async () => {
    renderPage(clientWith(parsed).client);

    const summary = await screen.findByRole('list', { name: 'Resumo da biblioteca' });
    const applied = parsed.entries.filter((entry) => entry.presence === 'applied').length;
    const [total, appliedItem, modified, outside] = within(summary).getAllByRole('listitem');
    expect(total).toHaveTextContent(`No catálogo${parsed.entries.length}`);
    expect(appliedItem).toHaveTextContent(`Aplicadas${applied}`);
    expect(modified).toHaveTextContent('Modificadas à mão0');
    expect(outside).toHaveTextContent(`Fora do projeto${parsed.entries.length - applied}`);
  });

  it('busca sem resultado diz o que fazer e limpar devolve o catálogo', async () => {
    renderPage(clientWith(parsed).client);
    await screen.findByRole('heading', { name: 'Agente verificador' });

    await userEvent.type(screen.getByRole('searchbox', { name: 'Buscar capacidades' }), 'nada-com-esse-nome');
    expect(screen.getByText('Nenhuma capacidade neste filtro')).toBeInTheDocument();
    expect(screen.getByText('0 capacidades encontradas')).toBeInTheDocument();

    await userEvent.click(screen.getByRole('button', { name: 'Limpar filtros' }));
    expect(await screen.findByRole('heading', { name: 'Agente verificador' })).toBeInTheDocument();
  });

  describe('filtro por stack', () => {
    const stackButton = (name: RegExp) => screen.getByRole('button', { name });

    it('oferece as stacks do catálogo, cada uma com a sua contagem, e Todas começa escolhida', async () => {
      renderPage(clientWith(parsed).client);
      await screen.findByRole('heading', { name: 'Agente verificador' });

      const picker = screen.getByRole('group', { name: 'Filtrar por stack' });
      expect(
        within(picker)
          .getAllByRole('button')
          .map((button) => button.querySelector('.label')?.textContent)
      ).toEqual(['Todas', 'Geral', '.NET', 'React', 'Angular', 'JavaScript e TypeScript']);
      expect(stackButton(/^Todas/)).toHaveAttribute('aria-pressed', 'true');
      expect(stackButton(/^\.NET/)).toHaveAttribute('aria-pressed', 'false');
    });

    it('escolher uma stack deixa só o que é dela e recolhe o que vale para qualquer projeto', async () => {
      renderPage(clientWith(parsed).client);
      await screen.findByRole('heading', { name: 'Agente verificador' });

      await userEvent.click(stackButton(/^React/));

      expect(stackButton(/^React/)).toHaveAttribute('aria-pressed', 'true');
      expect(screen.getByRole('heading', { name: 'Skill React: o que não copiar e checklist' })).toBeInTheDocument();
      expect(screen.getByRole('heading', { name: 'Regras da stack JavaScript e TypeScript' })).toBeInTheDocument();
      expect(screen.queryByRole('heading', { name: 'Skill Angular: o que não copiar e checklist' })).toBeNull();
      expect(screen.queryByRole('heading', { name: 'Regras da stack .NET' })).toBeNull();
      expect(screen.getByText('Vale para qualquer stack')).toBeInTheDocument();
    });

    it('Geral mostra só o que vale para qualquer projeto', async () => {
      renderPage(clientWith(parsed).client);
      await screen.findByRole('heading', { name: 'Agente verificador' });

      await userEvent.click(stackButton(/^Geral/));

      expect(screen.getByRole('heading', { name: 'Agente verificador' })).toBeInTheDocument();
      expect(screen.queryByRole('heading', { name: 'Skill React: o que não copiar e checklist' })).toBeNull();
      expect(screen.queryByText('Vale para qualquer stack')).toBeNull();
    });

    it('marca "No projeto" nas stacks que a descoberta achou', async () => {
      renderPage(clientWith(parsed, parsedMcp, parsedPolicy, parsedDiscovery).client);

      expect(
        await within(await screen.findByRole('group', { name: 'Filtrar por stack' })).findByText('No projeto')
      ).toBeInTheDocument();
      expect(stackButton(/^\.NET/)).toHaveTextContent('No projeto');
      expect(stackButton(/^Angular/)).not.toHaveTextContent('No projeto');
    });

    it('se a descoberta falha, a biblioteca aparece do mesmo jeito, sem a marca', async () => {
      renderPage(clientWith(parsed).client);

      expect(await screen.findByRole('heading', { name: 'Agente verificador' })).toBeInTheDocument();
      expect(screen.queryByText('No projeto')).toBeNull();
    });

    it('limpar os filtros volta para Todas', async () => {
      renderPage(clientWith(parsed).client);
      await screen.findByRole('heading', { name: 'Agente verificador' });
      await userEvent.click(stackButton(/^Angular/));
      await userEvent.type(screen.getByRole('searchbox', { name: 'Buscar capacidades' }), 'nada-com-esse-nome');

      await userEvent.click(screen.getByRole('button', { name: 'Limpar filtros' }));

      expect(stackButton(/^Todas/)).toHaveAttribute('aria-pressed', 'true');
      expect(await screen.findByRole('heading', { name: 'Agente verificador' })).toBeInTheDocument();
    });
  });

  it('o detalhe mostra as ações que cabem ao estado: dispensar o aplicado, voltar a aplicar o dispensado', async () => {
    renderPage(clientWith(parsed).client);

    const reviewer = await openDetails('Agente revisor de código');
    expect(within(reviewer).getByText('Estado neste projeto')).toBeInTheDocument();
    expect(within(reviewer).getByRole('button', { name: 'Dispensar' })).toBeInTheDocument();
    expect(within(reviewer).queryByRole('button', { name: 'Voltar a aplicar' })).toBeNull();
    await userEvent.click(within(reviewer).getByRole('button', { name: 'Fechar o detalhe' }));

    const verifier = await openDetails('Agente verificador');
    expect(within(verifier).getByRole('button', { name: 'Voltar a aplicar' })).toBeInTheDocument();
    expect(within(verifier).queryByRole('button', { name: 'Dispensar' })).toBeNull();
    await userEvent.click(within(verifier).getByRole('button', { name: 'Fechar o detalhe' }));

    const notApplied = await openDetails('Regras da stack JavaScript e TypeScript');
    expect(within(notApplied).queryByRole('button', { name: /Dispensar|Voltar a aplicar/ })).toBeNull();
    expect(within(notApplied).getByRole('button', { name: 'Abrir Configurar' })).toBeInTheDocument();
  });

  it('projeto sem Harness aplicado manda para Configurar e não há editor na tela', async () => {
    renderPage(
      clientWith({
        ...parsed,
        applied: false,
        entries: parsed.entries.map((entry) => ({ ...entry, presence: 'not_applied', state: null }))
      }).client
    );

    expect(await screen.findByText(/ainda não tem o Harness aplicado/)).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Abrir Configurar' })).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: /Editar|Salvar|Aplicar/ })).toBeNull();
  });

  it('uma regra do projeto aparece com a ficha genérica e um tipo novo do motor aparece depois dos conhecidos', async () => {
    const custom = {
      sheet: {
        ...parsed.entries[0]!.sheet,
        id: 'mariliz.rule.custom.pagamentos',
        kind: 'regra-nova',
        title: 'Regra do projeto: pagamentos'
      },
      presence: 'applied',
      state: 'intact'
    };
    renderPage(clientWith({ ...parsed, entries: [...parsed.entries, custom] }).client);

    expect(await card('Regra do projeto: pagamentos')).toBeInTheDocument();
    expect(groupTitles().at(-1)).toBe('regra-nova');
  });

  it('se o motor recusa mostra o motivo', async () => {
    renderPage(clientWith(new EngineError('PROJECT_NOT_AUTHORIZED', 'O projeto não foi autorizado.')).client);

    expect(await screen.findByRole('alert')).toHaveTextContent('O projeto não foi autorizado.');
  });

  describe('política do hook', () => {
    it('mostra o que bloqueia, o que pergunta e o que libera, em palavras simples', async () => {
      renderPage(clientWith(parsed).client);
      await openArea('Política do hook');

      const blocks = await screen.findByRole('list', { name: 'Bloqueia' });
      expect(blocks).toHaveTextContent('Formatar um disco (mkfs).');
      expect(blocks).toHaveTextContent(
        'Forçar o envio (git push --force, --force-with-lease ou um refspec com +) para um branch protegido'
      );
      expect(blocks).toHaveTextContent('Mesclar um pull request com gh pr merge');
      expect(screen.getByRole('list', { name: 'Pergunta a você antes' })).toHaveTextContent('git reset --hard');
      expect(screen.getByRole('list', { name: 'Libera, como exceção' })).toHaveTextContent('.mariliz/proposal.json');
    });

    it('diz o que o hook vigia e que ele só lê', async () => {
      renderPage(clientWith(parsed).client);
      await openArea('Política do hook');

      const intro = await screen.findByText(/confere o que o Claude Code vai fazer, antes de acontecer/);
      expect(intro).toHaveTextContent(
        'rodar comandos no terminal, rodar comandos no PowerShell, gravar arquivos, editar arquivos e editar cadernos de notebook.'
      );
      expect(intro).toHaveTextContent('Ele só lê');
    });

    it('diz o que a política não garante', async () => {
      renderPage(clientWith(parsed).client);
      await openArea('Política do hook');

      const limits = await screen.findByRole('list', { name: 'Limites da política' });
      expect(limits).toHaveTextContent('não uma barreira de segurança');
      expect(limits).toHaveTextContent('não passa pelo hook');
    });

    it('a política aparece também sem projeto aberto', async () => {
      renderPage(clientWith({ ...parsed, projectId: null, applied: null }).client, null);
      await screen.findByRole('heading', { name: 'Agente verificador' });
      await openArea('Política do hook');

      expect(await screen.findByRole('list', { name: 'Bloqueia' })).toBeInTheDocument();
    });

    it('uma decisão nova do script aparece depois das conhecidas, com o nome que veio', async () => {
      const extra: AgentPolicy = {
        ...parsedPolicy,
        rules: [...parsedPolicy.rules, { decision: 'log', scope: 'command', plain: 'Registrar o comando.' }]
      };
      renderPage(clientWith(parsed, parsedMcp, extra).client);
      await openArea('Política do hook');

      expect(await screen.findByRole('list', { name: 'log' })).toHaveTextContent('Registrar o comando.');
    });

    it('se a política falha, só a área dela mostra o motivo; a biblioteca segue lida', async () => {
      renderPage(
        clientWith(parsed, parsedMcp, new EngineError('POLICY_UNAVAILABLE', 'A política não está disponível.')).client
      );

      expect(await screen.findByRole('heading', { name: 'Agente verificador' })).toBeInTheDocument();
      expect(screen.queryByRole('alert')).toBeNull();
      await openArea('Política do hook');
      expect(await screen.findByRole('alert')).toHaveTextContent('A política não está disponível.');
    });
  });

  describe('servidores MCP do projeto', () => {
    const server = async (name: string) => (await screen.findByRole('heading', { name })).closest('li')!;

    it('pede o inventário do projeto aberto e não pede nada sem projeto', async () => {
      const withProject = clientWith(parsed);
      const { unmount } = renderPage(withProject.client);
      await screen.findByRole('heading', { name: 'Agente verificador' });
      expect(withProject.request).not.toHaveBeenCalledWith('engineering.mcp', expect.anything(), expect.anything());
      await openArea('Servidores MCP');
      await screen.findByRole('heading', { name: 'github' });
      expect(withProject.request).toHaveBeenCalledWith(
        'engineering.mcp',
        { projectId: project.projectId },
        expect.anything()
      );
      unmount();

      const general = clientWith({ ...parsed, projectId: null, applied: null });
      renderPage(general.client, null);
      await screen.findByRole('heading', { name: 'Agente verificador' });
      expect(general.request.mock.calls.map((call) => call[0])).toEqual(['engineering.catalog']);
      expect(screen.queryByRole('button', { name: 'Servidores MCP' })).toBeNull();
    });

    it('mostra o que cada servidor roda, em palavras simples, e de onde vem cada variável', async () => {
      renderPage(clientWith(parsed).client);
      await openArea('Servidores MCP');

      const github = await server('github');
      expect(github).toHaveTextContent('Programa local');
      expect(github).toHaveTextContent('Roda na sua máquina o programa npx');
      expect(within(github).getByText('LOG_LEVEL').parentElement).toHaveTextContent('valor escrito no arquivo');

      const docs = await server('docs');
      expect(docs).toHaveTextContent('Servidor remoto');
      expect(docs).toHaveTextContent('Conecta no servidor mcp.exemplo.com');
      expect(within(docs).queryByText('Credencial escrita no arquivo')).toBeNull();
    });

    it('avisa de credencial escrita no arquivo, diz onde e o que fazer, sem mostrar valor algum', async () => {
      const { container } = renderPage(clientWith(parsed).client);
      await openArea('Servidores MCP');

      const github = await server('github');
      expect(within(github).getByText('Credencial escrita no arquivo')).toBeInTheDocument();
      expect(within(github).getAllByText('env.GITHUB_TOKEN').length).toBeGreaterThan(0);
      expect(github).toHaveTextContent('revogue a credencial atual');
      expect(screen.getByText('servidor com credencial escrita no arquivo')).toBeInTheDocument();
      expect(container.textContent).not.toMatch(/ghp_/);
    });

    it('resume o total por tipo e diz que o arquivo é só lido, sem afirmar que o servidor está conectado', async () => {
      renderPage(clientWith(parsed).client);
      await openArea('Servidores MCP');

      const summary = await screen.findByRole('list', { name: 'Resumo dos servidores MCP' });
      expect(summary).toHaveTextContent('Servidores2');
      expect(summary).toHaveTextContent('1 local · 1 remoto');
      expect(summary).toHaveTextContent('.mcp.json');
      expect(screen.getByText(/só lê o/)).toHaveTextContent(
        'nunca mostra valores de variáveis, argumentos ou cabeçalhos'
      );
      expect(screen.getByText(/não se cada servidor está conectado/)).toBeInTheDocument();
    });

    it('sem credencial escrita diz que não há nenhuma', async () => {
      const clean: McpInventory = {
        ...parsedMcp,
        servers: parsedMcp.servers.map((item) => ({ ...item, literalSecrets: [] }))
      };
      renderPage(clientWith(parsed, clean).client);
      await openArea('Servidores MCP');

      expect(await screen.findByText(/nenhuma credencial escrita no arquivo/)).toBeInTheDocument();
    });

    it('projeto sem .mcp.json e arquivo inválido têm cada um a sua mensagem', async () => {
      const none = renderPage(clientWith(parsed, { ...parsedMcp, present: false, servers: [] }).client);
      await openArea('Servidores MCP');
      expect(await screen.findByText(/não tem \.mcp\.json: nenhum servidor MCP declarado/)).toBeInTheDocument();
      none.unmount();

      renderPage(clientWith(parsed, { ...parsedMcp, readable: false, servers: [] }).client);
      await openArea('Servidores MCP');
      expect(await screen.findByRole('note')).toHaveTextContent('não é um JSON válido');
    });

    it('se o inventário falha, só a área dele mostra o motivo; a biblioteca segue lida', async () => {
      renderPage(clientWith(parsed, new EngineError('PROJECT_NOT_AUTHORIZED', 'O projeto não foi autorizado.')).client);

      expect(await screen.findByRole('heading', { name: 'Agente verificador' })).toBeInTheDocument();
      expect(screen.queryByRole('alert')).toBeNull();
      await openArea('Servidores MCP');
      expect(await screen.findByRole('alert')).toHaveTextContent('O projeto não foi autorizado.');
    });
  });

  it('não tem violações de acessibilidade', async () => {
    const { container } = renderPage(clientWith(parsed).client);
    await screen.findByRole('heading', { name: 'Agentes (assistentes de IA)' });

    await expectNoA11yViolations(container);
  });
});
