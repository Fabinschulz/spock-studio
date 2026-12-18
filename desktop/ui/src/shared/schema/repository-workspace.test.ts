import autoCleanupDefaultFixture from '@contracts/fixtures/golden/repo-autocleanup-default.json';
import autoCleanupOffFixture from '@contracts/fixtures/golden/repo-autocleanup-off.json';
import autoCleanupRanFixture from '@contracts/fixtures/golden/repo-autocleanup-ran.json';
import catalogFixture from '@contracts/fixtures/golden/repo-catalog.json';
import cleanupOutcomeFixture from '@contracts/fixtures/golden/repo-cleanup-outcome.json';
import cleanupPlanFixture from '@contracts/fixtures/golden/repo-cleanup-plan.json';
import decisionFixture from '@contracts/fixtures/golden/repo-prepare-decision.json';
import discardFixture from '@contracts/fixtures/golden/repo-discard.json';
import readyFixture from '@contracts/fixtures/golden/repo-prepare-ready.json';
import resolveFixture from '@contracts/fixtures/golden/repo-resolve.json';
import workspacesFixture from '@contracts/fixtures/golden/repo-workspaces.json';
import { describe, expect, it } from 'vitest';
import {
  autoCleanupResultSchema,
  repositoryCatalogResultSchema,
  repositoryCleanupOutcomeResultSchema,
  repositoryCleanupPlanResultSchema,
  repositoryDiscardResultSchema,
  repositoryPrepareResultSchema,
  repositoryResolveResultSchema,
  repositoryWorkspacesResultSchema
} from './repository-workspace';

// As fixtures são o que o motor respondeu de verdade (git real; GitHub simulado), geradas por RepositoryContractTests.
describe('contrato do preparo de repositório (fixtures do motor)', () => {
  it('o preparo pronto traz o ambiente isolado, a base e o estado da pasta original', () => {
    const { outcome } = repositoryPrepareResultSchema.parse(readyFixture);

    expect(outcome.state).toBe('ready');
    expect(outcome.workspace).toMatchObject({
      kind: 'local',
      baseBranch: 'develop',
      baseRef: 'origin/develop',
      workBranch: 'spock/app-1-tarefa',
      created: true
    });
    expect(outcome.workspace?.originalTree).toMatchObject({ clean: true });
    expect(outcome.steps.length).toBeGreaterThan(0);
  });

  it('aceita os passos de submódulos e de LFS, com o aviso que o motor der quando não conseguiu baixar', () => {
    const steps = [
      { id: 'submodules', label: 'Baixar os submódulos', status: 'done', detail: '2 submódulos' },
      { id: 'lfs', label: 'Baixar os arquivos do LFS', status: 'warning', detail: 'O git-lfs não está instalado.' }
    ];
    const { outcome } = repositoryPrepareResultSchema.parse({
      outcome: { ...readyFixture.outcome, steps: [...readyFixture.outcome.steps, ...steps] }
    });

    expect(outcome.steps.slice(-2)).toEqual(steps);
  });

  it('sem base conhecida o motor pede a decisão em vez de escolher', () => {
    const { outcome } = repositoryPrepareResultSchema.parse(decisionFixture);

    expect(outcome.state).toBe('needs_decision');
    expect(outcome.workspace).toBeNull();
    expect(outcome.decision?.options.length).toBeGreaterThan(0);
  });

  it('a resolução do projeto selecionado, o catálogo, a lista e o descarte seguem o formato', () => {
    expect(repositoryResolveResultSchema.parse(resolveFixture).resolution.state).toBe('ready');
    // As branches que servem de base vêm junto, com a escolha da regra padrão; um motor antigo não as manda.
    expect(repositoryResolveResultSchema.parse(resolveFixture).bases).toEqual({
      default: 'develop',
      branches: [{ name: 'develop', local: true, remote: true, task: false }]
    });
    expect(repositoryResolveResultSchema.parse({ resolution: resolveFixture.resolution }).bases).toBeUndefined();
    expect(repositoryCatalogResultSchema.parse(catalogFixture).catalog.repositories[0]).toMatchObject({
      fullName: 'acme/loja',
      private: true
    });
    expect(repositoryWorkspacesResultSchema.parse(workspacesFixture).workspaces[0]?.assessment.safe).toBe(true);
    expect(repositoryDiscardResultSchema.parse(discardFixture).result.discarded).toBe(true);
  });

  it('um estado que o motor não conhece é recusado, não aceito em silêncio', () => {
    expect(() =>
      repositoryPrepareResultSchema.parse({ outcome: { ...readyFixture.outcome, state: 'quase_pronto' } })
    ).toThrow();
  });

  it('o plano de limpeza separa o que sai do que fica, com o motivo', () => {
    const { plan } = repositoryCleanupPlanResultSchema.parse(cleanupPlanFixture);

    expect(plan.minIdleDays).toBe(14);
    expect(plan.workspaces).toHaveLength(1);
    expect(plan.workspaces[0]).toMatchObject({ idleDays: 20, state: 'ready' });
    expect(plan.workspacesKept[0]?.reasons.join(' ')).toContain('não commitadas');
    expect(plan.clones).toEqual([]);
  });

  it('o resultado da limpeza diz item a item o que saiu e o que ficou', () => {
    const { outcome } = repositoryCleanupOutcomeResultSchema.parse(cleanupOutcomeFixture);

    expect(outcome.results).toEqual([expect.objectContaining({ kind: 'workspace', removed: true, reason: null })]);
  });

  it('o plano aceita clones, que a fixture do motor não traz', () => {
    const { plan } = repositoryCleanupPlanResultSchema.parse({
      plan: {
        ...cleanupPlanFixture.plan,
        clones: [{ cloneId: 'abc123def456', projectId: 'p-aaaaaaaaaaaa', repository: 'acme/loja', idleDays: 45 }],
        clonesKept: [{ cloneId: 'fff', repository: null, reasons: ['não está aberto como projeto no Spock'] }]
      }
    });

    expect(plan.clones[0]?.repository).toBe('acme/loja');
    expect(plan.clonesKept[0]?.repository).toBeNull();
  });
});

describe('contrato da limpeza automática (fixtures do motor)', () => {
  it('ligada de partida e sem nenhuma limpeza feita', () => {
    const { autoCleanup } = autoCleanupResultSchema.parse(autoCleanupDefaultFixture);

    expect(autoCleanup.settings.enabled).toBe(true);
    expect(autoCleanup.ran).toBe(false);
    expect(autoCleanup.lastRun).toBeNull();
  });

  it('desligada pela pessoa não roda', () => {
    const { autoCleanup } = autoCleanupResultSchema.parse(autoCleanupOffFixture);

    expect(autoCleanup.settings.enabled).toBe(false);
    expect(autoCleanup.ran).toBe(false);
  });

  it('depois de rodar diz o que saiu', () => {
    const { autoCleanup } = autoCleanupResultSchema.parse(autoCleanupRanFixture);

    expect(autoCleanup).toMatchObject({ ran: true, settings: { enabled: true, minIdleDays: 30 } });
    expect(autoCleanup.lastRun?.removed).toHaveLength(1);
    expect(autoCleanup.lastRun?.failed).toEqual([]);
    expect(autoCleanup.lastRun?.clones).toEqual([]);
  });
});
