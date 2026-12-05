namespace Shop.Catalog;

// Consulta de produtos. Leitura apenas; o cadastro mora no sistema de gestão de produtos e chega por importação noturna.
public sealed class CatalogService(IProductReader products)
{
    public IReadOnlyList<Product> Search(string text, int page = 1, int pageSize = 20) =>
        [.. products.All().Where(product => product.Name.Contains(text, StringComparison.OrdinalIgnoreCase))
            .Skip((page - 1) * pageSize).Take(pageSize)];

    public Product? Get(string sku) => products.All().FirstOrDefault(product => product.Sku == sku);
}

public sealed record Product(string Sku, string Name, decimal Price);
