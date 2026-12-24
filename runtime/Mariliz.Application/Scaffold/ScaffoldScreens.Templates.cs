namespace Mariliz.Application.Scaffold;

// Os modelos das telas de exemplo. Ver ScaffoldTemplate para os trechos opcionais.
internal static partial class ScaffoldScreens
{
    private const string ResponseSchema = """
        import { z } from 'zod'

        // Exemplo da camada de service de __label__ (um arquivo por responsabilidade). Troque os campos e o caminho pelos do contrato da API e copie o formato nos outros domínios.
        export const __camel__ItemSchema = z.object({ id: z.string(), name: z.string() })

        //#if paginated
        export const __camel__ListResponseSchema = z.object({ items: z.array(__camel__ItemSchema), total: z.number().int().min(0) })
        //#else
        export const __camel__ListResponseSchema = z.object({ items: z.array(__camel__ItemSchema) })
        //#end

        export type __Pascal__Item = z.infer<typeof __camel__ItemSchema>
        export type __Pascal__ListResponse = z.infer<typeof __camel__ListResponseSchema>
        """;

    private const string RequestSchema = """
        import { z } from 'zod'

        //#if url
        export const __camel__ListRequestSchema = z.object({
        //#if paginated
          page: z.number().int().min(1).default(1),
          pageSize: z.number().int().min(1).default(10),
        //#end
        //#if filter
          search: z.string().trim().optional(),
        //#end
        })

        export type __Pascal__ListRequest = z.input<typeof __camel__ListRequestSchema>
        //#end
        //#if create
        export const __camel__SaveRequestSchema = z.object({
          name: z.string().trim().min(1, 'Informe o nome').max(120, 'Use até 120 caracteres'),
        })

        export type __Pascal__SaveRequest = z.infer<typeof __camel__SaveRequestSchema>
        //#end
        //#if !url
        //#if !create
        export const __camel__IdSchema = z.string().min(1)
        //#end
        //#end
        """;

    private const string Api = """
        import { http } from '@/shared/api'
        //#if url|create
        import {
        //#if url
          __camel__ListRequestSchema,
          type __Pascal__ListRequest,
        //#end
        //#if create
          __camel__SaveRequestSchema,
          type __Pascal__SaveRequest,
        //#end
        } from './__slug__-request-schema'
        //#end
        //#if detail
        import { __camel__ItemSchema, __camel__ListResponseSchema } from './__slug__-response-schema'
        //#else
        import { __camel__ListResponseSchema } from './__slug__-response-schema'
        //#end

        // A chamada valida o pedido e a resposta com os schemas e não tem efeito de interface: toast, navegação e mensagens ficam na tela.
        //#if url
        export async function list__Pascal__(params: __Pascal__ListRequest = {}) {
          const query = __camel__ListRequestSchema.parse(params)
          const { data } = await http.get<unknown>('/api/__slug__', { params: query })
          return __camel__ListResponseSchema.parse(data)
        }
        //#else
        export async function list__Pascal__() {
          const { data } = await http.get<unknown>('/api/__slug__')
          return __camel__ListResponseSchema.parse(data)
        }
        //#end
        //#if detail

        export async function get__Pascal__(id: string) {
          const { data } = await http.get<unknown>(`/api/__slug__/${encodeURIComponent(id)}`)
          return __camel__ItemSchema.parse(data)
        }
        //#end
        //#if create

        export async function create__Pascal__(body: __Pascal__SaveRequest) {
          await http.post('/api/__slug__', __camel__SaveRequestSchema.parse(body))
        }
        //#end
        //#if delete

        export async function remove__Pascal__(id: string) {
          await http.delete(`/api/__slug__/${encodeURIComponent(id)}`)
        }
        //#end
        """;

    private const string Keys = """
        //#if url
        import type { __Pascal__ListRequest } from './__slug__-request-schema'

        //#end
        export const __camel__Keys = {
          all: ['__slug__'] as const,
        //#if url
          list: (params: __Pascal__ListRequest) => [...__camel__Keys.all, 'list', params] as const,
        //#else
          list: () => [...__camel__Keys.all, 'list'] as const,
        //#end
        //#if detail
          detail: (id: string) => [...__camel__Keys.all, 'detail', id] as const,
        //#end
        }
        """;

