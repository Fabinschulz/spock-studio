import catalogFixture from '@contracts/fixtures/integrations/catalog.json';
import connectionsFixture from '@contracts/fixtures/integrations/connections.json';
import integrationsFixture from '@contracts/fixtures/integrations/integrations.json';
import oauthConnectionFixture from '@contracts/fixtures/integrations/oauth-connection.json';
import oauthLoginFixture from '@contracts/fixtures/integrations/oauth-login.json';
import answerFixture from '@contracts/fixtures/management/assistant-answer.json';
import investigationFixture from '@contracts/fixtures/management/investigation.json';
import portfolioAnswerFixture from '@contracts/fixtures/management/portfolio-answer.json';
import portfolioEvidenceFixture from '@contracts/fixtures/management/portfolio-evidence.json';
import evidenceFixture from '@contracts/fixtures/management/assistant-evidence.json';
import forecastFixture from '@contracts/fixtures/management/forecast.json';
import metricsFixture from '@contracts/fixtures/management/metrics.json';
import portfolioFixture from '@contracts/fixtures/management/portfolio.json';
import milestonesFixture from '@contracts/fixtures/management/milestones.json';
import reportFixture from '@contracts/fixtures/management/report.json';
import riskHistoryFixture from '@contracts/fixtures/management/risk-history.json';
import risksFixture from '@contracts/fixtures/management/risks.json';

import { EngineError, type EngineClient } from '@/shared/api';
import type {
  Connection,
  ConnectionHealth,
  ConnectionReach,
  IdeLevel,
  ProjectIntegration,
  RunEvent,
  SyncExecution
} from '@/shared/schema';

type Call = { method: string; params: Record<string, unknown> };

/** Os estados que o motor manda (`ConnectionHealth`), com o texto dele: as telas só repetem o que ele diz. */
export const HEALTHY: ConnectionHealth = { state: 'ok', reason: null, label: 'Conectada', message: null, fix: null };
export const CREDENTIAL_REJECTED: ConnectionHealth = {
  state: 'attention',
  reason: 'credential_rejected',
  label: 'Credencial recusada',
  message: 'O provedor recusou a credencial: o token foi revogado, venceu ou não tem os escopos certos.',
  fix: 'Atualize a credencial da conexão em Serviços.'
};
export const NO_CREDENTIAL: ConnectionHealth = {
  state: 'disconnected',
  reason: 'not_connected',
  label: 'Sem credencial',
  message: 'A conexão está sem credencial ou foi desconectada.',
  fix: 'Reconecte ou atualize a credencial em Serviços.'
};

/** Uma conexão e um vínculo já sincronizado, exatamente como o motor real os devolve (fixtures do contrato). */
export const githubConnection = connectionsFixture.connections[0] as Connection;
export const syncedIntegration = integrationsFixture.integrations[0] as ProjectIntegration;
/** Uma conexão que entrou pela conta do provedor, como o motor a devolve. */
export const oauthConnection = oauthConnectionFixture.connection as Connection;

/** Como o login pela conta termina, do ponto de vista do motor. */
export type OAuthOutcome = 'connected' | 'cancelled' | { code: string; message: string };

const NEVER_SYNCED = { total: 0, byKind: {}, byStatusCategory: {}, lastSyncedAt: null };

/** Respostas do assistente: a do motor real (fixture), uma com afirmações descartadas, ou um erro com código. */
type AssistantReply = 'answer' | 'rejected' | { code: string; message: string };

