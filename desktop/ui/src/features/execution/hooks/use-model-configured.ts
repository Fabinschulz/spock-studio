import { createModelApi } from '@/features/settings';
import type { EngineClient } from '@/shared/api';
import { useEffect, useState } from 'react';

/**
 * Se há modelo de IA configurado, perguntado só quando a tela precisa da resposta (a execução terminou). Uma falha ao
 * perguntar conta como "não": a ação de configurar é oferecida e a pessoa vê o estado real na tela de modelos.
 */
export function useModelConfigured(client: EngineClient, enabled: boolean): boolean | null {
  const [configured, setConfigured] = useState<boolean | null>(null);

  useEffect(() => {
    if (!enabled) return;
    let active = true;
    createModelApi(client)
      .status()
      .then(
        (status) => active && setConfigured(status.configured),
        () => active && setConfigured(false)
      );
    return () => {
      active = false;
    };
  }, [client, enabled]);

  return configured;
}
