import catalogFixture from '@contracts/fixtures/golden/repo-catalog.json';
import decisionFixture from '@contracts/fixtures/golden/repo-prepare-decision.json';
import discardFixture from '@contracts/fixtures/golden/repo-discard.json';
import readyFixture from '@contracts/fixtures/golden/repo-prepare-ready.json';
import resolveFixture from '@contracts/fixtures/golden/repo-resolve.json';
import workspacesFixture from '@contracts/fixtures/golden/repo-workspaces.json';
import { describe, expect, it } from 'vitest';
import {
  repositoryCatalogResultSchema,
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

  it('sem base conhecida o motor pede a decisão em vez de escolher', () => {
    const { outcome } = repositoryPrepareResultSchema.parse(decisionFixture);

    expect(outcome.state).toBe('needs_decision');
    expect(outcome.workspace).toBeNull();
    expect(outcome.decision?.options.length).toBeGreaterThan(0);
  });

  it('a resolução do projeto selecionado, o catálogo, a lista e o descarte seguem o formato', () => {
    expect(repositoryResolveResultSchema.parse(resolveFixture).resolution.state).toBe('ready');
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
});
