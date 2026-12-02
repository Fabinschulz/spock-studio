import { Disclosure, InlineNotice, PageSection } from '@/shared/components';
import { Checkbox } from '@mariliz/ui-kit';

import type { Reporter } from '../domain/reporter';
import { useErrorReporting } from '../hooks/use-error-reporting';
import { reporter as defaultReporter } from '../service/reporting';
import styles from './error-reporting-section.module.scss';

const SENT = [
  'O tipo e a mensagem do erro, e o rastro de onde ele aconteceu no código do aplicativo.',
  'A versão do Spock Studio, o sistema operacional e a versão do navegador interno.'
];

const NEVER_SENT = [
  'Chaves, senhas e tokens: o que parecer segredo é trocado por um marcador antes de sair do computador.',
  'Caminhos de pasta e endereços de e-mail, também trocados por marcadores.',
  'Nome de projeto, texto dos seus pedidos e conteúdo de arquivos.',
  'Quem você é: nenhum nome, endereço de rede ou nome do computador.',
  'O que você clicou ou visitou na tela antes do erro, e nenhuma gravação da tela.'
];

/** Ligado por padrão (ADR-0012): a pessoa vê o que sai e desliga quando quiser. */
export function ErrorReportingSection({ reporter = defaultReporter }: { reporter?: Reporter }) {
  const { available, remembers, enabled, busy, error, change } = useErrorReporting(reporter);

  return (
    <PageSection
      title="Envio de erros"
      description="Ligado por padrão: o Spock Studio envia ao time que o mantém um relatório de cada erro inesperado, para ele ser corrigido. Você pode desligar quando quiser."
    >
      {!available ? (
        <InlineNotice tone="info">
          Esta versão do Spock Studio foi montada sem um destino para os relatórios, então nada é enviado.
        </InlineNotice>
      ) : null}
      {available && !remembers ? (
        <InlineNotice tone="warning">
          Este computador não guarda as preferências do aplicativo, então não há como lembrar a sua escolha. Por isso o
          envio fica desligado.
        </InlineNotice>
      ) : null}

      <Checkbox
        label="Enviar relatórios de erro"
        description="Vale só neste computador. Ao desligar, a interface e o aplicativo param de enviar na hora; o motor, na próxima vez que você abrir o Spock Studio."
        checked={enabled}
        disabled={!available || !remembers || busy}
        onChange={(event) => void change(event.target.checked)}
      />

      <p className={styles.status} role="status">
        {busy ? 'Aplicando…' : null}
      </p>
      {error ? <InlineNotice tone="warning">{error}</InlineNotice> : null}

      <Disclosure summary="O que é enviado e o que nunca é">
        <div className={styles.lists}>
          <div>
            <h3 className={styles.listTitle}>Enviado</h3>
            <ul className={styles.list}>
              {SENT.map((text) => (
                <li key={text}>{text}</li>
              ))}
            </ul>
          </div>
          <div>
            <h3 className={styles.listTitle}>Nunca enviado</h3>
            <ul className={styles.list}>
              {NEVER_SENT.map((text) => (
                <li key={text}>{text}</li>
              ))}
            </ul>
          </div>
        </div>
      </Disclosure>
    </PageSection>
  );
}
