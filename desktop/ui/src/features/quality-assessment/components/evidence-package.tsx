import type { EngineClient } from '@/shared/api';
import { errorMessage } from '@/shared/api';
import { InlineNotice, SectionCard } from '@/shared/components';
import { useAction, useAsyncResource } from '@/shared/hooks';
import type { PackageResult } from '@/shared/schema';
import { Button, Checkbox } from '@mariliz/ui-kit';
import { useCallback, useState } from 'react';

import { omissionReason, packageSize } from '../domain/package';
import { shortHash } from '../domain/labels';
import { exportPackage, previewPackage } from '../service/assessment-api';
import styles from './assessment.module.scss';

interface EvidencePackageProps {
  client: EngineClient;
  projectId: string;
  assessmentId: string;
  /** Muda quando os comentários mudam: o que vai no pacote muda junto. */
  revision: number;
}

/**
 * O pacote para levar para fora do Spock: o relatório, as evidências que o resultado registrou e ainda conferem com o hash, os comentários e um
 * manifesto, num zip na pasta Downloads. Nada é enviado a lugar nenhum. Num ambiente que não é local a pessoa confirma antes, porque as imagens
 * podem mostrar dados pessoais de verdade.
 */
export function EvidencePackage({ client, projectId, assessmentId, revision }: EvidencePackageProps) {
  const load = useCallback(
    () => previewPackage(client, projectId, assessmentId).then((value) => ({ value, revision })),
    [client, projectId, assessmentId, revision]
  );
  const preview = useAsyncResource(load, { keepPrevious: true });
  const [acknowledged, setAcknowledged] = useState(false);
  const [result, setResult] = useState<PackageResult | null>(null);
  const action = useAction(() => undefined);

  if (preview.status === 'loading') return <p className={styles.muted}>Conferindo o que iria no pacote…</p>;
  if (preview.status === 'error') {
    return (
      <InlineNotice tone="warning">
        {errorMessage(preview.error, 'Não foi possível conferir o pacote desta avaliação.')}
      </InlineNotice>
    );
  }
  const info = preview.value.value;

  const generate = () =>
    void action.run(async () => {
      const made = await exportPackage(client, projectId, assessmentId, acknowledged);
      setResult(made);
      return made;
    }, 'Não foi possível salvar o pacote.');

  return (
    <SectionCard title="Pacote para levar">
      <p className={styles.muted}>
        {`Um zip com o relatório, ${info.images} ${info.images === 1 ? 'imagem' : 'imagens'} e os textos das evidências, ${info.comments} ${info.comments === 1 ? 'comentário' : 'comentários'} e um manifesto que liga cada arquivo ao cenário, ao passo e ao hash. ${info.files} arquivos, cerca de ${packageSize(info.bytes)}. Vai para ${info.folder}; nada é enviado a lugar nenhum.`}
      </p>
      {info.nonLocal ? (
        <>
          <InlineNotice tone="warning">
            Este resultado vem de um ambiente que não é local. As imagens mostram o que a página mostrou, e podem ter
            dados pessoais de verdade. Trate o pacote como dado sensível.
          </InlineNotice>
          <Checkbox
            label="Sei que as imagens podem mostrar dados pessoais de verdade"
            checked={acknowledged}
            onChange={(event) => setAcknowledged(event.target.checked)}
          />
        </>
      ) : null}
      {info.omitted.length > 0 ? (
        <InlineNotice tone="warning">
          <span>{`${info.omitted.length} ${info.omitted.length === 1 ? 'arquivo ficaria' : 'arquivos ficariam'} de fora:`}</span>
          <ul className={styles.problems}>
            {info.omitted.map((item) => (
              <li key={item.file}>
                <span className={styles.mono}>{item.file}</span>
                {`: ${omissionReason(item.reason)}`}
              </li>
            ))}
          </ul>
        </InlineNotice>
      ) : null}
      <div className={styles.actions}>
        <Button type="button" disabled={action.busy || (info.nonLocal && !acknowledged)} onClick={generate}>
          {action.busy ? 'Salvando…' : 'Salvar pacote em Downloads'}
        </Button>
      </div>
      {action.error ? <InlineNotice tone="danger">{action.error}</InlineNotice> : null}
      {result ? (
        <InlineNotice tone="success">
          <span>{`Pacote salvo: ${result.fileName} (${packageSize(result.bytes)}, ${result.files} arquivos, impressão ${shortHash(result.sha256)}).`}</span>
          <span className={styles.mono}>{result.path}</span>
        </InlineNotice>
      ) : null}
    </SectionCard>
  );
}
