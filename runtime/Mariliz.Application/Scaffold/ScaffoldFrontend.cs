namespace Mariliz.Application.Scaffold;

// O que todo frontend React criado pelo Spock traz além do template do Vite: a camada HTTP com axios (cliente único, interceptor de
// sessão, erro de domínio) e o TanStack Query para os dados. O conteúdo sai pronto do motor, como o .nvmrc e os Dockerfiles: o agente
// só grava, e a conferência olha os arquivos-chave e as versões, sem prender o conteúdo depois que o projeto evoluir.
internal static class ScaffoldFrontend
{
    public const string Part = "camada HTTP";

    public const string ApiFolder = "src/shared/api";
    public const string HttpFile = ApiFolder + "/http.ts";
    public const string QueryClientFile = "src/shared/query/query-client.ts";
    public const string MainFile = "src/main.tsx";
    public const string ViteConfigFile = "vite.config.ts";
    public const string TsConfigFile = "tsconfig.app.json";

    /// <summary>Os arquivos que a conferência exige, na ordem em que o plano os grava.</summary>
    public static IReadOnlyList<string> KeyFiles =>
    [
        ApiFolder + "/axios-base.ts", HttpFile, ApiFolder + "/axios-auth.ts", ApiFolder + "/index.ts",
        "src/shared/auth/auth-request-schema.ts", "src/shared/auth/auth-response-schema.ts", "src/shared/auth/auth-session-api.ts", "src/shared/auth/index.ts",
        "src/shared/schema/domain-error-schema.ts", "src/shared/utils/parse-api-error.ts", "src/shared/hooks/use-query-api-error.ts",
        QueryClientFile, ".env.example", "src/env.d.ts"
    ];

    public static string ViteConfig(bool devProxy) => devProxy ? ViteConfigWithProxy : ViteConfigPlain;

    private const string ViteConfigPlain = """
        import react from '@vitejs/plugin-react'
        import { fileURLToPath } from 'node:url'
        import { defineConfig } from 'vite'

        // O alias @/ aponta para src: as importações da camada HTTP e do restante do projeto não sobem pastas com ../.
        export default defineConfig({
          plugins: [react()],
          resolve: { alias: { '@': fileURLToPath(new URL('./src', import.meta.url)) } },
        })

        """;

    private const string ViteConfigWithProxy = """
        import react from '@vitejs/plugin-react'
        import { fileURLToPath } from 'node:url'
        import { defineConfig, loadEnv } from 'vite'

        // O alias @/ aponta para src: as importações da camada HTTP e do restante do projeto não sobem pastas com ../.
        export default defineConfig(({ mode }) => {
          // DEV_API_PROXY não tem o prefixo VITE_ de propósito: fica no servidor de desenvolvimento e não vai para o bundle.
          const apiProxy = loadEnv(mode, process.cwd(), '').DEV_API_PROXY
          return {
            plugins: [react()],
            resolve: { alias: { '@': fileURLToPath(new URL('./src', import.meta.url)) } },
            server: apiProxy ? { proxy: { '/api': { target: apiProxy, changeOrigin: true } } } : undefined,
          }
        })

        """;

    // O template do Vite com o alias @/ e nada mais; o conteúdo é o do template (react-ts) para o build, o lint e o tsc seguirem passando.
    public const string TsConfigApp = """
        {
          "compilerOptions": {
            "tsBuildInfoFile": "./node_modules/.tmp/tsconfig.app.tsbuildinfo",
            "target": "ES2022",
            "useDefineForClassFields": true,
            "lib": ["ES2022", "DOM", "DOM.Iterable"],
            "module": "ESNext",
            "types": ["vite/client"],
            "skipLibCheck": true,

            /* Bundler mode */
            "moduleResolution": "bundler",
            "allowImportingTsExtensions": true,
            "verbatimModuleSyntax": true,
            "moduleDetection": "force",
            "noEmit": true,
            "jsx": "react-jsx",

            /* Alias */
            "paths": { "@/*": ["./src/*"] },

            /* Linting */
            "strict": true,
            "noUnusedLocals": true,
            "noUnusedParameters": true,
            "erasableSyntaxOnly": true,
            "noFallthroughCasesInSwitch": true,
            "noUncheckedSideEffectImports": true
          },
          "include": ["src"]
        }

        """;

