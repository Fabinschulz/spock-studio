import { readPreference, writePreference } from '@/shared/utils';

import { UI_LOCALES, type UiLocale } from './types';

const UI_KEY = 'spock.ui.locale';
const AGENTS_KEY = 'spock.agents.locale';

export function isUiLocale(value: string | null | undefined): value is UiLocale {
  return UI_LOCALES.includes(value as UiLocale);
}

export function readUiLocale(): UiLocale {
  const stored = readPreference(UI_KEY);
  return isUiLocale(stored) ? stored : 'pt-BR';
}

export function writeUiLocale(locale: UiLocale): void {
  writePreference(UI_KEY, locale);
}

export function readAgentsLocale(): UiLocale {
  const stored = readPreference(AGENTS_KEY);
  return isUiLocale(stored) ? stored : 'pt-BR';
}

export function writeAgentsLocale(locale: UiLocale): void {
  writePreference(AGENTS_KEY, locale);
}
