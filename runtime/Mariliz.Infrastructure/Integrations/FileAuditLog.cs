using System.Globalization;
using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Mariliz.Application.Execution;
using Mariliz.Application.Integrations;
using Mariliz.Application.Ports;

namespace Mariliz.Infrastructure.Integrations;

// Só acrescenta. Toda gravação (e o giro) passa pela trava audit.write.lock. Ao passar do tamanho da política, o arquivo ativo (audit.ndjson) é renomeado para audit.<primeira linha>.ndjson e um novo
// começa: o nome carrega o número da primeira linha para que a linha citada em outros registros nunca mude de lugar. Sai o rodado mais
// antigo quando passa do limite; o mais novo fica sempre, porque é dele que a numeração continua.
public sealed partial class FileAuditLog(string dataRoot, IClock clock, AuditRotationPolicy? policy = null) : IAuditLog, IAuditReader
{
    // A numeração é a do conjunto de arquivos: o que é lido são as últimas MaxLines linhas dele.
    public const int MaxLines = 100_000;
    private const int WriteAttempts = 5;
    private const int ReadAttempts = 4;
    private const int GateAttempts = 150;

    private readonly object _gate = new();
    private readonly AuditRotationPolicy _policy = policy ?? AuditRotationPolicy.FromEnvironment(Environment.GetEnvironmentVariable);
    private string FilePath => Path.Combine(dataRoot, "audit.ndjson");
    private string LockPath => Path.Combine(dataRoot, "audit.write.lock");

    [GeneratedRegex(@"^audit\.(\d{1,9})\.ndjson$", RegexOptions.CultureInvariant)]
    private static partial Regex SegmentName();

    public IReadOnlyList<AuditRecord> ReadAll()
    {
        lock (_gate)
        {
            // Outro processo pode girar ou podar enquanto lemos: se o conjunto de arquivos mudou no meio, lê de novo.
            List<AuditRecord> records = [];
            for (var attempt = 1; attempt <= ReadAttempts; attempt++)
            {
                var before = Segments();
                records = Read(before);
                if (Segments().Select(segment => segment.First).SequenceEqual(before.Select(segment => segment.First))) break;
            }
            return records;
        }
    }

    public void Record(string action, JsonObject detail)
    {
        var line = new JsonObject { ["at"] = EventStamp.Format(clock.UtcNow), ["action"] = action, ["detail"] = detail.DeepClone() };
        lock (_gate)
        {
            try
            {
                Directory.CreateDirectory(dataRoot);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                ReportLost(ex);
                return;
            }

            // O servidor MCP de cada IDE grava no mesmo arquivo que o aplicativo. No Linux e no macOS o .NET anexa com um deslocamento
            // próprio e sem trava, então dois processos gravando ao mesmo tempo se sobrescrevem; por isso toda gravação passa pela trava
            // de arquivo, que também deixa o giro sem escritor no meio. No Windows o arquivo aberto já se serializa, e a trava é redundante.
            using var write = AcquireWriteGate();
            for (var attempt = 1; ; attempt++)
            {
                try
                {
                    File.AppendAllText(FilePath, line.ToJsonString() + "\n", new UTF8Encoding(false));
                    break;
                }
                catch (IOException) when (attempt < WriteAttempts)
                {
                    Thread.Sleep(20 * attempt);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    ReportLost(ex);
                    return;
                }
            }
            if (write is not null) RotateIfNeeded();
        }
    }

    // A trilha não pode derrubar a operação que ela registra; quem hospeda o motor fica sabendo pelo stderr.
    private static void ReportLost(Exception ex) => Console.Error.WriteLine($"Não foi possível gravar a auditoria ({ex.GetType().Name}).");

