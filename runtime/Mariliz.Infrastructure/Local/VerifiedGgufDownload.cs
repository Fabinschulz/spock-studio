using System.Security.Cryptography;
using Mariliz.Application.Execution;
using Mariliz.Application.Models.Local;

namespace Mariliz.Infrastructure.Local;

// Baixa o blob pinado do registry Ollama para .partial e só renomeia se tamanho e sha256 baterem.
public static class VerifiedGgufDownload
{
    public static async Task DownloadAsync(
        LocalModelSpec spec,
        string targetPath,
        IProgress<LocalPullProgress> progress,
        HttpMessageHandler? handler,
        CancellationToken ct)
    {
        var partial = targetPath + ".partial";
        Directory.CreateDirectory(Path.GetDirectoryName(targetPath)!);
        if (File.Exists(partial)) File.Delete(partial);

        using var http = handler is null ? new HttpClient() : new HttpClient(handler, disposeHandler: false);
        http.Timeout = Timeout.InfiniteTimeSpan;

        try
        {
            using var response = await http.GetAsync(LocalModelCatalog.BlobUrl(spec), HttpCompletionOption.ResponseHeadersRead, ct);
            if (!response.IsSuccessStatusCode)
                throw new EngineException("LOCAL_MODEL_PULL_FAILED", $"O registry de modelos respondeu HTTP {(int)response.StatusCode}.");

            await using var input = await response.Content.ReadAsStreamAsync(ct);
            await using var output = new FileStream(partial, FileMode.CreateNew, FileAccess.Write, FileShare.None, 82_192, FileOptions.Asynchronous);
            using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            var buffer = new byte[82_192];
            long completed = 0;
            while (true)
            {
                var read = await input.ReadAsync(buffer.AsMemory(0, buffer.Length), ct);
                if (read == 0) break;
                completed += read;
                if (completed > spec.SizeBytes)
                    throw new EngineException("LOCAL_MODEL_INTEGRITY", "Arquivo do modelo não confere (integridade). Download descartado.");
                hash.AppendData(buffer, 0, read);
                await output.WriteAsync(buffer.AsMemory(0, read), ct);
                progress.Report(new LocalPullProgress("downloading", completed, spec.SizeBytes));
            }

            await output.FlushAsync(ct);
            var digest = Convert.ToHexString(hash.GetHashAndReset()).ToLowerInvariant();
            if (completed != spec.SizeBytes || !string.Equals(digest, spec.Digest, StringComparison.OrdinalIgnoreCase))
                throw new EngineException("LOCAL_MODEL_INTEGRITY", "Arquivo do modelo não confere (integridade). Download descartado.");

            if (File.Exists(targetPath)) File.Delete(targetPath);
            File.Move(partial, targetPath);
            progress.Report(new LocalPullProgress("success", spec.SizeBytes, spec.SizeBytes));
        }
        catch
        {
            try { if (File.Exists(partial)) File.Delete(partial); } catch (IOException) { /* best effort */ }
            throw;
        }
    }
}
