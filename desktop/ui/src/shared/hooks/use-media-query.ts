import { useCallback, useSyncExternalStore } from 'react';

/**
 * O `resize` da janela cobre as consultas de tamanho em toda WebView. As de preferência do sistema (movimento, contraste, cores
 * forçadas) mudam sem redimensionar nada, e só o `change` da própria consulta as avisa: ele é ouvido quando a WebView o oferece.
 */
function useSubscribe(query: string) {
  return useCallback(
    (onChange: () => void) => {
      window.addEventListener('resize', onChange);
      const list = typeof window.matchMedia === 'function' ? window.matchMedia(query) : null;
      const listens = list !== null && typeof list.addEventListener === 'function';
      if (listens) list.addEventListener('change', onChange);
      return () => {
        window.removeEventListener('resize', onChange);
        if (listens) list.removeEventListener('change', onChange);
      };
    },
    [query]
  );
}

/** Sem `matchMedia` (jsdom) a consulta responde que não casa: o layout padrão é o da janela larga. */
export function useMediaQuery(query: string): boolean {
  return useSyncExternalStore(
    useSubscribe(query),
    () => typeof window.matchMedia === 'function' && window.matchMedia(query).matches,
    () => false
  );
}
