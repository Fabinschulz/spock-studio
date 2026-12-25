using Mariliz.Application.Design;

namespace Mariliz.Application.Scaffold;

// O que um frontend React novo traz quando a decisão de design system do projeto é o @mariliz/ui-kit: o kit e as peers em versão exata, o
// Provider com o tema escolhido pela pessoa, a fonte Lato, o roteador ligado ao tema, o modelo de página, o formulário com validação e uma
// tela mínima com o teste de acessibilidade que prova o resultado. Os arquivos saem prontos do motor e foram instalados, compilados e testados de verdade antes de entrar aqui.
internal static class ScaffoldKit
{
    public const string Part = "interface";

    public const string ThemeFile = UiKitGuidance.ThemeFile;
    public const string AppProviderFile = "src/shared/ui/app-provider.tsx";
    public const string PageModelFile = UiKitGuidance.PageModelFolder + "/index.tsx";
    public const string ColumnsFile = UiKitGuidance.PageModelFolder + "/columns.ts";
    public const string ThemeTestFile = "src/shared/ui/theme.test.ts";
    public const string LinkBehaviorFile = "src/shared/ui/link-behavior.tsx";
    public const string AppFile = SourceLayoutRules.AppFolder + "/App.tsx";
    // A tela de partida é a primeira feature: pasta própria, a página no index.tsx e o teste ao lado.
    public const string HomeFile = "src/features/home/index.tsx";
    public const string HomeTestFile = "src/features/home/index.test.tsx";
    public const string LegacyHomeFile = "src/pages/home/home-page.tsx";
    public const string LegacyHomeTestFile = "src/pages/home/home-page.test.tsx";
    public const string AxeFile = "src/test/axe.ts";

    /// <summary>
    /// Versões exatas do kit e do que ele pede como peer. Ficam aqui porque o catálogo de lançamentos ainda não as traz;
    /// mover para o catálogo é o passo seguinte. As peers seguem o que o kit declara (MUI 9, Emotion 11, react-hook-form 7).
    /// </summary>
    public static readonly IReadOnlyList<(string Package, string Version)> Runtime =
    [
        ("@mariliz/ui-kit", "0.11.4"), ("@mui/material", "9.6.0"), ("@mui/x-data-grid", "9.19.0"), ("@emotion/react", "11.14.0"),
        ("@emotion/styled", "11.14.1"), ("react-hook-form", "7.93.0")
    ];

    /// <summary>O roteador, o resolvedor do formulário e a fonte que o kit pede que a aplicação carregue.</summary>
    public static readonly IReadOnlyList<(string Package, string Version)> Support =
    [
        ("react-router-dom", "7.18.8"), ("@hookform/resolvers", "7.0.22"), ("@fontsource/lato", "5.3.1")
    ];

    /// <summary>As bibliotecas de teste de interface: acessibilidade e interação de verdade.</summary>
    public static readonly IReadOnlyList<(string Package, string Version)> Testing =
    [
        ("axe-core", "4.14.1"), ("@testing-library/user-event", "14.6.15"),
        // O driver da conferência visual (npm run check:visual): usa o navegador que já está na máquina.
        ScaffoldVisual.Driver
    ];

    public static IEnumerable<(string Package, string Version)> All => [.. Runtime, .. Support, .. Testing];

    public static string Install(IEnumerable<(string Package, string Version)> packages, bool dev = false) =>
        $"npm install --save-exact {(dev ? "--save-dev " : "")}{string.Join(' ', packages.Select(item => $"{item.Package}@{item.Version}"))}";

    public const string RemoveTemplateStyles =
        "node -e \"const fs=require('fs');for(const f of ['src/App.tsx','src/App.css','src/index.css','src/assets'])fs.rmSync(f,{recursive:true,force:true})\"";

