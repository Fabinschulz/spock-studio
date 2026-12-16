import { useUsageProfiles } from '@/shared/usage-profile';
import { useMemo } from 'react';

import { navigationFor, type Navigation } from './navigation';

/** O menu dos perfis escolhidos; trocar o perfil em Configurações refaz o menu na hora, sem reiniciar. */
export function useNavigation(): Navigation {
  const { profiles } = useUsageProfiles();
  return useMemo(() => navigationFor(profiles), [profiles]);
}
