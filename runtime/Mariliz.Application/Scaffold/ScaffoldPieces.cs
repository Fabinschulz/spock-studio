namespace Mariliz.Application.Scaffold;

// As peças que toda tela de lista repete, prontas no esqueleto com teste: a lista paginada com a página e o filtro na URL, a barra de filtros, a gaveta
// de detalhe, a janela de confirmação e os rótulos dos códigos do contrato. Sem elas cada etapa do agente recria a sua, e o orçamento vai nisso.
internal static class ScaffoldPieces
{
    public const string ListFolder = "src/shared/ui/list";
    public const string ListParamsFile = ListFolder + "/use-list-params.ts";
    public const string ListTableFile = ListFolder + "/list-table.tsx";
    public const string FilterBarFile = ListFolder + "/filter-bar.tsx";
    public const string ListTestFile = ListFolder + "/list-table.test.tsx";
    public const string DetailDrawerFile = "src/shared/ui/detail/detail-drawer.tsx";
    public const string CodeLabelsFile = "src/shared/labels/code-labels.ts";

    public static IReadOnlyList<(string File, string Title, string Content)> Files(IReadOnlyList<string> codes)
    {
        var files = new List<(string File, string Title, string Content)>
        {
            (ListParamsFile, "Gravar a página e os filtros da lista na URL", ListParams),
            (ListTableFile, "Gravar a tabela da lista: paginação, carregamento, erro e vazio", ListTable),
            (FilterBarFile, "Gravar a barra de filtros, na linha ou numa gaveta", FilterBar),
            (ListTestFile, "Gravar o teste da lista paginada com filtro", ListTest),
            (DetailDrawerFile, "Gravar a gaveta de detalhe", DetailDrawer),
            (DetailDrawerFile.Replace(".tsx", ".test.tsx"), "Gravar o teste da gaveta de detalhe", DetailDrawerTest),
            (ScaffoldScreens.ActionBarFile, "Gravar a fileira de botões que empilha em tela estreita", ScaffoldScreens.ActionBar),
            (ScaffoldScreens.ConfirmDialogFile, "Gravar a janela de confirmação", ScaffoldScreens.ConfirmDialog),
            (ScaffoldScreens.ConfirmDialogFile.Replace(".tsx", ".test.tsx"), "Gravar o teste da janela de confirmação", ConfirmDialogTest)
        };
        if (codes.Count == 0) return files;
        files.Add((CodeLabelsFile, "Gravar os rótulos dos códigos do contrato", CodeLabels(codes)));
        files.Add((CodeLabelsFile.Replace(".ts", ".test.ts"), "Gravar o teste dos rótulos dos códigos", CodeLabelsTest));
        return files;
    }

    private static string CodeLabels(IReadOnlyList<string> codes) =>
        "import { NO_DATA } from '@/shared/ui/page'\n\n" +
        "// Os códigos que a API devolve (enums do contrato), cada um com o nome que a pessoa lê. Preencha o rótulo em português de cada um: sem rótulo o código\n" +
        "// aparece cru, e o check:visual reprova. A tela nunca mostra o valor do campo direto: passa por codeLabel, também nas opções de filtro e de formulário.\n" +
        "export const codeLabels: Record<string, string> = {\n" + string.Concat(codes.Select(code => $"  '{code}': '',\n")) + "}\n\n" +
        "export function codeLabel(code: string | null | undefined): string {\n  if (!code) return NO_DATA\n  return codeLabels[code] || code\n}\n";

    private const string CodeLabelsTest = """
        import { describe, expect, it } from 'vitest'
        import { codeLabel, codeLabels } from './code-labels'
        import { NO_DATA } from '@/shared/ui/page'

        describe('codeLabel', () => {
          it('troca o código pelo rótulo e diz quando o dado falta', () => {
            for (const [code, label] of Object.entries(codeLabels)) expect(codeLabel(code)).toBe(label || code)
            expect(codeLabel(undefined)).toBe(NO_DATA)
            expect(codeLabel('')).toBe(NO_DATA)
          })
        })

        """;

