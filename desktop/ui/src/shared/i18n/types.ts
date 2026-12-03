export const UI_LOCALES = ['pt-BR', 'en'] as const;
export type UiLocale = (typeof UI_LOCALES)[number];

export type MessageTree = {
  [key: string]: string | MessageTree;
};
