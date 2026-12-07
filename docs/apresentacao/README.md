# Apresentação do Spock Studio

Material para apresentar o Spock a quem decide: 15 slides com o tema do Spock, do problema à proposta de um piloto.

| Arquivo | O que é |
| --- | --- |
| [ROTEIRO.md](ROTEIRO.md) | O texto de cada slide e as notas do apresentador, para ler sem abrir o deck |
| [slides-stakeholders/](slides-stakeholders/) | O deck em si: `deck.json`, `deck.css` e um HTML por slide em `slides/` |

## Antes de apresentar

- Preencha os campos entre colchetes no último slide: `[metas a definir]` e `[nome e contato de quem apresenta]`.
- Confira os slides 3 (diagrama da camada sob a IDE e o modelo) e 8 (tabela de qualidade) na tela em que vai apresentar.
- Não prometa número que ainda não foi medido. As notas de cada slide dizem o que está construído, o que está em validação e o que é próximo passo, na mesma linha do [ROADMAP](../ROADMAP.md).

## Como abrir e editar

O deck segue o formato de apresentações do Claude (artefato do tipo Slides): cada slide é um HTML de 1920 por 1080 em `slides-stakeholders/slides/`, a ordem e as seções ficam em `deck.json` e o tema (cores, tipografia, classes) em `deck.css`. As cores e as fontes são as do aplicativo: fundo `#151515`, destaque `#33c1ba`, Inter e JetBrains Mono.

Para publicar de novo, peça ao Claude para criar uma apresentação a partir desta pasta. Para mudar um texto, edite o HTML do slide e o roteiro juntos, para os dois não se separarem.
