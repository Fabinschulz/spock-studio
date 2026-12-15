using System.Text.RegularExpressions;

namespace Mariliz.Application.Models.Local;

// Passos da ladder GPU → contexto menor → CPU (RF-010 Kaivor). O rótulo "cpu" cobre
// contexto pleno e reduzido: aprender "cpu" salta direto para a primeira tentativa em CPU.
public static class LlamaStartSteps
{
    public const string Gpu = "gpu";
    public const string GpuSmallContext = "gpu-small-context";
    public const string Cpu = "cpu";

    public static readonly string[] All = [Gpu, GpuSmallContext, Cpu];

    public static bool IsKnown(string? step) =>
        All.Any(known => string.Equals(known, step, StringComparison.Ordinal));
}

public sealed record LlamaStartProfile(string Label, string GpuLayers, int ContextSize, string? Device = null);

// Perfis de arranque e detecção de falha recuperável (memória/GPU), puro e testável.
public static partial class LlamaStartLadder
{
    public const int FallbackContextSize = 4096;
    public const string AutoGpuOffload = "auto";

    [GeneratedRegex(
        @"failed to create context|out of memory|failed to allocate|insufficient memory|device memory|kv cache|unable to allocate|ErrorOutOfDeviceMemory|vk::|\bvk[a-z]+: |VUID-|failed to fit params",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex RetryableFailure();

    public static IReadOnlyList<LlamaStartProfile> Profiles(
        int contextSize,
        string? startStep = null,
        bool cpuOnly = false,
        string? device = null)
    {
        var requested = contextSize > 0 ? contextSize : 16_384;
        var gpuDevice = LlamaGpuDevices.IsSafeDeviceList(device) ? device : null;
        if (cpuOnly)
            return [new LlamaStartProfile(LlamaStartSteps.Cpu, "0", requested)];

        var profiles = new List<LlamaStartProfile>
        {
            new(LlamaStartSteps.Gpu, AutoGpuOffload, requested, gpuDevice)
        };
        if (requested > FallbackContextSize)
            profiles.Add(new(LlamaStartSteps.GpuSmallContext, AutoGpuOffload, FallbackContextSize, gpuDevice));
        profiles.Add(new(LlamaStartSteps.Cpu, "0", requested));
        if (requested > FallbackContextSize)
            profiles.Add(new(LlamaStartSteps.Cpu, "0", FallbackContextSize));

        if (!LlamaStartSteps.IsKnown(startStep))
            return profiles;

        var first = profiles.FindIndex(profile =>
            string.Equals(profile.Label, startStep, StringComparison.Ordinal));
        return first <= 0 ? profiles : profiles.GetRange(first, profiles.Count - first);
    }

    public static bool IsRetryableFailure(string? stderr) =>
        !string.IsNullOrEmpty(stderr) && RetryableFailure().IsMatch(stderr);
}
