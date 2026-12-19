import harnessFixture from '@contracts/fixtures/engineering/harness.json';
import knowledgeFixture from '@contracts/fixtures/engineering/knowledge.json';
import knowledgeMapFixture from '@contracts/fixtures/engineering/knowledge-map.json';
import policyFixture from '@contracts/fixtures/engineering/policy.json';
import revisionsFixture from '@contracts/fixtures/engineering/revisions.json';
import profileFixture from '@contracts/fixtures/engineering/profile.json';
import { vi } from 'vitest';

import type { EngineClient } from '@/shared/api';
import { diagnosticsFixture } from '@/test/ide-diagnostics-fixture';

export const project = { projectId: 'p-aaaaaaaaaaaa', displayName: 'Loja', displayPath: '~\\Loja' };

export const item = (name: string, managed = true) => ({ name, path: `.claude/${name}`, managed, issue: null });

export const discovery = {
  projectId: project.projectId,
  projectName: 'Loja',
  stacks: [{ id: 'dotnet', name: '.NET', root: '.', version: '10.0', confidence: 'high', evidence: [], notes: [] }],
  tooling: [{ kind: 'test', name: 'dotnet test', command: 'dotnet test', evidence: [] }],
  aiEnvironments: [],
  inventory: { agents: [item('revisor', false)], skills: [], hooks: [], rules: [], mcpServers: [], evals: [] },
  specification: {
    state: 'not_installed',
    version: null,
    lockedHash: null,
    computedHash: null,
    versionTested: false,
    problems: []
  },
  git: { isRepository: true, hasUncommittedChanges: false, changedPaths: [] },
  tools: { git: null, node: null, python: null, pythonCommand: null },
  hasDeclaredConfig: false,
  declaredAiEnvironments: [],
  warnings: [],
  naming: {
    declaration: 'spock.yaml',
    lock: 'spock.lock',
    stateDirectory: '.spock',
    proposal: '.spock/proposal.json',
    proposalSchema: '.spock/schemas/harness-proposal.v1.schema.json',
    harnessEngineer: 'spock-harness-engineer',
    harnessEngineerAgent: '.claude/agents/spock-harness-engineer.md'
  }
};

export interface EngineOverrides {
  /** O que `project.discover` devolve; o padrão é um projeto com um item não gerenciado. */
  discovery?: unknown;
  /** O que `model.status` devolve; o padrão é um modelo configurado, para o resumo não acusar a falta dele. */
  modelConfigured?: boolean;
}

/** O perfil salvo começa vazio quando `saved` é falso: a tela precisa pedir ao motor que crie o primeiro. */
export function clientWith(
  runs: unknown[],
  saved = true,
  knowledge: unknown = knowledgeFixture,
  compatibility: unknown = null,
  profile: unknown = profileFixture.profile,
  overrides: EngineOverrides = {}
): EngineClient {
  let stored: unknown = saved ? profile : null;
  const refreshed = {
    ...profileFixture.profile,
    analyzedAt: '2026-11-12T12:00:00+00:00',
    history: [
      { at: '2026-11-12T12:00:00+00:00', kind: 'changed', subject: 'Next.js', from: '16.0.1', to: '16.1.0' },
      ...profileFixture.profile.history
    ]
  };
  return {
    request: vi.fn(async (method: string, _params: unknown, schema: { parse(value: unknown): unknown }) => {
      if (method === 'harness.runs') return schema.parse({ runs });
      if (method === 'engineering.profile') return schema.parse({ profile: stored, compatibility });
      if (method === 'engineering.knowledge') return schema.parse(knowledge);
      if (method === 'engineering.knowledge.map') return schema.parse(knowledgeMapFixture);
      if (method === 'engineering.knowledge.refresh') return schema.parse(knowledgeFixture.lastRefresh);
      if (method === 'engineering.knowledge.refresh.status')
        return schema.parse({ projectId: project.projectId, progress: null, last: knowledgeFixture.lastRefresh });
      if (method === 'engineering.harness') return schema.parse(harnessFixture);
      if (method === 'engineering.revisions') return schema.parse(revisionsFixture);
      if (method === 'permission.rule.list') return schema.parse({ rules: [] });
      if (method === 'engineering.policy') return schema.parse(policyFixture);
      if (method === 'model.status')
        return schema.parse({ configured: overrides.modelConfigured ?? true, provider: 'openrouter' });
      if (method === 'ide.diagnostics') return schema.parse({ diagnostics: diagnosticsFixture() });
      if (method === 'engineering.analyze') {
        stored = stored === null ? profileFixture.profile : refreshed;
        return schema.parse({ profile: stored });
      }
      return schema.parse(overrides.discovery ?? discovery);
    }),
    onEvent: vi.fn()
  } as unknown as EngineClient;
}
