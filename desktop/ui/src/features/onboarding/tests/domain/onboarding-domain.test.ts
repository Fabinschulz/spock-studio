import type { HubEntry } from '@/features/connections-hub';
import type { AiTool, Discovery, HarnessStatus, ProjectIntegration, ProjectKnowledge } from '@/shared/schema';
import { describe, expect, it } from 'vitest';

import { connectionCounts, groupConnections } from '../../domain/connection-order';
import { projectFacts } from '../../domain/project-facts';
import { summaryRows } from '../../domain/summary';

const entry = (id: string, kind: HubEntry['kind'], provider: string, health: HubEntry['health']): HubEntry => ({
  id,
  kind,
  provider,
  name: id,
  detail: '',
  health,
  statusLabel: health,
  tone: 'neutral',
  checkedAt: null,
  failure: null,
  projects: null,
  manageTo: '/conexoes',
  recheck: health === 'available' ? null : { kind, id }
});

const JIRA = entry('jira', 'service', 'jira', 'ok');
const GITHUB = entry('github', 'service', 'github', 'attention');
const AWS = entry('aws', 'cloud', 'aws', 'available');
const AZURE = entry('azure', 'cloud', 'azure', 'ok');
const OPENAI = entry('openai', 'model', 'openai', 'available');

describe('configuração guiada · conexões', () => {
  it('as do perfil vêm primeiro; das outras só as que a pessoa já conectou', () => {
    const groups = groupConnections([JIRA, GITHUB, AWS, AZURE, OPENAI], ['management']);
    expect(groups.relevant.map((item) => item.id)).toEqual(['jira', 'github', 'openai']);
    expect(groups.others.map((item) => item.id)).toEqual(['azure']);
  });

  it('perfis combinados somam as conexões de cada um', () => {
    const groups = groupConnections([JIRA, AWS, AZURE], ['management', 'engineering']);
    expect(groups.relevant.map((item) => item.id)).toEqual(['jira', 'aws', 'azure']);
  });

  it('sem perfil, mostra todas', () => {
    expect(groupConnections([JIRA, AWS], []).relevant).toHaveLength(2);
  });

  it('conta prontas e as que pedem uma ação da pessoa', () => {
    expect(connectionCounts([JIRA, GITHUB, AWS, AZURE])).toEqual({ ready: 2, attention: 1 });
  });
});

const discovery = {
  git: { isRepository: true, hasUncommittedChanges: false, changedPaths: [] },
  stacks: [
    { id: 'dotnet', name: '.NET', root: '.', version: '10.0', confidence: 'high', evidence: [], notes: [] },
    { id: 'react', name: 'React', root: 'ui', version: null, confidence: 'high', evidence: [], notes: [] }
  ]
} as unknown as Discovery;

describe('onboarding · projeto', () => {
  it('diz o que leu: git, tecnologias, Harness, índice e fontes vinculadas', () => {
    const facts = projectFacts({
      discovery,
      harness: { applied: true } as HarnessStatus,
      knowledge: { indexState: 'read', indexed: 1 } as ProjectKnowledge,
      integrations: [{ scope: { resourceName: 'Projeto ABC' } } as ProjectIntegration]
    });
    expect(Object.fromEntries(facts.map((fact) => [fact.id, fact.value]))).toEqual({
      repository: 'Git',
      stacks: '.NET 10.0, React',
      harness: 'Configurado',
      knowledge: '1 arquivo',
      integrations: 'Projeto ABC'
    });
  });

  it('uma leitura que falhou aparece como nula, sem esconder a linha nem inventar valor', () => {
    const facts = projectFacts({ discovery: null, harness: null, knowledge: null, integrations: null });
    expect(facts).toHaveLength(5);
    expect(facts.every((fact) => fact.value === null)).toBe(true);
  });
});

const agent = { name: 'Claude Code', installed: true, harnessSupport: true } as AiTool;

describe('onboarding · resumo', () => {
  it('tudo pronto', () => {
    const rows = summaryRows({
      profiles: ['engineering', 'quality'],
      projectName: 'loja',
      connections: [JIRA],
      modelConfigured: true,
      agents: [agent]
    });
    expect(rows.map((row) => row.state)).toEqual(['done', 'done', 'done', 'done']);
    expect(rows[0]?.text).toBe('Engenharia e Qualidade');
    expect(rows[3]?.text).toBe('Pronto: chave de provedor configurada e agente instalado (Claude Code).');
  });

  it('pendências viram texto, e sem resposta do motor a linha diz que não leu em vez de dizer que falta', () => {
    const rows = summaryRows({
      profiles: [],
      projectName: null,
      connections: null,
      modelConfigured: null,
      agents: null
    });
    expect(rows.map((row) => row.state)).toEqual(['pending', 'pending', 'unknown', 'unknown']);
  });

  it('sem chave nem agente, o modelo fica pendente e diz o que deixa de funcionar', () => {
    const [, , connections, model] = summaryRows({
      profiles: [],
      projectName: null,
      connections: [GITHUB, AWS],
      modelConfigured: false,
      agents: []
    });
    expect(connections).toMatchObject({ state: 'pending', text: '1 pedindo atenção' });
    expect(model).toMatchObject({ state: 'pending' });
    expect(model?.text).toContain('não conversa com IA');
  });
});
