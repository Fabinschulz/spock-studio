namespace Mariliz.Application.Cloud;

public enum CloudRegionUse
{
    // Global: a região não muda o resultado.
    None,

    // Lê uma região por vez; sem região no pedido, vale a padrão da conexão (AWS).
    Required,

    // Filtro opcional: sem região no pedido, vêm todas (Azure, Google).
    Filter
}
