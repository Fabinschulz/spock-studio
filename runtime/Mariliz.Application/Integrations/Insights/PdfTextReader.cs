using System.Diagnostics;
using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;

namespace Mariliz.Application.Integrations;

/// <param name="Code">Nulo quando há texto; senão o motivo em <see cref="InsightCodes"/>.</param>
public sealed record PdfTextResult(string? Text, int Pages, string? Code);

/// <summary>
/// Lê o texto de um PDF com camada de texto, sem biblioteca de terceiros e sem executar nada do arquivo: só procura fluxos, descomprime os de Flate
/// com teto e junta o que os operadores de texto mostram. Não abre PDF protegido por senha, não faz OCR e não decodifica fontes compostas sem um
/// único mapa de caracteres (o que sai disso é recusado com motivo, nunca texto torto). O tamanho de cada fluxo descomprimido, o total, o número de
/// fluxos e o tempo têm teto: um PDF-bomba vira <c>pdf_too_complex</c>, não memória esgotada.
/// </summary>
public static partial class PdfTextReader
{
    public const int MaxStreams = 5_000;
    public const int MaxInflatedStream = 8 * 1024 * 1024;
    public const int MaxInflatedTotal = 32 * 1024 * 1024;
    public const int MaxChars = 200_000;
    public const int MaxMapBytes = 1024 * 1024;
    public const int MaxMapEntries = 70_000;
    public static readonly TimeSpan Budget = TimeSpan.FromSeconds(8);

    private static readonly TimeSpan PatternTimeout = TimeSpan.FromSeconds(2);

    private sealed class LimitException : Exception;

    public static PdfTextResult Read(byte[] pdf)
    {
        if (pdf.Length < 8 || pdf.AsSpan(0, Math.Min(pdf.Length, 1024)).IndexOf("%PDF-"u8) < 0)
            return new PdfTextResult(null, 0, InsightCodes.PdfMalformed);
        if (pdf.AsSpan().IndexOf("/Encrypt"u8) >= 0) return new PdfTextResult(null, 0, InsightCodes.PdfEncrypted);

        var clock = Stopwatch.StartNew();
        try
        {
            var (streams, corrupt, truncated) = Streams(pdf, clock);
            var maps = new List<CharacterMap>();
            var contents = new List<byte[]>();
            foreach (var stream in streams)
            {
                if (stream.AsSpan().IndexOf("begincmap"u8) >= 0)
                {
                    if (stream.Length <= MaxMapBytes && CharacterMap.Parse(Encoding.Latin1.GetString(stream)) is { } map) maps.Add(map);
                }
                else if (LooksLikeContent(stream)) contents.Add(stream);
            }

            if (contents.Count == 0)
                return new PdfTextResult(null, Pages(pdf), corrupt > 0 || truncated ? InsightCodes.PdfMalformed : InsightCodes.PdfNoText);

            var twoByte = maps.Where(map => map.CodeBytes == 2).ToList();
            if (twoByte.Count > 1) return new PdfTextResult(null, Pages(pdf), InsightCodes.PdfUnsupportedEncoding);

            var text = new StringBuilder();
            var decoder = new Decoder(twoByte.Count == 1 ? twoByte[0] : null);
            foreach (var content in contents)
            {
                if (clock.Elapsed > Budget) throw new LimitException();
                ContentText.Extract(content, decoder, text, MaxChars);
                if (text.Length >= MaxChars) break;
            }

            if (decoder.Undecodable > 0 && decoder.Undecodable >= Math.Max(1, decoder.Decoded / 3))
                return new PdfTextResult(null, Pages(pdf), InsightCodes.PdfUnsupportedEncoding);
            var result = text.ToString();
            return result.Trim().Length == 0
                ? new PdfTextResult(null, Pages(pdf), InsightCodes.PdfNoText)
                : new PdfTextResult(result, Pages(pdf), null);
        }
        catch (LimitException)
        {
            return new PdfTextResult(null, 0, InsightCodes.PdfTooComplex);
        }
        catch (RegexMatchTimeoutException)
        {
            return new PdfTextResult(null, 0, InsightCodes.PdfTooComplex);
        }
    }

