import { useCallback, useEffect, useRef } from 'react';

/**
 * Um botão que abre um formulário no lugar dele some do DOM enquanto o formulário está aberto, e o foco cai no `<body>`
 * (WCAG 2.4.3: quem usa leitor de tela volta ao início da página). `openKey` é o gatilho aberto agora, ou `null`; ao
 * fechar, o foco volta ao botão que abriu. `register(chave)` entrega o `ref` de cada botão.
 */
export function useReturnFocus(openKey: string | null) {
  const triggers = useRef(new Map<string, HTMLElement>());
  const previous = useRef<string | null>(null);

  useEffect(() => {
    if (openKey === null && previous.current !== null) triggers.current.get(previous.current)?.focus();
    previous.current = openKey;
  }, [openKey]);

  return useCallback(
    (key: string) => (element: HTMLElement | null) => {
      if (element) triggers.current.set(key, element);
      else triggers.current.delete(key);
    },
    []
  );
}
