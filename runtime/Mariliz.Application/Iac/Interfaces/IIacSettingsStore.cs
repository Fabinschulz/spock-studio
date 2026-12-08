namespace Mariliz.Application.Iac;

public interface IIacSettingsStore
{
    IacRuntimeSettings Read();

    void Write(IacRuntimeSettings settings);
}
