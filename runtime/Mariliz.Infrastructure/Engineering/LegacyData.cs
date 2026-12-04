namespace Mariliz.Infrastructure.Engineering;

// O que versões anteriores deixaram na pasta de dados e nada mais lê.
public static class LegacyData
{
    // A investigação mantinha aqui um índice só dela, cópia das decisões e dos itens sincronizados. As origens continuam onde estavam
    // e o índice do projeto já tem os mesmos documentos: apagar não perde nada. Se o disco recusar, a pasta só ocupa espaço.
    public static void RemoveInvestigationIndex(string dataRoot)
    {
        var folder = Path.Combine(dataRoot, "investigation-index");
        try
        {
            if (Directory.Exists(folder)) Directory.Delete(folder, recursive: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
        }
    }
}