    private const string ListParams = """
        import { useCallback } from 'react'
        import { useSearchParams } from 'react-router-dom'

        export const PAGE_SIZE = 10

        /** O que a tabela precisa saber para paginar no servidor. */
        export interface Paging {
          page: number
          pageSize: number
          setPage: (page: number) => void
          setPageSize: (size: number) => void
          correctPage: (last: number) => void
        }

        /**
         * Página, tamanho e filtros de uma lista na URL: recarregar, voltar e compartilhar o endereço mostram o mesmo recorte.
         * `names` são os filtros da tela; o vazio sai do endereço, e trocar um filtro volta à primeira página.
         */
        export function useListParams<F extends string = never>(names: readonly F[] = []) {
          const [params, setParams] = useSearchParams()

          const update = useCallback(
            (values: Record<string, string | number>, replace = false) => {
              setParams(
                (current) => {
                  const next = new URLSearchParams(current)
                  for (const [name, value] of Object.entries(values)) {
                    if (value === '' || (name === 'page' && value === 1) || (name === 'pageSize' && value === PAGE_SIZE)) next.delete(name)
                    else next.set(name, String(value))
                  }
                  return next
                },
                { replace },
              )
            },
            [setParams],
          )
          const setPage = useCallback((page: number) => update({ page }), [update])
          const setPageSize = useCallback((pageSize: number) => update({ pageSize, page: 1 }), [update])
          const correctPage = useCallback((page: number) => update({ page }, true), [update])

          const filters = Object.fromEntries(names.map((name) => [name, params.get(name) ?? ''])) as Record<F, string>

          return {
            page: positive(params.get('page'), 1),
            pageSize: positive(params.get('pageSize'), PAGE_SIZE),
            filters,
            filtered: names.some((name) => filters[name] !== ''),
            setPage,
            setPageSize,
            correctPage,
            setFilters: (values: Partial<Record<F, string>>) => update({ ...(values as Record<string, string>), page: 1 }),
          }
        }

        function positive(value: string | null, fallback: number): number {
          const number = Number(value)
          return Number.isInteger(number) && number > 0 ? number : fallback
        }

        """;

    private const string ListTable = """
        import { DataTable, EmptyState, ErrorState } from '@mariliz/ui-kit'
        import { Stack } from '@mui/material'
        import type { GridColDef, GridValidRowModel } from '@mui/x-data-grid'
        import { useEffect, useState, type ReactNode } from 'react'
        import { useQueryApiError } from '@/shared/hooks/use-query-api-error'
        import { usePhoneColumns } from '@/shared/ui/page/columns'
        import { PAGE_SIZE, type Paging } from './use-list-params'

        /** O resultado do useQuery de uma lista serve como está. */
        export interface ListResult<R> {
          data?: { items: R[]; total?: number }
          error: unknown
          isError: boolean
          isPending: boolean
          isFetching: boolean
          isPlaceholderData?: boolean
          refetch: () => unknown
        }

        interface ListTableProps<R extends GridValidRowModel> {
          label: string
          columns: GridColDef<R>[]
          /** No celular ficam só estas colunas e a de ações. */
          phone: string[]
          list: ListResult<R>
          /** Paginação no servidor, na URL (useListParams). Sem isto a lista veio inteira e é paginada aqui. */
          params?: Paging
          empty?: ReactNode
          getRowId?: (row: R) => string | number
        }

        /** A tabela de uma lista, com os estados de carregamento, erro e vazio. */
        export function ListTable<R extends GridValidRowModel>({ label, columns, phone, list, params, empty = 'Ainda não há registros.', getRowId }: ListTableProps<R>) {
          const problem = useQueryApiError(list.error, 'A lista')
          const visibleColumns = usePhoneColumns(columns, phone)
          const [localPage, setLocalPage] = useState(0)
          const [localSize, setLocalSize] = useState(PAGE_SIZE)
          const items = list.data?.items ?? []
          const total = params ? (list.data?.total ?? items.length) : items.length
          const pageSize = params?.pageSize ?? localSize
          const lastPage = Math.max(1, Math.ceil(total / pageSize))
          // Os dados anteriores ficam na tela enquanto os novos chegam; saindo de um recorte vazio não há o que manter.
          const waiting = list.isPending || (Boolean(list.isPlaceholderData) && items.length === 0)

          // Apagou o último item da página, ou o endereço pede uma que não existe: vai para a última que existe.
          const beyond = params !== undefined && !list.isPlaceholderData && list.data?.items.length === 0 && params.page > lastPage
          const correctPage = params?.correctPage
          useEffect(() => {
            if (beyond) correctPage?.(lastPage)
          }, [beyond, lastPage, correctPage])

          if (list.isError) return <ErrorState onRetry={() => void list.refetch()}>{problem.message}</ErrorState>
          if (!waiting && total === 0) return <EmptyState title="Nada encontrado">{empty}</EmptyState>

          return (
            <Stack>
              <DataTable<R>
                aria-label={label}
                columns={columns}
                columnVisibilityModel={visibleColumns}
                rows={items}
                getRowId={getRowId}
                rowCount={total}
                paginationMode={params ? 'server' : 'client'}
                page={params ? Math.min(params.page, lastPage) - 1 : Math.min(localPage, lastPage - 1)}
                rowsPerPage={pageSize}
                // O kit chama os dois a cada troca: só grava o que mudou.
                setPage={(index) => {
                  if (!params) setLocalPage(index)
                  else if (index + 1 !== params.page) params.setPage(index + 1)
                }}
                setRowsPerPage={(size) => {
                  if (!params) setLocalSize(size)
                  else if (size !== params.pageSize) params.setPageSize(size)
                }}
                loading={list.isFetching}
                skeleton={waiting}
              />
            </Stack>
          )
        }

        """;

