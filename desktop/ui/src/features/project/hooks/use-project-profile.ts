import { errorMessage, type EngineClient } from '@/shared/api';
import { useAsyncResource, type Resource } from '@/shared/hooks';
import type { ProfileResult } from '@/shared/schema';
import { useCallback, useState } from 'react';

import { readProfile, refreshProfile } from '../service/project-api';

export interface ProjectProfile {
  resource: Resource<ProfileResult>;
  refreshing: boolean;
  refreshError: string | null;
  refresh: () => Promise<void>;
}

/**
 * O perfil tecnológico do projeto, lido uma vez para as abas que o usam (tecnologias, versões em fim de suporte e
 * ferramentas vinculadas). Na primeira visita o motor cria o perfil: a análise só lê o projeto.
 */
export function useProjectProfile(client: EngineClient, projectId: string): ProjectProfile {
  const read = useAsyncResource(
    useCallback(async () => {
      const result = await readProfile(client, projectId);
      return result.profile ? result : refreshProfile(client, projectId);
    }, [client, projectId])
  );
  // O "Atualizar perfil" já traz o perfil novo: ele vale sobre a leitura, sem pedir de novo ao motor.
  const [refreshed, setRefreshed] = useState<ProfileResult | null>(null);
  const [refreshing, setRefreshing] = useState(false);
  const [refreshError, setRefreshError] = useState<string | null>(null);

  const refresh = async () => {
    setRefreshing(true);
    setRefreshError(null);
    try {
      setRefreshed(await refreshProfile(client, projectId));
    } catch (error) {
      setRefreshError(errorMessage(error, 'Não foi possível atualizar o perfil.'));
    } finally {
      setRefreshing(false);
    }
  };

  const resource = refreshed && read.status === 'ready' ? { ...read, value: refreshed } : read;
  return { resource, refreshing, refreshError, refresh };
}
