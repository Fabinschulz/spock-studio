using System.Text.Json;
using System.Text.RegularExpressions;

namespace Mariliz.Application.Scaffold;

/// <summary>O identificador que o contrato exige nas leituras e que a API não lista: o nome do parâmetro, o nome que a pessoa lê e os recursos que o pedem.</summary>
internal sealed record ScaffoldContextParameter(string Parameter, string Label, IReadOnlyList<string> Resources);

// Sem isto a tela nasce vazia e o agente gasta a primeira etapa criando o seletor: a guarda (só enquanto a aba está aberta), o formulário, a troca no
// cabeçalho e a porta das telas que dependem do identificador. Os arquivos saem prontos do motor; o nome do contrato entra como literal.
internal static partial class ScaffoldContext
{
    public const string Folder = "src/shared/context";
    public const string StoreFile = Folder + "/context-store.ts";
    public const string TestFile = Folder + "/require-context.test.tsx";

    /// <summary>O identificador de exemplo da conferência visual e dos testes: comprido, como os de verdade.</summary>
    public const string Example = "00000000-0000-4000-8000-000000000001";

    public static string StorageKey(ScaffoldContextParameter context) => "contexto." + context.Parameter;

    private static readonly Dictionary<string, string> Labels = new(StringComparer.OrdinalIgnoreCase)
    {
        ["tenant"] = "Tenant", ["company"] = "Empresa", ["organization"] = "Organização", ["organisation"] = "Organização", ["account"] = "Conta",
        ["store"] = "Loja", ["shop"] = "Loja", ["unit"] = "Unidade", ["branch"] = "Filial", ["workspace"] = "Espaço de trabalho", ["project"] = "Projeto",
        ["customer"] = "Cliente", ["client"] = "Cliente", ["merchant"] = "Lojista", ["seller"] = "Vendedor", ["environment"] = "Ambiente", ["user"] = "Usuário"
    };

    [GeneratedRegex(@"(?<=[a-z0-9])(?=[A-Z])|_")]
    private static partial Regex WordBoundary();

    /// <summary>"tenantId" vira "Tenant" e "companyId" vira "Empresa"; o que o glossário não traz fica com as palavras do contrato.</summary>
    public static string Label(string parameter)
    {
        var stem = parameter.EndsWith("_id", StringComparison.Ordinal) ? parameter[..^3] : parameter[..^2];
        if (Labels.TryGetValue(stem, out var label)) return label;
        var words = string.Join(' ', WordBoundary().Split(stem).Where(word => word.Length > 0)).ToLowerInvariant();
        return words.Length == 0 ? "Contexto" : char.ToUpperInvariant(words[0]) + words[1..];
    }

    public static IReadOnlyList<(string File, string Title, string Content)> Files(ScaffoldContextParameter context)
    {
        string Fill(string template) => template
            .Replace("__PARAMETER__", Literal(context.Parameter))
            .Replace("__LABEL__", Literal(context.Label))
            .Replace("__EXAMPLE__", Example);
        return
        [
            (StoreFile, $"Gravar a guarda do contexto ({context.Parameter}), só enquanto a aba está aberta", Fill(Store)),
            (Folder + "/context-form.tsx", "Gravar o formulário que informa o contexto", Fill(Form)),
            (Folder + "/context-switcher.tsx", "Gravar a troca de contexto no cabeçalho", Fill(Switcher)),
            (Folder + "/require-context.tsx", "Gravar a porta das telas que dependem do contexto", Fill(Require)),
            (Folder + "/index.ts", "Gravar o índice do contexto", Index),
            (TestFile, "Gravar o teste do contexto, com acessibilidade", Fill(Test))
        ];
    }

    private static string Literal(string text) => JsonSerializer.Serialize(text, Relaxed);

