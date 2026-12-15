using System.Text.RegularExpressions;

namespace Mariliz.Application.Models.Local;

public static class LlamaGpuKinds
{
    public const string Software = "software";
    public const string Dedicated = "dedicated";
    public const string Integrated = "integrated";
    public const string Unknown = "unknown";
}

public sealed record LlamaGpuDevice(string Id, string Name, string Kind, long TotalBytes, long FreeBytes);

// RF-015: parseia a saída de --list-devices e escolhe a GPU dedicada quando há kinds mistos.
public static partial class LlamaGpuDevices
{
    private static readonly (string Kind, Regex Pattern)[] KindRules =
    [
        (LlamaGpuKinds.Software, SoftwarePattern()),
        (LlamaGpuKinds.Dedicated, DedicatedPattern()),
        (LlamaGpuKinds.Integrated, IntegratedPattern())
    ];

    private static readonly Dictionary<string, int> KindRank = new(StringComparer.Ordinal)
    {
        [LlamaGpuKinds.Dedicated] = 3,
        [LlamaGpuKinds.Unknown] = 2,
        [LlamaGpuKinds.Integrated] = 1,
        [LlamaGpuKinds.Software] = 0
    };

    [GeneratedRegex(@"^[A-Za-z][A-Za-z0-9_]{0,23}$", RegexOptions.CultureInvariant)]
    private static partial Regex DeviceId();

    [GeneratedRegex(@"^([A-Za-z][A-Za-z0-9_]{0,23})(?:,([A-Za-z][A-Za-z0-9_]{0,23})){0,3}$", RegexOptions.CultureInvariant)]
    private static partial Regex DeviceList();

    [GeneratedRegex(@"^\s*([A-Za-z][A-Za-z0-9_]{0,23}):\s*(.*?)\s*\((\d+) MiB, (\d+) MiB free\)\s*$", RegexOptions.CultureInvariant)]
    private static partial Regex DeviceLine();

    [GeneratedRegex(@"llvmpipe|lavapipe|swiftshader|software|microsoft basic", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex SoftwarePattern();

    [GeneratedRegex(@"nvidia|geforce|\brtx\b|\bgtx\b|quadro|tesla|radeon (rx|pro)|\barc\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex DedicatedPattern();

    [GeneratedRegex(@"intel|\buhd\b|\biris\b|radeon\(tm\) graphics|radeon graphics|vega|integrated", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex IntegratedPattern();

    public static bool IsSafeDeviceList(string? device) =>
        !string.IsNullOrEmpty(device) && DeviceList().IsMatch(device);

    public static string KindOf(string name)
    {
        foreach (var (kind, pattern) in KindRules)
            if (pattern.IsMatch(name)) return kind;
        return LlamaGpuKinds.Unknown;
    }

    public static IReadOnlyList<LlamaGpuDevice> Parse(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return [];
        var devices = new List<LlamaGpuDevice>();
        foreach (var line in text.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries))
        {
            var match = DeviceLine().Match(line);
            if (!match.Success) continue;
            var id = match.Groups[1].Value;
            if (!DeviceId().IsMatch(id)) continue;
            var total = long.Parse(match.Groups[3].Value) * 1024L * 1024L;
            if (total <= 0) continue;
            var free = Math.Max(0, long.Parse(match.Groups[4].Value) * 1024L * 1024L);
            var name = Regex.Replace(match.Groups[2].Value, @"\s+", " ").Trim();
            if (name.Length > 80) name = name[..80];
            devices.Add(new LlamaGpuDevice(id, name, KindOf(name), total, free));
            if (devices.Count >= 8) break;
        }

        return devices;
    }

    // Com GPUs de kinds diferentes, nomeia só as do melhor kind; senão o motor decide sozinho.
    public static string? Recommend(IReadOnlyList<LlamaGpuDevice> devices)
    {
        if (devices.Count < 2) return null;
        var best = devices.Max(device => KindRank[device.Kind]);
        if (devices.All(device => KindRank[device.Kind] == best)) return null;
        var chosen = devices.Where(device => KindRank[device.Kind] == best).Take(4).Select(device => device.Id);
        return string.Join(',', chosen);
    }
}
