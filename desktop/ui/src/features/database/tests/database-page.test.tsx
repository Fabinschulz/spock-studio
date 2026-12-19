import { render, screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { MemoryRouter } from 'react-router';
import { beforeEach, describe, expect, it, vi } from 'vitest';

import { EngineError, type EngineClient } from '@/shared/api';
import { AppProviders } from '@/shared/components';
import { expectNoA11yViolations } from '@/test/a11y';
import { editorText, writeInEditor } from '@/test/code-editor';

import { DatabasePage } from '../database-page';

const project = { projectId: 'p-000000000001', displayName: 'Svc', displayPath: '~\\Svc' };
const PASSWORD = 'segredo-que-nao-pode-voltar';

/** O nome de um item da árvore traz o apoio visível depois do rótulo (WCAG 2.5.3): o rótulo abre o nome. */
const named = (label: string) => new RegExp(`^${label.replace(/[.*+?^${}()|[\]\\]/g, '\\$&')}( |$)`);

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
    const next = queue.length > 1 ? queue.shift() : queue[0];
    if (next instanceof Error) throw next;
    return schema.parse(next);
  });
  return { client: { request, onEvent: vi.fn() } as unknown as EngineClient, request };
}

const renderPage = (client: EngineClient) =>
  render(
    <AppProviders>
      <MemoryRouter>
        <DatabasePage client={client} project={project} />
      </MemoryRouter>
    </AppProviders>
  );

type User = ReturnType<typeof userEvent.setup>;

const openNewDatabase = async (user: User) => {
  await user.click(await screen.findByRole('button', { name: 'Novo banco' }));
  await screen.findByLabelText('Credenciais do banco');
};

async function fillForm(user: User) {
  await user.type(screen.getByLabelText('Nome da conexão'), 'loja');
  await user.type(screen.getByLabelText('Endereço (host)'), 'db.interno');
  await user.type(screen.getByLabelText('Banco de dados'), 'loja_prod');
  await user.type(screen.getByLabelText('Usuário'), 'leitor');
  await user.type(screen.getByLabelText('Senha'), PASSWORD);
}

/** O seletor do kit não é um select nativo: abre a lista e escolhe a opção pelo nome. */
async function chooseSqlite(user: User) {
  await user.click(screen.getByRole('combobox', { name: 'Tipo de banco' }));
  await user.click(await screen.findByRole('option', { name: 'SQLite' }));
}

const drawerClosed = () =>
  waitFor(() => expect(screen.queryByLabelText('Credenciais do banco')).not.toBeInTheDocument());

const saveButton = () => screen.getByRole('button', { name: /^Salvar$|Salvando/ });

