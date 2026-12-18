namespace Mariliz.Application.Scaffold;

// O que um frontend React novo traz quando a decisão de design system do projeto é o @mariliz/ui-kit: o kit e as peers em versão exata, o
// Provider com o tema, a fonte Lato, o roteador ligado ao tema, o formulário com validação e uma tela mínima com o teste de acessibilidade
// que prova o resultado. Os arquivos saem prontos do motor e foram instalados, compilados e testados de verdade antes de entrar aqui.
internal static class ScaffoldKit
{
    public const string Part = "interface";

    public const string ThemeFile = "src/shared/ui/theme.ts";
    public const string LinkBehaviorFile = "src/shared/ui/link-behavior.tsx";
    public const string AppFile = "src/App.tsx";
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
        ("@mariliz/ui-kit", "0.11.1"), ("@mui/material", "9.6.0"), ("@mui/x-data-grid", "9.19.0"), ("@emotion/react", "11.14.0"),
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
        ("axe-core", "4.14.1"), ("@testing-library/user-event", "14.6.15")
    ];

    public static IEnumerable<(string Package, string Version)> All => [.. Runtime, .. Support, .. Testing];

    public static string Install(IEnumerable<(string Package, string Version)> packages, bool dev = false) =>
        $"npm install --save-exact {(dev ? "--save-dev " : "")}{string.Join(' ', packages.Select(item => $"{item.Package}@{item.Version}"))}";

    public const string RemoveTemplateStyles =
        "node -e \"const fs=require('fs');for(const f of ['src/App.css','src/index.css','src/assets'])fs.rmSync(f,{recursive:true,force:true})\"";

    public const string Main = """
        import '@fontsource/lato/300.css'
        import '@fontsource/lato/400.css'
        import '@fontsource/lato/700.css'
        import { Provider } from '@mariliz/ui-kit'
        import { QueryClientProvider } from '@tanstack/react-query'
        import { StrictMode } from 'react'
        import { createRoot } from 'react-dom/client'
        import { BrowserRouter } from 'react-router-dom'
        import App from './App.tsx'
        import { queryClient } from '@/shared/query/query-client'
        import { theme } from '@/shared/ui/theme'

        createRoot(document.getElementById('root')!).render(
          <StrictMode>
            <Provider theme={theme}>
              <QueryClientProvider client={queryClient}>
                <BrowserRouter>
                  <App />
                </BrowserRouter>
              </QueryClientProvider>
            </Provider>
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

    public const string Theme = """
        import { initializeTheme } from '@mariliz/ui-kit'
        import { LinkBehavior } from './link-behavior'

        // Para outra identidade visual, troque os tokens em `overrides` (por exemplo palette.primary.main): os componentes não mudam.
        export const theme = initializeTheme({
          overrides: {
            components: {
              MuiLink: { defaultProps: { component: LinkBehavior } },
              MuiButtonBase: { defaultProps: { LinkComponent: LinkBehavior } },
            },
          },
        })

        """;

    public const string App = """
        import { Route, Routes } from 'react-router-dom'
        import { HomePage } from '@/features/home'

        export default function App() {
          return (
            <Routes>
              <Route path="/" element={<HomePage />} />
            </Routes>
          )
        }

        """;

    public const string Home = """
        import { zodResolver } from '@hookform/resolvers/zod'
        import { Button, EmptyState, FormProvider, SuccessState, TextFormField, Typography } from '@mariliz/ui-kit'
        import { useState } from 'react'
        import { z } from 'zod'

        const schema = z.object({ nome: z.string().trim().min(1, 'Informe o nome.') })

        // Tela de partida: mostra o formulário com validação, o estado vazio e o resultado. Troque pelo conteúdo do produto e mantenha o teste.
        export function HomePage() {
          const [nome, setNome] = useState<string | null>(null)

          return (
            <main>
              <Typography variant="h1">Bem-vindo</Typography>
              <FormProvider resolver={zodResolver(schema)} defaultValues={{ nome: '' }} onSubmit={(values: z.infer<typeof schema>) => setNome(values.nome)}>
                <>
                  <TextFormField name="nome" label="Nome" required />
                  <Button type="submit">Cumprimentar</Button>
                </>
              </FormProvider>
              {nome ? (
                <SuccessState>Olá, {nome}.</SuccessState>
              ) : (
                <EmptyState title="Nada por aqui ainda">Digite um nome e envie para ver o resultado.</EmptyState>
              )}
            </main>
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
        import { Provider } from '@mariliz/ui-kit'
        import { render, screen } from '@testing-library/react'
        import userEvent from '@testing-library/user-event'
        import { MemoryRouter } from 'react-router-dom'
        import { describe, expect, it } from 'vitest'
        import { HomePage } from './index'
        import { accessibilityViolations } from '@/test/axe'

        function renderPage() {
          return render(
            <Provider>
              <MemoryRouter>
                <HomePage />
              </MemoryRouter>
            </Provider>,
          )
        }

        describe('HomePage', () => {
          it('não tem violações de acessibilidade', async () => {
            const { container } = renderPage()

            expect(await accessibilityViolations(container)).toEqual([])
          })

          it('mostra o erro do campo, ligado ao campo, quando o envio vem vazio', async () => {
            renderPage()

            await userEvent.click(screen.getByRole('button', { name: 'Cumprimentar' }))

            expect(await screen.findByText('Informe o nome.')).toBeInTheDocument()
            expect(screen.getByRole('textbox', { name: /nome/i })).toBeInvalid()
          })

          it('mostra o resultado quando o nome é informado', async () => {
            renderPage()

            await userEvent.type(screen.getByRole('textbox', { name: /nome/i }), 'Ana')
            await userEvent.click(screen.getByRole('button', { name: 'Cumprimentar' }))

            expect(await screen.findByText('Olá, Ana.')).toBeInTheDocument()
          })
        })

        """;
}
