using Mariliz.Application.Analysis;
using Mariliz.Application.Context;
using Mariliz.Application.Engineering;
using Mariliz.Application.Tests.Support;
using Mariliz.Application.Workflows;
using Mariliz.Infrastructure;
using Mariliz.Infrastructure.Engineering;

namespace Mariliz.Application.Tests;

// O analisador de antes (manifestos e leitura textual dos imports) contra o de agora (o mapa do índice) num projeto montado com a resposta conhecida: o que é violação de
// verdade e o que só parece, para o mesmo código. A medida é sobre este corpus pequeno e escrito para ter armadilhas; no Spock (sem violação nenhuma) os dois caminhos dão os mesmos 16 achados.
public sealed class ArchitectureCorpusTests(ITestOutputHelper output) : IDisposable
{
    private static readonly DateTimeOffset Now = new(2026, 12, 21, 9, 0, 0, TimeSpan.Zero);
    private readonly TempProject _project = new();
    private readonly LoopbackAiRuntime _runtime = new();

    public void Dispose()
    {
        _runtime.ShutdownAsync().GetAwaiter().GetResult();
        _project.Dispose();
    }

    // O que é violação de verdade neste código.
    private static readonly string[] Truth =
    [
        "cross:a>b", "cross:c>d", "cross:e>f", "cross:g>a", "cross:b>c", "shared:a",
        "dir:Svc.Application>Svc.Infrastructure", "dir:Svc.Domain>Svc.Application", "fw:Svc.Domain"
    ];

    // O que parece violação e não é: import de arquivo de teste, comentário, texto de string, fronteira pública, e nome que existe em dois projetos.
    private static readonly string[] Decoys = ["cross:a>c", "cross:d>e", "cross:f>g", "cross:a>d", "cross:c>a", "dir:Svc.Domain>Svc.Infrastructure"];

    private void Build()
    {
        Csproj("Svc.Domain/Svc.Domain.csproj", "<PackageReference Include=\"Microsoft.EntityFrameworkCore\" Version=\"9.0.0\" />");
        Csproj("Svc.Application/Svc.Application.csproj", "<ProjectReference Include=\"..\\Svc.Domain\\Svc.Domain.csproj\" /><ProjectReference Include=\"..\\Svc.Infrastructure\\Svc.Infrastructure.csproj\" />");
        Csproj("Svc.Infrastructure/Svc.Infrastructure.csproj", "<ProjectReference Include=\"..\\Svc.Domain\\Svc.Domain.csproj\" />");
        Csproj("Svc.Tests/Svc.Tests.csproj", "<ProjectReference Include=\"..\\Svc.Application\\Svc.Application.csproj\" />");
        _project.Write("Svc.Domain/Pedido.cs", "using Svc.Application;\n\nnamespace Svc.Domain;\n\npublic class Pedido\n{\n    public PedidoServico Servico { get; set; } = new();\n}\n");
        _project.Write("Svc.Domain/Calculo.cs", "using Svc.Application;\nusing Svc.Infrastructure;\n\nnamespace Svc.Domain;\n\n// Mapper existe na aplicação e na infraestrutura: o nome sozinho não diz qual.\npublic class Calculo\n{\n    public Mapper? Conversor { get; set; }\n}\n");
        _project.Write("Svc.Application/PedidoServico.cs", "namespace Svc.Application;\n\npublic class PedidoServico\n{\n}\n");
        _project.Write("Svc.Application/Mapper.cs", "namespace Svc.Application;\n\npublic class Mapper\n{\n}\n");
        _project.Write("Svc.Application/Repositorio.cs", "using Svc.Infrastructure;\n\nnamespace Svc.Application;\n\npublic class Repositorio\n{\n    public PedidoRepo? Repo { get; set; }\n}\n");
        _project.Write("Svc.Infrastructure/PedidoRepo.cs", "namespace Svc.Infrastructure;\n\npublic class PedidoRepo\n{\n}\n");
        _project.Write("Svc.Infrastructure/Mapper.cs", "namespace Svc.Infrastructure;\n\npublic class Mapper\n{\n}\n");
        _project.Write("Svc.Tests/PedidoTests.cs", "namespace Svc.Tests;\n\npublic class PedidoTests\n{\n}\n");

        _project.Write("web/package.json", """{ "name": "web", "dependencies": { "react": "19.0.0" } }""");
        _project.Write("web/tsconfig.json", """{ "compilerOptions": { "baseUrl": ".", "paths": { "@app/*": ["src/*"] } } }""");
        const string F = "web/src/features";
        foreach (var feature in "abcdefg") _project.Write($"{F}/{feature}/index.ts", $"export const {feature} = 1;\n");
        _project.Write($"{F}/a/detail/list.ts", "export const lista = 1;\n");
        _project.Write($"{F}/a/detail/card.ts", "export const card = 1;\n");
        _project.Write($"{F}/b/detail/card.ts", "export const card = 1;\n");
        _project.Write($"{F}/c/detail/page.ts", "export const page = 1;\n");
        _project.Write($"{F}/d/internal/util.ts", "export const u = 1;\n");
        _project.Write($"{F}/d/internal/z.ts", "export const z = 1;\n");
        _project.Write($"{F}/e/service.ts", "export const s = 1;\n");
        _project.Write($"{F}/f/internal/q.ts", "export const q = 1;\n");
        _project.Write($"{F}/g/detail/y.ts", "export const y = 1;\n");
        _project.Write($"{F}/a/uses.ts", "import { card } from '../b/detail/card';\nexport const ua = card;\n");
        _project.Write($"{F}/c/uses.ts", "import { u } from '@/features/d/internal/util';\nexport const uc = u;\n");
        _project.Write($"{F}/e/uses.ts", "import { q } from '@app/features/f/internal/q';\nexport const ue = q;\n");
        _project.Write($"{F}/g/uses.ts", "export * from '../a/detail/list';\n");
        _project.Write($"{F}/b/uses.ts", "export const load = () => import('../c/detail/page');\n");
        _project.Write($"{F}/a/pub.ts", "import { c } from '../c';\nexport const pa = c;\n");
        _project.Write($"{F}/d/pub.ts", "import { s } from '../e/service';\nexport const pd = s;\n");
        _project.Write($"{F}/f/comment.ts", "// antes: import { y } from '../g/detail/y';\nexport const f1 = 1;\n");
        _project.Write($"{F}/a/text.ts", "export const doc = \"import x from '../d/internal/z'\";\n");
        _project.Write($"{F}/c/detail/card.test.ts", "import { card } from '../../a/detail/card';\ntest('x', () => card);\n");
        _project.Write("web/src/shared/ui.ts", "import { a } from '../features/a/index';\nexport const ui = a;\n");
        _project.Git("init", "-b", "main");
        _project.Git("add", "-A");
        _project.Git("-c", "commit.gpgsign=false", "commit", "-m", "inicio");
    }

