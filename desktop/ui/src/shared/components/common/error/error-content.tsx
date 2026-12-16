import { AppIcon } from '../../ui/atoms/app-icon';
import { Alert, Button } from '@mariliz/ui-kit';
import { useEffect } from 'react';
import styles from './error-content.module.scss';

export interface ErrorContentProps {
  error: unknown;
  source: string;
}

export function ErrorContent({ error, source }: ErrorContentProps) {
  useEffect(() => {
    console.error(`[${source}]`, error instanceof Error ? error.name : 'erro desconhecido');
  }, [error, source]);

  return (
    <div className={styles.content}>
      <Alert
        severity="error"
        title="Algo não saiu como esperado"
        description="Tivemos um problema ao exibir esta tela. Tente novamente e, se o problema persistir, reinicie o aplicativo."
      />
      <Button
        variant="contained"
        startIcon={<AppIcon name="refresh" size="sm" />}
        onClick={() => window.location.reload()}
      >
        Tentar novamente
      </Button>
    </div>
  );
}
