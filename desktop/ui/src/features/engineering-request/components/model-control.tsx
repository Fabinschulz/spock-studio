import { CheckboxFormField } from '@mariliz/ui-kit';

/** Usar o modelo no pedido. Sem modelo configurado não se oferece: o motor segue pelas regras dele. */
export function ModelControl({ configured }: { configured: boolean | null }) {
  return (
    <CheckboxFormField
      name="useModel"
      label="Usar o modelo de IA no planejamento e na análise"
      disabled={configured !== true}
      description="Opcional. Exige modelo em Conexões › Modelos de IA. Sem marcar, nada sai do seu computador."
    />
  );
}
