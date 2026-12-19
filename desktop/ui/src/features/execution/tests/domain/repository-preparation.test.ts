import decisionFixture from '@contracts/fixtures/golden/repo-prepare-decision.json';
import readyFixture from '@contracts/fixtures/golden/repo-prepare-ready.json';
import resolveFixture from '@contracts/fixtures/golden/repo-resolve.json';
import { describe, expect, it } from 'vitest';

import { repositoryPrepareResultSchema, repositoryResolveResultSchema } from '@/shared/schema';

import {
  applyDecision,
  keepFirstResult,
  keepOptionalSteps,
  viewOfOutcome,
  viewOfResolution
} from '../../domain/repository-preparation';

const BRANCH = 'spock/app-1-tarefa';
const resolution = repositoryResolveResultSchema.parse(resolveFixture).resolution;
const ready = repositoryPrepareResultSchema.parse(readyFixture).outcome;
const decision = repositoryPrepareResultSchema.parse(decisionFixture).outcome;

const rowOf = (view: ReturnType<typeof viewOfResolution>, label: string) =>
  view.rows.find((row) => row.label === label)?.value;

describe('o que o cartão de preparação diz', () => {
  it('antes de criar, mostra projeto, repositório, estado da pasta, base e branch, e deixa preparar', () => {
    const view = viewOfResolution(resolution, BRANCH);

    expect(view).toMatchObject({
      tone: 'info',
      status: 'Pronto para preparar',
      canPrepare: true,
      needsRepository: false
    });
    expect(rowOf(view, 'Projeto')).toBe('projeto');
    expect(rowOf(view, 'Repositório')).toBe('Local, sem remoto');
    expect(rowOf(view, 'Pasta original')).toBe('develop, sem alterações');
    expect(rowOf(view, 'Ambiente')).toBe('Ainda não preparado');
    expect(rowOf(view, 'Branch de trabalho')).toBe(BRANCH);
  });

  it('com o ambiente da tarefa já pronto, diz o caminho e a base dele em vez de "ainda não preparado"', () => {
    const view = viewOfResolution(resolution, BRANCH, {
      status: 'ready',
      environment: {
        projectId: 'p-000000000000',
        branch: BRANCH,
        state: 'ready',
        base: 'origin/develop',
        worktreePath: '/dados/ambientes/app-1',
        briefPath: null,
        created: false,
        preparedAt: null
      }
    });

    expect(view).toMatchObject({ tone: 'success', status: 'Ambiente pronto', canPrepare: true });
    expect(rowOf(view, 'Ambiente')).toBe('Pronto em /dados/ambientes/app-1');
    expect(rowOf(view, 'Branch-base')).toBe('origin/develop');
    expect(rowOf(view, 'Branch de trabalho')).toBe(BRANCH);
  });

  it('enquanto o ambiente não foi lido ou não existe, continua dizendo que ainda não foi preparado', () => {
    for (const environment of [{ status: 'unknown' }, { status: 'absent' }] as const) {
      expect(rowOf(viewOfResolution(resolution, BRANCH, environment), 'Ambiente')).toBe('Ainda não preparado');
    }
  });

  it('pasta que sumiu pede outro repositório em vez de oferecer preparar', () => {
    const view = viewOfResolution(
      { ...resolution, state: 'unavailable', reason: 'A pasta do projeto não existe mais neste computador.' },
      BRANCH
    );

    expect(view).toMatchObject({ tone: 'danger', canPrepare: false, needsRepository: true });
    expect(view.message).toContain('não existe mais');
  });

  it('um repositório só com endereço será baixado, e o texto diz que é uma cópia separada', () => {
    const view = viewOfResolution(
      {
        ...resolution,
        state: 'to_clone',
        local: null,
        projectId: null,
        displayName: null,
        remote: 'acme/loja',
        remoteUrl: 'https://github.com/acme/loja'
      },
      BRANCH
    );

    expect(view).toMatchObject({ status: 'Será baixado', canPrepare: true });
    expect(rowOf(view, 'Repositório')).toBe('acme/loja');
    expect(view.message).toContain('separada das suas pastas');
  });

  it('pronto: diz o que foi criado, de onde partiu e que a pasta original não foi tocada', () => {
    const view = viewOfOutcome(ready, BRANCH);

    expect(view).toMatchObject({ tone: 'success', status: 'Ambiente pronto', canPrepare: false });
    expect(rowOf(view, 'Ambiente')).toContain('Criado em');
    expect(rowOf(view, 'Branch-base')).toBe('develop, a partir da versão do servidor, buscada agora');
    expect(rowOf(view, 'Pasta original')).toContain('não foi tocada');
    expect(view.steps.map((step) => step.id)).toContain('workspace');
  });

  it('pasta original com alterações do usuário é dita como intacta', () => {
    const dirty = {
      ...ready,
      workspace: { ...ready.workspace!, originalTree: { branch: 'develop', clean: false, changed: 2, untracked: 1 } }
    };

    expect(rowOf(viewOfOutcome(dirty, BRANCH), 'Pasta original')).toBe(
      'develop, com alterações suas (não foram tocadas)'
    );
  });

  it('servidor fora do ar não esconde que a base é a última conhecida', () => {
    const offline = { ...ready, workspace: { ...ready.workspace!, baseFreshness: 'offline' as const } };

    expect(rowOf(viewOfOutcome(offline, BRANCH), 'Branch-base')).toContain('o servidor não respondeu');
  });

  it('criado agora diz "Criado em" e a base buscada, sem a frase quebrada "a partir da a mesma de antes"', () => {
    const view = viewOfOutcome(ready, BRANCH);

    expect(rowOf(view, 'Ambiente')).toMatch(/^Criado em /);
    expect(rowOf(view, 'Branch-base')).toBe('develop, a partir da versão do servidor, buscada agora');
  });

  it('um ambiente retomado diz que a base é a de quando foi criado, em frase completa', () => {
    const resumed = {
      ...ready,
      workspace: { ...ready.workspace!, created: false, baseFreshness: 'resumed' as const }
    };

    const view = viewOfOutcome(resumed, BRANCH);

    expect(rowOf(view, 'Ambiente')).toMatch(/^Retomado em /);
    expect(rowOf(view, 'Branch-base')).toBe('develop, a mesma de quando o ambiente foi criado');
    expect(rowOf(view, 'Branch-base')).not.toContain('a partir da a mesma');
  });

  it('antes de criar, a base escolhida aparece no lugar da regra padrão', () => {
    expect(rowOf(viewOfResolution(resolution, BRANCH), 'Branch-base')).toBe(
      'Definida ao preparar: develop, depois master, depois main'
    );
    expect(
      rowOf(viewOfResolution(resolution, BRANCH, { status: 'unknown' }, 'spock/feat/APP-1-anterior'), 'Branch-base')
    ).toBe('spock/feat/APP-1-anterior (escolhida por você)');
  });

  it('sem base conhecida o motor pergunta; nada foi criado', () => {
    const view = viewOfOutcome(decision, BRANCH);

    expect(view).toMatchObject({ tone: 'warning', status: 'Falta uma decisão', canPrepare: false });
    expect(view.decision?.options.map((option) => option.value)).toEqual(['trunk']);
    expect(rowOf(view, 'Ambiente')).toBe('Não criado');
  });

  it('bloqueado mostra o motivo do motor e permite tentar de novo', () => {
    const view = viewOfOutcome(
      {
        ...decision,
        state: 'blocked',
        decision: null,
        code: 'REPO_NOT_GIT',
        message: 'A pasta não é um repositório git.'
      },
      BRANCH
    );

    expect(view).toMatchObject({ tone: 'danger', canPrepare: true, message: 'A pasta não é um repositório git.' });
  });

  it('cada pergunta do motor vira a escolha que ele espera de volta', () => {
    const question = (code: string) => ({ code, question: '?', options: [] });

    expect(applyDecision(question('REPO_CHOOSE_PROJECT'), 'p-1', {})).toEqual({ projectId: 'p-1' });
    expect(applyDecision(question('REPO_BASE_LOCAL_AHEAD'), 'local', {})).toEqual({ baseSource: 'local' });
    expect(applyDecision(question('REPO_BASE_LOCAL_AHEAD'), 'remote', { baseBranch: 'develop' })).toEqual({
      baseBranch: 'develop',
      baseSource: 'remote'
    });
    expect(applyDecision(question('REPO_BASE_UNKNOWN'), 'trunk', {})).toEqual({ baseBranch: 'trunk' });
    expect(applyDecision(question('REPO_BASE_INVALID'), 'main', { url: 'https://github.com/acme/loja' })).toEqual({
      url: 'https://github.com/acme/loja',
      baseBranch: 'main'
    });
  });
});

