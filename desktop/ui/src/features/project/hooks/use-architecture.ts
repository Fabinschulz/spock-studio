import type { EngineClient } from '@/shared/api';
import { useAsyncResource } from '@/shared/hooks';
import type { ProjectModernization } from '@/shared/schema';
import { useCallback, useEffect, useRef } from 'react';

import { planHasCapability } from '../domain/modernization-gates';
import { readArchitecture, readModernization, readModernizationGates } from '../service/project-api';

/**
 * A arquitetura e o plano de modernização são lidos uma vez na área de trabalho: a lista lateral diz o que há em cada um e o
 * painel mostra o detalhe. "Ler de novo" mantém o resultado anterior na tela até o novo chegar.
 */
export function useArchitecture(client: EngineClient, projectId: string) {
  return useAsyncResource(
    useCallback(() => readArchitecture(client, projectId), [client, projectId]),
    { keepPrevious: true }
  );
}

export function useModernization(client: EngineClient, projectId: string) {
  return useAsyncResource(
    useCallback(() => readModernization(client, projectId), [client, projectId]),
    { keepPrevious: true }
  );
}

/**
 * Os portões dos passos do plano. Só são pedidos quando o plano é válido e algum passo diz a funcionalidade que entrega, e
 * são relidos a cada leitura nova do plano (uma decisão, uma conclusão, o "Ler de novo"): o estado de paridade e as
 * verificações mudam por fora desta tela. Os de antes ficam na tela até os novos chegarem.
 */
export function useModernizationGates(client: EngineClient, projectId: string, modernization: ProjectModernization) {
  const linked = Boolean(modernization.plan?.valid) && planHasCapability(modernization.plan?.steps ?? []);
  const gates = useAsyncResource(
    useCallback(
      () => (linked ? readModernizationGates(client, projectId) : Promise.resolve(null)),
      [client, projectId, linked]
    ),
    { keepPrevious: true }
  );
  const { reload } = gates;
  const read = useRef(modernization);
  useEffect(() => {
    if (read.current === modernization) return;
    read.current = modernization;
    reload();
  }, [modernization, reload]);
  return gates;
}

export type ArchitectureResource = ReturnType<typeof useArchitecture>;
export type ModernizationResource = ReturnType<typeof useModernization>;
