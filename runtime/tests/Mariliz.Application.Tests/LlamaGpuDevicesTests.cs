using Mariliz.Application.Models.Local;
using Mariliz.Infrastructure.Local;

namespace Mariliz.Application.Tests;

public class LlamaGpuDevicesTests
{
    private const string SampleList = """
          Vulkan0: Intel(R) UHD Graphics (128 MiB, 100 MiB free)
          Vulkan1: NVIDIA GeForce RTX 3060 (12288 MiB, 11000 MiB free)
          CUDA0: something without memory
        """;

    [Fact]
    public void Parseia_so_gpus_com_memoria_e_classifica_o_kind()
    {
        var devices = LlamaGpuDevices.Parse(SampleList);

        Assert.Equal(2, devices.Count);
        Assert.Equal(("Vulkan0", LlamaGpuKinds.Integrated), (devices[0].Id, devices[0].Kind));
        Assert.Equal(("Vulkan1", LlamaGpuKinds.Dedicated), (devices[1].Id, devices[1].Kind));
        Assert.Equal(12288L * 1024 * 1024, devices[1].TotalBytes);
    }

    [Fact]
    public void Recomenda_a_dedicada_quando_ha_kinds_mistos()
    {
        var devices = LlamaGpuDevices.Parse(SampleList);

        Assert.Equal("Vulkan1", LlamaGpuDevices.Recommend(devices));
    }

    [Fact]
    public void Sem_kinds_mistos_deixa_o_motor_decidir()
    {
        var onlyDedicated = LlamaGpuDevices.Parse("""
              Vulkan0: NVIDIA GeForce RTX 4090 (24576 MiB, 24000 MiB free)
              Vulkan1: NVIDIA GeForce RTX 3060 (12288 MiB, 11000 MiB free)
            """);

        Assert.Null(LlamaGpuDevices.Recommend(onlyDedicated));
        Assert.Null(LlamaGpuDevices.Recommend([]));
        Assert.Null(LlamaGpuDevices.Recommend(onlyDedicated.Take(1).ToList()));
    }

    [Theory]
    [InlineData("Vulkan0", true)]
    [InlineData("Vulkan0,Vulkan1", true)]
    [InlineData("bad;id", false)]
    [InlineData("../x", false)]
    public void Lista_de_device_precisa_bater_no_formato_do_motor(string device, bool ok) =>
        Assert.Equal(ok, LlamaGpuDevices.IsSafeDeviceList(device));
}

public class LlamaDeviceProbeTests
{
    private const string MixedGpus = """
          Vulkan0: Intel(R) UHD Graphics (128 MiB, 100 MiB free)
          Vulkan1: NVIDIA GeForce RTX 3060 (12288 MiB, 11000 MiB free)
        """;

    [Fact]
    public void Cacheia_a_lista_e_expoe_a_recomendacao()
    {
        var calls = 0;
        Func<string, string[], int, string?> runner = (_, _, _) =>
        {
            calls++;
            return MixedGpus;
        };
        var probe = new LlamaDeviceProbe(binaryRoot: null, run: runner);

        Assert.Equal(2, probe.List().Count);
        Assert.Equal("Vulkan1", probe.RecommendedDevice());
        Assert.Equal("Vulkan1", probe.RecommendedDevice());
        Assert.Equal(1, calls);
    }

    [Fact]
    public void Falha_na_listagem_vira_lista_vazia_sem_quebrar()
    {
        var probe = new LlamaDeviceProbe(binaryRoot: null, run: (_, _, _) => throw new TimeoutException());

        Assert.Empty(probe.List());
        Assert.Null(probe.RecommendedDevice());
    }
}
