import { render, screen, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { MemoryRouter } from 'react-router';
import { describe, expect, it, vi } from 'vitest';

import type { EngineClient } from '@/shared/api';
import { AppProviders } from '@/shared/components';
import { expectNoA11yViolations } from '@/test/a11y';

import { DatabasePage } from './database-page';

const project = { projectId: 'p-000000000001', displayName: 'Svc', displayPath: '~\\Svc' };
const PASSWORD = 'segredo-que-nao-pode-voltar';

const overview = (databases: unknown[] = [], extra: Record<string, unknown> = {}) => ({
  overview: {
    projectId: project.projectId,
    stableId: 'proj-abc',
    vaultAvailable: true,
    vaultName: 'Cofre de credenciais do Windows',
    vaultHint: null,
    databases,
    ...extra
  }
});

const configured = {
  id: 'loja',
  engine: 'postgres',
  ssl: false,
  path: null,
  maxRows: null,
  declared: true,
  local: { host: 'localhost', port: null, database: 'loja', user: 'leitor', savedAt: '2026-12-01T10:00:00Z' },
  passwordStored: true,
  configured: true,
  savedHere: true,
  fileExists: null
};

const sqliteView = {
  id: 'local',
  engine: 'sqlite',
  ssl: false,
  path: 'db/dev.sqlite',
  maxRows: null,
  declared: false,
  local: null,
  passwordStored: false,
  configured: false,
  savedHere: true,
  fileExists: false
};

const node = (state: string, version: string | null) => ({
  state,
  version,
  required: '22.5.0',
  message:
    state === 'ok'
      ? `Node ${version}, ok`
      : state === 'missing'
        ? 'Node ausente: o DBHub exige Node.js 22.5.0 ou mais novo e o comando node não foi encontrado no PATH'
        : `Node ${version}: o DBHub exige 22.5.0 ou mais novo`
});

/** Cada método tem a própria fila de respostas; a última se repete. */
function clientWith(responses: Record<string, unknown[]>) {
  const request = vi.fn(async (method: string, _params: unknown, schema: { parse(value: unknown): unknown }) => {
    const queue = responses[method];
    if (!queue) throw new Error(`método inesperado: ${method}`);
    return schema.parse(queue.length > 1 ? queue.shift() : queue[0]);
  });
  return { client: { request, onEvent: vi.fn() } as unknown as EngineClient, request };
}

async function openConfigureTab(user: ReturnType<typeof userEvent.setup>) {
  await user.click(await screen.findByRole('button', { name: 'Configurar' }));
}

const renderPage = (client: EngineClient) =>
  render(
    <AppProviders>
      <MemoryRouter>
        <DatabasePage client={client} project={project} />
      </MemoryRouter>
    </AppProviders>
  );

async function fillForm(user: ReturnType<typeof userEvent.setup>) {
  await user.type(screen.getByLabelText('Nome do banco neste projeto'), 'loja');
  await user.type(screen.getByLabelText('Endereço (host)'), 'db.interno');
  await user.type(screen.getByLabelText('Nome do banco de dados'), 'loja_prod');
  await user.type(screen.getByLabelText('Usuário'), 'leitor');
  await user.type(screen.getByLabelText('Senha'), PASSWORD);
}

/** O seletor do kit não é um select nativo: abre a lista e escolhe a opção pelo nome. */
async function chooseSqlite(user: ReturnType<typeof userEvent.setup>) {
  await user.click(screen.getByRole('combobox', { name: 'Tipo de banco' }));
  await user.click(await screen.findByRole('option', { name: 'SQLite' }));
}

describe('Banco de dados do projeto', () => {
  it('destaca que a credencial fica só no computador e que a IDE só consulta', async () => {
    const user = userEvent.setup();
    const { client } = clientWith({ 'database.list': [overview()] });
    const { container } = renderPage(client);
    await openConfigureTab(user);

    const notice = await screen.findByLabelText('Como o Spock trata o banco');
    expect(notice).toHaveTextContent('A senha vai para o cofre do sistema');
    expect(notice).toHaveTextContent('não é gravada no projeto, no Git nem em arquivo');
    expect(notice).toHaveTextContent('só faz consultas (leitura)');
    expect(notice).toHaveTextContent('Nunca grava no banco');
    expect(screen.getByText('Nenhum banco configurado')).toBeVisible();
    expect(screen.getByText('Preencha o formulário abaixo para ligar o primeiro.')).toBeVisible();
    await expectNoA11yViolations(container);
  });

  it('salva pelo motor, limpa a senha da tela e avisa que falta declarar o banco no projeto', async () => {
    const user = userEvent.setup();
    const saved = {
      ...overview([{ ...configured, declared: false }]),
      declarationInSync: false,
      warnings: []
    };
    const { client, request } = clientWith({
      'database.list': [overview(), overview([{ ...configured, declared: false }])],
      'database.save': [saved]
    });
    renderPage(client);
    await openConfigureTab(user);
    await screen.findByLabelText('Credenciais do banco');

    expect(screen.getByRole('button', { name: 'Salvar neste computador' })).toBeDisabled();
    await fillForm(user);
    await user.click(screen.getByRole('button', { name: 'Salvar neste computador' }));

    expect(request).toHaveBeenCalledWith(
      'database.save',
      {
        projectId: project.projectId,
        id: 'loja',
        engine: 'postgres',
        ssl: false,
        host: 'db.interno',
        database: 'loja_prod',
        user: 'leitor',
        password: PASSWORD
      },
      expect.anything()
    );
    expect(await screen.findByText(/salvo neste computador\. A senha está no cofre do sistema/)).toBeVisible();
    expect(screen.getByText(/Falta declarar o banco no projeto/)).toBeVisible();
    expect(screen.getByLabelText('Senha')).toHaveValue('');
    // A senha digitada nunca é repetida em nenhum texto da tela.
    expect(document.body).not.toHaveTextContent(PASSWORD);
    expect(within(screen.getByLabelText('Bancos configurados')).getByText('Falta declarar no projeto')).toBeVisible();
  });

  it('recusa porta e limite fora do intervalo antes de chamar o motor', async () => {
    const user = userEvent.setup();
    const { client, request } = clientWith({ 'database.list': [overview()] });
    renderPage(client);
    await openConfigureTab(user);
    await screen.findByLabelText('Credenciais do banco');

    await fillForm(user);
    await user.type(screen.getByLabelText('Porta'), '70000');
    await user.click(screen.getByRole('button', { name: 'Salvar neste computador' }));

    expect(await screen.findByRole('alert')).toHaveTextContent('A porta é um número de 1 a 65535');
    expect(request).not.toHaveBeenCalledWith('database.save', expect.anything(), expect.anything());
  });

  it('mostra o banco configurado sem senha e confere só o endereço', async () => {
    const user = userEvent.setup();
    const { client, request } = clientWith({
      'database.list': [overview([configured])],
      'database.check': [
        {
          check: {
            id: 'loja',
            reachable: true,
            message: 'O endereço localhost:5432 respondeu. O Spock não abriu sessão no banco.'
          }
        }
      ]
    });
    renderPage(client);
    await openConfigureTab(user);

    const row = await screen.findByLabelText('Bancos configurados');
    expect(row).toHaveTextContent('leitor@localhost/loja');
    expect(row).toHaveTextContent('Senha no cofre');
    expect(row).toHaveTextContent('Pronto para a IDE');
    expect(row).not.toHaveTextContent('segredo');

    await user.click(screen.getByRole('button', { name: 'Conferir endereço' }));
    expect(await screen.findByText(/O Spock não abriu sessão no banco/)).toBeVisible();
    expect(request).toHaveBeenCalledWith(
      'database.check',
      { projectId: project.projectId, id: 'loja' },
      expect.anything()
    );
  });

  it('mostra que o Node serve ao DBHub quando há bancos', async () => {
    const user = userEvent.setup();
    const { client } = clientWith({
      'database.list': [overview([configured], { node: node('ok', '24.1.0') })]
    });
    const { container } = renderPage(client);
    await openConfigureTab(user);

    expect(await screen.findByText('Node 24.1.0, ok')).toBeVisible();
    expect(screen.getByText('Node.js para o DBHub')).toBeVisible();
    expect(document.body).not.toHaveTextContent('nenhum banco chega à IDE');
    await expectNoA11yViolations(container);
  });

  it('avisa quando o Node está ausente', async () => {
    const user = userEvent.setup();
    const { client } = clientWith({ 'database.list': [overview([configured], { node: node('missing', null) })] });
    renderPage(client);
    await openConfigureTab(user);

    expect(await screen.findByText(/Node ausente/)).toBeVisible();
    expect(screen.getByText(/nenhum banco chega à IDE/)).toBeVisible();
  });

  it('avisa quando o Node é mais antigo do que o DBHub exige', async () => {
    const user = userEvent.setup();
    const { client } = clientWith({ 'database.list': [overview([sqliteView], { node: node('tooOld', '20.11.1') })] });
    const { container } = renderPage(client);
    await openConfigureTab(user);

    expect(await screen.findByText(/Node 20\.11\.1: o DBHub exige 22\.5\.0 ou mais novo/)).toBeVisible();
    await expectNoA11yViolations(container);
  });

  it('sem banco não mostra o estado do Node', async () => {
    const user = userEvent.setup();
    const { client } = clientWith({ 'database.list': [overview()] });
    renderPage(client);
    await openConfigureTab(user);
    await screen.findByLabelText('Credenciais do banco');

    expect(screen.queryByText('Node.js para o DBHub')).not.toBeInTheDocument();
  });

  it('só lê o Node ao abrir a tela e ao conferir, e a conferência mostra o estado novo', async () => {
    const user = userEvent.setup();
    const { client, request } = clientWith({
      'database.list': [
        overview([configured], { node: node('missing', null) }),
        overview([configured], { node: node('ok', '22.5.0') })
      ],
      'database.check': [{ check: { id: 'loja', reachable: true, message: 'O endereço respondeu.' } }]
    });
    renderPage(client);
    await openConfigureTab(user);
    expect(await screen.findByText(/Node ausente/)).toBeVisible();
    expect(request.mock.calls.filter(([method]) => method === 'database.list')).toHaveLength(1);

    await user.click(screen.getByRole('button', { name: 'Conferir endereço' }));

    expect(await screen.findByText('Node 22.5.0, ok')).toBeVisible();
    expect(request.mock.calls.filter(([method]) => method === 'database.list')).toHaveLength(2);
  });

  it('só remove depois da confirmação e diz que a senha sai do cofre', async () => {
    const user = userEvent.setup();
    const { client, request } = clientWith({
      'database.list': [overview([configured]), overview()],
      'database.remove': [overview()]
    });
    renderPage(client);
    await openConfigureTab(user);
    await screen.findByLabelText('Bancos configurados');

    await user.click(screen.getByRole('button', { name: 'Remover' }));
    expect(request).not.toHaveBeenCalledWith('database.remove', expect.anything(), expect.anything());
    await user.click(screen.getByRole('button', { name: 'Remover deste computador' }));

    expect(request).toHaveBeenCalledWith(
      'database.remove',
      { projectId: project.projectId, id: 'loja' },
      expect.anything()
    );
    expect(await screen.findByText(/removido deste computador, junto com a senha do cofre/)).toBeVisible();
  });

  it('liga um SQLite só pelo caminho do arquivo, sem pedir senha, e mostra o aviso do arquivo ausente', async () => {
    const user = userEvent.setup();
    const warning = 'O arquivo db/dev.sqlite ainda não existe na pasta do projeto.';
    const saved = { ...overview([sqliteView]), declarationInSync: false, warnings: [warning] };
    const { client, request } = clientWith({
      'database.list': [overview(), overview([sqliteView])],
      'database.save': [saved]
    });
    renderPage(client);
    await openConfigureTab(user);
    await screen.findByLabelText('Credenciais do banco');

    await chooseSqlite(user);
    expect(screen.queryByLabelText('Senha')).not.toBeInTheDocument();
    expect(screen.queryByLabelText('Endereço (host)')).not.toBeInTheDocument();
    await user.type(screen.getByLabelText('Nome do banco neste projeto'), 'local');
    expect(screen.getByRole('button', { name: 'Salvar neste computador' })).toBeDisabled();
    await user.type(screen.getByLabelText('Arquivo do banco (SQLite)'), 'db/dev.sqlite');
    await user.click(screen.getByRole('button', { name: 'Salvar neste computador' }));

    expect(request).toHaveBeenCalledWith(
      'database.save',
      { projectId: project.projectId, id: 'local', engine: 'sqlite', ssl: false, path: 'db/dev.sqlite' },
      expect.anything()
    );
    expect(await screen.findByLabelText('Avisos do banco')).toHaveTextContent(warning);
    expect(screen.getByText(/guardou só o caminho do arquivo/)).toBeVisible();
    const row = await within(screen.getByLabelText('Bancos configurados')).findByText('Arquivo não encontrado');
    expect(row).toBeVisible();
  });

  it('um SQLite salvo aqui confere o arquivo, edita e remove, sem falar em senha ou cofre', async () => {
    const user = userEvent.setup();
    const { client, request } = clientWith({
      'database.list': [overview([{ ...sqliteView, declared: true, configured: true, fileExists: true }])],
      'database.check': [{ check: { id: 'local', reachable: true, message: 'O arquivo db/dev.sqlite existe.' } }],
      'database.remove': [overview()]
    });
    renderPage(client);
    await openConfigureTab(user);

    const row = await screen.findByLabelText('Bancos configurados');
    expect(row).toHaveTextContent('db/dev.sqlite');
    expect(row).not.toHaveTextContent('Senha');
    expect(row).toHaveTextContent('Pronto para a IDE');
    await user.click(screen.getByRole('button', { name: 'Conferir arquivo' }));
    expect(await screen.findByText('O arquivo db/dev.sqlite existe.')).toBeVisible();
    expect(request).toHaveBeenCalledWith(
      'database.check',
      { projectId: project.projectId, id: 'local' },
      expect.anything()
    );

    await user.click(screen.getByRole('button', { name: 'Editar' }));
    expect(screen.getByLabelText('Arquivo do banco (SQLite)')).toHaveValue('db/dev.sqlite');
    await user.click(screen.getByRole('button', { name: 'Cancelar' }));

    await user.click(screen.getByRole('button', { name: 'Remover' }));
    await user.click(screen.getByRole('button', { name: 'Remover deste computador' }));
    expect(await screen.findByText(/O arquivo do SQLite não foi tocado/)).toBeVisible();
  });

  it('sem cofre o SQLite continua liberado, e só os bancos de rede ficam travados', async () => {
    const user = userEvent.setup();
    const { client } = clientWith({
      'database.list': [overview([], { vaultAvailable: false, vaultHint: 'Sem cofre.' })]
    });
    renderPage(client);
    await openConfigureTab(user);
    await screen.findByLabelText('Credenciais do banco');

    expect(screen.getByLabelText('Nome do banco neste projeto')).toBeEnabled();
    await chooseSqlite(user);
    expect(screen.getByLabelText('Arquivo do banco (SQLite)')).toBeEnabled();
  });

  it('sem cofre no sistema, explica o motivo e não deixa digitar a senha', async () => {
    const user = userEvent.setup();
    const { client } = clientWith({
      'database.list': [
        overview([], { vaultAvailable: false, vaultHint: 'Instale um serviço de segredos (libsecret).' })
      ]
    });
    renderPage(client);
    await openConfigureTab(user);

    expect(await screen.findByText(/Instale um serviço de segredos/)).toBeVisible();
    expect(screen.getByLabelText('Senha')).toBeDisabled();
    expect(screen.getByRole('button', { name: 'Salvar neste computador' })).toBeDisabled();
  });

  describe('estúdio de consulta', () => {
    const schema = {
      schema: {
        tables: [
          { name: 'clientes', columns: [{ name: 'id', type: 'int', nullable: false, primaryKey: true }] },
          {
            name: 'pedidos',
            columns: [
              { name: 'id', type: 'int', nullable: false, primaryKey: true },
              { name: 'cliente_id', type: 'int', nullable: false, primaryKey: false }
            ]
          }
        ],
        relations: [{ fromTable: 'pedidos', fromColumn: 'cliente_id', toTable: 'clientes', toColumn: 'id' }]
      }
    };
    const rows = {
      query: {
        columns: ['id', 'nome'],
        rows: [
          [1, 'Ana'],
          [2, null]
        ],
        rowCount: 2,
        truncated: false
      }
    };

    it('lista as tabelas sob o banco e um clique abre as primeiras linhas na consulta', async () => {
      const user = userEvent.setup();
      const { client, request } = clientWith({
        'database.list': [overview([configured])],
        'database.schema': [schema],
        'database.query': [rows]
      });
      renderPage(client);

      const tables = await screen.findByLabelText('Tabelas de loja');
      await user.click(await within(tables).findByRole('button', { name: /clientes/ }));

      expect(request).toHaveBeenCalledWith(
        'database.query',
        { projectId: project.projectId, id: 'loja', sql: 'SELECT * FROM "clientes" LIMIT 100' },
        expect.anything()
      );
      expect(await screen.findByText('2 linhas')).toBeVisible();
      expect(screen.getByText('nulo')).toBeVisible();
      expect(screen.getByLabelText('SQL (somente leitura)')).toHaveValue('SELECT * FROM "clientes" LIMIT 100');
    });

    it('Ctrl + Enter executa e a consulta vai para os recentes', async () => {
      const user = userEvent.setup();
      const { client, request } = clientWith({
        'database.list': [overview([configured])],
        'database.schema': [schema],
        'database.query': [rows]
      });
      renderPage(client);
      const editor = await screen.findByLabelText('SQL (somente leitura)');
      await screen.findByLabelText('Tabelas de loja');

      await user.click(editor);
      await user.keyboard('{Control>}{Enter}{/Control}');

      expect(request).toHaveBeenCalledWith(
        'database.query',
        { projectId: project.projectId, id: 'loja', sql: 'SELECT 1' },
        expect.anything()
      );
      await user.click(await screen.findByText('Consultas recentes (1)'));
      expect(screen.getByRole('button', { name: 'SELECT 1' })).toBeVisible();
    });

    it('sem banco nenhum, a consulta convida a cadastrar e o botão abre o formulário', async () => {
      const user = userEvent.setup();
      const { client } = clientWith({ 'database.list': [overview()] });
      renderPage(client);

      await user.click(await screen.findByRole('button', { name: 'Cadastrar um banco' }));

      expect(await screen.findByLabelText('Credenciais do banco')).toBeVisible();
    });

    it('o diagrama marca a chave estrangeira com o destino', async () => {
      const user = userEvent.setup();
      const { client } = clientWith({ 'database.list': [overview([configured])], 'database.schema': [schema] });
      renderPage(client);
      await screen.findByLabelText('Tabelas de loja');

      await user.click(screen.getByRole('button', { name: 'Diagrama' }));

      expect(await screen.findByText('FK → clientes.id')).toBeVisible();
      expect(screen.getByText('2 tabelas · 1 relações')).toBeVisible();
    });
  });
});