describe('Banco de dados do projeto', () => {
  beforeEach(() => localStorage.clear());

  describe('sem banco', () => {
    it('explica o que se ganha e abre o cadastro, que destaca que a credencial fica só no computador', async () => {
      const user = userEvent.setup();
      const { client } = clientWith({ 'database.list': [overview()] });
      renderPage(client);

      expect(screen.getByText('Conferindo…')).toBeVisible();
      expect(await screen.findByText('Nenhum banco ligado a este projeto')).toBeVisible();
      expect(screen.getByText('Svc')).toBeVisible();
      expect(screen.getByText('Nenhuma conexão ainda')).toBeVisible();
      const header = screen.getByRole('heading', { level: 1, name: 'Banco de dados' }).closest('header')!;
      expect(within(header).getByRole('button', { name: 'Novo banco' })).toBeEnabled();
      const empty = screen.getByText('Nenhum banco ligado a este projeto').closest('div')!.parentElement!;
      expect(within(empty).getAllByRole('listitem')).toHaveLength(3);
      expect(within(empty).getByText(/Consultas SELECT com limite de linhas/)).toBeVisible();
      await openNewDatabase(user);

      const notice = screen.getByLabelText('Como o Spock trata o banco');
      expect(notice).toHaveTextContent('A senha vai para o cofre do sistema');
      expect(notice).toHaveTextContent('não é gravada no projeto, no Git nem em arquivo');
      expect(notice).toHaveTextContent('só faz consultas (leitura)');
      expect(notice).toHaveTextContent('Nunca grava no banco');
      await expectNoA11yViolations(document.body);
    });

    it('sem banco não mostra o estado do Node', async () => {
      const { client } = clientWith({ 'database.list': [overview()] });
      renderPage(client);
      await screen.findByText('Nenhum banco ligado a este projeto');

      expect(screen.queryByText('Node.js para o DBHub')).not.toBeInTheDocument();
    });
  });

  describe('cadastro', () => {
    it('salva pelo motor, fecha o painel, limpa a senha e avisa que falta declarar o banco no projeto', async () => {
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
      await openNewDatabase(user);

      await fillForm(user);
      await user.click(saveButton());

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
      await drawerClosed();
      expect(await screen.findByText(/salvo neste computador\. A senha está no cofre do sistema/)).toBeVisible();
      expect(screen.getByText(/Falta declarar o banco no projeto/)).toBeVisible();
      expect(within(screen.getByLabelText('Conexão loja')).getByText('Falta declarar no projeto')).toBeVisible();
      // A senha digitada nunca é repetida em nenhum texto da tela, e o formulário reaberto não a traz.
      expect(document.body).not.toHaveTextContent(PASSWORD);
      await user.click(screen.getByRole('button', { name: 'Editar' }));
      expect(await screen.findByLabelText('Senha')).toHaveValue('');
    });

    it('"Testar conexão" salva, confere o endereço e mostra o resultado no painel, que continua aberto', async () => {
      const user = userEvent.setup();
      const saved = { ...overview([configured]), declarationInSync: true, warnings: [] };
      const { client, request } = clientWith({
        'database.list': [overview(), overview([configured])],
        'database.save': [saved],
        'database.check': [{ check: { id: 'loja', reachable: true, message: 'db.interno:5432 respondeu em 12 ms.' } }],
        'database.schema': [{ schema: { tables: [], indexes: [], relations: [] } }]
      });
      renderPage(client);
      await openNewDatabase(user);

      await fillForm(user);
      await user.click(screen.getByRole('button', { name: 'Testar conexão' }));

      // Com o painel aberto o cabeçalho atrás dele não repete o resultado: o leitor de tela anuncia uma vez só.
      const drawer = screen.getByLabelText('Credenciais do banco');
      expect(await within(drawer).findByText('db.interno:5432 respondeu em 12 ms.')).toBeVisible();
      expect(within(drawer).getByText('Respondeu agora')).toBeVisible();
      expect(screen.getAllByText('db.interno:5432 respondeu em 12 ms.')).toHaveLength(1);
      expect(request.mock.calls.map(([method]) => method)).toEqual(
        expect.arrayContaining(['database.save', 'database.check'])
      );
      // O painel segue aberto para quem quer corrigir; fechar é escolha da pessoa.
      expect(screen.getByLabelText('Credenciais do banco')).toBeVisible();
      await user.click(screen.getByRole('button', { name: 'Concluir' }));
      await drawerClosed();
    });

    it('mexer nos campos depois de testar tira o resultado, que já não vale para o que está digitado', async () => {
      const user = userEvent.setup();
      const saved = { ...overview([configured]), declarationInSync: true, warnings: [] };
      const { client } = clientWith({
        'database.list': [overview(), overview([configured])],
        'database.save': [saved],
        'database.check': [
          { check: { id: 'loja', reachable: false, message: 'Ninguém respondeu em db.interno:5432.' } }
        ],
        'database.schema': [{ schema: { tables: [], indexes: [], relations: [] } }]
      });
      renderPage(client);
      await openNewDatabase(user);
      await fillForm(user);
      await user.click(screen.getByRole('button', { name: 'Testar conexão' }));
      const drawer = screen.getByLabelText('Credenciais do banco');
      expect(await within(drawer).findByText('Não respondeu agora')).toBeVisible();

      await user.type(screen.getByLabelText('Porta'), '1');

      expect(within(drawer).queryByText('Não respondeu agora')).not.toBeInTheDocument();
    });

    it('o nome da conexão vira um identificador válido enquanto se digita, e host:porta colado se divide', async () => {
      const user = userEvent.setup();
      const { client } = clientWith({ 'database.list': [overview()] });
      renderPage(client);
      await openNewDatabase(user);

      await user.type(screen.getByLabelText('Nome da conexão'), 'Loja Matriz_01');
      await user.click(screen.getByLabelText('Endereço (host)'));
      await user.paste('db.interno:1433');

      expect(screen.getByLabelText('Nome da conexão')).toHaveValue('loja-matriz-01');
      expect(screen.getByLabelText('Endereço (host)')).toHaveValue('db.interno');
      expect(screen.getByLabelText('Porta')).toHaveValue('1433');
    });

    it('host:porta digitado letra a letra só se divide ao sair do campo', async () => {
      const user = userEvent.setup();
      const { client } = clientWith({ 'database.list': [overview()] });
      renderPage(client);
      await openNewDatabase(user);

      await user.type(screen.getByLabelText('Endereço (host)'), 'db.interno:5433');
      expect(screen.getByLabelText('Endereço (host)')).toHaveValue('db.interno:5433');
      await user.tab();

      expect(screen.getByLabelText('Endereço (host)')).toHaveValue('db.interno');
      expect(screen.getByLabelText('Porta')).toHaveValue('5433');
    });

    it('mostra o erro de cada campo, leva o foco ao primeiro e não chama o motor com dados inválidos', async () => {
      const user = userEvent.setup();
      const { client, request } = clientWith({ 'database.list': [overview()] });
      renderPage(client);
      await openNewDatabase(user);

      // Ninguém é repreendido antes de sair do campo ou de tentar salvar.
      expect(screen.queryByText('Dê um nome ao banco.')).not.toBeInTheDocument();
      await fillForm(user);
      await user.type(screen.getByLabelText('Porta'), '70000');
      await user.click(saveButton());

      expect(await screen.findByText(/A porta é um número de 1 a 65535/)).toBeVisible();
      await waitFor(() => expect(screen.getByLabelText('Porta')).toHaveFocus());
      expect(request).not.toHaveBeenCalledWith('database.save', expect.anything(), expect.anything());
    });

    it('um formulário vazio aponta o que falta, campo a campo', async () => {
      const user = userEvent.setup();
      const { client } = clientWith({ 'database.list': [overview()] });
      renderPage(client);
      await openNewDatabase(user);

      await user.click(saveButton());

      expect(await screen.findByText('Dê um nome ao banco.')).toBeVisible();
      expect(screen.getByText('Informe o endereço do servidor.')).toBeVisible();
      expect(screen.getByText('Informe o usuário.')).toBeVisible();
      expect(screen.getByText(/Informe a senha/)).toBeVisible();
      await waitFor(() => expect(screen.getByLabelText('Nome da conexão')).toHaveFocus());
    });

    it('se o motor recusa, o painel continua aberto com o que foi digitado e a mensagem', async () => {
      const user = userEvent.setup();
      const { client } = clientWith({
        'database.list': [overview()],
        'database.save': [new EngineError('DATABASE_INVALID', 'O projeto já declara cinco bancos.')]
      });
      renderPage(client);
      await openNewDatabase(user);
      await fillForm(user);

      await user.click(saveButton());

      expect(await screen.findByRole('alert')).toHaveTextContent('O projeto já declara cinco bancos.');
      expect(screen.getByLabelText('Credenciais do banco')).toBeVisible();
      expect(screen.getByLabelText('Endereço (host)')).toHaveValue('db.interno');
      expect(saveButton()).toBeEnabled();
    });

    it('um segundo clique enquanto salva não envia de novo', async () => {
      const user = userEvent.setup();
      let finish: (value: unknown) => void = () => undefined;
      const pending = new Promise((resolve) => (finish = resolve));
      const request = vi.fn(async (method: string, _params: unknown, schema: { parse(value: unknown): unknown }) => {
        if (method === 'database.list') return schema.parse(overview());
        await pending;
        return schema.parse({ ...overview([configured]), declarationInSync: true, warnings: [] });
      });
      renderPage({ request, onEvent: vi.fn() } as unknown as EngineClient);
      await openNewDatabase(user);
      await fillForm(user);

      await user.click(saveButton());
      expect(await screen.findByRole('button', { name: 'Salvando…' })).toBeDisabled();
      await user.keyboard('{Enter}');
      finish(undefined);

      await drawerClosed();
      expect(request.mock.calls.filter(([method]) => method === 'database.save')).toHaveLength(1);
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
      await openNewDatabase(user);

      await chooseSqlite(user);
      expect(screen.queryByLabelText('Senha')).not.toBeInTheDocument();
      expect(screen.queryByLabelText('Endereço (host)')).not.toBeInTheDocument();
      await user.type(screen.getByLabelText('Nome da conexão'), 'local');
      await user.click(saveButton());
      expect(await screen.findByText(/Informe o arquivo/)).toBeVisible();

      await user.type(screen.getByLabelText('Arquivo do banco (SQLite)'), 'db/dev.sqlite');
      await user.click(saveButton());

      expect(request).toHaveBeenCalledWith(
        'database.save',
        { projectId: project.projectId, id: 'local', engine: 'sqlite', ssl: false, path: 'db/dev.sqlite' },
        expect.anything()
      );
      await drawerClosed();
      expect(await screen.findByLabelText('Avisos do banco')).toHaveTextContent(warning);
      expect(screen.getByText(/guardou só o caminho do arquivo/)).toBeVisible();
      expect(await within(screen.getByLabelText('Conexão local')).findByText('Arquivo não encontrado')).toBeVisible();
    });

    it('sem cofre o SQLite continua liberado, e só os bancos de rede ficam travados', async () => {
      const user = userEvent.setup();
      const { client } = clientWith({
        'database.list': [overview([], { vaultAvailable: false, vaultHint: 'Sem cofre.' })]
      });
      renderPage(client);
      await openNewDatabase(user);

      expect(screen.getByLabelText('Nome da conexão')).toBeEnabled();
      expect(screen.getByLabelText('Senha')).toBeDisabled();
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

      expect(await screen.findByText(/Instale um serviço de segredos/)).toBeVisible();
      await openNewDatabase(user);
      expect(screen.getByLabelText('Senha')).toBeDisabled();
      expect(saveButton()).toBeDisabled();
    });

    it('sem id no projeto avisa como resolver e não deixa cadastrar', async () => {
      const { client } = clientWith({ 'database.list': [overview([], { stableId: null })] });
      renderPage(client);

      expect(await screen.findByText(/Identidade do projeto \(pendente\)/)).toBeVisible();
      expect(screen.getByText(/Ligar o banco \(bloqueada\)/)).toBeVisible();
      // A ação do cabeçalho leva a Configurar, e o vazio repete o caminho com o nome da etapa.
      expect(screen.getByRole('button', { name: 'Configurar projeto' })).toBeEnabled();
      expect(screen.getByRole('button', { name: 'Abrir Configurar' })).toBeEnabled();
      expect(screen.queryByRole('button', { name: 'Novo banco' })).not.toBeInTheDocument();
    });
  });

  describe('conexão aberta', () => {
    it('mostra o banco configurado sem senha e confere só o endereço', async () => {
      const user = userEvent.setup();
      const { client, request } = clientWith({
        'database.list': [overview([configured])],
        'database.schema': [{ schema: { tables: [], indexes: [], relations: [] } }],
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

      const header = await screen.findByLabelText('Conexão loja');
      expect(header).toHaveTextContent('leitor@localhost/loja');
      expect(header).toHaveTextContent('Senha no cofre');
      expect(header).toHaveTextContent('Configurado aqui');
      expect(header).not.toHaveTextContent('segredo');

      await user.click(screen.getByRole('button', { name: 'Testar conexão' }));
      expect(await screen.findByText(/O Spock não abriu sessão no banco/)).toBeVisible();
      expect(within(header).getByText('Respondeu agora')).toBeVisible();
      expect(request).toHaveBeenCalledWith(
        'database.check',
        { projectId: project.projectId, id: 'loja' },
        expect.anything()
      );
    });

    it('mostra que o Node serve ao DBHub quando há bancos', async () => {
      const { client } = clientWith({
        'database.list': [overview([configured], { node: node('ok', '24.1.0') })],
        'database.schema': [{ schema: { tables: [], indexes: [], relations: [] } }]
      });
      renderPage(client);

      expect(await screen.findByText('Node 24.1.0, ok')).toBeVisible();
      expect(screen.getByText('Node.js para o DBHub')).toBeVisible();
      expect(document.body).not.toHaveTextContent('nenhum banco chega à IDE');
      await expectNoA11yViolations(document.body);
    });

    it('avisa quando o Node está ausente', async () => {
      const { client } = clientWith({
        'database.list': [overview([configured], { node: node('missing', null) })],
        'database.schema': [{ schema: { tables: [], indexes: [], relations: [] } }]
      });
      renderPage(client);

      expect(await screen.findByText(/Node ausente/)).toBeVisible();
      expect(screen.getByText(/nenhum banco chega à IDE/)).toBeVisible();
    });

    it('avisa quando o Node é mais antigo do que o DBHub exige', async () => {
      const { client } = clientWith({ 'database.list': [overview([sqliteView], { node: node('tooOld', '20.11.1') })] });
      renderPage(client);

      expect(await screen.findByText(/Node 20\.11\.1: o DBHub exige 22\.5\.0 ou mais novo/)).toBeVisible();
    });

    it('só lê o Node ao abrir a tela e ao conferir, e a conferência mostra o estado novo', async () => {
      const user = userEvent.setup();
      const { client, request } = clientWith({
        'database.list': [
          overview([configured], { node: node('missing', null) }),
          overview([configured], { node: node('ok', '22.5.0') })
        ],
        'database.schema': [{ schema: { tables: [], indexes: [], relations: [] } }],
        'database.check': [{ check: { id: 'loja', reachable: true, message: 'O endereço respondeu.' } }]
      });
      renderPage(client);
      expect(await screen.findByText(/Node ausente/)).toBeVisible();
      expect(request.mock.calls.filter(([method]) => method === 'database.list')).toHaveLength(1);

      await user.click(screen.getByRole('button', { name: 'Testar conexão' }));

      expect(await screen.findByText('Node 22.5.0, ok')).toBeVisible();
      expect(request.mock.calls.filter(([method]) => method === 'database.list')).toHaveLength(2);
    });

    it('só remove depois da confirmação e diz que a senha sai do cofre', async () => {
      const user = userEvent.setup();
      const { client, request } = clientWith({
        'database.list': [overview([configured]), overview()],
        'database.schema': [{ schema: { tables: [], indexes: [], relations: [] } }],
        'database.remove': [overview()]
      });
      renderPage(client);
      await screen.findByLabelText('Conexão loja');

      await user.click(screen.getByRole('button', { name: 'Remover' }));
      expect(request).not.toHaveBeenCalledWith('database.remove', expect.anything(), expect.anything());
      await user.click(screen.getByRole('button', { name: 'Remover deste computador' }));

      expect(request).toHaveBeenCalledWith(
        'database.remove',
        { projectId: project.projectId, id: 'loja' },
        expect.anything()
      );
      expect(await screen.findByText(/removido deste computador, junto com a senha do cofre/)).toBeVisible();
      expect(await screen.findByText('Nenhum banco ligado a este projeto')).toBeVisible();
    });

    it('um SQLite salvo aqui confere o arquivo, edita e remove, sem falar em senha ou cofre', async () => {
      const user = userEvent.setup();
      const { client, request } = clientWith({
        'database.list': [overview([{ ...sqliteView, declared: true, configured: true, fileExists: true }])],
        'database.schema': [{ schema: { tables: [], indexes: [], relations: [] } }],
        'database.check': [{ check: { id: 'local', reachable: true, message: 'O arquivo db/dev.sqlite existe.' } }],
        'database.remove': [overview()]
      });
      renderPage(client);

      const header = await screen.findByLabelText('Conexão local');
      expect(screen.getByText('1 conexão')).toBeVisible();
      expect(header).toHaveTextContent('db/dev.sqlite');
      expect(header).not.toHaveTextContent('Senha');
      expect(header).toHaveTextContent('Configurado aqui');
      await user.click(screen.getByRole('button', { name: 'Conferir arquivo' }));
      expect(await screen.findByText('O arquivo db/dev.sqlite existe.')).toBeVisible();
      expect(request).toHaveBeenCalledWith(
        'database.check',
        { projectId: project.projectId, id: 'local' },
        expect.anything()
      );

      await user.click(screen.getByRole('button', { name: 'Editar' }));
      expect(await screen.findByLabelText('Arquivo do banco (SQLite)')).toHaveValue('db/dev.sqlite');
      await user.click(screen.getByRole('button', { name: 'Cancelar' }));
      await drawerClosed();

      await user.click(screen.getByRole('button', { name: 'Remover' }));
      await user.click(screen.getByRole('button', { name: 'Remover deste computador' }));
      expect(await screen.findByText(/O arquivo do SQLite não foi tocado/)).toBeVisible();
    });

    it('um banco incompleto leva ao painel de configuração em vez de uma consulta que vai falhar', async () => {
      const user = userEvent.setup();
      const { client } = clientWith({ 'database.list': [overview([sqliteView])] });
      renderPage(client);

      expect(await screen.findByText('Este banco ainda não está pronto')).toBeVisible();
      expect(screen.getByRole('button', { name: 'Executar' })).toBeDisabled();
      await user.click(screen.getByRole('button', { name: 'Completar a configuração' }));
      expect(await screen.findByLabelText('Arquivo do banco (SQLite)')).toHaveValue('db/dev.sqlite');
    });

    it('um SQLite com o arquivo mas sem declaração diz que falta declarar, sem mandar criar um arquivo que existe', async () => {
      const { client } = clientWith({ 'database.list': [overview([{ ...sqliteView, fileExists: true }])] });
      renderPage(client);

      expect(await screen.findByText('Este banco ainda não está pronto')).toBeVisible();
      expect(screen.getByText(/ainda não foi declarado no spock\.yaml/)).toBeVisible();
      expect(screen.queryByText(/crie-o ou corrija/)).not.toBeInTheDocument();
      expect(screen.queryByRole('button', { name: 'Completar a configuração' })).not.toBeInTheDocument();
      expect(screen.getByRole('button', { name: 'Executar' })).toBeDisabled();
    });
  });

  describe('estúdio de consulta', () => {
    const schema = {
      schema: {
        tables: [
          {
            name: 'clientes',
            columns: [{ name: 'id', type: 'int', nullable: false, primaryKey: true }],
            rowEstimate: 1200,
            sizeBytes: 2048
          },
          {
            name: 'pedidos',
            columns: [
              { name: 'id', type: 'int', nullable: false, primaryKey: true },
              { name: 'cliente_id', type: 'int', nullable: false, primaryKey: false }
            ],
            rowEstimate: null
          }
        ],
        indexes: [{ table: 'clientes', name: 'clientes_pkey', columns: ['id'], unique: true, primary: true }],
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
      await user.click(await within(tables).findByRole('treeitem', { name: /clientes/ }));

      expect(request).toHaveBeenCalledWith(
        'database.query',
        { projectId: project.projectId, id: 'loja', sql: 'SELECT * FROM "clientes" LIMIT 100' },
        expect.anything()
      );
      expect(await screen.findByText('2 linhas')).toBeVisible();
      expect(screen.getByText('nulo')).toBeVisible();
      expect(editorText(screen.getByLabelText('Consulta SQL'))).toBe('SELECT * FROM "clientes" LIMIT 100');
    });

    it('a árvore abre a tabela em colunas e índices, sem rodar consulta', async () => {
      const user = userEvent.setup();
      const { client, request } = clientWith({
        'database.list': [overview([configured])],
        'database.schema': [schema],
        'database.query': [rows]
      });
      renderPage(client);
      const tree = await screen.findByRole('tree', { name: 'Conexões do projeto' });
      const table = await within(tree).findByRole('treeitem', { name: /clientes/ });
      expect(table).toHaveAttribute('aria-expanded', 'false');

      table.focus();
      await user.keyboard('{ArrowRight}');

      expect(table).toHaveAttribute('aria-expanded', 'true');
      const indexes = within(tree).getByRole('treeitem', { name: named('Índices') });
      expect(within(tree).getByRole('treeitem', { name: named('Colunas') })).toHaveAttribute('aria-expanded', 'false');
      indexes.focus();
      await user.keyboard('{ArrowRight}');
      expect(within(tree).getByRole('group', { name: 'Índices de clientes' })).toBeVisible();
      expect(within(tree).getByRole('treeitem', { name: named('clientes_pkey') })).toHaveAccessibleName(
        'clientes_pkey (id) · chave primária'
      );
      expect(request).not.toHaveBeenCalledWith('database.query', expect.anything(), expect.anything());
    });

    it('Ctrl + Enter executa e a consulta vai para os recentes', async () => {
      const user = userEvent.setup();
      const { client, request } = clientWith({
        'database.list': [overview([configured])],
        'database.schema': [schema],
        'database.query': [rows]
      });
      renderPage(client);
      const editor = await screen.findByLabelText('Consulta SQL');
      await screen.findByLabelText('Tabelas de loja');

      await user.click(editor);
      await user.keyboard('{Control>}{Enter}{/Control}');

      expect(request).toHaveBeenCalledWith(
        'database.query',
        { projectId: project.projectId, id: 'loja', sql: 'SELECT 1' },
        expect.anything()
      );
      await user.click(await screen.findByRole('button', { name: 'Salvas e recentes' }));
      expect(
        within(screen.getByLabelText('Consultas recentes')).getByRole('button', { name: 'SELECT 1' })
      ).toBeVisible();
    });

    it('trocar de banco não deixa o resultado de um aparecer sob o outro', async () => {
      const user = userEvent.setup();
      const other = { ...configured, id: 'estoque', local: { ...configured.local, database: 'estoque' } };
      const { client } = clientWith({
        'database.list': [overview([configured, other])],
        'database.schema': [schema],
        'database.query': [rows]
      });
      renderPage(client);
      await screen.findByLabelText('Tabelas de loja');
      await user.click(screen.getByRole('button', { name: 'Executar' }));
      expect(await screen.findByText('2 linhas')).toBeVisible();

      await user.click(screen.getByRole('treeitem', { name: /estoque/ }));

      expect(await screen.findByLabelText('Conexão estoque')).toBeVisible();
      expect(screen.queryByText('2 linhas')).not.toBeInTheDocument();
    });

    it('o diagrama marca a chave estrangeira com o destino', async () => {
      const user = userEvent.setup();
      const { client } = clientWith({ 'database.list': [overview([configured])], 'database.schema': [schema] });
      renderPage(client);
      await screen.findByLabelText('Tabelas de loja');

      await user.click(screen.getByRole('tab', { name: 'Diagrama' }));
      await user.click(screen.getByRole('button', { name: 'Cartões' }));

      expect(await screen.findByText('FK → clientes.id')).toBeVisible();
      expect(screen.getByText('2 tabelas · 1 relação')).toBeVisible();
    });

    it('o diagrama abre como mapa, e escolher uma tabela realça as ligações dela', async () => {
      const user = userEvent.setup();
      const { client } = clientWith({ 'database.list': [overview([configured])], 'database.schema': [schema] });
      renderPage(client);
      await screen.findByLabelText('Tabelas de loja');

      await user.click(screen.getByRole('tab', { name: 'Diagrama' }));

      expect(await screen.findByRole('group', { name: 'Mapa do esquema: 2 tabelas e 1 relação' })).toBeVisible();
      const pick = screen.getByRole('button', { name: 'Realçar as ligações de pedidos' });
      await user.click(pick);
      expect(pick).toHaveAttribute('aria-pressed', 'true');
    });

    it('a estrutura mostra linhas, tamanho, colunas e índices, e avisa tabela sem índice', async () => {
      const user = userEvent.setup();
      const { client } = clientWith({ 'database.list': [overview([configured])], 'database.schema': [schema] });
      renderPage(client);
      await screen.findByLabelText('Tabelas de loja');

      await user.click(screen.getByRole('tab', { name: 'Estrutura' }));

      const detail = await screen.findByLabelText('Estrutura de clientes');
      expect(detail).toHaveTextContent('1 coluna · ~1.200 linhas · 2 KB · 1 índice');
      expect(screen.getByLabelText('Índices de clientes')).toHaveTextContent('clientes_pkey (id) · chave primária');

      await user.click(within(screen.getByLabelText('Tabelas do banco')).getByRole('button', { name: /pedidos/ }));

      expect(await screen.findByLabelText('Estrutura de pedidos')).toHaveTextContent(
        '2 colunas · linhas desconhecidas · 0 índices'
      );
      expect(screen.getByText(/Sem índices: consultas por qualquer coluna leem a tabela inteira/)).toBeVisible();
      expect(screen.getByLabelText('Colunas de pedidos')).toHaveTextContent('FK → clientes.id');
    });

    it('"Ver as primeiras linhas" da estrutura leva à consulta', async () => {
      const user = userEvent.setup();
      const { client, request } = clientWith({
        'database.list': [overview([configured])],
        'database.schema': [schema],
        'database.query': [rows]
      });
      renderPage(client);
      await screen.findByLabelText('Tabelas de loja');
      await user.click(screen.getByRole('tab', { name: 'Estrutura' }));
      await user.click(await screen.findByRole('button', { name: 'Ver as primeiras linhas' }));

      expect(request).toHaveBeenCalledWith(
        'database.query',
        { projectId: project.projectId, id: 'loja', sql: 'SELECT * FROM "clientes" LIMIT 100' },
        expect.anything()
      );
      expect(await screen.findByText('2 linhas')).toBeVisible();
      expect(screen.getByRole('tab', { name: /Consulta/ })).toHaveAttribute('aria-selected', 'true');
    });

    it('"Ver plano" pede o plano ao motor, sem executar a consulta', async () => {
      const user = userEvent.setup();
      const { client, request } = clientWith({
        'database.list': [overview([configured])],
        'database.schema': [schema],
        'database.explain': [
          { query: { columns: ['QUERY PLAN'], rows: [['Seq Scan on clientes']], rowCount: 1, truncated: false } }
        ]
      });
      renderPage(client);
      await screen.findByLabelText('Tabelas de loja');

      await user.click(screen.getByRole('button', { name: 'Ver plano' }));

      expect(request).toHaveBeenCalledWith(
        'database.explain',
        { projectId: project.projectId, id: 'loja', sql: 'SELECT 1' },
        expect.anything()
      );
      expect(request).not.toHaveBeenCalledWith('database.query', expect.anything(), expect.anything());
      expect(await screen.findByRole('region', { name: 'Plano de execução' })).toHaveTextContent(
        'Seq Scan on clientes'
      );
    });

    it('mostra o motivo quando o motor não dá o plano', async () => {
      const user = userEvent.setup();
      const { client } = clientWith({
        'database.list': [overview([configured])],
        'database.schema': [schema],
        'database.explain': [
          new EngineError('DATABASE_INVALID', 'O plano de execução ainda não está disponível para SQL Server.')
        ]
      });
      renderPage(client);
      await screen.findByLabelText('Tabelas de loja');

      await user.click(screen.getByRole('button', { name: 'Ver plano' }));

      expect(await screen.findByRole('alert')).toHaveTextContent('O plano de execução ainda não está disponível');
    });

    it('guarda a consulta do editor por nome, recarrega e remove', async () => {
      const user = userEvent.setup();
      const { client } = clientWith({ 'database.list': [overview([configured])], 'database.schema': [schema] });
      renderPage(client);
      const editor = await screen.findByLabelText('Consulta SQL');
      await screen.findByLabelText('Tabelas de loja');

      await user.click(screen.getByRole('button', { name: 'Salvas e recentes' }));
      const saved = screen.getByLabelText('Consultas salvas');
      expect(within(saved).getByRole('button', { name: 'Salvar' })).toBeDisabled();
      writeInEditor(editor, 'SELECT 42');
      await user.type(within(saved).getByLabelText('Nome da consulta'), 'Resposta');
      await user.click(within(saved).getByRole('button', { name: 'Salvar' }));

      expect(await within(saved).findByText('Salvas (1)')).toBeVisible();
      expect(localStorage.getItem(`spock.savedQueries.${project.projectId}`)).toContain('SELECT 42');

      writeInEditor(editor, '');
      await user.click(within(saved).getByRole('button', { name: 'Resposta' }));
      expect(editorText(editor)).toBe('SELECT 42');

      await user.click(within(saved).getByRole('button', { name: 'Remover Resposta' }));
      expect(await within(saved).findByText('Salvas (0)')).toBeVisible();
    });

    it('as abas respondem às setas, e a tela inteira passa na verificação de acessibilidade', async () => {
      const user = userEvent.setup();
      const { client } = clientWith({ 'database.list': [overview([configured])], 'database.schema': [schema] });
      renderPage(client);
      await screen.findByLabelText('Tabelas de loja');

      screen.getByRole('tab', { name: 'Consulta' }).focus();
      await user.keyboard('{ArrowRight}');

      expect(screen.getByRole('tab', { name: 'Estrutura' })).toHaveAttribute('aria-selected', 'true');
      expect(screen.getByRole('tab', { name: 'Estrutura' })).toHaveFocus();
      await expectNoA11yViolations(document.body);
    });
  });

  describe('conexão para as IDEs', () => {
    const ide = (state = 'inSync', config = 'inSync') => ({
      configPath: '.spock/dbhub.toml',
      config,
      entries: [{ environment: 'claude-code', path: '.mcp.json', state }]
    });

    const emptySchema = { 'database.schema': [{ schema: { tables: [], indexes: [], relations: [] } }] };

    it('não oferece a aba quando o projeto não declara banco', async () => {
      const { client } = clientWith({ 'database.list': [overview([sqliteView])] });
      renderPage(client);

      await screen.findByRole('tab', { name: 'Consulta' });
      expect(screen.queryByRole('tab', { name: 'IDEs' })).not.toBeInTheDocument();
    });

    it('mostra o arquivo do DBHub, a chave de cada IDE e o banco que chega lá, sem pedir o plano', async () => {
      const user = userEvent.setup();
      const { client, request } = clientWith({
        'database.list': [overview([configured], { ide: ide() })],
        ...emptySchema
      });
      renderPage(client);

      await user.click(await screen.findByRole('tab', { name: 'IDEs' }));

      const files = screen.getByRole('list', { name: 'Arquivos que ligam o banco à IDE' });
      expect(within(files).getByText('Configuração do DBHub')).toBeVisible();
      expect(within(files).getByText('.spock/dbhub.toml')).toBeVisible();
      expect(within(files).getByText('Claude Code · chave spock-db')).toBeVisible();
      expect(within(files).getAllByText('Em dia')).toHaveLength(2);
      const databases = screen.getByRole('list', { name: 'Bancos declarados e a IDE' });
      expect(within(databases).getByText('Pronto neste computador')).toBeVisible();
      expect(screen.queryByText('Falta gravar ou regravar algo no projeto')).not.toBeInTheDocument();
      // A seção só lê: nenhum pedido novo ao motor por abri-la.
      expect(request.mock.calls.map(([method]) => method)).not.toContain('database.save');
      await expectNoA11yViolations(document.body);
    });

    it('diz o que falta e leva ao plano quando o arquivo ou a chave não estão como o Spock geraria', async () => {
      const user = userEvent.setup();
      const { client } = clientWith({
        'database.list': [overview([configured], { ide: ide('differs', 'absent') })],
        ...emptySchema
      });
      renderPage(client);

      await user.click(await screen.findByRole('tab', { name: 'IDEs' }));

      expect(screen.getByText('Ainda não gravado')).toBeVisible();
      expect(screen.getByText('Diferente do esperado')).toBeVisible();
      expect(screen.getByText(/O trecho spock-db de \.mcp\.json difere/)).toBeVisible();
      expect(screen.getByRole('link', { name: 'Configurar' })).toHaveAttribute('href', '/configurar');
      await expectNoA11yViolations(document.body);
    });

    it('diz por que o banco fica de fora da IDE neste computador', async () => {
      const user = userEvent.setup();
      const missingPassword = { ...configured, configured: false, passwordStored: false };
      const { client } = clientWith({ 'database.list': [overview([missingPassword], { ide: ide() })] });
      renderPage(client);

      await user.click(await screen.findByRole('tab', { name: 'IDEs' }));

      const databases = screen.getByRole('list', { name: 'Bancos declarados e a IDE' });
      expect(within(databases).getByText('Fica de fora da IDE')).toBeVisible();
      expect(within(databases).getByText('Salve a conexão e a senha neste computador.')).toBeVisible();
    });
  });
});