    private static int Pages(byte[] pdf)
    {
        var count = 0;
        var span = pdf.AsSpan();
        var from = 0;
        while (from < span.Length)
        {
            var at = span[from..].IndexOf("/Type"u8);
            if (at < 0) break;
            var tail = span[(from + at + 5)..Math.Min(span.Length, from + at + 5 + 12)];
            var trimmed = tail.TrimStart((byte)' ');
            if (trimmed.StartsWith("/Page"u8) && (trimmed.Length == 5 || trimmed[5] != (byte)'s')) count++;
            from += at + 5;
        }
        return count;
    }

    private static bool LooksLikeContent(byte[] stream)
    {
        var span = stream.AsSpan();
        return (span.IndexOf("BT"u8) >= 0 && span.IndexOf("ET"u8) >= 0) && (span.IndexOf("Tj"u8) >= 0 || span.IndexOf("TJ"u8) >= 0 || span.IndexOf("'"u8) >= 0);
    }

    // ---------------------------------------------------------------------------------------------------------------------------------
    // Fluxos
    // ---------------------------------------------------------------------------------------------------------------------------------

    private static (List<byte[]> Streams, int Corrupt, bool Truncated) Streams(byte[] pdf, Stopwatch clock)
    {
        var streams = new List<byte[]>();
        var corrupt = 0;
        long total = 0;
        var span = pdf.AsSpan();
        var cursor = 0;
        var seen = 0;

        while (cursor < span.Length)
        {
            if (clock.Elapsed > Budget) throw new LimitException();
            var found = span[cursor..].IndexOf("stream"u8);
            if (found < 0) break;
            var at = cursor + found;
            cursor = at + 6;
            if (at >= 3 && span.Slice(at - 3, 3).SequenceEqual("end"u8)) continue;

            var start = at + 6;
            if (start < span.Length && span[start] == (byte)'\r') start++;
            if (start < span.Length && span[start] == (byte)'\n') start++;
            else if (start == at + 6) continue;

            var end = span[start..].IndexOf("endstream"u8);
            if (end < 0) return (streams, corrupt, true);
            if (++seen > MaxStreams) throw new LimitException();

            var dictFrom = Math.Max(0, at - 2048);
            var window = span[dictFrom..at];
            var obj = window.LastIndexOf("obj"u8);
            var dict = Encoding.Latin1.GetString(obj >= 0 ? window[(obj + 3)..] : window);
            var data = span.Slice(start, end).ToArray();
            cursor = start + end + 9;

            if (dict.Contains("/Image", StringComparison.Ordinal) || dict.Contains("/XRef", StringComparison.Ordinal) || dict.Contains("/ObjStm", StringComparison.Ordinal))
                continue;

            var filter = FilterOf(dict);
            if (filter is null)
            {
                streams.Add(data);
                continue;
            }
            if (filter != "Flate") continue;

            var inflated = Inflate(data, ref total);
            if (inflated is null) corrupt++;
            else streams.Add(inflated);
        }
        return (streams, corrupt, false);
    }

    // Nulo quando não há filtro; "Flate" quando só há ele; "other" para o resto (imagens, LZW, ASCII85...), que não se lê.
    private static string? FilterOf(string dict)
    {
        var match = FilterPattern().Match(dict);
        if (!match.Success) return null;
        var names = NamePattern().Matches(match.Groups[1].Value).Select(item => item.Groups[1].Value).ToList();
        return names.Count == 1 && names[0] is "FlateDecode" or "Fl" ? "Flate" : "other";
    }

    private static byte[]? Inflate(byte[] data, ref long total)
    {
        try
        {
            using var input = new MemoryStream(data);
            using var zlib = new ZLibStream(input, CompressionMode.Decompress);
            using var output = new MemoryStream();
            var buffer = new byte[81_920];
            int read;
            while ((read = zlib.Read(buffer, 0, buffer.Length)) > 0)
            {
                if (output.Length + read > MaxInflatedStream) throw new LimitException();
                total += read;
                if (total > MaxInflatedTotal) throw new LimitException();
                output.Write(buffer, 0, read);
            }
            return output.ToArray();
        }
        catch (InvalidDataException)
        {
            return null;
        }
        catch (IOException)
        {
            return null;
        }
    }