    public const string Main = """
        import '@fontsource/lato/300.css'
        import '@fontsource/lato/400.css'
        import '@fontsource/lato/700.css'
        import { QueryClientProvider } from '@tanstack/react-query'
        import { StrictMode } from 'react'
        import { createRoot } from 'react-dom/client'
        import { BrowserRouter } from 'react-router-dom'
        import App from './app/App.tsx'
        import { queryClient } from '@/shared/query/query-client'
        import { AppProvider } from '@/shared/ui/app-provider'
        import { ErrorBoundary } from '@/shared/ui/feedback/error-boundary'
        import { ErrorFallback } from '@/shared/ui/feedback/error-fallback'

        createRoot(document.getElementById('root')!).render(
          <StrictMode>
            <AppProvider>
              <ErrorBoundary fallback={(error, retry) => <ErrorFallback error={error} onRetry={retry} />}>
                <QueryClientProvider client={queryClient}>
                  <BrowserRouter>
                    <App />
                  </BrowserRouter>
                </QueryClientProvider>
              </ErrorBoundary>
            </AppProvider>
          </StrictMode>,
        )

        """;

    public const string LinkBehavior = """
        import { forwardRef } from 'react'
        import { Link as RouterLink, type LinkProps } from 'react-router-dom'

        // O kit navega por href: o tema liga o href ao roteador, e Button e Link do kit trocam de rota sem recarregar a página.
        export const LinkBehavior = forwardRef<HTMLAnchorElement, Omit<LinkProps, 'to'> & { href: string }>(({ href, ...props }, ref) => (
          <RouterLink ref={ref} to={href} {...props} />
        ))
        LinkBehavior.displayName = 'LinkBehavior'

        """;

