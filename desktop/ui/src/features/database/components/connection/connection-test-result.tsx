import { InlineNotice } from '@/shared/components';
import type { DatabaseCheck } from '@/shared/schema';
import { useEffect, useRef } from 'react';

import styles from './connection-drawer.module.scss';

interface ConnectionTestResultProps {
  /** O resultado da conferência feita logo depois de salvar; nulo antes de testar ou depois de a pessoa mexer nos campos. */
  check: DatabaseCheck | null;
  testing: boolean;
}

/**
 * O resultado do "Testar conexão", dentro do painel, junto do que a pessoa digitou. A conferência só abre a porta do
 * endereço: dizer "respondeu" não promete que o usuário e a senha servem, e o texto do motor já avisa isso.
 */
export function ConnectionTestResult({ check, testing }: ConnectionTestResultProps) {
  const ref = useRef<HTMLDivElement>(null);
  const shown = testing || check !== null;

  // O formulário é longo e a faixa de botões cobre o rodapé: o resultado é trazido à vista, sem tirar o foco do botão.
  useEffect(() => {
    if (shown) ref.current?.scrollIntoView?.({ block: 'nearest' });
  }, [shown, check]);

  if (!shown) return null;
  return (
    <div ref={ref} className={styles.result}>
      {testing ? (
        <InlineNotice tone="info">Salvando e testando a conexão…</InlineNotice>
      ) : check ? (
        <InlineNotice
          tone={check.reachable ? 'success' : 'warning'}
          title={check.reachable ? 'Respondeu agora' : 'Não respondeu agora'}
        >
          {check.message}
        </InlineNotice>
      ) : null}
    </div>
  );
}
