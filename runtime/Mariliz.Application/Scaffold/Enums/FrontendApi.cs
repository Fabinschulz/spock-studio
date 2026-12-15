namespace Mariliz.Application.Scaffold;

/// <summary>De onde o frontend recebe o /api: do backend que o Spock cria, de um sistema que já existe ou de lugar nenhum.</summary>
internal enum FrontendApi
{
    None,
    Created,
    Existing
}