    [GeneratedRegex(@"/Filter\s*(\[[^\]]*\]|/[A-Za-z0-9]+)", RegexOptions.None, 2000)]
    private static partial Regex FilterPattern();

    [GeneratedRegex(@"/([A-Za-z0-9]+)", RegexOptions.None, 2000)]
    private static partial Regex NamePattern();

    // ---------------------------------------------------------------------------------------------------------------------------------
    // Texto
    // ---------------------------------------------------------------------------------------------------------------------------------

    private sealed class Decoder(CharacterMap? map)
    {
        public int Decoded { get; private set; }
        public int Undecodable { get; private set; }

        public string Decode(byte[] bytes)
        {
            var text = new StringBuilder();
            if (map is not null)
            {
                for (var i = 0; i + 1 < bytes.Length; i += 2)
                {
                    var mapped = map.Map(bytes[i] << 8 | bytes[i + 1]);
                    if (mapped is null) Undecodable++;
                    else
                    {
                        Decoded++;
                        text.Append(mapped);
                    }
                }
                return text.ToString();
            }

            // Sem mapa, o texto é de uma fonte simples (um byte por caractere). Muitos bytes nulos dizem que são códigos de 2 bytes de uma fonte
            // composta: ler isso como Latin-1 daria texto torto.
            if (bytes.Length >= 4 && bytes.Count(b => b == 0) * 3 >= bytes.Length)
            {
                Undecodable += bytes.Length / 2;
                return "";
            }
            foreach (var b in bytes)
            {
                if (b < 32 && b is not (9 or 10 or 13)) continue;
                text.Append((char)b);
                Decoded++;
            }
            return text.ToString();
        }
    }

    private sealed partial class CharacterMap
    {
        private readonly Dictionary<int, string> _map = [];

        public int CodeBytes { get; private set; } = 2;

        public string? Map(int code) => _map.GetValueOrDefault(code);

        public static CharacterMap? Parse(string text)
        {
            var map = new CharacterMap();
            if (CodeSpacePattern().Match(text) is { Success: true } space) map.CodeBytes = Math.Max(1, space.Groups[1].Value.Length / 2);

            foreach (Match section in CharSection().Matches(text))
                foreach (Match pair in CharPair().Matches(section.Groups[1].Value))
                {
                    if (map._map.Count >= MaxMapEntries) return map;
                    map._map[Convert.ToInt32(pair.Groups[1].Value, 16)] = Utf16(pair.Groups[2].Value);
                }

            foreach (Match section in RangeSection().Matches(text))
                foreach (Match range in RangeItem().Matches(section.Groups[1].Value))
                {
                    var low = Convert.ToInt32(range.Groups[1].Value, 16);
                    var high = Convert.ToInt32(range.Groups[2].Value, 16);
                    if (high < low || high - low > 0xFFFF) continue;
                    if (range.Groups[4].Success)
                    {
                        var items = HexItem().Matches(range.Groups[4].Value);
                        for (var i = 0; i < items.Count && low + i <= high && map._map.Count < MaxMapEntries; i++)
                            map._map[low + i] = Utf16(items[i].Groups[1].Value);
                    }
                    else
                    {
                        var first = Utf16(range.Groups[3].Value);
                        for (var code = low; code <= high && map._map.Count < MaxMapEntries; code++)
                            map._map[code] = first.Length == 0 ? "" : first[..^1] + (char)(first[^1] + (code - low));
                    }
                }
            return map._map.Count == 0 ? null : map;
        }

        private static string Utf16(string hex)
        {
            if (hex.Length % 2 == 1) hex += "0";
            var bytes = Convert.FromHexString(hex);
            return bytes.Length % 2 == 0 ? Encoding.BigEndianUnicode.GetString(bytes) : Encoding.Latin1.GetString(bytes);
        }