    public const string Main = """
        import { QueryClientProvider } from '@tanstack/react-query'
        import { StrictMode } from 'react'
        import { createRoot } from 'react-dom/client'
        import './index.css'
        import App from './App.tsx'
        import { queryClient } from '@/shared/query/query-client'

        createRoot(document.getElementById('root')!).render(
          <StrictMode>
            <QueryClientProvider client={queryClient}>
              <App />
            </QueryClientProvider>
          </StrictMode>,
        )

        """;

    public const string EnvExample = """
        # Vazio = mesma origem: em produção o nginx leva /api ao backend; em desenvolvimento use DEV_API_PROXY.
        VITE_API_BASE_URL=

        # Só em desenvolvimento: o backend para onde o Vite leva /api (por exemplo, http://localhost:5000).
        # DEV_API_PROXY=

        """;

    public const string EnvTypes = """
        /// <reference types="vite/client" />

        interface ImportMetaEnv {
          readonly VITE_API_BASE_URL?: string
        }

        interface ImportMeta {
          readonly env: ImportMetaEnv
        }

        """;

    public const string AxiosBase = """
        import axios, { type AxiosInstance, type AxiosRequestConfig } from 'axios'

        export const buildAxiosParams = (): AxiosRequestConfig => ({
          // Vazio = mesma origem: o nginx (ou o proxy do Vite, em desenvolvimento) leva /api ao backend.
          baseURL: import.meta.env.VITE_API_BASE_URL || undefined,
          responseType: 'json',
          withCredentials: true,
          // Arrays viram parâmetros repetidos (?id=1&id=2), o formato que a maioria dos backends lê.
          paramsSerializer: { indexes: null },
        })

        let bareInstance: AxiosInstance | null = null

        const getBareInstance = () => {
          if (!bareInstance) {
            bareInstance = axios.create(buildAxiosParams())
          }

          return bareInstance
        }

        /**
         * Cliente sem o interceptor de sessão. É dos endpoints do próprio ciclo de sessão (/auth/refresh-token e /auth/logout),
         * que nunca podem disparar a renovação automática: ver `isAuthEndpoint` em axios-auth.ts. As demais chamadas usam `http`.
         */
        export const axiosBase = {
          get: <T>(url: string, config?: AxiosRequestConfig) => getBareInstance().get<T>(url, config),
          post: <T>(url: string, body?: unknown, config?: AxiosRequestConfig) => getBareInstance().post<T>(url, body, config),
        }

        """;

    public const string Http = """
        import axios, { type AxiosInstance, type AxiosRequestConfig } from 'axios'
        import { attachAxiosAuthInterceptor } from './axios-auth'
        import { buildAxiosParams } from './axios-base'

        let instance: AxiosInstance | null = null

        // Criada na primeira chamada: importar este módulo não monta cliente nem lê o ambiente.
        const getInstance = () => {
          if (!instance) {
            instance = axios.create(buildAxiosParams())
            attachAxiosAuthInterceptor(instance)
          }

          return instance
        }

        /** A única porta de saída HTTP do frontend: componentes e hooks chamam `http`, nunca fetch ou axios direto. */
        export const http = {
          get: <T>(url: string, config?: AxiosRequestConfig) => getInstance().get<T>(url, config),
          post: <T>(url: string, body?: unknown, config?: AxiosRequestConfig) => getInstance().post<T>(url, body, config),
          put: <T>(url: string, body?: unknown, config?: AxiosRequestConfig) => getInstance().put<T>(url, body, config),
          patch: <T>(url: string, body?: unknown, config?: AxiosRequestConfig) => getInstance().patch<T>(url, body, config),
          delete: <T>(url: string, config?: AxiosRequestConfig) => getInstance().delete<T>(url, config),
        }

        """;