    private const string Queries = """
        import {
        //#if url
          keepPreviousData,
        //#end
        //#if create|delete
          useMutation,
          useQueryClient,
        //#end
          useQuery,
        } from '@tanstack/react-query'
        import {
          list__Pascal__,
        //#if detail
          get__Pascal__,
        //#end
        //#if create
          create__Pascal__,
        //#end
        //#if delete
          remove__Pascal__,
        //#end
        } from './__slug__-api'
        import { __camel__Keys } from './__slug__-keys'
        //#if url
        import type { __Pascal__ListRequest } from './__slug__-request-schema'
        //#end

        // Os hooks do TanStack Query são puros: uma mutation só chama a API e invalida as chaves. O efeito de interface (toast, navegação) fica no container da tela.
        //#if url
        export function use__Pascal__List(params: __Pascal__ListRequest = {}) {
          // Ao trocar de página ou de filtro, a lista anterior fica na tela até a nova chegar.
          return useQuery({ queryKey: __camel__Keys.list(params), queryFn: () => list__Pascal__(params), placeholderData: keepPreviousData })
        }
        //#else
        export function use__Pascal__List() {
          return useQuery({ queryKey: __camel__Keys.list(), queryFn: () => list__Pascal__() })
        }
        //#end
        //#if detail

        export function use__Pascal__Detail(id: string) {
          return useQuery({ queryKey: __camel__Keys.detail(id), queryFn: () => get__Pascal__(id) })
        }
        //#end
        //#if create

        export function useCreate__Pascal__() {
          const client = useQueryClient()
          return useMutation({ mutationFn: create__Pascal__, onSuccess: () => client.invalidateQueries({ queryKey: __camel__Keys.all }) })
        }
        //#end
        //#if delete

        export function useRemove__Pascal__() {
          const client = useQueryClient()
          return useMutation({ mutationFn: remove__Pascal__, onSuccess: () => client.invalidateQueries({ queryKey: __camel__Keys.all }) })
        }
        //#end
        """;

