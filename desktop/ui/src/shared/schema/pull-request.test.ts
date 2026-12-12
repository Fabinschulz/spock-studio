import fullFixture from '@contracts/fixtures/golden/pullrequest-detail.json';
import partialFixture from '@contracts/fixtures/golden/pullrequest-detail-partial.json';
import { describe, expect, it } from 'vitest';
import { pullRequestViewResultSchema } from './pull-request';

// As fixtures são o que o motor respondeu de verdade (provedor simulado), geradas por PullRequestInspectionTests.
describe('contrato da leitura do pull request (fixtures do motor)', () => {
  it('a leitura completa traz commits, diff, checks, revisões, comentários e a tarefa ligada', () => {
    const { view } = pullRequestViewResultSchema.parse(fullFixture);
    const pr = view.pullRequest;

    expect(pr).toMatchObject({ repository: 'acme/app', number: '7', state: 'open', baseBranch: 'main' });
    expect(pr.commits?.length).toBeGreaterThan(0);
    expect(pr.files?.some((file) => file.patch?.startsWith('@@'))).toBe(true);
    expect(pr.files?.some((file) => file.patchOmitted)).toBe(true);
    expect(pr.checks?.map((check) => check.conclusion)).toContain('failure');
    expect(pr.comments?.map((comment) => comment.kind).sort()).toEqual([
      'general',
      'inline',
      'inline',
      'inline',
      'review'
    ]);
    expect(pr.comments?.find((comment) => comment.outdated)).toMatchObject({ kind: 'inline', path: 'src/Antigo.cs' });
    expect(pr.gaps).toEqual([]);
    expect(view.tickets).toEqual([expect.objectContaining({ key: 'APP-123', matchedBy: 'branch', synced: true })]);
  });

  it('a leitura parcial diz o que não foi lido e por quê, em vez de esconder', () => {
    const { view } = pullRequestViewResultSchema.parse(partialFixture);
    const pr = view.pullRequest;

    expect(pr.checks).toBeNull();
    expect(pr.gaps.map((gap) => [gap.section, gap.code])).toEqual(
      expect.arrayContaining([
        ['checks', 'INTEGRATION_FORBIDDEN'],
        ['comments', 'INTEGRATION_RATE_LIMITED']
      ])
    );
    expect(pr.gaps.every((gap) => gap.message.length > 0)).toBe(true);
    // As partes que o provedor entregou continuam.
    expect(pr.commits?.length).toBeGreaterThan(0);
    expect(pr.files?.length).toBeGreaterThan(0);
  });

  it('recusa uma resposta sem as partes que a tela precisa', () => {
    const broken = { view: { ...fullFixture.view, pullRequest: { ...fullFixture.view.pullRequest, gaps: undefined } } };

    expect(pullRequestViewResultSchema.safeParse(broken).success).toBe(false);
  });
});