    public const string AxiosAuth = """
        import { refreshToken, type UserLoggedResponse } from '@/shared/auth'
        import type { AxiosError, AxiosInstance, InternalAxiosRequestConfig } from 'axios'

        type AuthHandlers = {
          onSessionRefreshed: (logged: UserLoggedResponse) => void
          onLogout: () => void
        }

        let handlers: AuthHandlers | null = null
        let refreshPromise: Promise<UserLoggedResponse | null> | null = null

        export const registerAxiosAuthHandlers = (next: AuthHandlers) => (handlers = next)

        /** Renova a sessão com o refresh token do cookie httpOnly (enviado por `withCredentials`). Uma renovação só, compartilhada. */
        async function tryRefreshSession(): Promise<UserLoggedResponse | null> {
          if (!refreshPromise) {
            refreshPromise = refreshToken()
              .then((logged) => {
                handlers?.onSessionRefreshed(logged)
                return logged
              })
              .catch(() => null)
              .finally(() => {
                refreshPromise = null
              })
          }

          return refreshPromise
        }

        /** Os endpoints de sessão não disparam a renovação: um 401 neles criaria recursão. Ajuste os caminhos ao contrato do backend. */
        function isAuthEndpoint(url: string | undefined): boolean {
          if (!url) return false
          return url.includes('/auth/refresh-token') || url.includes('/auth/logout')
        }

        /** Trata o 401: tenta renovar a sessão uma vez e repete a chamada; se não der, avisa o `onLogout` e devolve o erro. */
        export function attachAxiosAuthInterceptor(instance: AxiosInstance) {
          instance.defaults.withCredentials = true

          instance.interceptors.response.use(
            (response) => response,
            async (error: AxiosError) => {
              const config = error.config as (InternalAxiosRequestConfig & { _retry?: boolean }) | undefined
              if (!config || error.response?.status !== 401 || config._retry || isAuthEndpoint(config.url)) {
                return Promise.reject(error)
              }

              config._retry = true
              const refreshed = await tryRefreshSession()
              if (!refreshed) {
                handlers?.onLogout()
                return Promise.reject(error)
              }

              // A chamada repetida reautentica pelo cookie já renovado.
              return instance.request(config)
            },
          )
        }

        """;

    public const string ApiIndex = """
        export * from './axios-auth'
        export * from './axios-base'
        export * from './http'

        """;

    public const string AuthRequestSchema = """
        import { z } from 'zod'

        export const refreshTokenRequestSchema = z.object({
          refreshToken: z.string().min(1),
        })

        export type RefreshTokenRequest = z.infer<typeof refreshTokenRequestSchema>

        """;

    public const string AuthResponseSchema = """
        import { z } from 'zod'

        // O que o backend devolve ao renovar a sessão: só o que o frontend usa; o resto passa sem ser validado.
        export const userLoggedResponseSchema = z
          .object({
            userName: z.string().optional(),
            email: z.string().optional(),
            roles: z.array(z.string()).optional(),
          })
          .catchall(z.unknown())

        export type UserLoggedResponse = z.infer<typeof userLoggedResponseSchema>

        """;

    public const string AuthSessionApi = """
        import { axiosBase } from '@/shared/api/axios-base'
        import { refreshTokenRequestSchema, type RefreshTokenRequest } from './auth-request-schema'
        import { userLoggedResponseSchema, type UserLoggedResponse } from './auth-response-schema'

        /** Renova a sessão. Sem argumento, o refresh token é lido do cookie httpOnly (enviado por `withCredentials`). */
        export async function refreshToken(request?: RefreshTokenRequest): Promise<UserLoggedResponse> {
          const body = request ? refreshTokenRequestSchema.parse(request) : undefined
          const res = await axiosBase.post<unknown>('/api/auth/refresh-token', body)
          return userLoggedResponseSchema.parse(res.data)
        }

        /** Encerra a sessão no servidor (revoga o refresh token do cookie e limpa os cookies de auth). */
        export async function logout(): Promise<void> {
          await axiosBase.post<unknown>('/api/auth/logout')
        }

        """;