    private const string Screen = """
        import {
        //#if createModal|createDrawer|createPage
          AddIcon,
          Button,
        //#elif filter|cardActions
          Button,
        //#end
        //#if table
          DataTable,
        //#end
        //#if delete
          DeleteIcon,
        //#end
          EmptyState,
          ErrorState,
        //#if detail
          EyeIcon,
        //#end
        //#if cards
          LoadingState,
        //#end
        //#if filter
          SearchIcon,
          TextField,
        //#end
        //#if filterDrawer
          Drawer,
        //#end
        //#if table
        //#if rowActions
          Tooltip,
        //#end
        //#end
        //#if cards
          Typography,
        //#end
        } from '@mariliz/ui-kit'
        //#if table
        //#if rowActions
        import { IconButton, Stack } from '@mui/material'
        //#else
        import { Stack } from '@mui/material'
        //#end
        //#elif paginated
        import { Box, Card, CardContent, Pagination, Stack } from '@mui/material'
        //#else
        import { Box, Card, CardContent, Stack } from '@mui/material'
        //#end
        //#if table
        import type { GridColDef } from '@mui/x-data-grid'
        //#end
        //#if react
        import {
        //#if overlay
          lazy,
          Suspense,
        //#end
        //#if paginated
          useEffect,
        //#end
        //#if filter
          useState,
          type FormEvent,
        //#elif overlay|createCard|localPage
          useState,
        //#end
        } from 'react'
        //#end
        //#if url
        import { useSearchParams } from 'react-router-dom'
        //#end
        import { use__Pascal__List, type __Pascal__Item } from '__service__'
        //#if createCard
        import { __Pascal__Form } from './__slug__-form'
        //#end
        import { useQueryApiError } from '@/shared/hooks/use-query-api-error'
        //#if filter
        //#if createCard
        import { ControlRow, PageContainer, PageHeader, Section } from '@/shared/ui/page'
        //#else
        import { ControlRow, PageContainer, PageHeader } from '@/shared/ui/page'
        //#end
        //#elif createCard
        import { PageContainer, PageHeader, Section } from '@/shared/ui/page'
        //#else
        import { PageContainer, PageHeader } from '@/shared/ui/page'
        //#end
        //#if table
        import { textColumn, usePhoneColumns } from '@/shared/ui/page/columns'
        //#end
        //#if overlay

        // Janela e gaveta só são baixadas quando a pessoa abre.
        //#end
        //#if createModal
        const __Pascal__CreateModal = lazy(() => import('./__slug__-create-modal').then((module) => ({ default: module.__Pascal__CreateModal })))
        //#end
        //#if createDrawer
        const __Pascal__CreateDrawer = lazy(() => import('./__slug__-create-drawer').then((module) => ({ default: module.__Pascal__CreateDrawer })))
        //#end
        //#if delete
        const __Pascal__DeleteDialog = lazy(() => import('./__slug__-delete-dialog').then((module) => ({ default: module.__Pascal__DeleteDialog })))
        //#end
        //#if detail
        const __Pascal__DetailDrawer = lazy(() => import('./__slug__-detail-drawer').then((module) => ({ default: module.__Pascal__DetailDrawer })))
        //#end
        //#if paginated

        const PAGE_SIZE = 10
        //#end
        //#if overlay

        type Open =
        //#if createModal|createDrawer
          | { kind: 'create' }
        //#end
        //#if detail
          | { kind: 'detail'; item: __Pascal__Item }
        //#end
        //#if delete
          | { kind: 'delete'; item: __Pascal__Item }
        //#end
          | null
        //#end

        //#if paginated
        // Lista paginada no servidor, com a página (e o filtro) na URL: recarregar, voltar e compartilhar o endereço mostram o mesmo recorte.
        //#elif filter
        // O filtro fica na URL: recarregar, voltar e compartilhar o endereço mostram o mesmo recorte.
        //#end
        export function __Pascal__Page() {
        //#if url
          const [params, setParams] = useSearchParams()
        //#end
        //#if paginated
          const page = positive(params.get('page'), 1)
          const pageSize = positive(params.get('pageSize'), PAGE_SIZE)
        //#elif localPage
          const [page, setPage] = useState(0)
          const [pageSize, setPageSize] = useState(10)
        //#end
        //#if filter
          const search = params.get('search') ?? ''
        //#end
        //#if paginated
        //#if filter
          const list = use__Pascal__List({ page, pageSize, search: search || undefined })
        //#else
          const list = use__Pascal__List({ page, pageSize })
        //#end
        //#elif filter
          const list = use__Pascal__List({ search: search || undefined })
        //#else
          const list = use__Pascal__List()
        //#end
          const problem = useQueryApiError(list.error, 'A lista')
        //#if overlay
          const [open, setOpen] = useState<Open>(null)
        //#end
        //#if createCard
          const [saved, setSaved] = useState(0)
        //#end
          const items = list.data?.items ?? []
        //#if paginated
          const total = list.data?.total ?? 0
          const lastPage = Math.max(1, Math.ceil(total / pageSize))
        //#else
          const total = items.length
        //#end
        //#if url
          // Os dados anteriores ficam na tela enquanto os novos chegam; saindo de um recorte vazio não há o que manter, e o que aparece é o carregamento.
          const waiting = list.isPending || (list.isPlaceholderData && list.data.items.length === 0)
        //#else
          const waiting = list.isPending
        //#end
        //#if url

          function change(values: Record<string, string | number>) {
            setParams((current) => {
              const next = new URLSearchParams(current)
              for (const [name, value] of Object.entries(values)) {
        //#if paginated
                if (value === '' || (name === 'page' && value === 1) || (name === 'pageSize' && value === PAGE_SIZE)) next.delete(name)
        //#else
                if (value === '') next.delete(name)
        //#end
                else next.set(name, String(value))
              }
              return next
            })
          }
        //#end
        //#if paginated

          // Apagou o último item da página, ou o endereço pede uma página que não existe: vai para a última que existe.
          const beyond = !list.isPlaceholderData && list.data?.items.length === 0 && page > lastPage
          useEffect(() => {
            if (!beyond) return
            setParams(
              (current) => {
                const next = new URLSearchParams(current)
                next.set('page', String(lastPage))
                return next
              },
              { replace: true },
            )
          }, [beyond, lastPage, setParams])
        //#end
        //#if table

          const columns: GridColDef<__Pascal__Item>[] = [
            textColumn<__Pascal__Item>('name', 'Nome'),
        //#if rowActions
            {
              field: 'actions',
              headerName: 'Ações',
              width: 112,
              sortable: false,
              align: 'right',
              headerAlign: 'right',
              renderCell: ({ row }) => (
                <>
        //#if detail
                  <Tooltip title="Ver detalhe">
                    <IconButton aria-label={`Ver ${row.name}`} onClick={() => setOpen({ kind: 'detail', item: row })}>
                      <EyeIcon />
                    </IconButton>
                  </Tooltip>
        //#end
        //#if delete
                  <Tooltip title="Apagar">
                    <IconButton aria-label={`Apagar ${row.name}`} onClick={() => setOpen({ kind: 'delete', item: row })}>
                      <DeleteIcon />
                    </IconButton>
                  </Tooltip>
        //#end
                </>
              ),
            },
        //#end
          ]
          // No celular ficam a coluna que identifica o registro e as ações; coluna nova entra aqui só se couber.
          const visibleColumns = usePhoneColumns(columns, ['name'])
        //#end

          return (
            <PageContainer>
        //#if createModal|createDrawer
              <PageHeader
                title={__title__}
                actions={
                  <Button variant="contained" startIcon={<AddIcon />} onClick={() => setOpen({ kind: 'create' })}>
                    Criar
                  </Button>
                }
              />
        //#elif createPage
              <PageHeader
                title={__title__}
                actions={
                  <Button variant="contained" startIcon={<AddIcon />} href={__newRoute__}>
                    Criar
                  </Button>
                }
              />
        //#else
              <PageHeader title={__title__} />
        //#end
        //#if createCard
              <Section title="Criar">
                <__Pascal__Form key={saved} onSaved={() => setSaved((current) => current + 1)} />
              </Section>
        //#end
        //#if filterInline
              <SearchForm key={search} initial={search} onSearch={(text) => change({ search: text__resetPage__ })} />
        //#elif filterDrawer
              <Filters key={search} initial={search} onSearch={(text) => change({ search: text__resetPage__ })} />
        //#end
              {list.isError ? (
                <ErrorState onRetry={() => void list.refetch()}>{problem.message}</ErrorState>
              ) : !waiting && total === 0 ? (
                <EmptyState title="Nada encontrado">
        //#if filter
                  {search ? 'Nenhum resultado para essa busca. Troque o texto ou limpe o filtro.' : 'Ainda não há registros.'}
        //#else
                  Ainda não há registros.
        //#end
                </EmptyState>
        //#if table
              ) : (
                <Stack>
                  <DataTable<__Pascal__Item>
                    aria-label={__title__}
                    columns={columns}
                    columnVisibilityModel={visibleColumns}
                    rows={items}
                    rowCount={total}
        //#if paginated
                    paginationMode="server"
                    page={Math.min(page, lastPage) - 1}
                    rowsPerPage={pageSize}
                    // O kit chama os dois a cada troca: só grava o que mudou, e mudar o tamanho volta à primeira página.
                    setPage={(index) => {
                      if (index + 1 !== page) change({ page: index + 1 })
                    }}
                    setRowsPerPage={(size) => {
                      if (size !== pageSize) change({ pageSize: size, page: 1 })
                    }}
                    loading={list.isFetching}
        //#else
                    page={page}
                    rowsPerPage={pageSize}
                    setPage={setPage}
                    setRowsPerPage={setPageSize}
        //#end
                    skeleton={waiting}
                  />
                </Stack>
              )}
        //#else
              ) : waiting ? (
                <LoadingState>Carregando a lista</LoadingState>
              ) : (
                <Stack spacing={2}>
                  <Box sx={{ display: 'grid', gap: 2, gridTemplateColumns: { xs: '1fr', sm: 'repeat(2, 1fr)', md: 'repeat(3, 1fr)' } }}>
                    {items.map((item) => (
                      <Card key={item.id} variant="outlined">
                        <CardContent>
                          <Typography sx={{ overflowWrap: 'anywhere' }}>{item.name}</Typography>
        //#if detail
                          <Button variant="text" startIcon={<EyeIcon />} aria-label={`Ver ${item.name}`} onClick={() => setOpen({ kind: 'detail', item })}>
                            Ver
                          </Button>
        //#end
        //#if delete
                          <Button variant="text" startIcon={<DeleteIcon />} aria-label={`Apagar ${item.name}`} onClick={() => setOpen({ kind: 'delete', item })}>
                            Apagar
                          </Button>
        //#end
                        </CardContent>
                      </Card>
                    ))}
                  </Box>
        //#if paginated
                  <Pagination
                    count={lastPage}
                    page={Math.min(page, lastPage)}
                    onChange={(_, next) => change({ page: next })}
                    getItemAriaLabel={(type, number, selected) =>
                      type === 'page' ? `${selected ? '' : 'Ir para a '}página ${number}` : type === 'next' ? 'Próxima página' : 'Página anterior'
                    }
                  />
        //#end
                </Stack>
              )}
        //#end
        //#if overlay
              <Suspense fallback={null}>
        //#if createModal
                {open?.kind === 'create' && <__Pascal__CreateModal onClose={() => setOpen(null)} />}
        //#end
        //#if createDrawer
                {open?.kind === 'create' && <__Pascal__CreateDrawer onClose={() => setOpen(null)} />}
        //#end
        //#if detail
                {open?.kind === 'detail' && <__Pascal__DetailDrawer id={open.item.id} onClose={() => setOpen(null)} />}
        //#end
        //#if delete
                {open?.kind === 'delete' && <__Pascal__DeleteDialog item={open.item} onClose={() => setOpen(null)} />}
        //#end
              </Suspense>
        //#end
            </PageContainer>
          )
        }
        //#if filterInline

        function SearchForm({ initial, onSearch }: { initial: string; onSearch: (text: string) => void }) {
          const [text, setText] = useState(initial)

          function submit(event: FormEvent) {
            event.preventDefault()
            onSearch(text.trim())
          }

          return (
            <form role="search" onSubmit={submit}>
              <ControlRow>
                <TextField label="Buscar" value={text} onChange={(event) => setText(event.target.value)} />
                <Button type="submit" variant="outlined" startIcon={<SearchIcon />}>
                  Buscar
                </Button>
              </ControlRow>
            </form>
          )
        }
        //#elif filterDrawer

        // Muitos filtros ficam numa gaveta: o botão abre, aplicar grava na URL e fecha.
        function Filters({ initial, onSearch }: { initial: string; onSearch: (text: string) => void }) {
          const [text, setText] = useState(initial)
          const [open, setOpen] = useState(false)

          function submit(event: FormEvent) {
            event.preventDefault()
            setOpen(false)
            onSearch(text.trim())
          }

          return (
            <ControlRow>
              <Button variant="outlined" startIcon={<SearchIcon />} aria-expanded={open} onClick={() => setOpen(true)}>
                Filtros
              </Button>
              <Drawer anchor="right" open={open} onClose={() => setOpen(false)} title="Filtros" closeLabel="Fechar os filtros">
                <form role="search" onSubmit={submit}>
                  <Stack spacing={2} sx={{ width: { xs: '100%', sm: 320 } }}>
                    <TextField label="Buscar" value={text} onChange={(event) => setText(event.target.value)} />
                    <Button type="submit" variant="contained">
                      Aplicar filtros
                    </Button>
                  </Stack>
                </form>
              </Drawer>
            </ControlRow>
          )
        }
        //#end
        //#if paginated

        function positive(value: string | null, fallback: number): number {
          const number = Number(value)
          return Number.isInteger(number) && number > 0 ? number : fallback
        }
        //#end
        """;