    // Cada gravação dura microssegundos, então esperar a vez é rápido. Sem conseguir a trava (outro processo preso, pasta sem permissão),
    // grava mesmo assim: perder o isolamento é melhor do que perder a linha, e o giro fica para quando a trava vier.
    private FileStream? AcquireWriteGate()
    {
        for (var attempt = 0; attempt < GateAttempts; attempt++)
        {
            try
            {
                return new FileStream(LockPath, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
            }
            catch (IOException)
            {
                Thread.Sleep(Math.Min(20, 1 + attempt));
            }
            catch (UnauthorizedAccessException)
            {
                return null;
            }
        }
        return null;
    }

    // A linha já foi gravada: girar é um favor. Arquivo aberto por quem lê sem permitir renomear (o Windows) só adia para a próxima gravação.
    private void RotateIfNeeded()
    {
        try
        {
            var active = new FileInfo(FilePath);
            if (!active.Exists || active.Length < _policy.MaxBytes) return;

            var segments = Segments();
            var first = segments.Count == 0 ? 1 : segments[^1].First + ReadLines(segments[^1].Path).Length;
            var target = Path.Combine(dataRoot, $"audit.{first.ToString(CultureInfo.InvariantCulture)}.ndjson");
            if (File.Exists(target)) return;
            File.Move(FilePath, target);

            var excess = segments.Count + 1 - Math.Max(1, _policy.KeepFiles);
            foreach (var old in segments.Take(Math.Max(0, excess))) File.Delete(old.Path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Fica para a próxima gravação.
        }
    }

    private List<Segment> Segments()
    {
        if (!Directory.Exists(dataRoot)) return [];
        var found = new List<Segment>();
        foreach (var path in Directory.EnumerateFiles(dataRoot, "audit.*.ndjson"))
            if (SegmentName().Match(Path.GetFileName(path)) is { Success: true } match)
                found.Add(new Segment(int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture), path));
        found.Sort((a, b) => a.First.CompareTo(b.First));
        return found;
    }

    private List<AuditRecord> Read(List<Segment> segments)
    {
        // Do mais novo para o mais antigo, parando quando já há linhas de sobra: ler a trilha não cresce com a retenção.
        var blocks = new List<(int First, string[] Lines)>();
        var lastLines = segments.Count == 0 ? [] : ReadLines(segments[^1].Path);
        var activeFirst = segments.Count == 0 ? 1 : segments[^1].First + lastLines.Length;
        blocks.Add((activeFirst, ReadLines(FilePath)));
        if (segments.Count > 0) blocks.Add((segments[^1].First, lastLines));
        var total = blocks.Sum(block => block.Lines.Length);
        for (var index = segments.Count - 2; index >= 0 && total < MaxLines; index--)
        {
            var lines = ReadLines(segments[index].Path);
            blocks.Add((segments[index].First, lines));
            total += lines.Length;
        }

        var records = new List<AuditRecord>();
        var skip = Math.Max(0, total - MaxLines);
        foreach (var (first, lines) in Enumerable.Reverse(blocks))
        {
            for (var index = 0; index < lines.Length; index++)
            {
                if (skip > 0) { skip--; continue; }
                if (Parse(lines[index], first + index) is { } record) records.Add(record);
            }
        }
        return records;
    }

    // Aberto sem exclusividade: o processo que grava e o que gira o arquivo não ficam travados por quem lê.
    private static string[] ReadLines(string path)
    {
        try
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var reader = new StreamReader(stream, Encoding.UTF8);
            var lines = new List<string>();
            while (reader.ReadLine() is { } text) lines.Add(text);
            return [.. lines];
        }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
        {
            return [];
        }
    }

    private static AuditRecord? Parse(string text, int number)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        try
        {
            if (JsonNode.Parse(text) is not JsonObject line
                || line["action"]?.GetValue<string>() is not { } action
                || !DateTimeOffset.TryParse(line["at"]?.GetValue<string>(), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var at))
                return null;
            return new AuditRecord(number, at, action, line["detail"] as JsonObject ?? new JsonObject());
        }
        catch (Exception ex) when (ex is System.Text.Json.JsonException or InvalidOperationException or FormatException)
        {
            // Uma linha ilegível (corte no meio de uma escrita, por exemplo) não impede de ler as outras.
            return null;
        }
    }

    private sealed record Segment(int First, string Path);
}