        [GeneratedRegex(@"begincodespacerange\s*<([0-9A-Fa-f]+)>", RegexOptions.None, 2000)]
        private static partial Regex CodeSpacePattern();

        [GeneratedRegex(@"beginbfchar(.*?)endbfchar", RegexOptions.Singleline, 2000)]
        private static partial Regex CharSection();

        [GeneratedRegex(@"<([0-9A-Fa-f]{1,8})>\s*<([0-9A-Fa-f]{1,64})>", RegexOptions.None, 2000)]
        private static partial Regex CharPair();

        [GeneratedRegex(@"beginbfrange(.*?)endbfrange", RegexOptions.Singleline, 2000)]
        private static partial Regex RangeSection();

        [GeneratedRegex(@"<([0-9A-Fa-f]{1,8})>\s*<([0-9A-Fa-f]{1,8})>\s*(?:<([0-9A-Fa-f]{1,64})>|\[(.*?)\])", RegexOptions.Singleline, 2000)]
        private static partial Regex RangeItem();

        [GeneratedRegex(@"<([0-9A-Fa-f]{1,64})>", RegexOptions.None, 2000)]
        private static partial Regex HexItem();
    }

    // Só lê: percorre os operadores de texto e ignora todo o resto, sem interpretar nada como instrução.
    private static class ContentText
    {
        public static void Extract(byte[] content, Decoder decoder, StringBuilder sink, int maxChars)
        {
            var operands = new List<object>();
            var position = 0;
            while (position < content.Length && sink.Length < maxChars)
            {
                var token = Next(content, ref position);
                switch (token)
                {
                    case null:
                        return;
                    case Op op:
                        Apply(op.Name, operands, decoder, sink);
                        if (op.Name == "ID") SkipInlineImage(content, ref position);
                        operands.Clear();
                        break;
                    default:
                        if (operands.Count < 64) operands.Add(token);
                        break;
                }
            }
        }

        private sealed record Op(string Name);

        private static void Apply(string op, List<object> operands, Decoder decoder, StringBuilder sink)
        {
            switch (op)
            {
                case "Tj":
                    if (operands.LastOrDefault() is byte[] one) sink.Append(decoder.Decode(one));
                    break;
                case "'":
                case "\"":
                    NewLine(sink);
                    if (operands.LastOrDefault() is byte[] next) sink.Append(decoder.Decode(next));
                    break;
                case "TJ":
                    if (operands.LastOrDefault() is List<object> items)
                        foreach (var item in items)
                        {
                            if (item is byte[] bytes) sink.Append(decoder.Decode(bytes));
                            else if (item is double gap && gap < -250 && sink.Length > 0 && sink[^1] != ' ' && sink[^1] != '\n') sink.Append(' ');
                        }
                    break;
                case "T*":
                case "ET":
                case "Tm":
                    NewLine(sink);
                    break;
                case "Td":
                case "TD":
                    if (operands.Count >= 2 && operands[^1] is double ty && ty != 0) NewLine(sink);
                    else if (sink.Length > 0 && sink[^1] != ' ' && sink[^1] != '\n') sink.Append(' ');
                    break;
            }
        }

        private static void NewLine(StringBuilder sink)
        {
            if (sink.Length > 0 && sink[^1] != '\n') sink.Append('\n');
        }

        private static void SkipInlineImage(byte[] content, ref int position)
        {
            while (position < content.Length - 2)
            {
                if (content[position] == (byte)'E' && content[position + 1] == (byte)'I' && (position == 0 || IsSpace(content[position - 1]))
                    && (position + 2 >= content.Length || IsSpace(content[position + 2])))
                {
                    position += 2;
                    return;
                }
                position++;
            }
            position = content.Length;
        }

        private static bool IsSpace(byte b) => b is 0 or 9 or 10 or 12 or 13 or 32;

        private static bool IsDelimiter(byte b) => b is (byte)'(' or (byte)')' or (byte)'<' or (byte)'>' or (byte)'[' or (byte)']' or (byte)'{' or (byte)'}' or (byte)'/' or (byte)'%';