    private const string ScreenTest = """
        import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
        import { render, screen, within } from '@testing-library/react'
        //#if create|delete|detail|filter
        import userEvent from '@testing-library/user-event'
        //#end
        //#if create
        import { AxiosError, AxiosHeaders, type AxiosResponse, type InternalAxiosRequestConfig } from 'axios'
        //#elif delete
        import type { AxiosResponse } from 'axios'
        //#end
        import type { ReactNode } from 'react'
        //#if url
        import { MemoryRouter, useLocation } from 'react-router-dom'
        //#else
        import { MemoryRouter } from 'react-router-dom'
        //#end
        import { afterEach, describe, expect, it, vi } from 'vitest'
        import { __Pascal__Page } from '.'
        //#if createPage
        import { __Pascal__NewPage } from './new'
        //#end
        import { http } from '@/shared/api'
        import { AppProvider } from '@/shared/ui/app-provider'
        import { accessibilityViolations } from '@/test/axe'

        const item = (number: number) => ({ id: String(number), name: `Item ${number}` })
        //#if createModal|createDrawer|detail|delete

        // Janela e gaveta chegam sob demanda: a primeira vez pode passar de um segundo numa máquina ocupada.
        const slow = { timeout: 5000 }
        //#end

        //#if paginated
        // A API de mentira: 23 registros, dez por página.
        function api() {
          return vi.spyOn(http, 'get').mockImplementation((async (url: string, config?: { params?: { page: number; search?: string } }) => {
            if (url !== '/api/__slug__') return { data: item(Number(url.split('/').pop())) }
            const { page = 1, search } = config?.params ?? {}
            const all = Array.from({ length: 23 }, (_, index) => item(index + 1)).filter((row) => !search || row.name.includes(search))
            return { data: { items: all.slice((page - 1) * 10, page * 10), total: all.length } }
          }) as typeof http.get)
        }
        //#else
        // A API de mentira: três registros.
        function api() {
          return vi.spyOn(http, 'get').mockImplementation((async (url: string) =>
            url === '/api/__slug__' ? { data: { items: [1, 2, 3].map(item) } } : { data: item(Number(url.split('/').pop())) }) as typeof http.get)
        }
        //#end
        //#if url

        function Address() {
          return <output aria-label="endereço">{useLocation().search}</output>
        }
        //#end

        //#if url
        function open(entry = '/', page: ReactNode = <__Pascal__Page />) {
        //#else
        function open(page: ReactNode = <__Pascal__Page />) {
        //#end
          const client = new QueryClient({ defaultOptions: { queries: { retry: false } } })
          return render(
            <AppProvider>
              <QueryClientProvider client={client}>
        //#if url
                <MemoryRouter initialEntries={[entry]}>
                  <main>{page}</main>
                  <Address />
                </MemoryRouter>
        //#else
                <MemoryRouter>
                  <main>{page}</main>
                </MemoryRouter>
        //#end
              </QueryClientProvider>
            </AppProvider>,
          )
        }
        //#if create

        // Onde o formulário aparece.
        async function openForm() {
        //#if createModal|createDrawer
          open()
          await userEvent.click(await screen.findByRole('button', { name: 'Criar' }))
          return within(await screen.findByRole('dialog', {}, slow))
        //#elif createPage
        //#if url
          open('/', <__Pascal__NewPage />)
        //#else
          open(<__Pascal__NewPage />)
        //#end
          return within(document.body)
        //#else
          open()
          return within(document.body)
        //#end
        }
        //#end

        afterEach(() => vi.restoreAllMocks())

        describe('__Pascal__Page', () => {
        //#if paginated
          it('lê a página do endereço', async () => {
            const get = api()
            open('/?page=2')

            expect(await screen.findByText('Item 11')).toBeInTheDocument()
            expect(get).toHaveBeenCalledWith('/api/__slug__', { params: { page: 2, pageSize: 10 } })
          })

          it('volta à última página quando o endereço pede uma que não existe', async () => {
            api()
            open('/?page=9')

            expect(await screen.findByText('Item 21')).toBeInTheDocument()
            expect(screen.getByLabelText('endereço')).toHaveTextContent('?page=3')
          })
        //#else
          it('mostra os registros que a API devolve', async () => {
            api()
            open()

            expect(await screen.findByText('Item 3')).toBeInTheDocument()
          })
        //#end
        //#if filterInline

          it('grava a busca no endereço__firstPage__', async () => {
            api()
            open(__startUrl__)

            await userEvent.type(await screen.findByLabelText('Buscar'), 'Item 2')
            await userEvent.click(screen.getByRole('button', { name: 'Buscar' }))

            expect(screen.getByLabelText('endereço')).toHaveTextContent('?search=Item+2')
          })
        //#elif filterDrawer

          it('grava o filtro da gaveta no endereço__firstPage__', async () => {
            api()
            open(__startUrl__)

            await userEvent.click(await screen.findByRole('button', { name: 'Filtros' }))
            const drawer = within(await screen.findByRole('dialog', {}, slow))
            await userEvent.type(drawer.getByLabelText('Buscar'), 'Item 2')
            await userEvent.click(drawer.getByRole('button', { name: 'Aplicar filtros' }))

            expect(screen.getByLabelText('endereço')).toHaveTextContent('?search=Item+2')
          })
        //#end
        //#if detail

          it('abre o detalhe numa gaveta', async () => {
            api()
            open()

            await userEvent.click(await screen.findByRole('button', { name: 'Ver Item 1' }))

            expect(await within(await screen.findByRole('dialog', {}, slow)).findByText('Item 1')).toBeInTheDocument()
          })
        //#end
        //#if createPage

          it('leva à página de criação', async () => {
            api()
            open()

            expect(await screen.findByRole('link', { name: 'Criar' })).toHaveAttribute('href', __newRoute__)
          })
        //#end
        //#if create

          it('não envia o formulário inválido e mostra no campo o erro que o servidor devolve', async () => {
            api()
            const config = { headers: new AxiosHeaders() } as InternalAxiosRequestConfig
            const refused = new AxiosError('recusado', '422', config, null, {
              status: 422,
              data: { message: 'Confira os dados', errors: { Name: ['Já existe um com esse nome'] } },
            } as AxiosResponse)
            const post = vi.spyOn(http, 'post').mockRejectedValue(refused)
            const form = await openForm()

            await userEvent.click(form.getByRole('button', { name: 'Salvar' }))
            expect(await form.findByText('Informe o nome')).toBeInTheDocument()
            expect(post).not.toHaveBeenCalled()

            await userEvent.type(form.getByLabelText(/Nome/, { selector: 'input' }), 'Repetido')
            await userEvent.click(form.getByRole('button', { name: 'Salvar' }))

            expect(await form.findByText('Já existe um com esse nome')).toBeInTheDocument()
            expect(form.getByRole('alert')).toHaveTextContent('Confira os dados')
          })
        //#end
        //#if delete

          it('só apaga depois da confirmação', async () => {
            api()
            const remove = vi.spyOn(http, 'delete').mockResolvedValue({} as AxiosResponse)
            open()

            await userEvent.click(await screen.findByRole('button', { name: 'Apagar Item 1' }))
            const dialog = within(await screen.findByRole('dialog', {}, slow))
            expect(remove).not.toHaveBeenCalled()
            await userEvent.click(dialog.getByRole('button', { name: 'Apagar' }))

            expect(remove).toHaveBeenCalledWith('/api/__slug__/1')
          })
        //#end

          it('não tem violações de acessibilidade', async () => {
            api()
            const { container } = open()
            await screen.findByText('Item 1')

            expect(await accessibilityViolations(container)).toEqual([])
          })
        })
        """;

