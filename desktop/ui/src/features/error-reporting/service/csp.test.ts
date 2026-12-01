import { readFileSync } from 'node:fs';
import { resolve as resolvePath } from 'node:path';

import { describe, expect, it } from 'vitest';

// O vitest roda na pasta do pacote (desktop/ui).
const config = JSON.parse(readFileSync(resolvePath(process.cwd(), '../host/src-tauri/tauri.conf.json'), 'utf8')) as {
  app: { security: { csp: string } };
};
const directives = new Map(
  config.app.security.csp.split(';').map((part) => {
    const [name = '', ...sources] = part.trim().split(/\s+/);
    return [name, sources] as const;
  })
);

describe('CSP · destino do envio de erros', () => {
  it('as conexões saem só para o host e para o domínio de envio do serviço, nada mais amplo', () => {
    expect(directives.get('connect-src')).toEqual(['ipc:', 'http://ipc.localhost', 'https://*.ingest.us.sentry.io']);
  });

  it('o resto da política continua restrito ao próprio aplicativo', () => {
    expect(directives.get('default-src')).toEqual(["'self'"]);
    expect(directives.get('script-src')).toEqual(["'self'"]);
  });
});
