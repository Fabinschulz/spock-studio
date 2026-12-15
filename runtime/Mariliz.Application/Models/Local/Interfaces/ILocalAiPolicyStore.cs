namespace Mariliz.Application.Models.Local;

public interface ILocalAiPolicyStore
{
    string ReadProfile();
    void WriteProfile(string profile);
}