    private const string Form = """
        import { Button, FormProvider, InlineNotice, SaveIcon, TextFormField, useFormContext } from '@mariliz/ui-kit'
        import { zodResolver } from '@hookform/resolvers/zod'
        import { Stack } from '@mui/material'
        import { useState } from 'react'
        import { __camel__SaveRequestSchema, useCreate__Pascal__, type __Pascal__SaveRequest } from '__service__'
        import { ActionBar } from '@/shared/ui/confirm/action-bar'
        import { fieldErrors } from '@/shared/utils/field-errors'
        import { parseApiError } from '@/shared/utils/parse-api-error'

        interface Problem {
          message: string
          fields: Record<string, string>
        }

        // Formulário com esquema zod (o mesmo do pedido ao servidor); o erro que o servidor devolve por campo aparece no próprio campo.
        export function __Pascal__Form({ onSaved, onCancel }: { onSaved: () => void; onCancel?: () => void }) {
          const create = useCreate__Pascal__()
          const [problem, setProblem] = useState<Problem | null>(null)

          async function submit(values: __Pascal__SaveRequest) {
            setProblem(null)
            try {
              await create.mutateAsync(values)
              onSaved()
            } catch (error) {
              setProblem({ message: parseApiError(error).message, fields: fieldErrors(error) })
            }
          }

          return (
            <FormProvider<__Pascal__SaveRequest> resolver={zodResolver(__camel__SaveRequestSchema)} defaultValues={{ name: '' }} onSubmit={submit}>
              <Stack spacing={2} sx={{ maxWidth: 480 }}>
                {problem && (
                  <InlineNotice tone="danger" role="alert">
                    {problem.message}
                  </InlineNotice>
                )}
                <TextFormField name="name" label="Nome" required fullWidth error={Boolean(problem?.fields.name)} helperText={problem?.fields.name} />
                <Actions onCancel={onCancel} />
              </Stack>
            </FormProvider>
          )
        }

        function Actions({ onCancel }: { onCancel?: () => void }) {
          const { submitting } = useFormContext()
          return (
            <ActionBar>
              {onCancel && (
                <Button variant="outlined" onClick={onCancel}>
                  Cancelar
                </Button>
              )}
              <Button type="submit" variant="contained" startIcon={<SaveIcon />} disabled={submitting} aria-busy={submitting}>
                Salvar
              </Button>
            </ActionBar>
          )
        }
        """;

