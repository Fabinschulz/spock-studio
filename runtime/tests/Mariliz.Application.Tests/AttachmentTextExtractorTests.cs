using System.Diagnostics;
using System.Text;
using Mariliz.Application.Integrations;
using Mariliz.Application.Tests.Support;

namespace Mariliz.Application.Tests;

// EP-10: a extração de texto de anexos roda sem modelo, nunca executa o conteúdo e recusa o que é hostil com um motivo estruturado.
public sealed class AttachmentTextExtractorTests
{
    private const string Secret = "ghp_abcdefghijklmnopqrstuvwxyz0123456789";

    private static TextExtraction Text(string content, string mime = "text/plain") => AttachmentTextExtractor.Extract(mime, Encoding.UTF8.GetBytes(content));

    // ---------- texto ----------

    [Theory]
    [InlineData("text/plain")]
    [InlineData("text/markdown")]
    [InlineData("text/csv")]
    [InlineData("application/json")]
    public void Arquivos_de_texto_sao_lidos_como_estao(string mime)
    {
        var result = Text("linha um\nlinha dois", mime);

        Assert.Null(result.Code);
        Assert.Equal("linha um\nlinha dois", result.Text);
        Assert.False(result.Truncated);
    }

    [Fact]
    public void Latin1_antigo_e_lido_e_byte_nulo_e_recusado()
    {
        var latin = AttachmentTextExtractor.Extract("text/plain", Encoding.Latin1.GetBytes("ação de cobrança"));
        var binary = AttachmentTextExtractor.Extract("text/plain", [0x41, 0x00, 0x42, 0x43]);

        Assert.Equal("ação de cobrança", latin.Text);
        Assert.Equal(InsightCodes.TextNotText, binary.Code);
        Assert.Null(binary.Text);
    }

    [Fact]
    public void Arquivo_vazio_ou_so_com_espacos_diz_que_esta_vazio()
    {
        Assert.Equal(InsightCodes.TextEmpty, Text("  \n\n  ").Code);
        Assert.Equal(InsightCodes.TextEmpty, Text("").Code);
    }

    [Fact]
    public void Texto_longo_e_cortado_no_teto_e_diz_que_foi_cortado()
    {
        var result = Text(new string('a', AttachmentTextExtractor.MaxStoredChars + 500));

        Assert.True(result.Truncated);
        Assert.Equal(AttachmentTextExtractor.MaxStoredChars, result.Text!.Length);
        Assert.Equal(AttachmentTextExtractor.MaxStoredChars + 500, result.Chars);
    }

    [Fact]
    public void Segredo_no_texto_e_mascarado_antes_de_guardar_e_contado()
    {
        var result = Text($"normal\ntoken = {Secret}\nfim");

        Assert.DoesNotContain(Secret, result.Text);
        Assert.Contains("normal", result.Text);
        Assert.Equal(1, result.SecretsMasked);
    }

    [Fact]
    public void Segredo_no_limite_do_corte_nao_sobra_pela_metade()
    {
        var padding = new string('x', AttachmentTextExtractor.MaxStoredChars - 10);
        var result = Text($"{padding}\npassword = {Secret}\n");

        Assert.DoesNotContain(Secret[..20], result.Text);
        Assert.True(result.SecretsMasked >= 1);
    }

    [Fact]
    public void Tipo_sem_leitor_e_recusado_com_motivo()
    {
        var result = AttachmentTextExtractor.Extract("application/zip", [1, 2, 3]);

        Assert.Equal(InsightCodes.TypeUnsupported, result.Code);
        Assert.False(AttachmentTextExtractor.Reads("image/png"));
        Assert.True(AttachmentTextExtractor.Reads("application/pdf"));
    }

    // ---------- PDF ----------

    [Fact]
    public void Pdf_simples_devolve_o_texto_e_as_paginas()
    {
        var pdf = PdfFixtures.Pdf(["BT /F1 12 Tf 72 700 Td (Pedido 123 criado) Tj ET", "BT /F1 12 Tf 72 700 Td (Segunda pagina) Tj ET"]);

        var result = AttachmentTextExtractor.Extract("application/pdf", pdf);

        Assert.Null(result.Code);
        Assert.Contains("Pedido 123 criado", result.Text);
        Assert.Contains("Segunda pagina", result.Text);
        Assert.Equal(2, result.Pages);
    }

    [Fact]
    public void Pdf_com_fluxo_comprimido_e_lido()
    {
        var result = AttachmentTextExtractor.Extract("application/pdf", PdfFixtures.Single("Texto comprimido", flate: true));

        Assert.Null(result.Code);
        Assert.Contains("Texto comprimido", result.Text);
    }

