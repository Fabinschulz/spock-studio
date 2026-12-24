using Mariliz.Application.Design;

namespace Mariliz.Application.Scaffold;

// A estrutura de pastas do código decidida com o desenho (.spock/arquitetura/interface.json, layout.codeStructure) vira árvore no esqueleto: a tela de cada
// domínio numa pasta própria, um exemplo da camada de service no primeiro domínio, os barrels de shared e o teste de arquitetura que o agente mantém verde.
// Os arquivos saem prontos do motor; o texto do desenho entra só como nome de arquivo e de identificador, nunca como código.
internal static class ScaffoldStructure
{
    public const string Part = "estrutura";

    public const string ArchitectureTestFile = CodeStructureRules.ArchitectureTestFile;

    /// <summary>Os barrels de shared que o esqueleto grava (api e auth já têm o índice da camada HTTP): hooks, utils e schema.</summary>
    public static readonly IReadOnlyList<(string File, string Title, string Content)> SharedBarrels =
    [
        ("src/shared/schema/index.ts", "Gravar o índice de shared/schema", "export * from './domain-error-schema'\n"),
        ("src/shared/utils/index.ts", "Gravar o índice de shared/utils", "export * from './field-errors'\nexport * from './parse-api-error'\n"),
        ("src/shared/hooks/index.ts", "Gravar o índice de shared/hooks", "export * from './use-query-api-error'\n")
    ];

    /// <summary>A estrutura do desenho; num desenho gravado antes dela existir, a recomendada agora.</summary>
    public static CodeStructure Of(InterfaceLayout layout) => layout.Structure ?? CodeStructureAnalyzer.Recommend(UiFrameworks.React, layout.Resources, namesFromContract: layout.Signals.ContractRead);