    private const string FilterBar = """
        import { Button, Drawer, SearchIcon, SelectField, TextField } from '@mariliz/ui-kit'
        import { Stack } from '@mui/material'
        import { useState, type FormEvent } from 'react'
        import { ControlRow } from '@/shared/ui/page'

        export interface Filter<F extends string> {
          name: F
          label: string
          /** Com opções, o filtro é uma lista de escolha: o "Todos" entra sozinho. */
          options?: { label: string; value: string }[]
        }

        interface FilterBarProps<F extends string> {
          filters: Filter<F>[]
          values: Record<F, string>
          onApply: (values: Record<F, string>) => void
          /** Muitos filtros ficam numa gaveta: o botão abre, aplicar grava e fecha. */
          drawer?: boolean
        }

        export function FilterBar<F extends string>({ filters, values, onApply, drawer = false }: FilterBarProps<F>) {
          const applied = JSON.stringify(filters.map((filter) => values[filter.name]))
          const [state, setState] = useState({ applied, draft: values })
          const [open, setOpen] = useState(false)
          // O endereço mudou por fora (voltar, link): os campos acompanham, sem perder o foco.
          if (state.applied !== applied) setState({ applied, draft: values })

          function submit(event: FormEvent) {
            event.preventDefault()
            setOpen(false)
            onApply(Object.fromEntries(filters.map((filter) => [filter.name, state.draft[filter.name].trim()])) as Record<F, string>)
          }

          const fields = filters.map((filter) => {
            const change = (value: string) => setState((current) => ({ ...current, draft: { ...current.draft, [filter.name]: value } }))
            // O SelectField do kit recebe as opções pela prop options: MenuItem filho é ignorado e a lista abre vazia.
            return filter.options ? (
              <SelectField
                key={filter.name}
                label={filter.label}
                value={state.draft[filter.name]}
                onChange={(event) => change(String(event.target.value))}
                options={[{ label: 'Todos', value: '' }, ...filter.options]}
                fullWidth={false}
              />
            ) : (
              <TextField key={filter.name} label={filter.label} value={state.draft[filter.name]} onChange={(event) => change(event.target.value)} />
            )
          })

          if (!drawer)
            return (
              <form role="search" onSubmit={submit}>
                <ControlRow>
                  {fields}
                  <Button type="submit" variant="outlined" startIcon={<SearchIcon />}>
                    Buscar
                  </Button>
                </ControlRow>
              </form>
            )

          return (
            <ControlRow>
              <Button variant="outlined" startIcon={<SearchIcon />} aria-expanded={open} onClick={() => setOpen(true)}>
                Filtros
              </Button>
              <Drawer anchor="right" open={open} onClose={() => setOpen(false)} title="Filtros" closeLabel="Fechar os filtros">
                <form role="search" onSubmit={submit}>
                  <Stack spacing={2} sx={{ width: { xs: '100%', sm: 320 } }}>
                    {fields}
                    <Button type="submit" variant="contained">
                      Aplicar filtros
                    </Button>
                  </Stack>
                </form>
              </Drawer>
            </ControlRow>
          )
        }

        """;

