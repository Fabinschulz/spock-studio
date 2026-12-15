namespace Mariliz.Application.Context;

public enum IndexedHitKind
{
    File,
    Decision,
    Reference,
    Analysis,
    Activity,
    Knowledge,
    Shared,
    // Uma execução ou revisão do Spock (@run/, @review/): imutável depois de gravada, ancorada nos arquivos do diff.
    Work
}
