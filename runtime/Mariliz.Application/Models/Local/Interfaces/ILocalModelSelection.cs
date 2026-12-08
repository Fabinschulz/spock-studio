namespace Mariliz.Application.Models.Local;

// O modelo local que o Spock usa nas conversas, por nome do catálogo. Um só: a escolha por finalidade já existe nas preferências de modelo.
public interface ILocalModelSelection
{
    string? Read();

    void Write(string modelRef);

    void Clear();
}
