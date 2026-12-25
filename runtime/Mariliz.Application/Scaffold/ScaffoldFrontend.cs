namespace Mariliz.Application.Scaffold;

// O que todo frontend React criado pelo Spock traz além do template do Vite: a camada HTTP com axios (cliente único, autenticação
// que o contrato da API pede, erro de domínio), o TanStack Query para os dados e o passo de testes (Vitest com jsdom). O conteúdo sai pronto do motor, como o .nvmrc e os Dockerfiles: o agente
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

    public const string TestPart = "testes";

    // Sem o kit, o App do template do Vite (com o logo e o contador) daria lugar ao do produto na raiz de src: sai, e a casca nasce em src/app.
    public const string RemoveTemplateApp =
        "node -e \"const fs=require('fs');for(const f of ['src/App.tsx','src/App.css','src/assets'])fs.rmSync(f,{recursive:true,force:true})\"";

    public const string PlainApp = """
        export default function App() {
          return (
            <main>
              <h1>Início</h1>
            </main>
          )
        }

        """;
    public const string TestSetupFile = "src/test/setup.ts";
    public const string TestScript = "vitest run";

    /// <summary>As bibliotecas do passo de testes: id no catálogo e nome do pacote no npm, todas com versão exata.</summary>
    public static readonly IReadOnlyList<(string Id, string Package)> TestPackages =
    [
        ("vitest", "vitest"), ("jsdom", "jsdom"), ("testing-library-react", "@testing-library/react"),
        ("testing-library-dom", "@testing-library/dom"), ("testing-library-jest-dom", "@testing-library/jest-dom")
    ];

    public static IEnumerable<string> TestTechnologies => TestPackages.Select(package => package.Id);

    /// <summary>Os arquivos que a conferência exige, na ordem em que o plano os grava.</summary>
    public static IReadOnlyList<string> KeyFiles(FrontendAuth auth)
    {
        var files = new List<string> { ApiFolder + "/axios-base.ts", HttpFile };
        if (auth.HasInterceptor) files.Add(ApiFolder + "/axios-auth.ts");
        files.Add(ApiFolder + "/index.ts");
        files.AddRange(AuthFiles(auth));
        files.AddRange(["src/shared/schema/domain-error-schema.ts", "src/shared/utils/parse-api-error.ts", "src/shared/hooks/use-query-api-error.ts",
            QueryClientFile, ".env.example", "src/env.d.ts"]);
        return files;
    }

    /// <summary>Os arquivos de src/shared/auth que o contrato pede; vazio quando não há o que autenticar.</summary>
    public static IReadOnlyList<string> AuthFiles(FrontendAuth auth) => auth.Kind switch
    {
        FrontendAuthKind.Session =>
        [
            "src/shared/auth/auth-request-schema.ts", "src/shared/auth/auth-response-schema.ts", "src/shared/auth/auth-session-api.ts", "src/shared/auth/index.ts"
        ],
        FrontendAuthKind.ApiKeyHeader => ["src/shared/auth/api-key-store.ts", "src/shared/auth/index.ts"],
        _ => []
    };

    public static string ViteConfig(bool devProxy) => devProxy ? ViteConfigWithProxy : ViteConfigPlain;

    private const string ViteConfigPlain = """
        import react from '@vitejs/plugin-react'
        import { fileURLToPath } from 'node:url'
        import { defineConfig } from 'vitest/config'

        // Sem isto a tela com tabela passa de 500 kB. React, a base do MUI, o apoio da tabela e o Material que só algumas telas usam (entriesAware)
        // saem em pacotes próprios. O @mui/x-data-grid fica com a tela que o usa: agrupado, ele quebra o app construído ou pesa na carga inicial.
        const vendorGroups = [
          { name: 'react', test: /node_modules[\\/](react|react-dom|scheduler)[\\/]/, priority: 3 },
          { name: 'mui-core', test: /node_modules[\\/](@emotion|@mui[\\/](system|utils|styled-engine|private-theming))[\\/]/, priority: 2 },
          { name: 'grid-support', test: /node_modules[\\/](@mui[\\/](x-virtualizer|x-internals)|reselect)[\\/]/, priority: 1 },
          { name: 'mui-material', test: /node_modules[\\/](@mui[\\/]material|@popperjs)[\\/]/, priority: 0, entriesAware: true },
        ]

        // O alias @/ aponta para src: as importações da camada HTTP e do restante do projeto não sobem pastas com ../.
        export default defineConfig({
          plugins: [react()],
          resolve: { alias: { '@': fileURLToPath(new URL('./src', import.meta.url)) } },
          build: { rolldownOptions: { output: { codeSplitting: { groups: vendorGroups } } } },
          // Cada teste fica ao lado da unidade que testa e os transversais em src/test; o setup liga os matchers do jest-dom e limpa o DOM a cada teste.
          // Os arquivos rodam em paralelo e disputam a máquina: o limite de 5 s do padrão reprova um teste diferente a cada rodada.
          test: { environment: 'jsdom', setupFiles: ['./src/test/setup.ts'], include: ['src/**/*.test.{ts,tsx}'], testTimeout: 20_000 },
        })

        """;

    private const string ViteConfigWithProxy = """
        import react from '@vitejs/plugin-react'
        import { fileURLToPath } from 'node:url'
        import { loadEnv } from 'vite'
        import { defineConfig } from 'vitest/config'

        // Sem isto a tela com tabela passa de 500 kB. React, a base do MUI, o apoio da tabela e o Material que só algumas telas usam (entriesAware)
        // saem em pacotes próprios. O @mui/x-data-grid fica com a tela que o usa: agrupado, ele quebra o app construído ou pesa na carga inicial.
        const vendorGroups = [
          { name: 'react', test: /node_modules[\\/](react|react-dom|scheduler)[\\/]/, priority: 3 },
          { name: 'mui-core', test: /node_modules[\\/](@emotion|@mui[\\/](system|utils|styled-engine|private-theming))[\\/]/, priority: 2 },
          { name: 'grid-support', test: /node_modules[\\/](@mui[\\/](x-virtualizer|x-internals)|reselect)[\\/]/, priority: 1 },
          { name: 'mui-material', test: /node_modules[\\/](@mui[\\/]material|@popperjs)[\\/]/, priority: 0, entriesAware: true },
        ]

        // O alias @/ aponta para src: as importações da camada HTTP e do restante do projeto não sobem pastas com ../.
        export default defineConfig(({ mode }) => {
          // DEV_API_PROXY não tem o prefixo VITE_ de propósito: fica no servidor de desenvolvimento e não vai para o bundle.
          const apiProxy = loadEnv(mode, process.cwd(), '').DEV_API_PROXY
          return {
            plugins: [react()],
            resolve: { alias: { '@': fileURLToPath(new URL('./src', import.meta.url)) } },
            build: { rolldownOptions: { output: { codeSplitting: { groups: vendorGroups } } } },
            server: apiProxy ? { proxy: { '/api': { target: apiProxy, changeOrigin: true } } } : undefined,
            // Cada teste fica ao lado da unidade que testa e os transversais em src/test; o setup liga os matchers do jest-dom e limpa o DOM a cada teste.
            // Os arquivos rodam em paralelo e disputam a máquina: o limite de 5 s do padrão reprova um teste diferente a cada rodada.
            test: { environment: 'jsdom', setupFiles: ['./src/test/setup.ts'], include: ['src/**/*.test.{ts,tsx}'], testTimeout: 20_000 },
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
        import App from './app/App.tsx'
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

    public static string AxiosBase(FrontendAuth auth) => auth.Kind == FrontendAuthKind.Session ? AxiosBaseSession : AxiosBasePlain;

    private const string AxiosBasePlain = """
        import type { AxiosRequestConfig } from 'axios'

        // Sem cookies: a API não usa sessão por cookie, então nenhuma chamada leva credenciais do navegador.
        export const buildAxiosParams = (): AxiosRequestConfig => ({
          // Vazio = mesma origem: o nginx (ou o proxy do Vite, em desenvolvimento) leva /api ao backend.
          baseURL: import.meta.env.VITE_API_BASE_URL || undefined,
          responseType: 'json',
          // Arrays viram parâmetros repetidos (?id=1&id=2), o formato que a maioria dos backends lê.
          paramsSerializer: { indexes: null },
        })

        """;

    private const string AxiosBaseSession = """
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

    public static string Http(FrontendAuth auth) => auth.HasInterceptor ? HttpWithAuth : HttpPlain;

    private const string HttpPlain = """
        import axios, { type AxiosInstance, type AxiosRequestConfig } from 'axios'
        import { buildAxiosParams } from './axios-base'

        let instance: AxiosInstance | null = null

        // Criada na primeira chamada: importar este módulo não monta cliente nem lê o ambiente.
        const getInstance = () => {
          if (!instance) {
            instance = axios.create(buildAxiosParams())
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

    private const string HttpWithAuth = """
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

    private const string AxiosAuthSession = """
        import { refreshToken, type UserLoggedResponse } from '@/shared/auth'
        import { clearSessionCache } from '@/shared/query/session-cache'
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
                clearSessionCache()
                handlers?.onLogout()
                return Promise.reject(error)
              }

              // A chamada repetida reautentica pelo cookie já renovado.
              return instance.request(config)
            },
          )
        }

        """;

    public static string AxiosAuth(FrontendAuth auth) => auth.Kind == FrontendAuthKind.ApiKeyHeader ? AxiosAuthApiKey(auth.Header!) : AxiosAuthSession;

    // Chave em cabeçalho: sem refresh token e sem repetir a chamada. Um 401 só diz que a chave não vale mais.
    private static string AxiosAuthApiKey(string header) => $$"""
        import { getApiKey, rejectApiKey } from '@/shared/auth'
        import type { AxiosError, AxiosInstance } from 'axios'

        /** O cabeçalho que o contrato da API (securitySchemes) define para a chave. */
        export const API_KEY_HEADER = '{{header}}'

        type AuthHandlers = {
          onUnauthorized: () => void
        }

        let handlers: AuthHandlers | null = null

        export const registerAxiosAuthHandlers = (next: AuthHandlers) => (handlers = next)

        /** Leva a chave em toda chamada e, se a API a recusar (401), descarta a chave e avisa a tela de entrada. Não há renovação. */
        export function attachAxiosAuthInterceptor(instance: AxiosInstance) {
          instance.interceptors.request.use((config) => {
            const key = getApiKey()
            if (key) config.headers.set(API_KEY_HEADER, key)
            return config
          })

          instance.interceptors.response.use(
            (response) => response,
            (error: AxiosError) => {
              if (error.response?.status === 401) {
                rejectApiKey()
                handlers?.onUnauthorized()
              }

              return Promise.reject(error)
            },
          )
        }

        """;

    public const string IndexHtmlFile = "index.html";

    public static string IndexHtml(string productName) => $$"""
        <!doctype html>
        <html lang="pt-BR">
          <head>
            <meta charset="UTF-8" />
            <link rel="icon" href="data:," />
            <meta name="viewport" content="width=device-width, initial-scale=1.0" />
            <title>{{System.Net.WebUtility.HtmlEncode(productName)}}</title>
          </head>
          <body>
            <div id="root"></div>
            <script type="module" src="/src/main.tsx"></script>
          </body>
        </html>

        """;

    public const string ApiKeyStore = """
        import { useSyncExternalStore } from 'react'
        import { clearSessionCache } from '@/shared/query/session-cache'

        // A chave fica só na memória da página: nunca em sessionStorage, localStorage, cookie, URL ou bundle. Recarregar a aba pede a chave de novo.
        let apiKey: string | null = null
        let rejected = false
        const listeners = new Set<() => void>()

        // Quem mostra a tela de acesso ou as telas do app se inscreve aqui e troca quando a chave muda.
        function notify() {
          listeners.forEach((listener) => listener())
        }

        function subscribe(listener: () => void) {
          listeners.add(listener)
          return () => {
            listeners.delete(listener)
          }
        }

        export function getApiKey(): string | null {
          return apiKey
        }

        export function setApiKey(key: string): void {
          // Outra chave é outra identidade.
          clearSessionCache()
          apiKey = key
          rejected = false
          notify()
        }

        export function clearApiKey(): void {
          clearSessionCache()
          apiKey = null
          rejected = false
          notify()
        }

        /** A API recusou a chave (401): descarta e deixa o aviso para a tela de acesso. */
        export function rejectApiKey(): void {
          if (!apiKey) return
          clearApiKey()
          rejected = true
          notify()
        }

        export const useApiKey = () => useSyncExternalStore(subscribe, getApiKey)

        export const useApiKeyRejected = () => useSyncExternalStore(subscribe, () => rejected)

        """;

    public const string ApiKeyAuthIndex = """
        export * from './api-key-store'

        """;

    public static string ApiIndex(FrontendAuth auth) => auth.HasInterceptor ? ApiIndexWithAuth : ApiIndexPlain;

    private const string ApiIndexWithAuth = """
        export * from './axios-auth'
        export * from './axios-base'
        export * from './http'

        """;

    private const string ApiIndexPlain = """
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
        import { clearSessionCache } from '@/shared/query/session-cache'
        import { refreshTokenRequestSchema, type RefreshTokenRequest } from './auth-request-schema'
        import { userLoggedResponseSchema, type UserLoggedResponse } from './auth-response-schema'

        /** Renova a sessão. Sem argumento, o refresh token é lido do cookie httpOnly (enviado por `withCredentials`). */
        export async function refreshToken(request?: RefreshTokenRequest): Promise<UserLoggedResponse> {
          const body = request ? refreshTokenRequestSchema.parse(request) : undefined
          const res = await axiosBase.post<unknown>('/api/auth/refresh-token', body)
          return userLoggedResponseSchema.parse(res.data)
        }

        /** Encerra a sessão no servidor (revoga o refresh token do cookie e limpa os cookies de auth) e esquece os dados guardados, mesmo se a chamada falhar. */
        export async function logout(): Promise<void> {
          try {
            await axiosBase.post<unknown>('/api/auth/logout')
          } finally {
            clearSessionCache()
          }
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
        import { ZodError } from 'zod'
        import { domainErrorSchema, type DomainErrorResponse } from '@/shared/schema/domain-error-schema'

        export type ParsedApiError = {
          message: string
          statusCode: number | undefined
          domainError: DomainErrorResponse | null
          correlationId: string | undefined
        }

        const GENERIC = 'Algo deu errado. Tente de novo em instantes.'
        const UNEXPECTED_ANSWER = 'A resposta do servidor veio em um formato inesperado. Tente de novo em instantes.'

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
            // A mensagem destes erros é técnica (a da validação é um JSON em inglês): a tela nunca a mostra.
            return { message: error instanceof ZodError ? UNEXPECTED_ANSWER : GENERIC, statusCode: undefined, domainError: null, correlationId: undefined }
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
              gcTime: 5 * 60_000,
              refetchOnWindowFocus: false,
            },
          },
        })

        """;

    public const string SessionCacheFile = "src/shared/query/session-cache.ts";

    public const string SessionCache = """
        import { queryClient } from './query-client'

        /**
         * Esquece o que ficou guardado quando a sessão acaba, para a próxima pessoa não ver os dados da anterior. Só sai a consulta que tem dado:
         * a que acabou de tomar 401 fica com o erro, senão a tela aberta a refaria sem parar.
         */
        export function clearSessionCache(): void {
          queryClient.removeQueries({ predicate: (query) => query.state.data !== undefined })
          queryClient.getMutationCache().clear()
        }

        """;

    public const string SessionCacheTestFile = "src/shared/query/session-cache.test.ts";

    public const string SessionCacheTest = """
        import { describe, expect, it } from 'vitest'
        import { queryClient } from './query-client'
        import { clearSessionCache } from './session-cache'

        describe('clearSessionCache', () => {
          it('tira os dados guardados, para a próxima sessão buscar de novo', () => {
            queryClient.setQueryData(['pessoas'], [{ id: '1' }])

            clearSessionCache()

            expect(queryClient.getQueryData(['pessoas'])).toBeUndefined()
          })
        })

        """;

    public const string TestSetup = """
        import '@testing-library/jest-dom/vitest'
        import { cleanup, configure } from '@testing-library/react'
        import { afterEach } from 'vitest'

        // Com a máquina ocupada, a tela carregada sob demanda passa de um segundo, o padrão do findBy.
        configure({ asyncUtilTimeout: 10_000 })

        // Sem os globais do Vitest o Testing Library não limpa o DOM sozinho: cada teste começa com a tela vazia.
        afterEach(() => cleanup())

        """;

    public const string ParseApiErrorTestFile = "src/shared/utils/parse-api-error.test.ts";

    public const string ParseApiErrorTest = """
        import { AxiosError, AxiosHeaders, type InternalAxiosRequestConfig } from 'axios'
        import { describe, expect, it } from 'vitest'
        import { z } from 'zod'
        import { parseApiError } from './parse-api-error'

        function apiError(status: number, data: unknown): AxiosError {
          const config = { headers: new AxiosHeaders() } as InternalAxiosRequestConfig
          return new AxiosError('falhou', String(status), config, null, { status, statusText: '', headers: {}, config, data })
        }

        describe('parseApiError', () => {
          it('usa a mensagem do erro de domínio da API', () => {
            const parsed = parseApiError(apiError(422, { message: 'Documento inválido', code: 'documento.invalido' }))

            expect(parsed.message).toBe('Documento inválido')
            expect(parsed.statusCode).toBe(422)
            expect(parsed.domainError?.code).toBe('documento.invalido')
          })

          it('cai na mensagem do status quando a resposta não segue o padrão', () => {
            const parsed = parseApiError(apiError(404, '<html>erro</html>'), 'O pedido')

            expect(parsed.message).toBe('O pedido não foi encontrado.')
            expect(parsed.domainError).toBeNull()
          })

          it('avisa que não há conexão quando o servidor não responde', () => {
            const parsed = parseApiError(new AxiosError('Network Error'))

            expect(parsed.statusCode).toBeUndefined()
            expect(parsed.message).toContain('Sem conexão')
          })

          it('nunca mostra o texto técnico de uma resposta fora do formato esperado', () => {
            const invalid = z.object({ items: z.array(z.string()) }).safeParse('<!doctype html>')

            const parsed = parseApiError(invalid.error)

            expect(parsed.message).toBe('A resposta do servidor veio em um formato inesperado. Tente de novo em instantes.')
            expect(parsed.domainError).toBeNull()
          })

          it('troca a mensagem de um erro qualquer pela genérica', () => {
            expect(parseApiError(new Error('Cannot read properties of undefined')).message).toBe('Algo deu errado. Tente de novo em instantes.')
          })
        })

        """;

    public const string EnvironmentTestFile = "src/test/ambiente.test.tsx";

    public const string EnvironmentTest = """
        import { QueryClient, QueryClientProvider, useQuery } from '@tanstack/react-query'
        import { render, screen } from '@testing-library/react'
        import { describe, expect, it } from 'vitest'

        function Saudacao() {
          const { data } = useQuery({ queryKey: ['saudacao'], queryFn: () => Promise.resolve('Olá') })
          return <p>{data ?? 'Carregando…'}</p>
        }

        // Prova o ambiente de testes: jsdom, Testing Library, matchers do jest-dom e o TanStack Query no mesmo teste.
        describe('ambiente de testes', () => {
          it('renderiza um componente que lê dados com o TanStack Query', async () => {
            render(
              <QueryClientProvider client={new QueryClient()}>
                <Saudacao />
              </QueryClientProvider>,
            )

            expect(screen.getByText('Carregando…')).toBeInTheDocument()
            expect(await screen.findByText('Olá')).toBeInTheDocument()
          })
        })

        """;

    public const string ApiKeyTestFile = "src/shared/api/axios-auth.test.ts";

    public const string ApiKeyTest = """
        import { clearApiKey, getApiKey, setApiKey } from '@/shared/auth'
        import axios, { AxiosError, type AxiosAdapter, type InternalAxiosRequestConfig } from 'axios'
        import { afterEach, describe, expect, it, vi } from 'vitest'
        import { API_KEY_HEADER, attachAxiosAuthInterceptor, registerAxiosAuthHandlers } from './axios-auth'

        const answer = (status: number): AxiosAdapter => async (config: InternalAxiosRequestConfig) => {
          const response = { data: {}, status, statusText: '', headers: {}, config }
          if (status >= 400) throw new AxiosError('recusada', String(status), config, null, response)
          return response
        }

        function clientAnswering(status: number) {
          const instance = axios.create({ adapter: answer(status) })
          attachAxiosAuthInterceptor(instance)
          return instance
        }

        describe('autenticação por chave em cabeçalho', () => {
          afterEach(() => clearApiKey())

          it('guarda a chave só na memória: nada vai para o armazenamento do navegador', () => {
            setApiKey('chave-de-teste')

            expect(getApiKey()).toBe('chave-de-teste')
            expect(sessionStorage.length).toBe(0)
            expect(localStorage.length).toBe(0)
          })

          it('envia a chave no cabeçalho do contrato', async () => {
            setApiKey('chave-de-teste')

            const response = await clientAnswering(200).get('/api/ping')

            expect(response.config.headers.get(API_KEY_HEADER)).toBe('chave-de-teste')
          })

          it('não envia o cabeçalho quando não há chave', async () => {
            const response = await clientAnswering(200).get('/api/ping')

            expect(response.config.headers.has(API_KEY_HEADER)).toBe(false)
          })

          it('descarta a chave e avisa a tela quando a API recusa, sem renovar', async () => {
            const onUnauthorized = vi.fn()
            registerAxiosAuthHandlers({ onUnauthorized })
            setApiKey('chave-vencida')

            await expect(clientAnswering(401).get('/api/ping')).rejects.toBeInstanceOf(AxiosError)

            expect(getApiKey()).toBeNull()
            expect(onUnauthorized).toHaveBeenCalledOnce()
          })
        })

        """;
}
