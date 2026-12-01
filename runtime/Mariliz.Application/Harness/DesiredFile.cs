using Mariliz.Core.Plan;

namespace Mariliz.Application.Harness;

// Mode: "file" = a aplicação é dona do arquivo inteiro; "merge" = só de chaves dele; block, json-key e toml-table = só do
// trecho em Region (ManagedRegion). Nesses, Content é o arquivo inteiro com o trecho no lugar. Reference é de onde veio uma regra
// gerada da pasta Organização; vai para o lock. Parts: um arquivo que a pessoa compartilha com o Spock em mais de um trecho
// (o .mcp.json com o servidor do Spock e o do banco) é um só DesiredFile, com o conteúdo de todos e um RegionPart por trecho;
// ComponentId, Region e Reason são os do primeiro. Releases: trechos de um componente dispensado que saem do mesmo arquivo; o
// conteúdo já vem sem eles, e o plano os conta como mudança mesmo quando os trechos que ficam não mudam.
public sealed record DesiredFile(string Path, ComponentKind Kind, string ComponentId, string Origin, string Reason, string Content, string Mode,
    string? Region = null, ReferenceProvenance? Reference = null, IReadOnlyList<RegionPart>? Parts = null,
    IReadOnlyList<RegionPart>? Releases = null)
{
    /// <summary>Todos os trechos que o Spock gerencia neste arquivo: nenhum fora dos modos de trecho, um na maioria dos casos.</summary>
    public IReadOnlyList<RegionPart> Regions => Parts ?? (Region is null ? [] : [new RegionPart(ComponentId, Region, Reason)]);
}

public sealed record RegionPart(string ComponentId, string Region, string Reason);
