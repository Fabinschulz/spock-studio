import { useCallback, useState } from 'react';

/** O que a tela diz depois de tirar algo de uma lista, com o caminho de volta quando existe. */
export interface UndoNotice {
  message: string;
  /** Desfaz a remoção. Sem isto o aviso só informa. */
  undo?: () => unknown;
}

export interface UndoFeedback {
  /** `id` muda a cada aviso: o mesmo texto repetido reinicia o tempo e é lido de novo pelo leitor de tela. */
  notice: (UndoNotice & { id: number }) | null;
  announce: (notice: UndoNotice) => void;
  dismiss: () => void;
}

/** Um aviso por vez: o mais recente substitui o anterior, que já não tem o que desfazer depois de outra remoção. */
export function useUndoFeedback(): UndoFeedback {
  const [notice, setNotice] = useState<UndoFeedback['notice']>(null);
  const announce = useCallback(
    (next: UndoNotice) => setNotice((previous) => ({ ...next, id: (previous?.id ?? 0) + 1 })),
    []
  );
  const dismiss = useCallback(() => setNotice(null), []);
  return { notice, announce, dismiss };
}