    /// <summary>O único arquivo do projeto com cor escrita: a escolha da pessoa aplicada com initializeTheme e overrides.</summary>
    public static string Theme(InterfaceTheme? chosen)
    {
        var theme = chosen ?? InterfaceTheme.From(new() { ["proposal"] = InterfaceThemes.Proposals[0].Id })!;
        var fieldSize = theme.Density == ThemeDensities.Compact ? "\n          defaultProps: { size: 'small' }," : "";
        var origin = chosen is null
            ? "// A pessoa ainda não escolheu o tema no desenho: este é o padrão do kit. Peça a escolha em Da ideia ao projeto, etapa Arquitetura."
            : $"// Tema escolhido pela pessoa no desenho: {theme.Name} (.spock/arquitetura/interface.json, designSystem.theme).";
        return $$"""
            import { initializeTheme } from '@mariliz/ui-kit'
            import { alpha, createTheme } from '@mui/material/styles'
            import type {} from '@mui/x-data-grid/themeAugmentation'
            import { LinkBehavior } from './link-behavior'

            {{origin}}
            // É a única fonte de cor, raio e densidade: as telas usam as chaves da paleta.
            export const themeMode: 'system' | 'light' | 'dark' = '{{theme.Mode}}'

            /** A altura de campo e de botão: os dois ficam alinhados na mesma linha. */
            export const controlHeight = {{theme.ControlHeight}}

            const palettes = {
              light: {{Tokens(ThemeTokens.From(theme.Light, darkMode: false))}},
              dark: {{Tokens(ThemeTokens.From(theme.Dark, darkMode: true))}},
            }

            type Mode = keyof typeof palettes

            // Todas as chaves de cor do kit (neutral, brand e action inclusive), para não sobrar cor do padrão dele.
            function palette(mode: Mode) {
              const t = palettes[mode]
              const tone = (main: string) => ({ light: main, main, dark: main, contrastText: t.onStatus })
              return {
                primary: { light: t.primary, main: t.primary, dark: t.primaryStrong, contrastText: t.onPrimary },
                secondary: { light: t.textSecondary, main: t.textSecondary, dark: t.textSecondary, contrastText: t.paper },
                neutral: {
                  lightest: t.paper,
                  light: t.border,
                  medium: t.textSecondary,
                  dark: t.text,
                  darkest: t.text,
                  primaryShade: {
                    '10': alpha(t.primary, 0.06), '15': alpha(t.primary, 0.08), '20': t.selection, '30': t.selection,
                    '45': t.textDisabled, '87': t.textSecondary,
                  },
                },
                brand: { lightest: t.selection, light: t.textSecondary, medium: t.primary, dark: t.primaryStrong, darkest: t.text },
                error: tone(t.error),
                warning: tone(t.warning),
                success: tone(t.success),
                info: tone(t.info),
                background: { default: t.background, paper: t.paper },
                text: { primary: t.text, secondary: t.textSecondary, disabled: t.textDisabled },
                divider: t.border,
                action: {
                  hover: alpha(t.text, 0.05),
                  selected: t.selection,
                  focus: alpha(t.text, 0.12),
                  active: t.textSecondary,
                  disabled: t.textDisabled,
                  disabledBackground: t.selection,
                },
              }
            }

            function buildTheme(mode: Mode) {
              const t = palettes[mode]
              return initializeTheme({
                mode,
                overrides: {
                  palette: palette(mode),
                  shape: { borderRadius: {{theme.Radius}} },
                  // O kit junta os overrides ao tema já criado: aqui vai a função de espaçamento, um número a apagaria.
                  spacing: createTheme({ spacing: {{theme.SpacingUnit}} }).spacing,
                  components: {
                    MuiLink: { defaultProps: { component: LinkBehavior } },
                    MuiButtonBase: {
                      defaultProps: { LinkComponent: LinkBehavior },
                      // O foco do teclado tem contorno, além do efeito de onda.
                      styleOverrides: { root: { '&.Mui-focusVisible': { outline: `2px solid ${t.primary}`, outlineOffset: 2 } } },
                    },
                    // Sem o respiro vertical do kit o botão fica com a altura exata do campo, e um rótulo de duas linhas ainda cresce.
                    MuiButton: { styleOverrides: { root: { '&.MuiButton-root': { minHeight: controlHeight, paddingTop: 0, paddingBottom: 0 } } } },
                    // O SelectField do kit só reduz a altura com a prop size, e a busca soma o próprio respiro: o tema iguala os dois ao campo de texto.
                    MuiFormControl: {{{fieldSize}}
                      styleOverrides: {
                        root: {
                          '& .MuiInputBase-root .MuiSelect-select.MuiInputBase-input': { height: `${controlHeight}px !important`, boxSizing: 'border-box', paddingTop: 8, paddingBottom: 8 },
                        },
                      },
                    },
                    MuiAutocomplete: { styleOverrides: { root: { '& .MuiOutlinedInput-root.MuiInputBase-root': { paddingTop: 0, paddingBottom: 0 } } } },
                    // O TabBar do kit dá 64px de cada lado a cada aba e esconde as setas a partir de 600px: numa janela estreita a última fica cortada, sem como chegar a ela.
                    MuiTab: { styleOverrides: { root: { '&.MuiTab-root': { paddingLeft: 24, paddingRight: 24 } } } },
                    MuiTabs: {
                      styleOverrides: {
                        root: {
                          // A seta volta quando não couber, e a que não tem para onde ir não ocupa lugar. No celular vale o do kit.
                          '@media (min-width:600px)': {
                            '& .MuiTabs-scrollButtons.MuiTabScrollButton-root': { display: 'inline-flex' },
                            '& .MuiTabs-scrollButtons.MuiTabScrollButton-root.Mui-disabled': { width: 0, overflow: 'hidden' },
                          },
                        },
                      },
                    },
                    MuiTextField: {{{fieldSize}}
                      styleOverrides: {
                        root: {
                          // O campo do kit tem altura própria: o seletor mais específico o iguala ao botão (texto de várias linhas fica de fora).
                          '& .MuiInputBase-root input.MuiInputBase-input': { height: controlHeight, boxSizing: 'border-box', padding: '8px 14px' },
                          // Ajuda alinhada à borda do campo, no estilo secundário.
                          '& .MuiFormHelperText-root.MuiFormHelperText-root': { margin: '4px 0 0', fontSize: '0.875rem' },
                          '& .MuiFormHelperText-root.MuiFormHelperText-root:not(.Mui-error)': { color: t.textSecondary },
                        },
                      },
                    },
                    // Barra de rolagem e controles nativos acompanham o tema.
                    MuiCssBaseline: { styleOverrides: { html: { colorScheme: mode } } },
                    // No escuro o MUI clareia superfícies elevadas: aqui a superfície é sempre a do tema.
                    MuiPaper: { styleOverrides: { root: { backgroundImage: 'none' } } },
                    // Texto longo quebra em vez de ser cortado com reticências.
                    MuiDataGrid: {
                      // Só o rótulo: o resto da tradução vem do tema do kit. A prop labelRowsPerPage do DataTable trocaria a tradução inteira.
                      // A linha tem a altura do conteúdo: na altura fixa do kit, o texto que quebra passa por cima da linha seguinte.
                      defaultProps: { localeText: { paginationRowsPerPage: 'Por página' }, getRowHeight: () => 'auto' },
                      styleOverrides: {
                        columnHeaderTitle: { whiteSpace: 'normal', lineHeight: 1.25 },
                        cell: {
                          '&.MuiDataGrid-cell': { display: 'flex', alignItems: 'center', whiteSpace: 'normal', lineHeight: 1.4, overflowWrap: 'anywhere', paddingTop: 6, paddingBottom: 6 },
                        },
                      },
                    },
                  },
                },
              })
            }

            export const themes = { light: buildTheme('light'), dark: buildTheme('dark') }

            """;
    }

