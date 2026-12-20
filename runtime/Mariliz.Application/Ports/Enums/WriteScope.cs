namespace Mariliz.Application.Ports;

// SpecificationRestore só serve para desfazer o efeito do instalador da estrutura de especificação, que é dono dos próprios arquivos.
// SecurityFix é o de uma correção de segurança aprovada (e da reversão dela): o gerenciado mais o .gitignore da raiz.
// Infrastructure é o de arquivos de infraestrutura aprovados (e da reversão deles): .tf e .tofu, mais o .gitignore da raiz.
// Intelligence é o de levar a inteligência do projeto para a worktree de uma tarefa: o gerenciado mais o .gitignore da raiz.
public enum WriteScope { Managed, SpecificationRestore, SecurityFix, Infrastructure, Intelligence, TaskSpec }