        // Devolve byte[] (cadeia), double, string (nome), List<object> (vetor), Op (operador) ou nulo no fim.
        private static object? Next(byte[] data, ref int position)
        {
            while (position < data.Length)
            {
                var b = data[position];
                if (IsSpace(b)) { position++; continue; }
                if (b == (byte)'%')
                {
                    while (position < data.Length && data[position] is not (10 or 13)) position++;
                    continue;
                }
                break;
            }
            if (position >= data.Length) return null;

            var c = data[position];
            if (c == (byte)'(') return Literal(data, ref position);
            if (c == (byte)'<')
            {
                if (position + 1 < data.Length && data[position + 1] == (byte)'<')
                {
                    position += 2;
                    SkipDictionary(data, ref position);
                    return new Op("<<>>");
                }
                return Hex(data, ref position);
            }
            if (c == (byte)'[') return Array(data, ref position);
            if (c == (byte)'/')
            {
                var from = ++position;
                while (position < data.Length && !IsSpace(data[position]) && !IsDelimiter(data[position])) position++;
                return Encoding.Latin1.GetString(data, from, position - from);
            }
            if (c is (byte)']' or (byte)'>' or (byte)')' or (byte)'{' or (byte)'}')
            {
                position++;
                return new Op("");
            }

            var start = position;
            while (position < data.Length && !IsSpace(data[position]) && !IsDelimiter(data[position])) position++;
            var word = Encoding.Latin1.GetString(data, start, position - start);
            return double.TryParse(word, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var number)
                ? number
                : new Op(word);
        }

        private static void SkipDictionary(byte[] data, ref int position)
        {
            var depth = 1;
            while (position < data.Length && depth > 0)
            {
                if (data[position] == (byte)'<' && position + 1 < data.Length && data[position + 1] == (byte)'<') { depth++; position += 2; }
                else if (data[position] == (byte)'>' && position + 1 < data.Length && data[position + 1] == (byte)'>') { depth--; position += 2; }
                else position++;
            }
        }

        private static List<object> Array(byte[] data, ref int position)
        {
            position++;
            var items = new List<object>();
            while (position < data.Length && items.Count < 10_000)
            {
                var item = Next(data, ref position);
                if (item is null) break;
                if (item is Op { Name: "" } && position > 0 && data[position - 1] == (byte)']') break;
                if (item is Op) continue;
                items.Add(item);
            }
            return items;
        }

        private static byte[] Literal(byte[] data, ref int position)
        {
            position++;
            var depth = 1;
            var bytes = new List<byte>();
            while (position < data.Length)
            {
                var b = data[position++];
                if (b == (byte)'\\' && position < data.Length)
                {
                    var e = data[position++];
                    switch (e)
                    {
                        case (byte)'n': bytes.Add(10); break;
                        case (byte)'r': bytes.Add(13); break;
                        case (byte)'t': bytes.Add(9); break;
                        case (byte)'b': bytes.Add(8); break;
                        case (byte)'f': bytes.Add(12); break;
                        case (byte)'\r': if (position < data.Length && data[position] == (byte)'\n') position++; break;
                        case (byte)'\n': break;
                        case >= (byte)'0' and <= (byte)'7':
                            var value = e - '0';
                            for (var i = 0; i < 2 && position < data.Length && data[position] is >= (byte)'0' and <= (byte)'7'; i++) value = value * 8 + (data[position++] - '0');
                            bytes.Add((byte)(value & 0xFF));
                            break;
                        default: bytes.Add(e); break;
                    }
                    continue;
                }
                if (b == (byte)'(') depth++;
                else if (b == (byte)')' && --depth == 0) break;
                if (bytes.Count < 1_000_000) bytes.Add(b);
            }
            return [.. bytes];
        }

        private static byte[] Hex(byte[] data, ref int position)
        {
            position++;
            var digits = new StringBuilder();
            while (position < data.Length && data[position] != (byte)'>')
            {
                var c = (char)data[position++];
                if (Uri.IsHexDigit(c) && digits.Length < 2_000_000) digits.Append(c);
            }
            position++;
            if (digits.Length % 2 == 1) digits.Append('0');
            return Convert.FromHexString(digits.ToString());
        }
    }
}