    private static string Tokens(ThemeTokens t) =>
        $$"""
        {
            primary: '{{t.Primary}}', primaryStrong: '{{t.PrimaryStrong}}', onPrimary: '{{t.OnPrimary}}', background: '{{t.Background}}', paper: '{{t.Paper}}',
            text: '{{t.Text}}', textSecondary: '{{t.TextSecondary}}', textDisabled: '{{t.TextDisabled}}', border: '{{t.Border}}', selection: '{{t.Selection}}',
            error: '{{t.Error}}', warning: '{{t.Warning}}', success: '{{t.Success}}', info: '{{t.Info}}', onStatus: '{{t.OnStatus}}',
          }
        """;

    public const string ThemeTest = """
        import { getContrastRatio } from '@mui/material/styles'
        import { describe, expect, it } from 'vitest'
        import { themes } from './theme'

        const sources = import.meta.glob<string>('/src/**/*.{ts,tsx}', { query: '?raw', import: 'default', eager: true })

        describe.each(['light', 'dark'] as const)('tema (%s)', (mode) => {
          const { background, text, primary, action, neutral, error, warning, success, info } = themes[mode].palette

          it.each([
            ['texto no fundo', text.primary, background.default],
            ['texto na superfície', text.primary, background.paper],
            ['texto na seleção', text.primary, action.selected],
            ['texto secundário no fundo', text.secondary, background.default],
            ['texto secundário na superfície', text.secondary, background.paper],
            ['botão preenchido', primary.contrastText, primary.main],
            ['botão preenchido com o cursor em cima', primary.contrastText, primary.dark],
            ['item do menu', neutral.medium, background.paper],
            ['erro', error.main, background.paper],
            ['aviso', warning.main, background.paper],
            ['sucesso', success.main, background.paper],
            ['informação', info.main, background.paper],
          ])('contraste de %s é de pelo menos 4,5:1', (_name, foreground, surface) => {
            expect(getContrastRatio(foreground, surface)).toBeGreaterThanOrEqual(4.5)
          })
        })

        describe('cores numa única fonte', () => {
          it('nenhum arquivo fora do tema tem cor solta', () => {
            const offenders = Object.entries(sources)
              .filter(([path]) => !/\.test\.tsx?$/.test(path) && path !== '/src/shared/ui/theme.ts')
              .filter(([, source]) => /['"`]#(?:[0-9a-f]{3}|[0-9a-f]{6}|[0-9a-f]{8})['"`]|\b(?:rgba?|hsla?)\(/i.test(source))
              .map(([path]) => path)
            expect(offenders).toEqual([])
          })
        })

        describe('dado ausente', () => {
          // Na tela, no formatador e no teste o que falta é "Sem dado" (NO_DATA, do modelo de página).
          it('nenhum arquivo usa travessão nem meia-risca', () => {
            const offenders = Object.entries(sources)
              .filter(([, source]) => /[\u2012-\u2015]/.test(source))
              .map(([path]) => path)
            expect(offenders).toEqual([])
          })
        })

        """;

