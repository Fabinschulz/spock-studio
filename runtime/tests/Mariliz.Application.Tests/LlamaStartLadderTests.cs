using Mariliz.Application.Models.Local;
using Mariliz.Infrastructure.Local;

namespace Mariliz.Application.Tests;

public class LlamaStartLadderTests
{
    [Fact]
    public void Ladder_completa_comeca_na_gpu_e_desce_para_cpu()
    {
        var profiles = LlamaStartLadder.Profiles(16_384);

        Assert.Equal(
            [
                (LlamaStartSteps.Gpu, LlamaStartLadder.AutoGpuOffload, 16_384, (string?)null),
                (LlamaStartSteps.GpuSmallContext, LlamaStartLadder.AutoGpuOffload, LlamaStartLadder.FallbackContextSize, (string?)null),
                (LlamaStartSteps.Cpu, "0", 16_384, (string?)null),
                (LlamaStartSteps.Cpu, "0", LlamaStartLadder.FallbackContextSize, (string?)null)
            ],
            profiles.Select(p => (p.Label, p.GpuLayers, p.ContextSize, p.Device)));
    }

    [Fact]
    public void Device_recomendado_vai_so_nos_passos_de_gpu()
    {
        var profiles = LlamaStartLadder.Profiles(16_384, device: "Vulkan1");

        Assert.Equal("Vulkan1", profiles[0].Device);
        Assert.Equal("Vulkan1", profiles[1].Device);
        Assert.Null(profiles[2].Device);
        Assert.Null(profiles[3].Device);
    }

    [Fact]
    public void Device_inseguro_e_ignorado()
    {
        var profiles = LlamaStartLadder.Profiles(8_192, device: "Vulkan0;rm -rf");

        Assert.All(profiles, profile => Assert.Null(profile.Device));
    }

    [Fact]
    public void Passo_aprendido_cpu_pula_as_tentativas_de_gpu()
    {
        var profiles = LlamaStartLadder.Profiles(16_384, LlamaStartSteps.Cpu);

        Assert.All(profiles, profile => Assert.Equal(LlamaStartSteps.Cpu, profile.Label));
        Assert.Equal(2, profiles.Count);
        Assert.Equal(16_384, profiles[0].ContextSize);
    }

    [Fact]
    public void Cpu_only_tem_um_unico_perfil()
    {
        var profiles = LlamaStartLadder.Profiles(8_192, cpuOnly: true);

        Assert.Equal([new LlamaStartProfile(LlamaStartSteps.Cpu, "0", 8_192)], profiles);
    }

    [Theory]
    [InlineData("failed to create context with model", true)]
    [InlineData("ErrorOutOfDeviceMemory", true)]
    [InlineData("model file is corrupt", false)]
    [InlineData("", false)]
    public void Falha_recuperavel_so_para_memoria_ou_gpu(string stderr, bool expected) =>
        Assert.Equal(expected, LlamaStartLadder.IsRetryableFailure(stderr));
}

public class FileLocalAiTuningStoreTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "spock-tuning-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_root)) Directory.Delete(_root, recursive: true);
    }

    [Fact]
    public void Guarda_e_devolve_o_passo_aprendido()
    {
        var store = new FileLocalAiTuningStore(_root);
        store.WriteStep("qwen3:4b", LlamaStartSteps.Cpu, 4096);

        Assert.Equal(LlamaStartSteps.Cpu, new FileLocalAiTuningStore(_root).ReadStep("qwen3:4b"));
    }

    [Fact]
    public void Passo_desconhecido_ou_modelo_fora_do_catalogo_nao_gravam()
    {
        var store = new FileLocalAiTuningStore(_root);
        store.WriteStep("qwen3:4b", "inventado", 4096);
        store.WriteStep("evil:model", LlamaStartSteps.Gpu, 4096);

        Assert.Null(store.ReadStep("qwen3:4b"));
        Assert.Null(store.ReadStep("evil:model"));
    }

    [Fact]
    public void Clear_de_um_modelo_nao_apaga_os_outros()
    {
        var store = new FileLocalAiTuningStore(_root);
        store.WriteStep("qwen3:4b", LlamaStartSteps.Cpu, 4096);
        store.WriteStep("llama3.2:3b", LlamaStartSteps.Gpu, 16_384);

        store.Clear("qwen3:4b");

        Assert.Null(store.ReadStep("qwen3:4b"));
        Assert.Equal(LlamaStartSteps.Gpu, store.ReadStep("llama3.2:3b"));
    }
}
