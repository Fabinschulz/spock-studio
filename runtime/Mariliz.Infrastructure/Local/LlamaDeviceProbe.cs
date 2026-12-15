using System.Diagnostics;
using System.Text;
using Mariliz.Application.Models.Local;

namespace Mariliz.Infrastructure.Local;

// Lista GPUs via `llama-server --list-devices` (sem shell, timeout curto). Cache até falhar de novo.
public sealed class LlamaDeviceProbe
{
    private readonly string? _binaryRoot;
    private readonly Func<string, string[], int, string?>? _run;
    private readonly object _gate = new();
    private IReadOnlyList<LlamaGpuDevice>? _cached;
    private DateTime? _failedAt;
    private static readonly TimeSpan RetryAfterFailure = TimeSpan.FromMinutes(2);

    public LlamaDeviceProbe(string? binaryRoot = null, Func<string, string[], int, string?>? run = null)
    {
        _binaryRoot = binaryRoot;
        _run = run;
    }

    public IReadOnlyList<LlamaGpuDevice> List()
    {
        lock (_gate)
        {
            if (_cached is not null) return _cached;
            if (_failedAt is { } failed && DateTime.UtcNow - failed < RetryAfterFailure) return [];

            try
            {
                var text = _run is not null
                    ? _run("llama-server", ["--list-devices"], 10_000)
                    : RunFromBinary();
                _cached = LlamaGpuDevices.Parse(text);
                return _cached;
            }
            catch
            {
                _failedAt = DateTime.UtcNow;
                return [];
            }
        }
    }

    public string? RecommendedDevice() => LlamaGpuDevices.Recommend(List());

    public void Reset()
    {
        lock (_gate)
        {
            _cached = null;
            _failedAt = null;
        }
    }

    private string? RunFromBinary()
    {
        var binary = LlamaBinary.FindServer(_binaryRoot)
            ?? throw new InvalidOperationException("Motor local ausente.");
        return RunProcess(binary, ["--list-devices"], 10_000);
    }

    private static string? RunProcess(string fileName, string[] args, int timeoutMs)
    {
        var start = new ProcessStartInfo
        {
            FileName = fileName,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            WorkingDirectory = Path.GetDirectoryName(fileName) ?? Environment.CurrentDirectory
        };
        ChildEnvironment.Apply(start.Environment, inheritedSecrets: null, explicitValues: null);
        foreach (var arg in args) start.ArgumentList.Add(arg);

        using var process = Process.Start(start)
            ?? throw new InvalidOperationException("Não foi possível listar os dispositivos do motor local.");
        var output = new StringBuilder();
        process.OutputDataReceived += (_, e) => { if (e.Data is not null) output.AppendLine(e.Data); };
        process.ErrorDataReceived += (_, e) => { if (e.Data is not null) output.AppendLine(e.Data); };
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();
        if (!process.WaitForExit(timeoutMs))
        {
            try { process.Kill(entireProcessTree: true); } catch (InvalidOperationException) { /* gone */ }
            throw new TimeoutException("list-devices");
        }

        return output.ToString();
    }
}
