namespace Mariliz.Application.Integrations;

public static class InsightKinds
{
    /// <summary>Texto lido do arquivo por um leitor do motor, sem modelo: nada sai do computador.</summary>
    public const string Text = "text";

    /// <summary>Imagem lida por um modelo com visão: a imagem sai do computador para o provedor configurado.</summary>
    public const string Vision = "vision";
}

public static class InsightBasis
{
    public const string DeterministicExtraction = "deterministic_extraction";

    /// <summary>Um modelo leu a imagem: é uma interpretação, não um fato verificado.</summary>
    public const string ModelInterpretation = "model_interpretation";
}

public static class InsightStatuses
{
    public const string Ready = "ready";

    /// <summary>Não há o que entregar deste anexo, e o motivo vai em <see cref="AttachmentInsight.Code"/>.</summary>
    public const string Unavailable = "unavailable";
}

// Todo anexo sem leitura tem um destes motivos. Nunca silêncio, nunca o texto do provedor.
public static class InsightCodes
{
    public const string VisionUnavailable = "vision_unavailable";
    public const string ConfirmationRequired = "ATTACHMENT_CONFIRMATION_REQUIRED";
    public const string TargetChanged = "ATTACHMENT_VISION_TARGET_CHANGED";
    public const string NotDownloaded = "attachment_not_downloaded";
    public const string FileMissing = "attachment_file_missing";
    public const string FileChanged = "attachment_file_changed";
    public const string TypeUnsupported = "attachment_type_unsupported";
    public const string PdfEncrypted = "pdf_encrypted";
    public const string PdfMalformed = "pdf_malformed";
    public const string PdfNoText = "pdf_no_text_layer";
    public const string PdfUnsupportedEncoding = "pdf_unsupported_encoding";
    public const string PdfTooComplex = "pdf_too_complex";
    public const string TextNotText = "text_not_text";
    public const string TextEmpty = "text_empty";
    public const string ProviderRateLimited = "provider_rate_limited";
    public const string ProviderTimeout = "provider_timeout";
    public const string ProviderUnavailable = "provider_unavailable";
    public const string ProviderAuthFailed = "provider_auth_failed";
    public const string InvalidOutput = "vision_invalid_output";

    public static string Reason(string code) => code switch
    {
        VisionUnavailable => "Nenhum modelo configurado lê imagens. O anexo segue só com os metadados; configure um modelo com visão em Modelos para interpretá-lo.",
        NotDownloaded => "O anexo ainda não foi baixado: prepare o ticket para baixá-lo.",
        FileMissing => "O arquivo baixado não está mais na pasta do Spock: prepare o ticket de novo.",
        FileChanged => "O arquivo no disco não confere com o registro do download (o conteúdo mudou): prepare o ticket de novo.",
        TypeUnsupported => "Este tipo de arquivo não tem leitor: o Spock lê imagem (por modelo, com a sua confirmação), PDF com texto, texto, markdown, CSV, JSON e log.",
        PdfEncrypted => "O PDF é protegido por senha: o Spock não o abre.",
        PdfMalformed => "O PDF está malformado ou truncado e não pôde ser lido com segurança.",
        PdfNoText => "O PDF não tem camada de texto (provavelmente é uma digitalização): o Spock não faz OCR.",
        PdfTooComplex => "O PDF passou dos limites de leitura (fluxos demais, descompressão grande demais ou tempo esgotado) e foi recusado por segurança.",
        PdfUnsupportedEncoding => "O texto do PDF usa fontes que o leitor do Spock não decodifica (fontes compostas sem mapa de caracteres): o texto não pôde ser recuperado.",
        TextNotText => "O arquivo não é texto legível.",
        TextEmpty => "O arquivo não tem texto.",
        ProviderRateLimited => "O provedor limitou o uso agora. Tente de novo em instantes.",
        ProviderTimeout => "O modelo não respondeu no prazo.",
        ProviderUnavailable => "O modelo não pôde ser contactado ou estava indisponível.",
        ProviderAuthFailed => "O provedor recusou a chave. Confira a conexão em Modelos.",
        InvalidOutput => "O modelo respondeu fora do formato esperado e a resposta foi descartada.",
        ConfirmationRequired => "Interpretar a imagem a envia ao provedor do modelo. Confirme na tela antes de continuar.",
        TargetChanged => "O modelo que leria a imagem mudou desde que você viu o aviso. Confira o destino e confirme de novo.",
        _ => "Anexo sem leitura."
    };
}

/// <param name="Text">O texto, já com os segredos mascarados e o teto aplicado.</param>
/// <param name="Pages">Páginas lidas (PDF); zero nos demais.</param>
/// <param name="Chars">Caracteres do texto extraído antes do teto.</param>
public sealed record AttachmentTextExcerpt(string Text, int Pages, int Chars, bool Truncated);

public sealed record VisionComponent(string Name, string Kind, string? Text);

public sealed record VisionField(string Label, string Type, string? Value);

/// <summary>O que o modelo disse ter visto, na forma fechada do prompt: nada de texto livre solto.</summary>
public sealed record VisionReading(
    string ScreenKind,
    IReadOnlyList<VisionComponent> Components,
    IReadOnlyList<VisionField> Fields,
    IReadOnlyList<string> States,
    IReadOnlyList<string> VisibleTexts,
    IReadOnlyList<string> Errors,
    IReadOnlyList<string> Flow,
    IReadOnlyList<string> Uncertainties);

/// <summary>
/// A leitura de um anexo, sempre presa ao ticket de origem, ao anexo (id, nome, hash) e ao método (extrator ou versão do prompt) e, na visão, ao
/// provedor e modelo. É o que o contexto da tarefa cita; nunca guarda a imagem nem o arquivo.
/// </summary>
/// <param name="Method">O extrator de texto (<c>text-extract.v1</c>) ou a versão do prompt de visão (<c>attachment-vision.v1</c>).</param>
/// <param name="Summary">Resumo curto para o contexto; só quando <see cref="Status"/> é <c>ready</c>.</param>
/// <param name="SecretsMasked">Quantos trechos com cara de segredo foram trocados por um marcador; o valor nunca é guardado.</param>
public sealed record AttachmentInsight(
    string Contract,
    string ProjectId,
    string Key,
    string AttachmentId,
    string AttachmentName,
    string AttachmentSha256,
    long Size,
    string MimeType,
    string Kind,
    string Basis,
    string Status,
    string? Code,
    string? Reason,
    string Method,
    string? Provider,
    string? Model,
    DateTimeOffset CreatedAt,
    string? Summary,
    AttachmentTextExcerpt? Text,
    VisionReading? Vision,
    int SecretsMasked)
{
    public const string ContractId = "attachment.insight.v1";

    /// <summary>A marca que acompanha a leitura onde quer que ela apareça: a de modelo nunca se passa por fato.</summary>
    public string Label => Basis == InsightBasis.ModelInterpretation
        ? "Interpretação por modelo, não é fato verificado"
        : "Texto extraído do arquivo, sem modelo";
}
