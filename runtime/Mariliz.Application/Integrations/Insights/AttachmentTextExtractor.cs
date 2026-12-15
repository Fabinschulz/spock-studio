using System.Text;
using Mariliz.Core.Policy;

namespace Mariliz.Application.Integrations;

/// <param name="Code">Nulo quando há texto.</param>
/// <param name="Chars">Caracteres lidos antes do teto de armazenamento.</param>
public sealed record TextExtraction(string? Text, int Pages, int Chars, bool Truncated, int SecretsMasked, string? Code);

/// <summary>
/// Texto de um anexo sem modelo: PDF com camada de texto e arquivos de texto (texto, markdown, CSV, JSON, log). Nada é executado nem aberto: só
/// bytes viram caracteres. O que tem cara de segredo é trocado por um marcador antes de o texto ir a qualquer lugar. DOCX e XLSX não entram porque o
/// download de anexos recusa arquivos zip: se um dia entrarem, precisam de leitor com proteção contra zip-bomba.
/// </summary>
public static class AttachmentTextExtractor
{
    public const string Method = "text-extract.v1";

    /// <summary>O que fica guardado e é entregue de uma vez; o resto é contado e dito como cortado.</summary>
    public const int MaxStoredChars = 20_000;

    /// <summary>O quanto do texto lido é limpo e varrido atrás de segredo: um arquivo de 10 MB não vira minutos de regex.</summary>
    public const int MaxScanChars = 1_000_000;

    public static bool Reads(string? mime) => mime == "application/pdf" || IsText(mime);

    public static bool IsText(string? mime) => mime is "text/plain" or "text/markdown" or "text/csv" or "application/json";

    public static TextExtraction Extract(string mime, byte[] content)
    {
        string? raw;
        var pages = 0;
        if (mime == "application/pdf")
        {
            var pdf = PdfTextReader.Read(content);
            if (pdf.Text is null) return new TextExtraction(null, pdf.Pages, 0, false, 0, pdf.Code);
            raw = pdf.Text;
            pages = pdf.Pages;
        }
        else if (IsText(mime))
        {
            raw = Decode(content);
            if (raw is null) return new TextExtraction(null, 0, 0, false, 0, InsightCodes.TextNotText);
        }
        else return new TextExtraction(null, 0, 0, false, 0, InsightCodes.TypeUnsupported);

        var cut = raw.Length > MaxScanChars;
        var clean = Clean(cut ? raw[..MaxScanChars] : raw);
        if (clean.Length == 0) return new TextExtraction(null, pages, 0, false, 0, InsightCodes.TextEmpty);

        // Mascara o texto inteiro antes do teto: um segredo no limite do corte não pode sobrar pela metade.
        var masked = SecretScanner.Scan(clean).Select(finding => finding.Line).Distinct().Count();
        if (masked > 0) clean = SecretScanner.RedactLines(clean);

        var truncated = cut || clean.Length > MaxStoredChars;
        return new TextExtraction(clean.Length > MaxStoredChars ? clean[..MaxStoredChars] : clean, pages, clean.Length, truncated, masked, null);
    }

    // UTF-8 estrito; se não for, Latin-1 (logs antigos), desde que não haja byte nulo.
    private static string? Decode(byte[] content)
    {
        if (content.AsSpan(0, Math.Min(content.Length, 8192)).Contains((byte)0)) return null;
        var bytes = content.AsSpan();
        if (bytes.StartsWith("﻿"u8)) bytes = bytes[3..];
        try
        {
            return new UTF8Encoding(false, true).GetString(bytes);
        }
        catch (DecoderFallbackException)
        {
            return Encoding.Latin1.GetString(bytes);
        }
    }

    // Sem controles (além de quebra de linha e tabulação) e sem mais de duas linhas em branco seguidas.
    private static string Clean(string text)
    {
        var builder = new StringBuilder(text.Length);
        var blank = 0;
        foreach (var line in text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n'))
        {
            var cleaned = new string(line.Where(c => !char.IsControl(c) || c == '\t').ToArray()).TrimEnd();
            blank = cleaned.Length == 0 ? blank + 1 : 0;
            if (blank > 2) continue;
            builder.Append(cleaned).Append('\n');
        }
        return builder.ToString().Trim();
    }
}