    private const string CreateModal = """
        import { Modal } from '@mariliz/ui-kit'
        import { __Pascal__Form } from './__slug__-form'

        export function __Pascal__CreateModal({ onClose }: { onClose: () => void }) {
          return (
            <Modal open title={__createTitle__} onClose={onClose} closeLabel="Fechar a janela">
              <__Pascal__Form onSaved={onClose} onCancel={onClose} />
            </Modal>
          )
        }
        """;

    private const string CreateDrawer = """
        import { Drawer } from '@mariliz/ui-kit'
        import { Box } from '@mui/material'
        import { __Pascal__Form } from './__slug__-form'

        export function __Pascal__CreateDrawer({ onClose }: { onClose: () => void }) {
          return (
            <Drawer anchor="right" open onClose={onClose} title={__createTitle__} closeLabel="Fechar a gaveta">
              <Box sx={{ width: { xs: '100%', sm: 360 } }}>
                <__Pascal__Form onSaved={onClose} onCancel={onClose} />
              </Box>
            </Drawer>
          )
        }
        """;

    private const string CreatePage = """
        import { useNavigate } from 'react-router-dom'
        import { __Pascal__Form } from '../__slug__-form'
        import { PageContainer, PageHeader, Section } from '@/shared/ui/page'

        export function __Pascal__NewPage() {
          const navigate = useNavigate()
          const back = () => void navigate(__route__)

          return (
            <PageContainer>
              <PageHeader title={__createTitle__} />
              <Section title="Dados">
                <__Pascal__Form onSaved={back} onCancel={back} />
              </Section>
            </PageContainer>
          )
        }
        """;

