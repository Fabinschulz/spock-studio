import { useCallback, useState } from 'react';

import type { Reporter } from '../domain/reporter';
import { canRememberChoice, readConsent, writeConsent } from '../service/consent-store';
import { sendConsentToHost } from '../service/host-consent';

/**
 * A preferência só muda depois de o serviço responder: ligar que falhou não deixa "ligado" na tela nem guardado, e quem
 * desligou fica desligado mesmo que fechar o serviço demore.
 */
export function useErrorReporting(reporter: Reporter) {
  const [remembers] = useState(canRememberChoice);
  const [enabled, setEnabled] = useState(() => reporter.available && readConsent());
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);

  const change = useCallback(
    async (on: boolean) => {
      setBusy(true);
      setError(null);
      try {
        if (on) {
          if (!(await reporter.enable())) return;
        } else {
          await reporter.disable();
        }
        writeConsent(on);
        setEnabled(on);
        void sendConsentToHost(on);
      } catch {
        setError(
          on
            ? 'Não foi possível ligar o envio agora. Nada foi enviado; tente de novo em instantes.'
            : 'Não foi possível desligar o envio por inteiro. Feche e abra o aplicativo para garantir que nada seja enviado.'
        );
      } finally {
        setBusy(false);
      }
    },
    [reporter]
  );

  return { available: reporter.available, remembers, enabled, busy, error, change };
}
