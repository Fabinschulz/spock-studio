namespace Mariliz.Application.Models.Local;

// Passo de arranque que funcionou por modelo neste computador (RF-010).
public interface ILocalAiTuningStore
{
    string? ReadStep(string modelRef);
    void WriteStep(string modelRef, string step, int contextSize);
    void Clear(string? modelRef = null);
}
