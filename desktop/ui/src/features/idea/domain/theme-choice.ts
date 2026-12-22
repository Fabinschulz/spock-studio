import type { IdeaArtifact, ThemeProposalView } from '@/shared/schema';
import { ideaArchitectureView } from '@/shared/schema';

export const THEME_MODE_LABELS = {
  system: 'Acompanha o sistema da pessoa',
  light: 'Sempre claro',
  dark: 'Sempre escuro'
} as const;

export const DENSITY_LABELS = {
  comfortable: 'Confortável (campos e botões de 56px)',
  compact: 'Compacta (campos e botões de 40px)'
} as const;

export interface ThemeForm {
  proposal: string;
  mode: keyof typeof THEME_MODE_LABELS;
  density: keyof typeof DENSITY_LABELS;
  /** Cor de marca opcional; vazia usa a da proposta. */
  brand: string;
}

const BRAND = /^#[0-9a-fA-F]{6}$/;

export const brandError = (brand: string) =>
  brand === '' || BRAND.test(brand) ? null : 'Use o formato #RRGGBB, por exemplo #0F6E6A.';

/** As propostas que o motor anexou à arquitetura; vazio quando o design system não é o kit. */
export function themeProposals(artifact: IdeaArtifact): ThemeProposalView[] {
  return ideaArchitectureView.safeParse(artifact).data?.themeProposals ?? [];
}

/** O tema que a pessoa já tinha gravado no projeto, se houver: é o único que vem marcado. */
export function savedTheme(artifact: IdeaArtifact): ThemeForm | null {
  const saved = ideaArchitectureView.safeParse(artifact).data?.savedTheme;
  if (!saved) return null;
  return {
    proposal: saved.proposal,
    mode: saved.mode in THEME_MODE_LABELS ? (saved.mode as ThemeForm['mode']) : 'system',
    density: saved.density in DENSITY_LABELS ? (saved.density as ThemeForm['density']) : 'comfortable',
    brand: saved.brand ?? ''
  };
}

/** Grava a escolha em `designSystem.theme`, marcada como da pessoa: é só assim que o motor a aceita. */
export function withTheme(artifact: IdeaArtifact, theme: ThemeForm): IdeaArtifact {
  const designSystem = (artifact.designSystem ?? {}) as Record<string, unknown>;
  const { brand, ...chosen } = theme;
  return {
    ...artifact,
    designSystem: {
      ...designSystem,
      theme: { ...chosen, ...(brand ? { brand } : {}), chosenBy: 'pessoa' }
    }
  };
}
