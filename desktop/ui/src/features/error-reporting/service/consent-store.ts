import { readPreference, writePreference } from '@/shared/utils';

const KEY = 'spock.errorReporting';

/** Só vale o que a pessoa ligou: sem preferência guardada, ou com o armazenamento recusando, o envio fica desligado. */
export function readConsent(): boolean {
  return readPreference(KEY) === 'on';
}

export function writeConsent(on: boolean): void {
  writePreference(KEY, on ? 'on' : 'off');
}
