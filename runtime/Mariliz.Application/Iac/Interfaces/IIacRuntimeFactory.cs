namespace Mariliz.Application.Iac;

public interface IIacRuntimeFactory
{
    // Um adaptador por operação: as etapas dele dividem o prazo total daquela operação (IacTimeouts).
    IIacRuntime For(IacInstallation installation, IacDeadline? deadline = null);
}
