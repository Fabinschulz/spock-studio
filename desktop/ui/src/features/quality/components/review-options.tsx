import { CollapsibleSection } from '@/shared/components';
import { Checkbox, TextField } from '@mariliz/ui-kit';
import type { ReactNode } from 'react';

import styles from '../quality-page.module.scss';
import dashboard from '../review-dashboard.module.scss';
import type { GatesInfo, QualityApi, ReviewRequest } from '../service/quality-api';
import { ItemSource } from './item-source';

/**
 * A configuração em quatro grupos: o essencial à vista e o resto sob demanda. O que vai além da revisão simples é sempre por
 * escolha da pessoa: o modelo recebe o diff e o código ao redor (sem as linhas com cara de segredo), e as
 * verificações rodam comandos do próprio projeto neste computador, sem sandbox, e a consulta de vulnerabilidades envia a lista de
 * pacotes e versões alterados a um serviço público.
 */
export function ReviewOptionsForm({
  api,
  projectId,
  info,
  request,
  onChange,
  disabled,
  advanced
}: {
  api: QualityApi;
  projectId: string;
  info: GatesInfo | null;
  request: ReviewRequest;
  onChange: (next: ReviewRequest) => void;
  disabled: boolean;
  /** Fora da revisão das alterações locais: o que muda o alvo da revisão (uma branch, um commit). */
  advanced?: ReactNode;
}) {
  const modelAvailable = info?.modelAvailable ?? false;
  const gates = info?.gates ?? [];
  const toggleGate = (id: string, checked: boolean) => {
    const next = checked ? [...request.gates, id] : request.gates.filter((item) => item !== id);
    onChange({ ...request, gates: next, gatesApproved: next.length === 0 ? false : request.gatesApproved });
  };

  const extraChecks = gates.length === 0 ? 0 : request.gates.length;
  const hasCriteria = request.requirements.trim() !== '' || request.item !== null;

  return (
    <fieldset className={styles.options} disabled={disabled}>
      <legend>Opções da revisão</legend>

      <div className={dashboard.group}>
        <p className={dashboard.subTitle}>Essenciais</p>
        <Checkbox
          label="Incluir a revisão por modelo de IA"
          description={
            modelAvailable
              ? 'Envia o trecho alterado e o código ao redor dele no mesmo arquivo, sem as linhas com cara de segredo, ao provedor de IA configurado. O que o modelo aponta é hipótese e nunca bloqueia a entrega.'
              : 'Configure um provedor de IA em Configurações para usar esta opção.'
          }
          checked={request.useModel}
          disabled={disabled || !modelAvailable}
          onChange={(_, checked) => onChange({ ...request, useModel: checked })}
        />
        <Checkbox
          label="Consultar vulnerabilidades das dependências alteradas"
          description="Envia ao osv.dev, uma base pública de vulnerabilidades, a lista de pacotes e versões que a alteração acrescentou ou mudou (por exemplo, lodash 4.17.15). Pacotes internos da sua empresa também são enviados pelo nome. Não envia caminhos, nome do projeto nem código. Sem internet a consulta não roda, e a revisão não passa limpa."
          checked={request.scanDependencies}
          disabled={disabled}
          onChange={(_, checked) => onChange({ ...request, scanDependencies: checked })}
        />
      </div>

      <CollapsibleSection
        title="Critérios de revisão"
        hint="Item sincronizado e critérios de aceite"
        defaultOpen={hasCriteria}
      >
        <div className={dashboard.group}>
          <ItemSource
            api={api}
            projectId={projectId}
            item={request.item}
            disabled={disabled || !modelAvailable}
            onPick={(item, criteria) =>
              onChange({
                ...request,
                item,
                // Critérios achados no item substituem o campo; sem eles, o que a pessoa já escreveu fica como está.
                requirements: criteria.criteria.length > 0 ? criteria.criteria.join('\n') : request.requirements
              })
            }
            onClear={() => onChange({ ...request, item: null })}
          />
          <TextField
            label="Critérios de aceite (um por linha)"
            multiline
            minRows={2}
            size="small"
            fullWidth
            value={request.requirements}
            disabled={disabled || !modelAvailable}
            onChange={(event) => onChange({ ...request, requirements: event.target.value })}
            helperText="Opcional. Cada critério só conta como atendido se o modelo apontar a linha do diff que o atende."
          />
        </div>
      </CollapsibleSection>

      <CollapsibleSection
        title="Verificações adicionais"
        hint="Regras do Harness e comandos do projeto"
        count={extraChecks > 0 ? extraChecks : undefined}
        countLabel="verificações do projeto marcadas"
      >
        <div className={dashboard.group}>
          <Checkbox
            label="Conferir se a alteração seguiu as regras do Harness"
            description={
              modelAvailable
                ? 'Uma chamada a mais ao provedor de IA configurado: envia o texto das regras e skills do Harness que valem para os arquivos alterados (as que você não editou, e as regras QR-* declaradas em rules:) junto com o trecho alterado. O que o modelo aponta é hipótese e nunca bloqueia a entrega.'
                : 'Configure um provedor de IA em Configurações para usar esta opção.'
            }
            checked={request.checkConformance}
            disabled={disabled || !modelAvailable}
            onChange={(_, checked) => onChange({ ...request, checkConformance: checked })}
          />
          {gates.length > 0 ? (
            <div className={styles.gates} role="group" aria-label="Verificações do projeto">
              <p className={styles.note}>
                Verificações que o próprio projeto define. Elas rodam código do projeto neste computador, sem sandbox.
              </p>
              {gates.map((gate) => (
                <Checkbox
                  key={gate.id}
                  label={gate.command}
                  description={`${gate.origin}${gate.directory === '.' ? '' : `, em ${gate.directory}`}`}
                  checked={request.gates.includes(gate.id)}
                  disabled={disabled}
                  onChange={(_, checked) => toggleGate(gate.id, checked)}
                />
              ))}
              {request.gates.length > 0 ? (
                <Checkbox
                  label="Autorizo rodar os comandos marcados neste computador"
                  checked={request.gatesApproved}
                  disabled={disabled}
                  onChange={(_, checked) => onChange({ ...request, gatesApproved: checked })}
                />
              ) : null}
            </div>
          ) : null}
        </div>
      </CollapsibleSection>

      {advanced ? (
        <CollapsibleSection
          title="Opções avançadas"
          hint="Revisar uma branch ou um commit, em vez das alterações locais"
        >
          {advanced}
        </CollapsibleSection>
      ) : null}
    </fieldset>
  );
}
