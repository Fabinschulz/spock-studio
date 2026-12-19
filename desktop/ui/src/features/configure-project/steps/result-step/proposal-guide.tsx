import { InputField } from '@/shared/components';
import { Button } from '@mariliz/ui-kit';

import { Term } from '@/shared/components/ui';
import { useCopyToClipboard } from '@/shared/hooks';
import type { HarnessNames } from '@/shared/schema';

import styles from '../../components/panels.module.scss';
import { PlanError } from '../../components/plan-error';
import { harnessEngineerPrompt } from '../../domain/harness-engineer-prompt';
import type { Loadable } from '../../domain/journey';

interface ProposalGuideProps {
  onReplan: () => void;
  replan: Loadable<unknown>;
  /** Uma reversão ou validação em andamento: gerar outro plano agora tiraria a pessoa do resultado no meio dela. */
  busy: boolean;
  naming: HarnessNames;
  /** Quando é a saída principal do Resultado, o botão vem preenchido; senão, contornado. */
  primary?: boolean;
}

export function ProposalGuide({ onReplan, replan, busy, naming, primary = true }: ProposalGuideProps) {
  const { state: copyState, copy } = useCopyToClipboard();
  const prompt = harnessEngineerPrompt(naming);

  return (
    <div className={styles.card}>
      <h3 className={styles.cardTitle}>Próximo passo: peça a proposta ao Harness Engineer</h3>
      <span className={styles.muted}>
        O plano usou as <Term id="baseRules" />. O agente{' '}
        <Term id="harnessEngineer">
          <span className={styles.mono}>{naming.harnessEngineer}</span>
        </Term>{' '}
        já está no projeto (<span className={styles.mono}>{naming.harnessEngineerAgent}</span>). Abra a pasta no Claude
        Code, cole o pedido abaixo e deixe que ele escreva a proposta (
        <span className={styles.mono}>{naming.proposal}</span>). O motor valida a proposta antes de usá-la e você revisa
        tudo de novo antes de aplicar.
      </span>
      <InputField
        label="Pedido para o Harness Engineer"
        multiline
        minRows={8}
        fullWidth
        value={prompt}
        onFocus={(event) => event.target.select()}
        slotProps={{ input: { readOnly: true }, htmlInput: { className: styles.prompt } }}
      />
      <div className={styles.actions}>
        <Button variant="outlined" color="inherit" onClick={() => void copy(prompt)}>
          {copyState === 'copied' ? 'Copiado' : 'Copiar pedido'}
        </Button>
        <Button
          variant={primary ? 'contained' : 'outlined'}
          color={primary ? 'primary' : 'inherit'}
          onClick={onReplan}
          disabled={busy || replan.status === 'loading'}
        >
          {replan.status === 'loading' ? 'Gerando plano…' : 'Gerar o plano de novo'}
        </Button>
      </div>
      <div role="status" aria-live="polite">
        {copyState === 'copied' ? (
          <span className={styles.muted}>Pedido copiado para a área de transferência.</span>
        ) : null}
        {copyState === 'failed' ? (
          <span className={styles.muted}>
            Não foi possível copiar automaticamente. Selecione o texto acima e copie com Ctrl+C.
          </span>
        ) : null}
      </div>
      <PlanError plan={replan} />
    </div>
  );
}
