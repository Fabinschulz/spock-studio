import type { EngineClient } from '@/shared/api';
import { useAsyncResource } from '@/shared/hooks';
import { useCallback, useMemo } from 'react';

import { mcpStatus, type McpStatus } from '../domain/mcp-status';
import { readMcpRegistrations } from '../service/mcp-registrations';
import { createAgentApi } from '../service/agent-api';

/** O estado do MCP no projeto, reaproveitando o diagnóstico por IDE que o motor já calcula; uma falha vira "não sei". */
export function useMcpStatus(client: EngineClient, projectId: string): McpStatus {
  const load = useCallback(() => createAgentApi(client).ideDiagnostics(projectId), [client, projectId]);
  const diagnostics = useAsyncResource(load);
  const registrations = useMemo(() => readMcpRegistrations(projectId), [projectId]);

  if (diagnostics.status === 'loading') return mcpStatus(undefined, registrations);
  return mcpStatus(diagnostics.status === 'ready' ? diagnostics.value : null, registrations);
}