    private static readonly JsonSerializerOptions Relaxed = new() { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    private const string Store = """
        import { useSyncExternalStore } from 'react'
        import { queryClient } from '@/shared/query/query-client'

        // O identificador que o contrato exige nas leituras e que a API não lista. A pessoa informa, as chamadas o levam (getContextId) e ele vale até a aba fechar.
        export const CONTEXT_PARAMETER = __PARAMETER__
        export const CONTEXT_LABEL = __LABEL__

        const KEY = `contexto.${CONTEXT_PARAMETER}`
        const listeners = new Set<() => void>()

        function notify() {
          listeners.forEach((listener) => listener())
        }

        function subscribe(listener: () => void) {
          listeners.add(listener)
          return () => {
            listeners.delete(listener)
          }
        }

        export function getContextId(): string {
          return sessionStorage.getItem(KEY) ?? ''
        }

        export function setContextId(value: string): void {
          const next = value.trim()
          if (next === getContextId()) return
          if (next) sessionStorage.setItem(KEY, next)
          else sessionStorage.removeItem(KEY)
          // Outro contexto são outros dados: as consultas abertas buscam de novo.
          void queryClient.resetQueries()
          notify()
        }

        /** Ao sair: esquece o identificador sem refazer as consultas. */
        export function forgetContextId(): void {
          sessionStorage.removeItem(KEY)
          notify()
        }

        export const useContextId = () => useSyncExternalStore(subscribe, getContextId)

        """;

    private const string Form = """
        import { zodResolver } from '@hookform/resolvers/zod'
        import { Button, FormProvider, TextFormField } from '@mariliz/ui-kit'
        import { z } from 'zod'
        import { ControlRow } from '@/shared/ui/page'
        import { CONTEXT_LABEL, getContextId, setContextId } from './context-store'

        const schema = z.object({ contexto: z.string().trim().min(1, 'Informe o identificador.') })

        export function ContextForm({ onDone }: { onDone?: () => void }) {
          function submit({ contexto }: z.infer<typeof schema>) {
            setContextId(contexto)
            onDone?.()
          }

          return (
            <FormProvider resolver={zodResolver(schema)} defaultValues={{ contexto: getContextId() }} onSubmit={submit}>
              <ControlRow>
                <TextFormField name="contexto" label={CONTEXT_LABEL} required autoComplete="off" helperText="Identificador usado nas consultas. A API não lista os valores." />
                <Button type="submit" variant="contained">
                  Usar
                </Button>
              </ControlRow>
            </FormProvider>
          )
        }

        """;

    private const string Switcher = """
        import { Button, Modal } from '@mariliz/ui-kit'
        import { useMediaQuery, useTheme } from '@mui/material'
        import { useState } from 'react'
        import { controlHeight } from '@/shared/ui/theme'
        import { ContextForm } from './context-form'
        import { CONTEXT_LABEL, useContextId } from './context-store'

        /** No cabeçalho: mostra o contexto em uso e abre a troca. No celular fica só o começo do identificador, para caber na linha. */
        export function ContextSwitcher() {
          const value = useContextId()
          const theme = useTheme()
          const wide = useMediaQuery(theme.breakpoints.up('sm'))
          const [open, setOpen] = useState(false)
          const short = value.length > 10 ? `${value.slice(0, 6)}…` : value
          const text = !value ? CONTEXT_LABEL : wide ? `${CONTEXT_LABEL}: ${short}` : short

          return (
            <>
              <Button
                variant="outlined"
                sx={{ minHeight: controlHeight, flexShrink: 0 }}
                aria-label={value ? `${CONTEXT_LABEL}: ${value}. Trocar` : `${CONTEXT_LABEL}: informar`}
                onClick={() => setOpen(true)}
              >
                {text}
              </Button>
              <Modal open={open} title={CONTEXT_LABEL} onClose={() => setOpen(false)} closeLabel="Fechar a janela">
                {open && <ContextForm onDone={() => setOpen(false)} />}
              </Modal>
            </>
          )
        }

        """;

    private const string Require = """
        import { Fragment, type ReactNode } from 'react'
        import { PageContainer, PageHeader } from '@/shared/ui/page'
        import { ContextForm } from './context-form'
        import { CONTEXT_LABEL, useContextId } from './context-store'

        /** A tela que depende do contexto só abre com ele; ao trocar, ela nasce de novo (nada do contexto anterior fica na tela). */
        export function RequireContext({ title, children }: { title: string; children: ReactNode }) {
          const value = useContextId()
          if (value) return <Fragment key={value}>{children}</Fragment>

          return (
            <PageContainer>
              <PageHeader title={title} context={`${CONTEXT_LABEL}: informe para ver os dados desta tela.`} />
              <ContextForm />
            </PageContainer>
          )
        }

        """;

    private const string Index = "export * from './context-form'\nexport * from './context-store'\nexport * from './context-switcher'\nexport * from './require-context'\n";

    private const string Test = """
        import { render, screen } from '@testing-library/react'
        import userEvent from '@testing-library/user-event'
        import { afterEach, describe, expect, it } from 'vitest'
        import { CONTEXT_LABEL, forgetContextId, getContextId, setContextId } from './context-store'
        import { ContextSwitcher } from './context-switcher'
        import { RequireContext } from './require-context'
        import { AppProvider } from '@/shared/ui/app-provider'
        import { accessibilityViolations } from '@/test/axe'

        const field = () => screen.getByLabelText(new RegExp(CONTEXT_LABEL), { selector: 'input' })

        describe('contexto obrigatório', () => {
          afterEach(() => forgetContextId())

          it('sem o identificador, a tela o pede e só então aparece', async () => {
            const { container } = render(
              <AppProvider>
                <RequireContext title="Tela">
                  <p>Dados da tela</p>
                </RequireContext>
              </AppProvider>,
            )

            expect(screen.getByRole('heading', { level: 1, name: 'Tela' })).toBeInTheDocument()
            expect(screen.queryByText('Dados da tela')).not.toBeInTheDocument()
            expect(await accessibilityViolations(container)).toEqual([])

            await userEvent.type(field(), '__EXAMPLE__')
            await userEvent.click(screen.getByRole('button', { name: 'Usar' }))

            expect(await screen.findByText('Dados da tela')).toBeInTheDocument()
            expect(getContextId()).toBe('__EXAMPLE__')
          })

          it('o cabeçalho mostra o identificador em uso e deixa trocar', async () => {
            setContextId('primeiro')
            render(
              <AppProvider>
                <ContextSwitcher />
              </AppProvider>,
            )

            await userEvent.click(screen.getByRole('button', { name: `${CONTEXT_LABEL}: primeiro. Trocar` }))
            await screen.findByRole('dialog')
            await userEvent.clear(field())
            await userEvent.type(field(), 'segundo')
            await userEvent.click(screen.getByRole('button', { name: 'Usar' }))

            expect(await screen.findByRole('button', { name: `${CONTEXT_LABEL}: segundo. Trocar` })).toBeInTheDocument()
            expect(getContextId()).toBe('segundo')
          })
        })

        """;
}
