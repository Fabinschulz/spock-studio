import { errorMessage } from '@/shared/api';
import type { Resource } from '@/shared/hooks';
import type { ReactNode } from 'react';
import { ErrorState } from '@mariliz/ui-kit';

import { SkeletonList } from '../../atoms/skeleton';

interface ResourceViewProps<T> {
  resource: Resource<T>;
  /** O que dizer enquanto lê, no gerúndio: "Lendo o portfólio…". */
  loading: string;
  fallbackError: string;
  /** Sem isto, vale o `reload` da própria leitura (se ela tiver um). */
  onRetry?: () => void;
  /**
   * Formato do conteúdo no primeiro carregamento. Sem isto, usa o esqueleto de lista
   * (REF-R10: skeleton na carga inicial; LoadingState fica para ação em andamento).
   */
  skeleton?: ReactNode;
  children: (value: T) => ReactNode;
}

export function ResourceView<T>({
  resource,
  loading,
  fallbackError,
  onRetry,
  skeleton,
  children
}: ResourceViewProps<T>) {
  if (resource.status === 'loading') return skeleton ?? <SkeletonList label={loading} />;
  if (resource.status === 'error') {
    return <ErrorState onRetry={onRetry ?? resource.reload}>{errorMessage(resource.error, fallbackError)}</ErrorState>;
  }
  return <>{children(resource.value)}</>;
}