    private const string ListTest = """
        import { render, screen } from '@testing-library/react'
        import userEvent from '@testing-library/user-event'
        import { MemoryRouter, useLocation } from 'react-router-dom'
        import { describe, expect, it, vi } from 'vitest'
        import { FilterBar } from './filter-bar'
        import { ListTable, type ListResult } from './list-table'
        import { useListParams } from './use-list-params'
        import { AppProvider } from '@/shared/ui/app-provider'
        import { actionsColumn, textColumn } from '@/shared/ui/page/columns'
        import { accessibilityViolations } from '@/test/axe'

        interface Row {
          id: string
          name: string
        }

        const rows = Array.from({ length: 23 }, (_, index) => ({ id: String(index + 1), name: `Item ${index + 1}` }))
        const see = vi.fn()

        function List() {
          const params = useListParams(['search', 'state'])
          const found = rows.filter((row) => row.name.includes(params.filters.search))
          const list: ListResult<Row> = {
            data: { items: found.slice((params.page - 1) * params.pageSize, params.page * params.pageSize), total: found.length },
            error: null,
            isError: false,
            isPending: false,
            isFetching: false,
            refetch: () => undefined,
          }

          return (
            <>
              <FilterBar
                filters={[
                  { name: 'search', label: 'Buscar' },
                  { name: 'state', label: 'Situação', options: [{ label: 'Ativo', value: 'ativo' }] },
                ]}
                values={params.filters}
                onApply={params.setFilters}
              />
              <ListTable<Row>
                label="Itens"
                columns={[textColumn<Row>('name', 'Nome'), actionsColumn<Row>([{ label: 'Ver', icon: () => <svg />, onClick: see }], (row) => row.name)]}
                phone={['name']}
                list={list}
                params={params}
              />
              <output aria-label="endereço">{useLocation().search}</output>
            </>
          )
        }

        function open(entry = '/') {
          return render(
            <AppProvider>
              <MemoryRouter initialEntries={[entry]}>
                <main>
                  <List />
                </main>
              </MemoryRouter>
            </AppProvider>,
          )
        }

        describe('lista paginada', () => {
          it('mostra a página do endereço e corrige a que não existe', async () => {
            open('/?page=9')

            expect(await screen.findByText('Item 21')).toBeInTheDocument()
            expect(screen.getByLabelText('endereço')).toHaveTextContent('?page=3')
          })

          it('grava os filtros no endereço, volta à primeira página e usa as opções da lista de escolha', async () => {
            open('/?page=2')

            await userEvent.type(screen.getByLabelText('Buscar'), 'Item 2')
            await userEvent.click(screen.getByRole('combobox', { name: /Situação/ }))
            await userEvent.click(await screen.findByRole('option', { name: 'Ativo' }))
            await userEvent.click(screen.getByRole('button', { name: 'Buscar' }))

            expect(screen.getByLabelText('endereço')).toHaveTextContent('?search=Item+2&state=ativo')
          })

          it('a ação da linha diz de qual registro é', async () => {
            const { container } = open()

            await userEvent.click(await screen.findByRole('button', { name: 'Ver Item 1' }))

            expect(see).toHaveBeenCalledWith(rows[0])
            expect(await accessibilityViolations(container)).toEqual([])
          })
        })

        """;

