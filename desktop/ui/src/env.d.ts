/// <reference types="vite/client" />

interface ImportMetaEnv {
  /** O destino dos relatórios de erro. Vazio por padrão e fora do repositório: entra pelo build de distribuição. */
  readonly VITE_SENTRY_DSN?: string;
}
