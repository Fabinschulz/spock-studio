namespace Shop.Infra;

// Erro de regra de negócio. A API devolve 422 com a mensagem; qualquer outra exceção vira 500 sem detalhe.
public sealed class DomainException(string message) : Exception(message);
