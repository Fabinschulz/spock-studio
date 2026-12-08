namespace Mariliz.Application.Iac;

// As duas ferramentas que entendem a mesma linguagem (HCL) e os mesmos providers. O OpenTofu é o padrão: gratuito e de
// código aberto (MPL 2.0). O Terraform da HashiCorp segue disponível para quem precisar dele (BUSL 1.1).
// Terraform é o 0 de propósito: manifesto e escolha gravados antes do OpenTofu existir no Spock eram todos do Terraform.
public enum IacEngine
{
    Terraform,
    OpenTofu
}