    public const string Columns = """
        import { Tooltip } from '@mariliz/ui-kit'
        import { IconButton, useMediaQuery, useTheme } from '@mui/material'
        import type { GridColDef, GridColumnVisibilityModel, GridValidRowModel } from '@mui/x-data-grid'
        import { createElement, type ComponentType } from 'react'

        // Colunas do DataTable: o kit centraliza a que não diz o alinhamento. Texto à esquerda, número à direita, e flex em vez de largura fixa,
        // para a tabela caber na tela sem rolagem horizontal.
        export const textColumn = <R extends GridValidRowModel>(field: string, headerName: string, minWidth = 110): GridColDef<R> => ({
          field, headerName, minWidth, flex: 1, align: 'left', headerAlign: 'left',
        })

        /** Frases (mensagem, descrição): o dobro do espaço livre. */
        export const longTextColumn = <R extends GridValidRowModel>(field: string, headerName: string, minWidth = 160): GridColDef<R> => ({
          ...textColumn<R>(field, headerName, minWidth), flex: 2,
        })

        export const numberColumn = <R extends GridValidRowModel>(field: string, headerName: string, minWidth = 100): GridColDef<R> => ({
          ...textColumn<R>(field, headerName, minWidth), type: 'number', align: 'right', headerAlign: 'right',
        })

        /**
         * No celular a tabela não cabe inteira, e o que sobra fica fora da tela, inclusive as ações. Ali ficam só as colunas nomeadas (a que
         * identifica o registro e no máximo mais uma curta) e a coluna "actions": o resto vai no detalhe da linha. Vai em columnVisibilityModel.
         */
        export function usePhoneColumns<R extends GridValidRowModel>(columns: GridColDef<R>[], keep: string[]): GridColumnVisibilityModel {
          const theme = useTheme()
          const phone = useMediaQuery(theme.breakpoints.down('sm'))
          if (!phone) return {}
          return Object.fromEntries(columns.map((column) => [column.field, column.field === 'actions' || keep.includes(column.field)]))
        }

        export interface RowAction<R> {
          /** O que o botão faz, em uma ou duas palavras: é o balão e o começo do nome acessível. */
          label: string
          icon: ComponentType
          onClick: (row: R) => void
          /** A ação que não vale para a linha não aparece. */
          hidden?: (row: R) => boolean
        }

        /**
         * A coluna "actions": um botão de ícone por ação, com o balão e o nome do registro no nome acessível. Botão com texto na linha quebra em duas
         * no celular: o texto vai no balão.
         */
        export function actionsColumn<R extends GridValidRowModel>(actions: RowAction<R>[], nameOf: (row: R) => string): GridColDef<R> {
          return {
            field: 'actions',
            headerName: 'Ações',
            width: Math.max(96, 24 + actions.length * 44),
            sortable: false,
            align: 'right',
            headerAlign: 'right',
            renderCell: ({ row }) =>
              actions
                .filter((action) => !action.hidden?.(row))
                .map((action) =>
                  createElement(Tooltip, {
                    key: action.label,
                    title: action.label,
                    children: createElement(IconButton, { 'aria-label': `${action.label} ${nameOf(row)}`, onClick: () => action.onClick(row) }, createElement(action.icon)),
                  }),
                ),
          }
        }

        """;

    public const string AppProvider = """
        import { Provider } from '@mariliz/ui-kit'
        import { useMediaQuery } from '@mui/material'
        import type { ReactNode } from 'react'
        import { themeMode, themes } from './theme'

        /** Tema e CssBaseline do kit; no modo "system" o claro ou o escuro segue o sistema da pessoa. */
        export function AppProvider({ children }: { children: ReactNode }) {
          const prefersDark = useMediaQuery('(prefers-color-scheme: dark)', { noSsr: true })
          const mode = themeMode === 'system' ? (prefersDark ? 'dark' : 'light') : themeMode
          return <Provider theme={themes[mode]}>{children}</Provider>
        }

        """;

