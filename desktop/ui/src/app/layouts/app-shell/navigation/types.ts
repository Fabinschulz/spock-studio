import type { UsageProfileId } from '@/shared/usage-profile';
import type { ReactNode } from 'react';

/** Uma tela que divide o item do menu com outras. `keywords` guarda o nome antigo, para a busca ainda achá-la por ele. */
export interface NavTab {
  id: string;
  label: string;
  to: string;
  keywords?: string;
  /** Vale no lugar do layout do item: uma jornada passo a passo pode dividir o item com uma área de trabalho. */
  layout?: 'page' | 'workspace';
}

/** Tinta leve do ícone: sotaque semântico, sem neon. */
export type NavIconTone = 'primary' | 'success' | 'warning' | 'danger' | 'info' | 'neutral';

export interface NavItem {
  id: string;
  /** O painel abre uma seção com este título quando o grupo muda de um item para o seguinte. */
  group?: string;
  /** O nome que a pessoa lê: diz para que a tela serve. */
  label: string;
  icon: ReactNode;
  /** Cor do ícone no menu; o padrão herda o sotaque da área. */
  iconTone?: NavIconTone;
  /** Uma frase sobre o que se faz ali; a busca a mostra e a usa para achar a tela. */
  description?: string;
  /** A versão curta da descrição, que cabe sob o nome no painel da área: diz para que a tela serve a quem não conhece o nome. */
  summary?: string;
  /** O nome técnico, quando difere do apresentado: quem o conhece ainda acha a tela por ele. */
  technical?: string;
  /** Outras palavras com que a pessoa procura a tela, que o nome e a descrição não trazem (como "documentos"). */
  keywords?: string;
  /** A tela só tem o que mostrar com um projeto aberto: sem ele, o painel a guarda em "Depois de abrir um projeto". */
  needsProject?: boolean;
  /** Sem destino = indisponível; `unavailableReason` diz por quê. */
  to?: string;
  end?: boolean;
  unavailableReason?: string;
  activity?: { label: string; text: string; tone: 'warning' | 'info' };
  /** O item fica marcado em qualquer uma delas, e a página mostra as abas para ir de uma à outra. */
  tabs?: readonly NavTab[];
  /**
   * `workspace` entrega à tela a área de trabalho inteira, sem margem nem rolagem da página: a tela organiza as próprias
   * regiões (lista, editor, resultado). O padrão é a página, com a coluna de leitura.
   */
  layout?: 'page' | 'workspace';
  /** Os perfis que veem a tela no menu; sem a lista, todos. Visibilidade, não autorização: a rota abre do mesmo jeito. */
  profiles?: readonly UsageProfileId[];
}

/**
 * Destinos da sidebar, por responsabilidade: o que se faz agora (`home`), a IA que amplifica o trabalho
 * (`intelligence`), o projeto, do código à gestão (`projects`), a verificação e a decisão humana (`quality`), o que o
 * aplicativo alcança fora dele (`connections`) e as preferências do aplicativo (`settings`).
 */
export type AreaId = 'home' | 'intelligence' | 'projects' | 'quality' | 'connections' | 'settings';

/** Uma área do aplicativo: um grupo da sidebar e, dentro dele, as telas. A Home não tem telas próprias. */
export interface NavArea {
  id: AreaId;
  label: string;
  icon: ReactNode;
  to: string;
  description: string;
  /** Nomes antigos da área, para a busca ainda achá-la por eles. */
  keywords?: string;
  items: NavItem[];
  /** Telas da área que não aparecem na lista (abrem a partir de outra). */
  alsoOwns?: readonly string[];
  /** Quando há telas que só funcionam com um projeto aberto: o aviso que o painel mostra enquanto não há. */
  needsProjectNotice?: string;
  /** As telas da área são do projeto aberto: o painel diz de qual projeto, para não se confundir com o que é global. */
  projectScoped?: boolean;
  /** Os perfis que veem a área no menu; sem a lista, todos. Dentro dela, cada tela ainda pode restringir. */
  profiles?: readonly UsageProfileId[];
}
