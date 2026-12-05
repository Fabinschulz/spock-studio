import { readPreference, writePreference } from './preference';

const RESTORE_LAST_PROJECT_KEY = 'spock.restoreLastProject';
const OFF = 'off';

/** Ao abrir o aplicativo, volta ao último projeto. Só a escolha explícita de desligar muda o padrão. */
export function readRestoreLastProject(): boolean {
  return readPreference(RESTORE_LAST_PROJECT_KEY) !== OFF;
}

export function writeRestoreLastProject(on: boolean): void {
  writePreference(RESTORE_LAST_PROJECT_KEY, on ? 'on' : OFF);
}