    public const string PageModel = """
        import { Typography } from '@mariliz/ui-kit'
        import { Box, Paper, Stack } from '@mui/material'
        import { useId, type ReactNode } from 'react'
        import { controlHeight } from '@/shared/ui/theme'

        // O modelo de página: toda tela nasce destas peças, e a largura e o espaçamento saem só daqui.

        /** O que a tela e o formatador escrevem quando o dado não existe: nunca travessão nem meia-risca. */
        export const NO_DATA = 'Sem dado'

        /** Um campo sozinho esticado na tela inteira é difícil de ler. */
        export const FIELD_MAX_WIDTH = 400

        /** Limita a largura do conteúdo e o centraliza. */
        export function PageWidth({ children }: { children: ReactNode }) {
          return <Box sx={{ width: '100%', maxWidth: 1200, mx: 'auto', px: { xs: 2, md: 3 } }}>{children}</Box>
        }

        /** A tela inteira: largura máxima e o mesmo respiro entre os blocos. */
        export function PageContainer({ children }: { children: ReactNode }) {
          return (
            <PageWidth>
              <Stack spacing={3} sx={{ py: 3 }}>
                {children}
              </Stack>
            </PageWidth>
          )
        }

        /** O único título de nível 1 (recebe o foco ao trocar de área), o contexto ativo dos dados e as ações da página. */
        export function PageHeader({ title, context, actions }: { title: string; context?: ReactNode; actions?: ReactNode }) {
          return (
            <Stack direction={{ xs: 'column', sm: 'row' }} spacing={2} sx={{ alignItems: { sm: 'center' }, justifyContent: 'space-between' }}>
              <Stack spacing={1}>
                <Typography variant="h4" component="h1" tabIndex={-1}>
                  {title}
                </Typography>
                {context && (
                  <Typography variant="body2" sx={{ color: 'text.secondary' }}>
                    {context}
                  </Typography>
                )}
              </Stack>
              {actions && (
                <Stack direction="row" useFlexGap spacing={1} sx={{ flexWrap: 'wrap' }}>
                  {actions}
                </Stack>
              )}
            </Stack>
          )
        }

        /** Campos e botões na mesma linha, com a mesma altura e o campo com largura contida; em tela estreita empilham. */
        export function ControlRow({ children }: { children: ReactNode }) {
          return (
            <Box
              sx={{
                display: 'flex',
                flexDirection: { xs: 'column', sm: 'row' },
                flexWrap: 'wrap',
                gap: 2,
                alignItems: { xs: 'stretch', sm: 'flex-start' },
                // O campo de seleção e o de busca do kit vêm num invólucro: sem ele na regra, encolhem até cortar o rótulo.
                '& > .MuiFormControl-root, & > :has(> .MuiFormControl-root)': { flex: { sm: '1 1 240px' }, maxWidth: { sm: FIELD_MAX_WIDTH } },
                '& > .MuiButton-root': { minHeight: controlHeight },
              }}
            >
              {children}
            </Box>
          )
        }

        /** Uma superfície da tela, com o próprio título. */
        export function Section({ title, children }: { title: string; children: ReactNode }) {
          const id = useId()
          return (
            <Paper variant="outlined" component="section" aria-labelledby={id} sx={{ p: 3 }}>
              <Stack spacing={2}>
                <Typography id={id} variant="h6" component="h2">
                  {title}
                </Typography>
                {children}
              </Stack>
            </Paper>
          )
        }

        """;