describe('o resultado depois de criar e repetir o preparo para pôr o caminho no pedido', () => {
  const resumedAnswer = {
    ...ready,
    workspace: {
      ...ready.workspace!,
      created: false,
      baseFreshness: 'resumed' as const,
      briefPath: '/dados/pedido-novo.md',
      warnings: []
    },
    steps: [{ id: 'resume', label: 'Retomar o ambiente', status: 'done' as const, detail: 'já existia' }]
  };

  it('a primeira criação continua sendo "criado agora", com a base buscada e os passos da criação', () => {
    const merged = keepFirstResult(ready, resumedAnswer);

    expect(merged.workspace).toMatchObject({
      created: true,
      baseFreshness: ready.workspace!.baseFreshness,
      briefPath: '/dados/pedido-novo.md'
    });
    expect(merged.steps).toEqual(ready.steps);
    expect(merged.steps.map((step) => step.id)).not.toContain('resume');
    expect(rowOf(viewOfOutcome(merged, BRANCH), 'Ambiente')).toMatch(/^Criado em /);
    expect(rowOf(viewOfOutcome(merged, BRANCH), 'Branch-base')).not.toContain('retomado');
  });

  it('se o ambiente já existia, as duas respostas dizem retomado e vale a segunda', () => {
    const first = { ...resumedAnswer, steps: [] };

    expect(keepFirstResult(first, resumedAnswer)).toBe(resumedAnswer);
  });
});

