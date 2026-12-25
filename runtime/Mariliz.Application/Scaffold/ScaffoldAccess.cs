using System.Text.Json;

namespace Mariliz.Application.Scaffold;

/// <summary>
/// O que a casca do projeto novo precisa saber além das telas: o nome do produto, se há chave de acesso para pedir e para sair, se o
/// frontend chama uma API que já existe, o identificador que as leituras exigem e os códigos que o contrato devolve.
/// </summary>
internal sealed record ScaffoldShell(string ProductName, bool KeyGate, bool ExistingApi = false, ScaffoldContextParameter? Context = null, IReadOnlyList<string>? Codes = null)
{
    public static ScaffoldShell Plain(string productName) => new(productName, false);
}

// O nome do produto e, quando a API autentica por chave, a tela de acesso: o app só abre as telas com a chave informada, e a casca tem como sair.
// Sem isso o agente escreve a tela por conta própria, e ela nasce sem centralização, sem o nome do produto e sem ação de sair.
internal static class ScaffoldAccess
{
    public const string ProductFile = "src/shared/product.ts";
    public const string AccessFile = "src/features/access/index.tsx";
    public const string AccessTestFile = "src/features/access/index.test.tsx";
    public const string LegacyAccessFile = "src/pages/access/access-page.tsx";
    public const string LegacyAccessTestFile = "src/pages/access/access-page.test.tsx";

    /// <summary>O rótulo do campo da chave: a conferência visual o usa para entrar.</summary>
    public const string KeyLabel = "Chave de acesso";

    public const string SubmitLabel = "Entrar";
    public const string LeaveLabel = "Sair";

    public static string Product(string name) =>
        "// O nome do produto, do jeito que a especificação o escreve: a casca, a tela de acesso e o título da aba usam este.\n" +
        $"export const PRODUCT_NAME = {JsonSerializer.Serialize(WithoutDashes(name), Relaxed)}\n";

    // O teste do esqueleto reprova travessão e meia-risca em src/: o nome que os traz entra com hífen.
    internal static string WithoutDashes(string name) => string.Concat(name.Select(character => character is >= '\u2012' and <= '\u2015' ? '-' : character));

    private static readonly JsonSerializerOptions Relaxed = new() { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    /// <summary>Os arquivos da tela de acesso, na estrutura decidida (feature ou página).</summary>
    public static IReadOnlyList<(string File, string Title, string Content)> Files(bool features) =>
    [
        (features ? AccessFile : LegacyAccessFile, "Gravar a tela de acesso pela chave, centralizada", Page),
        (features ? AccessTestFile : LegacyAccessTestFile, "Gravar o teste da tela de acesso, com acessibilidade", features ? Test : Test.Replace("from './index'", "from './access-page'"))
    ];

    public static string Import(bool features) => features ? "@/features/access" : "@/pages/access/access-page";

    private const string Page = """
        import { zodResolver } from '@hookform/resolvers/zod'
        import { Alert, Button, FormProvider, TextFormField, Typography } from '@mariliz/ui-kit'
        import { Box, Paper, Stack } from '@mui/material'
        import { z } from 'zod'
        import { setApiKey, useApiKeyRejected } from '@/shared/auth'
        import { PRODUCT_NAME } from '@/shared/product'

        const schema = z.object({ chave: z.string().trim().min(1, 'Informe a chave de acesso.') })

        // Aparece em qualquer endereço enquanto não há chave; o endereço fica como está e a pessoa cai nele depois de entrar.
        export function AccessPage() {
          const rejected = useApiKeyRejected()

          return (
            <Box component="main" sx={{ minHeight: '100dvh', display: 'grid', placeItems: 'center', p: 2 }}>
              <Paper variant="outlined" sx={{ width: '100%', maxWidth: 400, p: 3 }}>
                <Stack spacing={3}>
                  <Stack spacing={1}>
                    <Typography variant="h5" component="h1" tabIndex={-1}>
                      {PRODUCT_NAME}
                    </Typography>
                    <Typography variant="body2" sx={{ color: 'text.secondary' }}>
                      Informe a chave de acesso para continuar. Ela fica só na memória: ao recarregar a página, informe de novo.
                    </Typography>
                  </Stack>
                  {rejected && <Alert severity="error">A chave foi recusada. Confira e informe de novo.</Alert>}
                  <FormProvider resolver={zodResolver(schema)} defaultValues={{ chave: '' }} onSubmit={({ chave }: z.infer<typeof schema>) => setApiKey(chave)}>
                    <Stack spacing={2}>
                      <TextFormField name="chave" label="Chave de acesso" type="password" autoComplete="off" required fullWidth />
                      <Button type="submit" variant="contained">
                        Entrar
                      </Button>
                    </Stack>
                  </FormProvider>
                </Stack>
              </Paper>
            </Box>
          )
        }

        """;

    private const string Test = """
        import { render, screen, waitFor } from '@testing-library/react'
        import userEvent from '@testing-library/user-event'
        import { afterEach, describe, expect, it } from 'vitest'
        import { AccessPage } from './index'
        import { clearApiKey, getApiKey } from '@/shared/auth'
        import { PRODUCT_NAME } from '@/shared/product'
        import { AppProvider } from '@/shared/ui/app-provider'
        import { accessibilityViolations } from '@/test/axe'

        function renderPage() {
          return render(
            <AppProvider>
              <AccessPage />
            </AppProvider>,
          )
        }

        describe('AccessPage', () => {
          afterEach(() => clearApiKey())

          it('mostra o nome do produto e não tem violações de acessibilidade', async () => {
            const { container } = renderPage()

            expect(screen.getByRole('heading', { level: 1, name: PRODUCT_NAME })).toBeInTheDocument()
            expect(await accessibilityViolations(container)).toEqual([])
          })

          it('pede a chave quando o envio vem vazio', async () => {
            renderPage()

            await userEvent.click(screen.getByRole('button', { name: 'Entrar' }))

            expect(await screen.findByText('Informe a chave de acesso.')).toBeInTheDocument()
            expect(getApiKey()).toBeNull()
          })

          it('guarda a chave informada', async () => {
            renderPage()

            await userEvent.type(screen.getByLabelText(/chave de acesso/i), 'chave-de-teste')
            await userEvent.click(screen.getByRole('button', { name: 'Entrar' }))

            await waitFor(() => expect(getApiKey()).toBe('chave-de-teste'))
          })
        })

        """;
}