    /// <summary>O App sem casca atrás da chave de acesso: sem a chave, qualquer endereço mostra a tela de acesso.</summary>
    public static string AppBehindKey(bool features) => $$"""
        import { EmptyState } from '@mariliz/ui-kit'
        import { Box } from '@mui/material'
        import { lazy, Suspense } from 'react'
        import { Route, Routes, useLocation } from 'react-router-dom'
        import { useApiKey } from '@/shared/auth'
        import { PageSkeleton } from '@/shared/ui/feedback/page-skeleton'
        import { RouteBoundary } from '@/shared/ui/feedback/route-boundary'
        import { PageContainer, PageHeader } from '@/shared/ui/page'

        // Cada tela é uma parte separada do pacote, baixada quando a rota abre.
        const HomePage = lazy(() => import('@/features/home').then((module) => ({ default: module.HomePage })))
        const AccessPage = lazy(() => import('{{ScaffoldAccess.Import(features)}}').then((module) => ({ default: module.AccessPage })))

        export default function App() {
          const { pathname } = useLocation()
          const key = useApiKey()

          // Sem chave (ainda não informada, ou recusada pela API) nenhuma tela abre.
          if (!key) {
            return (
              <Suspense fallback={<PageSkeleton />}>
                <AccessPage />
              </Suspense>
            )
          }

          return (
            <Box component="main">
              <RouteBoundary routeKey={pathname}>
                <Routes>
                  <Route path="/" element={<HomePage />} />
                  <Route
                    path="*"
                    element={
                      <PageContainer>
                        <PageHeader title="Página não encontrada" />
                        <EmptyState title="Este endereço não existe">Confira o endereço digitado.</EmptyState>
                      </PageContainer>
                    }
                  />
                </Routes>
              </RouteBoundary>
            </Box>
          )
        }

        """;

    public const string App = """
        import { EmptyState } from '@mariliz/ui-kit'
        import { Box } from '@mui/material'
        import { lazy } from 'react'
        import { Route, Routes, useLocation } from 'react-router-dom'
        import { RouteBoundary } from '@/shared/ui/feedback/route-boundary'
        import { PageContainer, PageHeader } from '@/shared/ui/page'

        // Cada tela é uma parte separada do pacote, baixada quando a rota abre.
        const HomePage = lazy(() => import('@/features/home').then((module) => ({ default: module.HomePage })))

        export default function App() {
          const { pathname } = useLocation()
          return (
            <Box component="main">
              <RouteBoundary routeKey={pathname}>
                <Routes>
                  <Route path="/" element={<HomePage />} />
                  <Route
                    path="*"
                    element={
                      <PageContainer>
                        <PageHeader title="Página não encontrada" />
                        <EmptyState title="Este endereço não existe">Confira o endereço digitado.</EmptyState>
                      </PageContainer>
                    }
                  />
                </Routes>
              </RouteBoundary>
            </Box>
          )
        }

        """;

    /// <summary>A partida do app sem casca: o nome do produto e o lugar da primeira funcionalidade.</summary>
    public const string Home = """
        import { EmptyState } from '@mariliz/ui-kit'
        import { PRODUCT_NAME } from '@/shared/product'
        import { PageContainer, PageHeader } from '@/shared/ui/page'

        // Tela de partida do produto: troque o conteúdo pelo da primeira funcionalidade e mantenha o teste.
        export function HomePage() {
          return (
            <PageContainer>
              <PageHeader title={PRODUCT_NAME} />
              <EmptyState title="Em breve">As funcionalidades do produto aparecem aqui.</EmptyState>
            </PageContainer>
          )
        }

        """;