describe('os passos de submódulos e LFS ao retomar o ambiente', () => {
  const asked = [
    { id: 'submodules', label: 'Submódulos', status: 'done' as const, detail: '2 baixados' },
    { id: 'lfs', label: 'LFS', status: 'warning' as const, detail: 'git-lfs não instalado' }
  ];

  it('a resposta que retoma não traz esses passos: eles continuam, vindos da primeira', () => {
    const first = { ...ready, steps: [...ready.steps, ...asked] };

    const merged = keepOptionalSteps(first, ready);

    expect(merged.steps).toEqual([...ready.steps, ...asked]);
  });

  it('se a segunda resposta já traz o passo, vale o resultado do pedido original', () => {
    const resumed = {
      ...ready,
      steps: [{ id: 'submodules', label: 'Submódulos', status: 'skipped' as const, detail: null }, ...ready.steps]
    };

    const merged = keepOptionalSteps({ ...ready, steps: asked }, resumed);

    expect(merged.steps.filter((step) => step.id === 'submodules')).toEqual([asked[0]]);
    expect(merged.steps.map((step) => step.id)).toEqual(['submodules', ...ready.steps.map((step) => step.id), 'lfs']);
  });

  it('sem pedido de download, a segunda resposta fica como está', () => {
    expect(keepOptionalSteps(ready, ready)).toBe(ready);
  });
});