    [Fact]
    public void Pdf_com_escapes_e_kerning_junta_o_texto()
    {
        var content = "BT /F1 12 Tf 72 700 Td [(Ol) -20 (\\341 mundo \\(ok\\))] TJ ET";

        var result = AttachmentTextExtractor.Extract("application/pdf", PdfFixtures.Pdf([content]));

        Assert.Null(result.Code);
        Assert.Contains("Olá mundo (ok)", result.Text);
    }

    [Fact]
    public void Pdf_com_tabela_de_caracteres_ToUnicode_decodifica_as_letras()
    {
        var cmap = "/CIDInit /ProcSet findresource begin 12 dict begin begincmap\n1 begincodespacerange <0000> <FFFF> endcodespacerange\n" +
                   "2 beginbfchar <0001> <0048> <0002> <0069> endbfchar\nendcmap end end";

        var result = AttachmentTextExtractor.Extract("application/pdf", PdfFixtures.Pdf(["BT /F1 12 Tf 72 700 Td <00010002> Tj ET"], toUnicode: cmap));

        Assert.Null(result.Code);
        Assert.Contains("Hi", result.Text);
    }

    [Fact]
    public void Pdf_sem_camada_de_texto_diz_que_nao_tem_texto_e_nao_inventa()
    {
        var scanned = PdfFixtures.Pdf(["q 612 0 0 792 0 0 cm /Im1 Do Q"]);

        var result = AttachmentTextExtractor.Extract("application/pdf", scanned);

        Assert.Equal(InsightCodes.PdfNoText, result.Code);
        Assert.Null(result.Text);
    }

    [Fact]
    public void Pdf_criptografado_e_recusado()
    {
        var result = AttachmentTextExtractor.Extract("application/pdf", PdfFixtures.Pdf(["BT (x) Tj ET"], trailerExtra: "/Encrypt 5 0 R"));

        Assert.Equal(InsightCodes.PdfEncrypted, result.Code);
    }

    [Theory]
    [InlineData("não é pdf")]
    [InlineData("%PDF-1.4\n1 0 obj\n<< /Length 99 >>\nstream\nBT (corta no meio")]
    public void Pdf_malformado_ou_truncado_devolve_motivo_e_nao_levanta(string content)
    {
        var result = AttachmentTextExtractor.Extract("application/pdf", Encoding.Latin1.GetBytes(content));

        Assert.NotNull(result.Code);
        Assert.Null(result.Text);
    }

    [Fact]
    public void Bomba_de_descompressao_e_recusada_rapido_sem_estourar_a_memoria()
    {
        // 40 MB de zeros comprimem em poucos KB: o leitor tem de parar no teto de bytes inflados.
        var zeros = PdfFixtures.Deflate(new byte[40 * 1024 * 1024]);
        var stream = new MemoryStream();
        stream.Write(Encoding.Latin1.GetBytes($"%PDF-1.4\n1 0 obj\n<< /Length {zeros.Length} /Filter /FlateDecode >>\nstream\n"));
        stream.Write(zeros);
        stream.Write(Encoding.Latin1.GetBytes("\nendstream\nendobj\n%%EOF"));

        var clock = Stopwatch.StartNew();
        var result = AttachmentTextExtractor.Extract("application/pdf", stream.ToArray());

        Assert.NotNull(result.Code);
        Assert.Null(result.Text);
        Assert.True(clock.Elapsed < TimeSpan.FromSeconds(15), $"levou {clock.Elapsed}");
    }

    [Fact]
    public void Pdf_com_fluxos_demais_e_recusado_como_complexo()
    {
        var many = Enumerable.Range(0, 5200).Select(_ => "BT (a) Tj ET");

        var result = AttachmentTextExtractor.Extract("application/pdf", PdfFixtures.Pdf(many));

        Assert.NotNull(result.Code);
    }

    [Fact]
    public void Pdf_com_javascript_e_acao_de_abertura_e_apenas_lido_como_dado()
    {
        var pdf = PdfFixtures.Pdf(["BT /F1 12 Tf 72 700 Td (Conteudo visivel) Tj ET"], trailerExtra: "/OpenAction << /S /JavaScript /JS (app.alert('x')) >>");

        var result = AttachmentTextExtractor.Extract("application/pdf", pdf);

        Assert.Null(result.Code);
        Assert.Contains("Conteudo visivel", result.Text);
        Assert.DoesNotContain("app.alert", result.Text);
    }

    [Fact]
    public void Segredo_dentro_do_pdf_e_mascarado()
    {
        var result = AttachmentTextExtractor.Extract("application/pdf", PdfFixtures.Single($"api_key = {Secret}"));

        Assert.DoesNotContain(Secret, result.Text ?? "");
    }
}
