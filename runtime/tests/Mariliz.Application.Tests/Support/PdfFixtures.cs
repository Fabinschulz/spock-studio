using System.IO.Compression;
using System.Text;

namespace Mariliz.Application.Tests.Support;

// PDFs mínimos montados à mão nos testes: o que o leitor lê é o que o teste escreveu, nunca um arquivo de terceiros.
internal static class PdfFixtures
{
    public static byte[] Pdf(IEnumerable<string> pageContents, bool flate = false, string? toUnicode = null, string trailerExtra = "")
    {
        var body = new MemoryStream();
        void Write(string text) => body.Write(Encoding.Latin1.GetBytes(text));
        void Stream(string dict, byte[] data, bool compress)
        {
            var payload = compress ? Deflate(data) : data;
            Write($"<< /Length {payload.Length}{(compress ? " /Filter /FlateDecode" : "")}{dict} >>\nstream\n");
            body.Write(payload);
            Write("\nendstream\n");
        }

        Write("%PDF-1.4\n");
        var id = 1;
        foreach (var content in pageContents)
        {
            Write($"{id++} 0 obj\n<< /Type /Page /Parent 99 0 R >>\nendobj\n");
            Write($"{id++} 0 obj\n");
            Stream("", Encoding.Latin1.GetBytes(content), flate);
            Write("endobj\n");
        }
        if (toUnicode is not null)
        {
            Write($"{id++} 0 obj\n");
            Stream("", Encoding.Latin1.GetBytes(toUnicode), false);
            Write("endobj\n");
        }
        Write($"trailer\n<< /Root 1 0 R {trailerExtra} >>\n%%EOF\n");
        return body.ToArray();
    }

    public static byte[] Single(string text, bool flate = false) => Pdf([$"BT /F1 12 Tf 72 700 Td ({text}) Tj ET"], flate);

    public static byte[] Deflate(byte[] data)
    {
        using var output = new MemoryStream();
        using (var zlib = new ZLibStream(output, CompressionLevel.SmallestSize, true)) zlib.Write(data);
        return output.ToArray();
    }
}