    private const string DeleteDialog = """
        import { DeleteIcon } from '@mariliz/ui-kit'
        import { useRemove__Pascal__, type __Pascal__Item } from '__service__'
        import { ConfirmDialog } from '@/shared/ui/confirm/confirm-dialog'
        import { parseApiError } from '@/shared/utils/parse-api-error'

        export function __Pascal__DeleteDialog({ item, onClose }: { item: __Pascal__Item; onClose: () => void }) {
          const remove = useRemove__Pascal__()

          return (
            <ConfirmDialog
              title="Apagar?"
              description={`${item.name} será apagado. Não dá para desfazer.`}
              confirmLabel="Apagar"
              icon={<DeleteIcon />}
              busy={remove.isPending}
              error={remove.error ? parseApiError(remove.error).message : null}
              onConfirm={() => remove.mutate(item.id, { onSuccess: onClose })}
              onClose={onClose}
            />
          )
        }
        """;

    private const string DetailDrawer = """
        import { Drawer, ErrorState, LoadingState, Typography } from '@mariliz/ui-kit'
        import { Box } from '@mui/material'
        import { use__Pascal__Detail } from '__service__'
        import { useQueryApiError } from '@/shared/hooks/use-query-api-error'

        // Detalhe em gaveta: o código e os dados só são buscados quando a pessoa abre.
        export function __Pascal__DetailDrawer({ id, onClose }: { id: string; onClose: () => void }) {
          const detail = use__Pascal__Detail(id)
          const problem = useQueryApiError(detail.error, 'O item')

          return (
            <Drawer anchor="right" open onClose={onClose} title="Detalhe" closeLabel="Fechar o detalhe">
              <Box sx={{ width: { xs: '100%', sm: 360 } }}>
                {detail.isPending ? (
                  <LoadingState>Carregando o detalhe</LoadingState>
                ) : detail.isError ? (
                  <ErrorState onRetry={() => void detail.refetch()}>{problem.message}</ErrorState>
                ) : (
                  <Box component="dl" sx={{ m: 0 }}>
                    <Typography variant="body2" component="dt" sx={{ color: 'text.secondary' }}>
                      Nome
                    </Typography>
                    <Typography component="dd" sx={{ m: 0, overflowWrap: 'anywhere' }}>
                      {detail.data.name}
                    </Typography>
                  </Box>
                )}
              </Box>
            </Drawer>
          )
        }
        """;