    /// <summary>A partida do app com casca: o nome do produto e um atalho por destino do menu, lidos da própria navegação.</summary>
    public const string ShellHome = """
        import { Button } from '@mariliz/ui-kit'
        import { Box } from '@mui/material'
        import { navigation, type NavigationItem } from '@/shared/layout/navigation'
        import { PRODUCT_NAME } from '@/shared/product'
        import { PageContainer, PageHeader, Section } from '@/shared/ui/page'
        import { controlHeight } from '@/shared/ui/theme'

        function Shortcuts({ items }: { items: NavigationItem[] }) {
          return (
            <Box sx={{ display: 'grid', gridTemplateColumns: { xs: '1fr', sm: 'repeat(auto-fill, minmax(240px, 1fr))' }, gap: 2 }}>
              {items.map((item) => (
                <Button key={item.href} href={item.href} variant="outlined" startIcon={<item.icon />} sx={{ justifyContent: 'flex-start', minHeight: controlHeight }}>
                  {item.label}
                </Button>
              ))}
            </Box>
          )
        }

        // Tela de partida do produto: um atalho por destino do menu. Destino novo em navigation.ts aparece aqui sozinho.
        export function HomePage() {
          // Os destinos de grupos sem título dividem a mesma grade.
          const loose = navigation.filter((group) => !group.title).flatMap((group) => group.items)

          return (
            <PageContainer>
              <PageHeader title={PRODUCT_NAME} context="Escolha por onde começar." />
              {loose.length > 0 && <Shortcuts items={loose} />}
              {navigation.map((group) => {
                if (!group.title) return null
                // Um grupo só não precisa de título: ele repetiria o que a página já diz.
                return navigation.length > 1 && group.title ? (
                  <Section key={group.title} title={group.title}>
                    <Shortcuts items={group.items} />
                  </Section>
                ) : (
                  <Shortcuts key={group.title} items={group.items} />
                )
              })}
            </PageContainer>
          )
        }

        """;

    public const string Axe = """
        import axe from 'axe-core'

        // O jsdom não calcula layout nem desenha: a regra de contraste fica de fora aqui e vale pelos tokens do tema do kit.
        const options: axe.RunOptions = { rules: { 'color-contrast': { enabled: false } } }

        // Devolve as violações de acessibilidade do trecho renderizado, uma linha por regra: o teste espera a lista vazia.
        export async function accessibilityViolations(container: HTMLElement): Promise<string[]> {
          const { violations } = await axe.run(container, options)
          return violations.map((violation) => `${violation.id}: ${violation.help} (${violation.nodes.length})`)
        }

        """;

    public const string HomeTest = """
        import { render, screen } from '@testing-library/react'
        import { MemoryRouter } from 'react-router-dom'
        import { describe, expect, it } from 'vitest'
        import { HomePage } from './index'
        import { PRODUCT_NAME } from '@/shared/product'
        import { AppProvider } from '@/shared/ui/app-provider'
        import { accessibilityViolations } from '@/test/axe'

        function renderPage() {
          return render(
            <AppProvider>
              <MemoryRouter>
                <HomePage />
              </MemoryRouter>
            </AppProvider>,
          )
        }

        describe('HomePage', () => {
          it('não tem violações de acessibilidade', async () => {
            const { container } = renderPage()

            expect(await accessibilityViolations(container)).toEqual([])
          })

          it('abre com o nome do produto no título', () => {
            renderPage()

            expect(screen.getByRole('heading', { level: 1, name: PRODUCT_NAME })).toBeInTheDocument()
          })
        })

        """;

    public const string ShellHomeTest = """
        import { render, screen } from '@testing-library/react'
        import { MemoryRouter } from 'react-router-dom'
        import { describe, expect, it } from 'vitest'
        import { HomePage } from './index'
        import { navigation } from '@/shared/layout/navigation'
        import { PRODUCT_NAME } from '@/shared/product'
        import { AppProvider } from '@/shared/ui/app-provider'
        import { accessibilityViolations } from '@/test/axe'

        function renderPage() {
          return render(
            <AppProvider>
              <MemoryRouter>
                <HomePage />
              </MemoryRouter>
            </AppProvider>,
          )
        }

        describe('HomePage', () => {
          it('não tem violações de acessibilidade', async () => {
            const { container } = renderPage()

            expect(await accessibilityViolations(container)).toEqual([])
          })

          it('mostra o nome do produto e um atalho para cada destino do menu', () => {
            renderPage()

            expect(screen.getByRole('heading', { level: 1, name: PRODUCT_NAME })).toBeInTheDocument()
            for (const item of navigation.flatMap((group) => group.items)) expect(screen.getByRole('link', { name: item.label })).toHaveAttribute('href', item.href)
          })
        })

        """;
}
