import { readPreference, writePreference } from './preference';

const RESTORE_LAST_PROJECT_KEY = 'spock.restoreLastProject';
const APPEARANCE_KEY = 'spock.appearance';
const OFF = 'off';

export type Appearance = 'dark' | 'light';

/** O padrão é o tema escuro. Só a escolha explícita de claro muda. */
export function readAppearance(): Appearance {
  return readPreference(APPEARANCE_KEY) === 'light' ? 'light' : 'dark';
}

export function writeAppearance(appearance: Appearance): void {
  writePreference(APPEARANCE_KEY, appearance);
}

/** Ao abrir o aplicativo, volta ao último projeto. Só a escolha explícita de desligar muda o padrão. */
export function readRestoreLastProject(): boolean {
  return readPreference(RESTORE_LAST_PROJECT_KEY) !== OFF;
}

export function writeRestoreLastProject(on: boolean): void {
  writePreference(RESTORE_LAST_PROJECT_KEY, on ? 'on' : OFF);
}