    public const string AuthIndex = """
        export * from './auth-request-schema'
        export * from './auth-response-schema'
        export * from './auth-session-api'

        """;

    public const string DomainErrorSchema = """
        import { z } from 'zod'

        // O erro de domínio das respostas 4xx e 5xx. Só `message` é obrigatória: uma resposta fora do padrão não pode esconder o erro.
        export const domainErrorSchema = z.object({
          statusCode: z.number().optional(),
          code: z.string().optional(),
          message: z.string(),
          errors: z.union([z.array(z.string()), z.record(z.string(), z.array(z.string()))]).optional(),
          correlationId: z.string().optional(),
        })

        export type DomainErrorResponse = z.infer<typeof domainErrorSchema>

        """;

    public const string ParseApiError = """
        import { isAxiosError } from 'axios'
        import { domainErrorSchema, type DomainErrorResponse } from '@/shared/schema/domain-error-schema'

        export type ParsedApiError = {
          message: string
          statusCode: number | undefined
          domainError: DomainErrorResponse | null
          correlationId: string | undefined
        }

        const GENERIC = 'Algo deu errado. Tente de novo em instantes.'

        const BY_STATUS: Record<number, string> = {
          400: 'A requisição não foi aceita. Confira os dados e tente de novo.',
          401: 'Sua sessão expirou. Entre de novo.',
          403: 'Você não tem permissão para isso.',
          409: 'Isso entra em conflito com o que já existe.',
          422: 'Alguns dados não são válidos. Confira e tente de novo.',
          429: 'Muitas tentativas. Espere um pouco e tente de novo.',
        }

        /** Transforma o erro de uma chamada HTTP no erro de domínio do backend, com uma mensagem que a pessoa entende. */
        export function parseApiError(error: unknown, resource?: string): ParsedApiError {
          if (!isAxiosError(error)) {
            return { message: error instanceof Error ? error.message : GENERIC, statusCode: undefined, domainError: null, correlationId: undefined }
          }

          const statusCode = error.response?.status
          const parsed = domainErrorSchema.safeParse(error.response?.data)
          const domainError = parsed.success ? parsed.data : null
          const header = error.response?.headers?.['x-correlation-id']
          const correlationId = domainError?.correlationId ?? (typeof header === 'string' ? header : undefined)

          const fallback =
            statusCode === 404
              ? `${resource ?? 'O item'} não foi encontrado.`
              : statusCode === undefined
                ? 'Sem conexão com o servidor. Confira a rede e tente de novo.'
                : (BY_STATUS[statusCode] ?? GENERIC)

          return { message: domainError?.message || fallback, statusCode, domainError, correlationId }
        }

        """;

    public const string UseQueryApiError = """
        import type { DomainErrorResponse } from '@/shared/schema/domain-error-schema'
        import { parseApiError } from '@/shared/utils/parse-api-error'

        export type QueryApiErrorState = {
          message: string | null
          statusCode: number | undefined
          domainError: DomainErrorResponse | null
          correlationId?: string
        }

        const EMPTY: QueryApiErrorState = { message: null, statusCode: undefined, domainError: null }

        /** Deriva a mensagem e os dados do erro de domínio a partir do `error` do TanStack Query. */
        export function useQueryApiError(error: unknown, resource?: string): QueryApiErrorState {
          if (!error) return EMPTY

          const parsed = parseApiError(error, resource)
          return {
            message: parsed.message,
            statusCode: parsed.statusCode,
            domainError: parsed.domainError,
            correlationId: parsed.correlationId,
          }
        }

        """;

    public const string QueryClient = """
        import { QueryClient } from '@tanstack/react-query'
        import { isAxiosError } from 'axios'

        // Erro 4xx não melhora ao repetir: só falha de rede ou 5xx merece nova tentativa.
        export const queryClient = new QueryClient({
          defaultOptions: {
            queries: {
              retry: (failureCount, error) =>
                isAxiosError(error) && error.response && error.response.status < 500 ? false : failureCount < 2,
              staleTime: 30_000,
              refetchOnWindowFocus: false,
            },
          },
        })

        """;
}
