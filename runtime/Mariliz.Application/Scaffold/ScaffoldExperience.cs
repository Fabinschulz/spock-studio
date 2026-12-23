using Mariliz.Application.Design;

namespace Mariliz.Application.Scaffold;

// As peças de experiência que o frontend com o kit traz desde o começo (ExperienceRules): o vocabulário de ícones por intenção, a fronteira de erro da
// aplicação e a de cada rota, o esqueleto de carregamento e o teste que as prova. Instalados, compilados e testados de verdade antes de entrar aqui.
internal static class ScaffoldExperience
{
    public const string ErrorBoundaryTestFile = ExperienceRules.FeedbackFolder + "/error-boundary.test.tsx";
    public const string RouteBoundaryTestFile = ExperienceRules.FeedbackFolder + "/route-boundary.test.tsx";

    public static IReadOnlyList<(string File, string Title, string Content)> Files =>
    [
        (ExperienceRules.IconsFile, "Gravar o vocabulário de ícones por intenção", Icons),
        (ExperienceRules.ErrorBoundaryFile, "Gravar a fronteira de erro", ErrorBoundary),
        (ExperienceRules.ErrorFallbackFile, "Gravar a tela de erro, com nova tentativa", ErrorFallback),
        (ExperienceRules.SkeletonFile, "Gravar o esqueleto de carregamento da página", Skeleton),
        (ExperienceRules.RouteBoundaryFile, "Gravar a fronteira de cada rota: erro, carregamento sob demanda e consultas", RouteBoundary),
        (ErrorBoundaryTestFile, "Gravar o teste da fronteira de erro", ErrorBoundaryTest),
        (RouteBoundaryTestFile, "Gravar o teste da rota carregada sob demanda", RouteBoundaryTest)
    ];

    /// <summary>A constante de uma tela carregada sob demanda; a tela continua exportada pelo nome.</summary>
    public static string LazyScreen(string component, string import) =>
        $"const {component} = lazy(() => import('{import}').then((module) => ({{ default: module.{component} }})))\n";

    private static readonly string Icons =
        "import {\n" + string.Concat(ExperienceRules.ActionIcons.Select(item => item.Icon).OrderBy(icon => icon, StringComparer.Ordinal).Select(icon => $"  {icon},\n")) +
        "} from '@mariliz/ui-kit'\n\n" +
        "// Um ícone por intenção, do kit: a mesma ação tem sempre o mesmo ícone. Use onde ajuda a achar a ação (a principal da tela ou do cartão,\n" +
        "// ações de tabela, ações de risco), ao lado do texto. Botão só com ícone leva aria-label e Tooltip.\n" +
        "export const actionIcons = {\n" + string.Concat(ExperienceRules.ActionIcons.Select(item => $"  {item.Intent}: {item.Icon},\n")) + "} as const\n";

    private const string ErrorBoundary = """
        import { Component, type ErrorInfo, type ReactNode } from 'react'

        interface ErrorBoundaryProps {
          children: ReactNode
          fallback: (error: Error, retry: () => void) => ReactNode
          /** Quando muda (outra rota), o erro anterior é esquecido. */
          resetKey?: string
          onReset?: () => void
        }

        /** Uma exceção na renderização fica contida aqui: o resto da aplicação continua de pé. */
        export class ErrorBoundary extends Component<ErrorBoundaryProps, { error: Error | null }> {
          state: { error: Error | null } = { error: null }

          static getDerivedStateFromError(error: Error) {
            return { error }
          }

          componentDidCatch(error: Error, info: ErrorInfo) {
            // Ponto único de relato: ligue aqui o serviço de monitoração do projeto.
            console.error(error, info.componentStack)
          }

          componentDidUpdate(previous: ErrorBoundaryProps) {
            if (this.state.error && previous.resetKey !== this.props.resetKey) this.retry()
          }

          retry = () => {
            this.props.onReset?.()
            this.setState({ error: null })
          }

          render() {
            return this.state.error ? this.props.fallback(this.state.error, this.retry) : this.props.children
          }
        }

        """;

    private const string ErrorFallback = """
        import { ErrorState } from '@mariliz/ui-kit'
        import { PageContainer, PageHeader } from '@/shared/ui/page'

        // Uma parte da página que não baixa (versão nova publicada, rede caiu) fica rejeitada no React: só recarregar resolve.
        const CHUNK_ERROR = /dynamically imported module|importing a module script failed|loading chunk/i

        export function ErrorFallback({ error, onRetry }: { error: Error; onRetry: () => void }) {
          const outdated = CHUNK_ERROR.test(error.message)
          return (
            <PageContainer>
              <PageHeader title="Algo deu errado" />
              <ErrorState onRetry={outdated ? () => window.location.reload() : onRetry} retryLabel={outdated ? 'Recarregar a página' : 'Tentar de novo'}>
                {outdated ? 'Não foi possível carregar esta parte do sistema.' : 'Esta tela falhou. Tente de novo; o restante continua disponível.'}
              </ErrorState>
            </PageContainer>
          )
        }

        """;

