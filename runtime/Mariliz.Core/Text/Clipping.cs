namespace Mariliz.Core.Text;

public static class Clipping
{
    /// <summary>Corta no limite, sem reticências: para texto que segue para um campo de tamanho fixo ou para o diário.</summary>
    public static string Cut(string text, int max) => text.Length <= max ? text : text[..max];
}