    private const string ActionBar = """
        import { Box } from '@mui/material'
        import type { ReactNode } from 'react'
        import { controlHeight } from '@/shared/ui/theme'

        /** Os botões de uma janela ou de um formulário: lado a lado quando cabem; em tela estreita, um embaixo do outro, com o principal em cima. */
        export function ActionBar({ children }: { children: ReactNode }) {
          return (
            <Box
              sx={{
                display: 'flex',
                flexDirection: { xs: 'column-reverse', sm: 'row' },
                flexWrap: 'wrap',
                justifyContent: 'flex-end',
                gap: 1,
                '& > .MuiButton-root': { minHeight: controlHeight },
              }}
            >
              {children}
            </Box>
          )
        }

        """;

    private const string ConfirmDialog = """
        import { Button, InlineNotice, Modal } from '@mariliz/ui-kit'
        import { Stack } from '@mui/material'
        import type { ReactNode } from 'react'
        import { ActionBar } from './action-bar'

        interface ConfirmDialogProps {
          title: string
          description: string
          confirmLabel: string
          icon?: ReactNode
          busy?: boolean
          error?: string | null
          onConfirm: () => void
          onClose: () => void
        }

        /** Toda ação que apaga ou não se desfaz passa por aqui antes de rodar. */
        export function ConfirmDialog({ title, description, confirmLabel, icon, busy, error, onConfirm, onClose }: ConfirmDialogProps) {
          return (
            <Modal open title={title} description={description} onClose={onClose} closeLabel="Fechar a janela">
              <Stack spacing={2}>
                {error && (
                  <InlineNotice tone="danger" role="alert">
                    {error}
                  </InlineNotice>
                )}
                <ActionBar>
                  <Button variant="outlined" onClick={onClose}>
                    Cancelar
                  </Button>
                  <Button variant="contained" color="error" startIcon={icon} disabled={busy} aria-busy={busy} onClick={onConfirm}>
                    {confirmLabel}
                  </Button>
                </ActionBar>
              </Stack>
            </Modal>
          )
        }

        """;

    public const string FieldErrors = """
        import { isAxiosError } from 'axios'

        /** Os erros que o servidor devolve por campo (`errors: { "Name": ["..."] }`), com o nome do campo como o formulário usa. */
        export function fieldErrors(error: unknown): Record<string, string> {
          if (!isAxiosError(error)) return {}
          const errors = (error.response?.data as { errors?: unknown } | undefined)?.errors
          if (!errors || typeof errors !== 'object' || Array.isArray(errors)) return {}
          return Object.fromEntries(
            Object.entries(errors as Record<string, unknown>).flatMap(([field, messages]) => {
              const text = Array.isArray(messages) ? messages.join(' ') : String(messages)
              return text ? [[field.charAt(0).toLowerCase() + field.slice(1), text]] : []
            }),
          )
        }

        """;
}
