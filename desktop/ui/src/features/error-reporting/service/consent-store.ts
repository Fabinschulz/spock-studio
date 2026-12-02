import { readPreference, writePreference } from '@/shared/utils';

const KEY = 'spock.errorReporting';
const NOTICE_KEY = 'spock.errorReporting.notice';
const PROBE_KEY = 'spock.errorReporting.probe';

/**
 * O armazenamento guarda de verdade? O padrão é ligado, então um "desligar" que não dura (armazenamento bloqueado ou cheio)
 * seria uma promessa falsa: a pessoa desligaria e, na abertura seguinte, o envio voltaria.
 */
export function canRememberChoice(): boolean {
  try {
    window.localStorage.setItem(PROBE_KEY, '1');
    const kept = window.localStorage.getItem(PROBE_KEY) === '1';
    window.localStorage.removeItem(PROBE_KEY);
    return kept;
  } catch {
    return false;
  }
}

/** Ligado por padrão (ADR-0012), até a pessoa desligar. Sem como guardar a escolha dela, não liga. */
export function readConsent(): boolean {
  return canRememberChoice() && readPreference(KEY) !== 'off';
}

export function writeConsent(on: boolean): void {
  writePreference(KEY, on ? 'on' : 'off');
}

/** O aviso da primeira abertura já foi dado e dispensado. */
export function noticeSeen(): boolean {
  return readPreference(NOTICE_KEY) === 'seen';
}

export function markNoticeSeen(): void {
  writePreference(NOTICE_KEY, 'seen');
}