    /// <summary>O exemplo do service: o primeiro recurso do primeiro domínio, com um arquivo por responsabilidade. Serve de modelo para os demais domínios.</summary>
    public static IReadOnlyList<(string File, string Title, string Content)> ServiceExample(InterfaceLayout layout, CodeStructure structure)
    {
        var feature = structure.Features.FirstOrDefault(item => item.Screens.Count > 0);
        var resource = feature is null ? null : layout.Resources.FirstOrDefault(item => string.Equals(item.Name, feature.Screens[0].Resource, StringComparison.OrdinalIgnoreCase));
        if (feature is null || resource is null || resource.Slug.Length == 0) return [];

        var slug = resource.Slug;
        var pascal = Pascal(slug);
        var camel = char.ToLowerInvariant(pascal[0]) + pascal[1..];
        var folder = feature.ServicePath;
        var label = resource.Title.Replace('\n', ' ').Replace("*/", "* /");
        var note = $"// Exemplo da camada de service de {label} (um arquivo por responsabilidade). Troque os campos e o caminho pelos do contrato da API e copie o formato nos outros domínios.\n";
        return
        [
            ($"{folder}/{slug}-response-schema.ts", $"Gravar o schema da resposta do service de {label}",
                "import { z } from 'zod'\n\n" + note +
                $"export const {camel}ItemSchema = z.object({{ id: z.string() }})\n\n" +
                $"export const {camel}ListResponseSchema = z.object({{ items: z.array({camel}ItemSchema) }})\n\n" +
                $"export type {pascal}Item = z.infer<typeof {camel}ItemSchema>\nexport type {pascal}ListResponse = z.infer<typeof {camel}ListResponseSchema>\n"),
            ($"{folder}/{slug}-request-schema.ts", $"Gravar o schema do pedido do service de {label}",
                "import { z } from 'zod'\n\n" +
                $"export const {camel}ListRequestSchema = z.object({{ page: z.number().int().min(1).default(1), search: z.string().trim().optional() }})\n\n" +
                $"export type {pascal}ListRequest = z.input<typeof {camel}ListRequestSchema>\n"),
            ($"{folder}/{slug}-api.ts", $"Gravar a chamada da API do service de {label}",
                "import { http } from '@/shared/api'\n" +
                $"import {{ {camel}ListRequestSchema, type {pascal}ListRequest }} from './{slug}-request-schema'\n" +
                $"import {{ {camel}ListResponseSchema }} from './{slug}-response-schema'\n\n" +
                "// A chamada valida o pedido e a resposta com os schemas e não tem efeito de interface: toast, navegação e mensagens ficam na tela.\n" +
                $"export async function list{pascal}(params: {pascal}ListRequest = {{}}) {{\n  const query = {camel}ListRequestSchema.parse(params)\n" +
                $"  const {{ data }} = await http.get<unknown>('/api/{slug}', {{ params: query }})\n  return {camel}ListResponseSchema.parse(data)\n}}\n"),
            ($"{folder}/{slug}-keys.ts", $"Gravar as chaves de consulta do service de {label}",
                $"import type {{ {pascal}ListRequest }} from './{slug}-request-schema'\n\n" +
                $"export const {camel}Keys = {{\n  all: ['{slug}'] as const,\n  list: (params: {pascal}ListRequest) => [...{camel}Keys.all, 'list', params] as const,\n}}\n"),
            ($"{folder}/{slug}-queries.ts", $"Gravar os hooks de consulta do service de {label}",
                "import { useQuery } from '@tanstack/react-query'\n" +
                $"import {{ list{pascal} }} from './{slug}-api'\nimport {{ {camel}Keys }} from './{slug}-keys'\nimport type {{ {pascal}ListRequest }} from './{slug}-request-schema'\n\n" +
                "// Os hooks do TanStack Query são puros: uma mutation só chama a API e invalida as chaves. O efeito de interface (toast, navegação) fica no container da tela.\n" +
                $"export function use{pascal}List(params: {pascal}ListRequest = {{}}) {{\n  return useQuery({{ queryKey: {camel}Keys.list(params), queryFn: () => list{pascal}(params) }})\n}}\n"),
            ($"{folder}/index.ts", $"Gravar o índice do service de {label}",
                $"export {{ use{pascal}List }} from './{slug}-queries'\nexport type {{ {pascal}Item, {pascal}ListResponse }} from './{slug}-response-schema'\n")
        ];
    }

    private static string Pascal(string slug)
    {
        var name = string.Concat(slug.Split('-', StringSplitOptions.RemoveEmptyEntries).Select(part => char.ToUpperInvariant(part[0]) + part[1..]));
        return name.Length == 0 || char.IsDigit(name[0]) ? "Screen" + name : name;
    }

    /// <summary>
    /// O teste de arquitetura: confere por varredura dos arquivos (import.meta.glob com ?raw, sem Node) as regras da estrutura. Quando uma regra reprova, o caminho do arquivo
    /// aparece na mensagem. Para uma exceção de verdade, a lista de duplicados permitidos aceita o nome com a justificativa ao lado.
    /// </summary>
    public static readonly string ArchitectureTest = ArchitectureTestTemplate
        .Replace("__TEST_WORDS__", Words(SourceLayoutRules.TestWorkWords))
        .Replace("__CODE_WORDS__", Words(SourceLayoutRules.CodeWorkWords))
        .Replace("__TICKET_KEY__", SourceLayoutRules.TicketKeyPattern);

    private static string Words(IReadOnlyList<string> words) => string.Join(", ", words.Select(word => $"'{word}'"));

