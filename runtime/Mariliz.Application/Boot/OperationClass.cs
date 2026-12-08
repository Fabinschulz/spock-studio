namespace Mariliz.Application.Boot;

// A ordem é a do risco: o que vem depois exige o mesmo controle que o anterior, e mais.
public enum OperationClass
{
    Read,
    Query,
    Analysis,
    Preparation,
    Configuration,
    InternalChange,
    ExternalChange,
    Sensitive,
    Destructive
}
