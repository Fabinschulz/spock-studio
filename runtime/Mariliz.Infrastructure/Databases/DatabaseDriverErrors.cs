using System.Data.Common;
using Mariliz.Application.Databases;
using Mariliz.Application.Execution;

namespace Mariliz.Infrastructure.Databases;

/// <summary>
/// O erro que o driver do banco devolve (login recusado, endereço sem resposta, tabela que não existe, SQL inválido) chega à tela com o
/// texto do próprio banco. Sem isto a tela só dizia "Falha interna (SqlException)" e ninguém sabia o que consertar.
/// </summary>
public static class DatabaseDriverErrors
{
    private const int MaxLength = 400;

    /// <param name="password">A senha da conexão, tirada do texto se o driver a repetir: ela nunca sai do motor.</param>
    public static EngineException From(DbException error, string? password)
    {
        var text = error.Message.ReplaceLineEndings(" ").Trim();
        if (!string.IsNullOrEmpty(password)) text = text.Replace(password, "***", StringComparison.Ordinal);
        if (text.Length > MaxLength) text = text[..MaxLength] + "…";
        return DatabaseErrors.Invalid($"Erro do banco: {text}");
    }
}