    private static readonly string Skeleton = """
        import { Box, Skeleton } from '@mui/material'
        import { useEffect, useState } from 'react'
        import { PageContainer } from '@/shared/ui/page'

        // Carga rápida não pisca: o esqueleto só aparece depois desta espera.
        const DELAY_MS = __DELAY__

        /** O lugar da página enquanto ela carrega: título e blocos, anunciado a quem usa leitor de tela. */
        export function PageSkeleton() {
          const [visible, setVisible] = useState(false)
          useEffect(() => {
            const timer = setTimeout(() => setVisible(true), DELAY_MS)
            return () => clearTimeout(timer)
          }, [])

          return (
            <Box role="status" aria-busy="true">
              <Box component="span" sx={{ position: 'absolute', width: '1px', height: '1px', overflow: 'hidden', clip: 'rect(0 0 0 0)' }}>
                Carregando a página
              </Box>
              {visible && (
                <PageContainer>
                  <Skeleton variant="text" width="40%" height={48} />
                  <Skeleton variant="rounded" height={120} />
                  <Skeleton variant="rounded" height={240} />
                </PageContainer>
              )}
            </Box>
          )
        }

        """.Replace("__DELAY__", ExperienceRules.SkeletonDelayMs.ToString(System.Globalization.CultureInfo.InvariantCulture));

    private const string RouteBoundary = """
        import { QueryErrorResetBoundary } from '@tanstack/react-query'
        import { Suspense, type ReactNode } from 'react'
        import { ErrorBoundary } from './error-boundary'
        import { ErrorFallback } from './error-fallback'
        import { PageSkeleton } from './page-skeleton'

        /** Cada rota carrega sob demanda e falha sozinha: a casca continua, e trocar de área ou tentar de novo limpa o erro e refaz as consultas. */
        export function RouteBoundary({ routeKey, children }: { routeKey: string; children: ReactNode }) {
          return (
            <QueryErrorResetBoundary>
              {({ reset }) => (
                <ErrorBoundary resetKey={routeKey} onReset={reset} fallback={(error, retry) => <ErrorFallback error={error} onRetry={retry} />}>
                  <Suspense key={routeKey} fallback={<PageSkeleton />}>
                    {children}
                  </Suspense>
                </ErrorBoundary>
              )}
            </QueryErrorResetBoundary>
          )
        }

        """;

    private const string ErrorBoundaryTest = """
        import { render, screen } from '@testing-library/react'
        import userEvent from '@testing-library/user-event'
        import { afterEach, describe, expect, it, vi } from 'vitest'
        import { ErrorBoundary } from './error-boundary'
        import { ErrorFallback } from './error-fallback'
        import { AppProvider } from '@/shared/ui/app-provider'

        let broken = true

        function Screen() {
          if (broken) throw new Error('falhou ao montar')
          return <h1>Tela</h1>
        }

        function renderBoundary() {
          return render(
            <AppProvider>
              <ErrorBoundary fallback={(error, retry) => <ErrorFallback error={error} onRetry={retry} />}>
                <Screen />
              </ErrorBoundary>
            </AppProvider>,
          )
        }

        afterEach(() => {
          broken = true
          vi.restoreAllMocks()
        })

        describe('ErrorBoundary', () => {
          it('mostra o erro com nova tentativa e volta à tela quando ela funciona', async () => {
            vi.spyOn(console, 'error').mockImplementation(() => {})
            renderBoundary()

            expect(screen.getByRole('heading', { level: 1, name: 'Algo deu errado' })).toBeInTheDocument()

            broken = false
            await userEvent.click(screen.getByRole('button', { name: 'Tentar de novo' }))

            expect(screen.getByRole('heading', { level: 1, name: 'Tela' })).toBeInTheDocument()
          })
        })

        """;

    private const string RouteBoundaryTest = """
        import { render, screen } from '@testing-library/react'
        import { lazy } from 'react'
        import { describe, expect, it } from 'vitest'
        import { RouteBoundary } from './route-boundary'
        import { AppProvider } from '@/shared/ui/app-provider'

        const Screen = lazy(async () => ({ default: () => <h1>Tela</h1> }))

        describe('RouteBoundary', () => {
          it('avisa que está carregando e depois mostra a tela', async () => {
            render(
              <AppProvider>
                <RouteBoundary routeKey="/">
                  <Screen />
                </RouteBoundary>
              </AppProvider>,
            )

            expect(screen.getByRole('status')).toHaveTextContent('Carregando a página')
            expect(await screen.findByRole('heading', { level: 1, name: 'Tela' })).toBeInTheDocument()
          })
        })

        """;
}
