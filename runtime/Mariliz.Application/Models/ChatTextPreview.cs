using System.Text;

namespace Mariliz.Application.Models;

/// <summary>
/// O texto parcial que sai do gateway enquanto o provedor escreve. Vai só até o último espaço, e o trecho inteiro passa de novo
/// pela redação a cada vez: um segredo nunca sai pela metade (a chave e os padrões do scanner não têm espaço), e uma redação que
/// só fecha com o resto da linha troca o que já tinha sido mostrado. Quem recebe ganha o trecho todo, não a diferença.
/// </summary>
internal sealed class ChatTextPreview(Action<string> onText, Func<string, string> clean, int maxText)
{
    private readonly StringBuilder _raw = new();
    private int _shown;
    private string _last = "";

    public void Push(string piece)
    {
        _raw.Append(piece);
        var cut = LastBreak();
        if (cut <= _shown) return;
        _shown = cut;

        var text = clean(_raw.ToString(0, cut));
        if (text.Length > maxText) text = text[..maxText];
        if (text == _last) return;
        _last = text;
        // Quem olha não derruba a resposta.
        try
        {
            onText(text);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
        }
    }

    private int LastBreak()
    {
        for (var i = _raw.Length - 1; i >= _shown; i--)
            if (char.IsWhiteSpace(_raw[i])) return i + 1;
        return _shown;
    }
}
