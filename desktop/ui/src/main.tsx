import { StrictMode } from 'react';
import { createRoot } from 'react-dom/client';

import { Root } from '@/app/root';
import { reportError, startErrorReporting } from '@/features/error-reporting';

// Só liga quem ligou antes em Configurações › Diagnóstico; sem isso, nada é iniciado nem enviado.
startErrorReporting();

// Os três ganchos substituem o registro padrão do React, então cada um continua escrevendo no console como antes.
const report = (error: unknown) => {
  console.error(error);
  reportError(error);
};

createRoot(document.getElementById('root')!, {
  onUncaughtError: report,
  onCaughtError: report,
  onRecoverableError: report
}).render(
  <StrictMode>
    <Root />
  </StrictMode>
);