    private void Csproj(string path, string items) => _project.Write(path, $"<Project Sdk=\"Microsoft.NET.Sdk\"><ItemGroup>{items}</ItemGroup></Project>");

    private static List<string> Keys(ArchitectureReport report) => [.. report.Findings.Select(finding => finding.Code switch
    {
        ArchitectureFindingCodes.FeatureCrossImport => Pair(finding.Title),
        ArchitectureFindingCodes.SharedImportsFeature => $"shared:{finding.Title["shared importa a feature ".Length..].Split(' ')[0]}",
        ArchitectureFindingCodes.DependencyDirection => $"dir:{finding.Title.Split(' ')[0]}>{finding.Title.Split(" depende de ")[1].Split(' ')[0]}",
        ArchitectureFindingCodes.FrameworkInDomain => $"fw:{finding.Title.Split(' ')[0]}",
        _ => ""
    }).Where(key => key.Length > 0).Distinct().Order()];

    private static string Pair(string title)
    {
        const string before = "A feature ", middle = " importa o interior da feature ", after = " (";
        var from = title[before.Length..title.IndexOf(middle, StringComparison.Ordinal)];
        var start = title.IndexOf(middle, StringComparison.Ordinal) + middle.Length;
        return $"cross:{from}>{title[start..title.IndexOf(after, start, StringComparison.Ordinal)]}";
    }

    [ToolFact("git")]
    public async Task O_mapa_acha_o_que_o_texto_nao_acha_e_nao_acusa_o_que_so_parece_violacao()
    {
        Build();
        var engine = LocalEngine.Create(_project.DataDir, (_, _, _, _, _) => { }, rememberWorkspaces: false);
        var projectId = engine.Workspace.Authorize(_project.Root).Project!.ProjectId;
        await new KnowledgeRefreshService(engine.Workspace, new KnowledgeFeed(engine.Files), _runtime, _runtime, new FileKnowledgeRefreshStore(_project.DataDir), _project.DataDir, new FakeClock { UtcNow = Now })
            .RefreshAsync(projectId, CancellationToken.None);
        var files = new TestFilesFactory().Open(_project.Root);

        var before = ArchitectureAnalyzer.Analyze(projectId, files, Now);
        var after = (await new ArchitectureReportService(new ProjectStructureMap(_runtime, _project.DataDir), new FileArchitectureReportStore(_project.DataDir), new FakeClock { UtcNow = Now })
            .GetAsync(projectId, files, CancellationToken.None)).Report;

        var oldKeys = Keys(before);
        var newKeys = Keys(after);
        foreach (var (name, keys) in new[] { ("antes", oldKeys), ("agora", newKeys) })
        {
            var tp = keys.Count(Truth.Contains);
            var fp = keys.Count(Decoys.Contains);
            output.WriteLine($"{name}: verdadeiros {tp}/{Truth.Length} (recall {(double)tp / Truth.Length:0.00}), falsos {fp} (precisao {(tp + fp == 0 ? 1.0 : (double)tp / (tp + fp)):0.00}); achados: {string.Join(", ", keys)}");
        }

        Assert.Equal(Truth.Order(), newKeys);
        Assert.All(oldKeys.Where(Truth.Contains), key => Assert.Contains(key, newKeys));
        // O que o texto errava: o comentário e a string viram import, e o apelido do tsconfig e a dependência só de código passam sem ser vistos.
        Assert.Equal(["cross:a>d", "cross:f>g"], oldKeys.Where(Decoys.Contains));
        Assert.Equal(["cross:e>f", "dir:Svc.Domain>Svc.Application"], Truth.Where(key => !oldKeys.Contains(key)).Order());
    }
}