    private const string ArchitectureTestTemplate = """
        import { describe, expect, it } from 'vitest'

        // Gerado pelo Spock da estrutura de pastas decidida (.spock/arquitetura/interface.json, layout.codeStructure). Mantenha-o verde: ele confere por varredura de
        // arquivos que as features não se importam, que só o service chama a API, que o service tem um arquivo por responsabilidade e sem efeito de interface,
        // que shared tem barrel e não importa de features, que nenhuma função fica duplicada entre features, que a raiz de src só tem o ponto de entrada,
        // que cada teste fica ao lado da unidade que testa (ou em src/test) e que nenhum arquivo é nomeado por rodada ou tarefa.
        const sources = import.meta.glob<string>('/src/**/*.{ts,tsx}', { query: '?raw', import: 'default', eager: true })
        const files = Object.entries(sources).filter(([path]) => !/\.test\.tsx?$/.test(path) && !path.startsWith('/src/test/'))

        // Nomes que podem se repetir entre features: acrescente aqui, com o motivo ao lado, só o que não é a mesma regra escrita duas vezes.
        const allowedDuplicates = new Set<string>(['default'])
        const barrelFolders = ['api', 'auth', 'components', 'context', 'hooks', 'schema', 'utils']

        const paths = Object.keys(sources)
        const testSuffix = /\.(test|spec)\.tsx?$/
        const testWorkWords = new Set([__TEST_WORDS__])
        const codeWorkWords = new Set([__CODE_WORDS__])
        const ticketKey = /__TICKET_KEY__/

        const nameOf = (path: string) => path.slice(path.lastIndexOf('/') + 1)
        const stemOf = (path: string) => nameOf(path).replace(testSuffix, '').replace(/(\.d)?\.tsx?$/, '')

        // A unidade de um teste é o arquivo de mesmo nome na mesma pasta (x.a11y.test.tsx aceita x.a11y ou x).
        function hasUnit(test: string): boolean {
          const folder = test.slice(0, test.lastIndexOf('/') + 1)
          const parts = stemOf(test).split('.')
          return parts.some((_, index) => {
            const unit = folder + parts.slice(0, parts.length - index).join('.')
            return ['.ts', '.tsx', '.d.ts'].some((extension) => paths.includes(unit + extension))
          })
        }

        function workRoundIn(path: string): string | null {
          const test = testSuffix.test(path)
          const plain = stemOf(path).normalize('NFD').replace(/\p{Diacritic}/gu, '')
          const words = plain.split(/(?<=[a-z0-9])(?=[A-Z])|[-_.\s]+/).map((word) => word.toLowerCase())
          const found = words.find((word) => (test ? testWorkWords : codeWorkWords).has(word))
          return found ?? (test ? (ticketKey.exec(plain.toLowerCase())?.[0] ?? null) : null)
        }

        function importsOf(source: string): string[] {
          const found: string[] = []
          const pattern = /(?:import|export)\s[^'";]*?from\s*['"]([^'"]+)['"]|import\s*\(\s*['"]([^'"]+)['"]\s*\)|import\s*['"]([^'"]+)['"]/g
          for (const match of source.matchAll(pattern)) found.push(match[1] ?? match[2] ?? match[3])
          return found
        }

        function resolveImport(from: string, target: string): string | null {
          if (target.startsWith('@/')) return `/src/${target.slice(2)}`
          if (!target.startsWith('.')) return null
          const parts = from.split('/').slice(0, -1)
          for (const part of target.split('/')) {
            if (part === '..') parts.pop()
            else if (part !== '.') parts.push(part)
          }
          return parts.join('/')
        }

        const featureOf = (path: string) => /^\/src\/features\/([^/]+)\//.exec(path)?.[1] ?? null
        const isService = (path: string) => /^\/src\/features\/[^/]+\/service\//.test(path)

        function violations(check: (path: string, source: string) => string[]): string[] {
          return files.flatMap(([path, source]) => check(path, source).map((reason) => `${path}: ${reason}`))
        }

        describe('arquitetura do código', () => {
          it('nenhuma feature importa arquivos internos de outra feature', () => {
            const found = violations((path, source) => {
              const own = featureOf(path)
              if (!own) return []
              return importsOf(source).flatMap((target) => {
                const other = featureOf(`${resolveImport(path, target) ?? ''}/`)
                return other && other !== own ? [`importa de features/${other} (o reuso passa por shared)`] : []
              })
            })
            expect(found).toEqual([])
          })

          it('shared não importa de features', () => {
            const found = violations((path, source) =>
              path.startsWith('/src/shared/')
                ? importsOf(source).flatMap((target) => ((resolveImport(path, target) ?? '').startsWith('/src/features/') ? ['shared importa de features'] : []))
                : [],
            )
            expect(found).toEqual([])
          })

          it('só o service chama a API', () => {
            const found = violations((path, source) =>
              featureOf(path) && !isService(path)
                ? importsOf(source).flatMap((target) => (target === 'axios' || (resolveImport(path, target) ?? '').startsWith('/src/shared/api') ? ['chama a API fora do service'] : []))
                : [],
            )
            expect(found).toEqual([])
          })

          it('o service tem um arquivo por responsabilidade, sem JSX e sem efeito de interface', () => {
            const naming = /\/(index|[a-z0-9-]+-(api|keys|queries|request-schema|response-schema))\.ts$/
            const effects = /\b(toast|enqueueSnackbar|useNavigate|navigate|alert)\s*[.(]|react-router|window\.location|@mui\/|@mariliz\/ui-kit|sonner|react-toastify/
            const found = violations((path, source) => {
              if (!isService(path)) return []
              const reasons: string[] = []
              if (!naming.test(path)) reasons.push('nome fora do padrão (*-api, *-keys, *-queries, *-request-schema, *-response-schema ou index)')
              if (effects.test(source)) reasons.push('efeito de interface no service (toast, navegação ou componente): isso fica na tela')
              return reasons
            })
            expect(found).toEqual([])
          })

          it('cada pasta de shared tem o barrel (index.ts)', () => {
            const folders = new Set(files.flatMap(([path]) => /^\/src\/shared\/([^/]+)\//.exec(path)?.[1] ?? []))
            const missing = [...folders].filter((folder) => barrelFolders.includes(folder) && !files.some(([path]) => /^\/src\/shared\/[^/]+\/index\.tsx?$/.test(path) && path.includes(`/shared/${folder}/`)))
            expect(missing).toEqual([])
          })

          it('nenhuma função fica duplicada entre features ou entre uma feature e shared', () => {
            const owners = new Map<string, Set<string>>()
            for (const [path, source] of files) {
              const area = featureOf(path) ?? (path.startsWith('/src/shared/') ? 'shared' : null)
              if (!area) continue
              for (const match of source.matchAll(/^export\s+(?:async\s+)?(?:function\s+([a-z][A-Za-z0-9]{5,})|const\s+([a-z][A-Za-z0-9]{5,})\s*=)/gm)) {
                const name = match[1] ?? match[2]
                if (allowedDuplicates.has(name)) continue
                owners.set(name, (owners.get(name) ?? new Set()).add(area))
              }
            }
            const duplicated = [...owners].filter(([, areas]) => areas.size > 1).map(([name, areas]) => `${name} em ${[...areas].join(', ')}`)
            expect(duplicated).toEqual([])
          })

          it('a raiz de src só tem o ponto de entrada (o App e as rotas ficam em src/app)', () => {
            const loose = paths.filter((path) => /^\/src\/[^/]+$/.test(path) && !/^\/src\/(main\.tsx?|[^/]+\.d\.ts)$/.test(path))
            expect(loose).toEqual([])
          })

          it('cada teste fica ao lado da unidade que testa, com o nome dela; os transversais ficam em src/test', () => {
            const misplaced = paths.filter((path) => testSuffix.test(path) && !path.startsWith('/src/test/') && !hasUnit(path))
            expect(misplaced).toEqual([])
          })

          it('nenhum arquivo é nomeado por rodada de trabalho ou tarefa', () => {
            const named = paths.filter((path) => !(testSuffix.test(path) && hasUnit(path))).flatMap((path) => {
              const word = workRoundIn(path)
              return word ? [`${path}: "${word}"`] : []
            })
            expect(named).toEqual([])
          })
        })

        """;
}