/** A sincronização fica "em andamento" até a lista ser relida, como no motor real, que roda em segundo plano. */
export function fakeIntegrationEngine(
  initial: {
    connections?: Connection[];
    vaultAvailable?: boolean;
    vaultHint?: string;
    modelConfigured?: boolean;
    assistant?: AssistantReply;
    /** O provedor recusa a credencial ao testar. O motor real não falha: marca a conexão com erro. */
    testRefused?: boolean;
    /** O gh ausente ou deslogado: o motor recusa a conexão pelo login do gh com este código. */
    cliFailure?: { code: string; message: string };
    /** O resumo das conexões: o que o teste quer que o motor diga, ou `fails` para o motor não conseguir. Sem isto, é derivado do que está em memória. */
    reach?: ConnectionReach[] | 'fails';
    /** O motor recusa abrir o login pela conta com este código (por exemplo, o provedor não aceitou registrar o aplicativo). */
    oauthBeginFailure?: { code: string; message: string };
  } = {}
) {
  const calls: Call[] = [];
  let connections = [...(initial.connections ?? [])];
  let integrations: ProjectIntegration[] = [];
  let sequence = 0;
  let linkedItems: unknown[] = [];
  const listeners = new Set<(event: RunEvent) => void>();
  let eventSeq = 0;
  const publish = (type: string, runId: string, data: Record<string, unknown>) => {
    const event: RunEvent = { v: 1, kind: 'event', runId, type, seq: ++eventSeq, data };
    for (const listener of listeners) listener(event);
  };
  const nextId = (prefix: string) => `${prefix}-${String(++sequence).padStart(12, '0')}`;
  // O motor tem um só login pendente por vez, e ele termina por um aviso, não pela resposta do pedido.
  let pendingLogin: { loginId: string; params: Record<string, unknown> } | null = null;
  const completedEvent = (
    loginId: string,
    status: 'connected' | 'cancelled' | 'failed',
    extra: { connectionId?: string; error?: string; message?: string } = {}
  ) =>
    publish('connection.oauth.completed', loginId, {
      loginId,
      status,
      connectionId: extra.connectionId ?? null,
      error: extra.error ?? null,
      message: extra.message ?? null
    });

  const finishRunningSyncs = () => {
    integrations = integrations.map((integration) =>
      integration.syncing
        ? {
            ...integration,
            syncing: false,
            lastSync: syncedIntegration.lastSync,
            checkpoint: syncedIntegration.checkpoint,
            items: syncedIntegration.items
          }
        : integration
    );
  };

  const handlers: Record<string, (params: Record<string, unknown>) => unknown> = {
    'integration.catalog': () => ({
      ...catalogFixture,
      vaultAvailable: initial.vaultAvailable ?? true,
      vaultHint: initial.vaultAvailable === false ? (initial.vaultHint ?? null) : null
    }),
    'connection.list': () => ({ connections }),
    'connection.reach': () => {
      if (initial.reach === 'fails') throw new EngineError('REACH_UNAVAILABLE', 'O resumo não está disponível.');
      if (initial.reach) return { connections: initial.reach };
      const kindLabels: Record<string, string> = { issues: 'Issues', pullRequests: 'Pull requests' };
      return {
        connections: connections.map((connection) => ({
          connectionId: connection.id,
          impact: 'read',
          projects: integrations
            .filter((integration) => integration.connectionId === connection.id)
            .map((integration) => ({
              projectId: integration.projectId,
              projectName: 'Loja',
              resource: integration.scope.resource,
              resourceName: integration.scope.resourceName,
              dataKinds: integration.scope.dataKinds.map((id) => ({ id, label: kindLabels[id] ?? id })),
              feedsKnowledge: integration.policy.feedsKnowledge,
              ide: integration.policy.ide,
              linkedAt: integration.linkedAt
            }))
        }))
      };
    },
    'connection.create': (params) => {
      if (params.secret === 'token-recusado') {
        throw new EngineError('INTEGRATION_AUTH_FAILED', 'O provedor recusou a credencial.');
      }
      if (params.credentialSource === 'cli' && initial.cliFailure) {
        throw new EngineError(initial.cliFailure.code, initial.cliFailure.message);
      }
      const connection: Connection = {
        ...githubConnection,
        id: nextId('conn'),
        provider: String(params.provider),
        name: String(params.name),
        lastSyncAt: null,
        credentialSource: params.credentialSource === 'cli' ? 'cli' : 'token',
        projects: 0
      };
      connections = [...connections, connection];
      return { connection };
    },
    'connection.oauth.begin': (params) => {
      if (initial.oauthBeginFailure)
        throw new EngineError(initial.oauthBeginFailure.code, initial.oauthBeginFailure.message);
      const loginId = nextId('login');
      pendingLogin = { loginId, params };
      return {
        login: {
          ...oauthLoginFixture.login,
          loginId,
          expiresAt: new Date(Date.now() + 5 * 60_000).toISOString()
        }
      };
    },
    'connection.oauth.cancel': (params) => {
      const pending = pendingLogin;
      if (!pending || pending.loginId !== params.loginId) return { cancelled: false };
      pendingLogin = null;
      completedEvent(pending.loginId, 'cancelled');
      return { cancelled: true };
    },
    'connection.test': (params) => {
      const connection = connections.find((entry) => entry.id === params.connectionId);
      if (!connection) throw new EngineError('CONNECTION_NOT_FOUND', 'Conexão não encontrada.');
      const tested: Connection = initial.testRefused
        ? {
            ...connection,
            status: 'error',
            lastError: {
              code: 'INTEGRATION_AUTH_FAILED',
              message: 'O provedor recusou a credencial.',
              at: '2026-11-12T12:00:00+00:00'
            },
            health: CREDENTIAL_REJECTED
          }
        : { ...connection, status: 'connected', lastError: null, health: HEALTHY };
      connections = connections.map((entry) => (entry.id === tested.id ? tested : entry));
      return { connection: tested };
    },
    // Sem credencial a enviar numa conexão pelo login do gh: o motor lê o login de novo e reconecta.
    'connection.rotate': (params) => {
      const connection = connections.find((entry) => entry.id === params.connectionId);
      if (!connection) throw new EngineError('CONNECTION_NOT_FOUND', 'Conexão não encontrada.');
      const updated: Connection = { ...connection, status: 'connected', lastError: null, health: HEALTHY };
      connections = connections.map((entry) => (entry.id === updated.id ? updated : entry));
      return { connection: updated };
    },
    'connection.disconnect': (params) => {
      const connection = connections.find((entry) => entry.id === params.connectionId);
      if (!connection) throw new EngineError('CONNECTION_NOT_FOUND', 'Conexão não encontrada.');
      const updated: Connection = { ...connection, status: 'disconnected', scopes: [], health: NO_CREDENTIAL };
      connections = connections.map((entry) => (entry.id === updated.id ? updated : entry));
      return { connection: updated };
    },
    'connection.remove': (params) => {
      connections = connections.filter((entry) => entry.id !== params.connectionId);
      return { removed: true };
    },
    'integration.list': (params) => {
      const listed = integrations.filter((integration) => integration.projectId === params.projectId);
      finishRunningSyncs();
      return { integrations: listed };
    },
    'integration.link': (params) => {
      const connection = connections.find((entry) => entry.id === params.connectionId);
      const integration: ProjectIntegration = {
        ...syncedIntegration,
        id: nextId('pint'),
        projectId: String(params.projectId),
        connectionId: String(params.connectionId),
        connectionName: connection?.name ?? '',
        scope: {
          resource: String(params.resource),
          resourceName: String(params.resource),
          dataKinds: params.dataKinds as string[]
        },
        checkpoint: null,
        lastSync: null,
        items: NEVER_SYNCED
      };
      integrations = [...integrations, integration];
      return { integration };
    },
    'integration.sync': (params) => {
      integrations = integrations.map((integration) =>
        integration.id === params.integrationId ? { ...integration, syncing: true } : integration
      );
      const sync: SyncExecution = { ...syncedIntegration.lastSync!, status: 'running', finishedAt: null };
      // Como o motor real: a sincronização anda em segundo plano e avisa quando termina, sem esperar ser perguntado.
      setTimeout(() => {
        const done = syncedIntegration.lastSync!;
        publish('sync.finished', sync.id, {
          projectId: params.projectId,
          integrationId: params.integrationId,
          status: 'succeeded',
          incremental: false,
          pages: done.pages,
          fetched: done.fetched,
          created: done.created,
          updated: done.updated,
          unchanged: done.unchanged,
          error: null
        });
      }, 300);
      return { sync };
    },
    'integration.configure': (params) => {
      integrations = integrations.map((integration) =>
        integration.id === params.integrationId
          ? {
              ...integration,
              scope: { ...integration.scope, dataKinds: (params.dataKinds as string[]) ?? integration.scope.dataKinds },
              policy: {
                ...integration.policy,
                feedsKnowledge: (params.feedsKnowledge as boolean) ?? integration.policy.feedsKnowledge,
                ide: (params.ide as IdeLevel) ?? integration.policy.ide,
                trackProgress: (params.trackProgress as boolean) ?? integration.policy.trackProgress
              }
            }
          : integration
      );
      return { integration: integrations.find((integration) => integration.id === params.integrationId) };
    },
    'integration.unlink': (params) => {
      integrations = integrations.filter((integration) => integration.id !== params.integrationId);
      return { removed: true };
    },
    'run.linked': () => ({ items: linkedItems }),
    'integration.history': () => ({ syncs: [syncedIntegration.lastSync] }),
    // Com fonte vinculada, os indicadores que o motor real calculou; sem fonte, a resposta vazia que ele dá.
    'management.metrics': (params) =>
      integrations.some((integration) => integration.projectId === params.projectId)
        ? { ...metricsFixture, projectId: params.projectId }
        : { ...metricsFixture, projectId: params.projectId, complete: false, sources: [], kinds: [] },
    'management.portfolio': () => portfolioFixture,
    'model.status': () => ({
      configured: initial.modelConfigured ?? true,
      provider: initial.modelConfigured === false ? '' : 'openai'
    }),
    'management.evidence': (params) => ({ ...evidenceFixture, projectId: params.projectId }),
    'management.portfolioevidence': (params) => {
      const chosen = (params.projectIds as string[] | undefined) ?? [];
      const projects = portfolioEvidenceFixture.projects.filter(
        (project) => chosen.includes(project.projectId) || chosen.length === 0
      );
      return { ...portfolioEvidenceFixture, projects };
    },
    'management.portfolioask': () => portfolioAnswerFixture,
    'management.investigate': (params) => ({
      ...investigationFixture,
      answer: { ...investigationFixture.answer, projectId: params.projectId }
    }),
    'management.ask': (params) => {
      const reply = initial.assistant ?? 'answer';
      if (typeof reply === 'object') throw new EngineError(reply.code, reply.message);
      return reply === 'answer'
        ? { ...answerFixture, projectId: params.projectId }
        : {
            ...answerFixture,
            projectId: params.projectId,
            summary: '',
            rejected: [
              {
                section: 'Cálculos',
                text: 'A média é de 3,5 entregas.',
                reason: 'Traz o número 3.5, que não está nos fatos citados.'
              }
            ]
          };
    },
    // Com fonte vinculada, os marcos que o motor real calculou; sem fonte, a resposta vazia que ele dá.
    'management.milestones': (params) =>
      integrations.some((integration) => integration.projectId === params.projectId)
        ? { ...milestonesFixture, projectId: params.projectId }
        : { ...milestonesFixture, projectId: params.projectId, complete: false, milestones: [], unassigned: [] },
    // Sem fonte, o histórico vazio que o motor dá: nenhum registro.
    'management.riskhistory': (params) =>
      integrations.some((integration) => integration.projectId === params.projectId)
        ? { ...riskHistoryFixture, projectId: params.projectId }
        : {
            ...riskHistoryFixture,
            projectId: params.projectId,
            since: null,
            lastCheckedAt: null,
            snapshots: 0,
            trails: [],
            omitted: 0
          },
    // Sem decisões registradas: a lista vazia que o motor dá.
    'decision.list': () => ({ decisions: [] }),
    'management.report': (params) => ({ ...reportFixture, projectId: params.projectId, weeks: params.weeks }),
    'management.forecast': (params) =>
      integrations.some((integration) => integration.projectId === params.projectId)
        ? { ...forecastFixture, projectId: params.projectId }
        : { ...forecastFixture, projectId: params.projectId, complete: false, kinds: [] },
    'management.risks': (params) =>
      integrations.some((integration) => integration.projectId === params.projectId)
        ? { ...risksFixture, projectId: params.projectId }
        : { ...risksFixture, projectId: params.projectId, complete: false, hasData: false, risks: [] }
  };

  const client: EngineClient = {
    async request(method, params, schema) {
      calls.push({ method, params });
      const handler = handlers[method];
      if (!handler) throw new Error(`Método sem resposta no dublê: ${method}`);
      return schema.parse(handler(params));
    },
    async onEvent(handler) {
      listeners.add(handler);
      return () => {
        listeners.delete(handler);
      };
    }
  };

  return {
    client,
    calls,
    /** Coloca itens com execuções ligadas, como `run.linked` os devolveria. */
    seedLinked(items: unknown[]) {
      linkedItems = items;
    },
    /** Publica um aviso do motor, como se ele o tivesse enviado. */
    emit: publish,
    /** O navegador voltou (ou não): termina o login pendente como o motor termina, gravando a conexão e avisando. */
    finishOAuth(outcome: OAuthOutcome) {
      const pending = pendingLogin;
      if (!pending) throw new Error('Não há login pendente no dublê.');
      pendingLogin = null;
      if (outcome === 'cancelled') return completedEvent(pending.loginId, 'cancelled');
      if (typeof outcome === 'object') {
        return completedEvent(pending.loginId, 'failed', { error: outcome.code, message: outcome.message });
      }
      const existing = connections.find((entry) => entry.id === pending.params.connectionId);
      const connection: Connection = existing
        ? { ...existing, status: 'connected', lastError: null, health: HEALTHY, checkedAt: '2026-11-12T12:00:00+00:00' }
        : {
            ...oauthConnection,
            id: nextId('conn'),
            name: String(pending.params.name),
            settings: { ...(pending.params.settings as Record<string, string>), accessMode: 'oauth' }
          };
      connections = existing
        ? connections.map((entry) => (entry.id === connection.id ? connection : entry))
        : [...connections, connection];
      completedEvent(pending.loginId, 'connected', { connectionId: connection.id });
    },
    /** Coloca um vínculo já sincronizado num projeto, sem passar pela tela. */
    seed(projectId: string, integration: ProjectIntegration = syncedIntegration) {
      integrations = [...integrations, { ...integration, projectId }];
    }
  };
}
