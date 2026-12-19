import { CheckboxFormField, useFormContext } from '@mariliz/ui-kit';

import { Disclosure, Term } from '@/shared/components';

import { optionsSummary } from '../../domain/goal-examples';
import styles from './compact-request-options.module.scss';

/** O que a pessoa precisa saber antes de marcar: o que sai do computador, para onde, e o que o motor faz para limitar. */
export function ModelOption({ configured }: { configured: boolean | null }) {
  return (
    <div className={styles.model}>
      <CheckboxFormField
        name="useModel"
        label="Usar o modelo de IA no planejamento e na análise"
        disabled={configured !== true}
        description="Opcional. Exige modelo em Conexões › Modelos de IA. Sem marcar, nada sai do seu computador."
      />
      <Disclosure summary="O que sai do computador ao usar o modelo">
        <p className={styles.privacy}>
          Se marcado, o pedido e os trechos do projeto recuperados para ele são enviados ao provedor do modelo
          configurado em Conexões › Modelos de IA, com segredos removidos antes. O gasto é limitado ao{' '}
          <Term id="token">teto de tokens</Term> por execução, que você ajusta em Conexões › Modelos de IA, e o Spock
          Studio o contabiliza.
        </p>
      </Disclosure>
    </div>
  );
}

export function RequestOptions() {
  const { watch } = useFormContext();
  const summary = optionsSummary({
    impact: Boolean(watch('impact')),
    requiresApproval: Boolean(watch('requiresApproval'))
  });
  return (
    <Disclosure summary={`Opções do pedido${summary ? ` · ${summary}` : ''}`}>
      <div className={styles.options}>
        <CheckboxFormField
          name="impact"
          label="Incluir análise de impacto técnico"
          description="Lista o que a mudança afeta no código, nos contratos e nos testes."
        />
        <CheckboxFormField
          name="requiresApproval"
          label="Pausar para aprovação antes de concluir"
          description="A execução para no fim e espera a sua decisão na tela de acompanhamento."
        />
      </div>
    </Disclosure>
  );
}
