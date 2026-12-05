import type { ReactNode } from 'react';

/** Uma tela do menu como o Início a mostra: só o que precisa para listar e abrir. */
export interface HomeAreaScreen {
  id: string;
  label: string;
  /** Uma frase curta: aparece como dica, para quem não conhece o nome da tela. */
  summary?: string;
  to: string;
  icon: ReactNode;
  /** A tela só tem o que mostrar com um projeto aberto. */
  needsProject?: boolean;
}

/** Uma área do menu como o Início a mostra. Quem conhece o menu é a camada de cima, que monta esta lista. */
export interface HomeArea {
  id: string;
  label: string;
  description: string;
  to: string;
  icon: ReactNode;
  screens: readonly HomeAreaScreen[];
}

/** Sem projeto aberto, só as telas que valem para o computador inteiro aparecem; as outras viram um aviso. */
export function visibleScreens(area: HomeArea, hasProject: boolean) {
  const available = hasProject ? area.screens : area.screens.filter((screen) => !screen.needsProject);
  return { available, hidden: area.screens.length - available.length };
}