    private const string DetailDrawer = """
        import { Drawer, ErrorState, Typography } from '@mariliz/ui-kit'
        import { Box, Skeleton, Stack } from '@mui/material'
        import type { ReactNode } from 'react'
        import { NO_DATA } from '@/shared/ui/page'

        export interface DetailField {
          label: string
          value: ReactNode
        }

        interface DetailDrawerProps {
          title: string
          onClose: () => void
          fields: DetailField[]
          loading?: boolean
          error?: string | null
          onRetry?: () => void
          /** Ações ou seções depois dos campos. */
          children?: ReactNode
        }

        /** O detalhe de um registro numa gaveta: um rótulo por campo, e "Sem dado" no que faltar. */
        export function DetailDrawer({ title, onClose, fields, loading, error, onRetry, children }: DetailDrawerProps) {
          return (
            <Drawer anchor="right" open onClose={onClose} title={title} closeLabel="Fechar o detalhe">
              <Box sx={{ width: { xs: '100%', sm: 360 } }}>
                {loading ? (
                  <Stack spacing={2} role="status" aria-label="Carregando o detalhe">
                    {fields.map((field) => (
                      <Skeleton key={field.label} variant="rounded" height={44} />
                    ))}
                  </Stack>
                ) : error ? (
                  <ErrorState onRetry={onRetry}>{error}</ErrorState>
                ) : (
                  <Stack spacing={2}>
                    <Box component="dl" sx={{ m: 0, display: 'flex', flexDirection: 'column', gap: 2 }}>
                      {fields.map((field) => (
                        <div key={field.label}>
                          <Typography variant="body2" component="dt" sx={{ color: 'text.secondary' }}>
                            {field.label}
                          </Typography>
                          <Typography component="dd" sx={{ m: 0, overflowWrap: 'anywhere' }}>
                            {field.value === null || field.value === undefined || field.value === '' ? NO_DATA : field.value}
                          </Typography>
                        </div>
                      ))}
                    </Box>
                    {children}
                  </Stack>
                )}
              </Box>
            </Drawer>
          )
        }

        """;

    private const string DetailDrawerTest = """
        import { render, screen } from '@testing-library/react'
        import { describe, expect, it, vi } from 'vitest'
        import { DetailDrawer } from './detail-drawer'
        import { AppProvider } from '@/shared/ui/app-provider'
        import { NO_DATA } from '@/shared/ui/page'
        import { accessibilityViolations } from '@/test/axe'

        describe('DetailDrawer', () => {
          it('mostra cada campo com o rótulo e diz quando falta o dado', async () => {
            render(
              <AppProvider>
                <DetailDrawer title="Detalhe" onClose={vi.fn()} fields={[{ label: 'Nome', value: 'Item 1' }, { label: 'Observação', value: null }]} />
              </AppProvider>,
            )

            expect(await screen.findByRole('dialog')).toBeInTheDocument()
            expect(screen.getByText('Item 1')).toBeInTheDocument()
            expect(screen.getByText(NO_DATA)).toBeInTheDocument()
            expect(await accessibilityViolations(document.body)).toEqual([])
          })
        })

        """;

    private const string ConfirmDialogTest = """
        import { render, screen } from '@testing-library/react'
        import userEvent from '@testing-library/user-event'
        import { describe, expect, it, vi } from 'vitest'
        import { ConfirmDialog } from './confirm-dialog'
        import { AppProvider } from '@/shared/ui/app-provider'

        describe('ConfirmDialog', () => {
          it('só roda a ação depois da confirmação e mostra o erro', async () => {
            const confirm = vi.fn()
            render(
              <AppProvider>
                <ConfirmDialog title="Apagar?" description="Não dá para desfazer." confirmLabel="Apagar" error="Não foi possível apagar." onConfirm={confirm} onClose={vi.fn()} />
              </AppProvider>,
            )

            expect(screen.getByRole('alert')).toHaveTextContent('Não foi possível apagar.')
            expect(confirm).not.toHaveBeenCalled()
            await userEvent.click(screen.getByRole('button', { name: 'Apagar' }))

            expect(confirm).toHaveBeenCalledOnce()
          })
        })

        """;
}
