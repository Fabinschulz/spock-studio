import { useAsyncResource } from './use-async-resource';

// Nunca resolve: com ele, a leitura desligada fica em "carregando" sem pedir nada ao motor.
const NEVER = () => new Promise<never>(() => undefined);

/**
 * Uma leitura que só serve de dado de apoio: sem `load` (desligada) ou enquanto não chegou, vale nulo; se falhar, vale
 * `onFailure`. Quem precisa mostrar o erro ou dar "Tentar de novo" usa `useAsyncResource`. Quem chama estabiliza `load`
 * (useCallback ou useMemo): trocá-lo descarta a leitura em andamento e volta a nulo, sem mostrar o valor de antes.
 */
export function useQuietRead<T>(load: (() => Promise<T>) | null, onFailure: T | null = null): T | null {
  const resource = useAsyncResource(load ?? NEVER);
  if (resource.status === 'ready') return resource.value;
  return resource.status === 'error' ? onFailure : null;
}
