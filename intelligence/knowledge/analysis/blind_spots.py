"""Os pontos cegos de uma análise de impacto: o que o mapa não enxerga, dito junto de toda resposta.

Duas fontes. A **lista fixa** (por linguagem e para todas) é o que nenhum extrator de hoje liga; amplia a que ``ProjectImpact.cs`` declara (a primeira
frase é a dele, sem mudar uma palavra, para a ferramenta passar a lê-la daqui sem perder texto). A **situação da consulta** são os dados reais:
arquivo fora do índice ou sem extrator, arestas cortadas, dependentes que o índice cortou, mapa velho em relação ao disco e chaves ambíguas.

Função pura sobre o que ``slice`` e ``freshness`` observaram: não lê banco nem disco. A lista nunca sai vazia, porque a linha geral é sempre
dita: uma resposta sem ponto cego pareceria uma garantia que o mapa não dá.
"""

from __future__ import annotations

from collections.abc import Iterable
from dataclasses import dataclass

from knowledge import graph
from knowledge.analysis.records import FileFacts

APPROXIMATION = "approximation"
BEHAVIOR = "behavior"
REFLECTION = "reflection"
ASSEMBLY_SCAN = "assembly_scan"
GLOBAL_USING = "global_using"
DYNAMIC_IMPORT = "dynamic_import"
COMPONENT_SCAN = "component_scan"
FILE_CEILING = "file_ceiling"
NOT_INDEXED = "not_indexed"
NO_EXTRACTOR = "no_extractor"
UNMAPPED_LANGUAGES = "unmapped_languages"
EDGES_CUT = "edges_cut"
DEPENDENTS_CUT = "dependents_cut"
STALE_MAP = "stale_map"
STALE_UNCHECKED = "stale_unchecked"
AMBIGUOUS_EDGES = "ambiguous_edges"
EXTERNAL_DEPENDENCIES = "external_dependencies"
NO_KNOWN_PATH = "no_known_path"
SEARCH_CUT = "search_cut"
MORE = "more"

# Quantos arquivos de cada situação saem pelo nome; o resto vira uma linha de contagem. Uma resposta com centenas de pontos cegos iguais esconde os que importam.
MAX_WHERE = 20

# A frase de ``ProjectImpact.cs``, palavra por palavra.
_APPROXIMATION = (
    "O mapa liga arquivos por importação, uso do nome (using, namespace, módulo) e convenção de nome de teste, lido do índice: é uma aproximação, não "
    "análise de chamadas. Não vê chamada por reflexão, injeção configurada fora do código, nome montado em texto nem uso entre projetos ou serviços diferentes."
)
_GENERAL = (
    (APPROXIMATION, _APPROXIMATION),
    (BEHAVIOR, "O mapa mede alcance estrutural, não comportamento: uma mudança de regra que não toca a assinatura chega a quem depende pelo efeito, e isso só aparece se houver dependência de arquivo."),
    (FILE_CEILING, "Arquivo acima do teto do índice tem o texto lido só até o teto: as relações do que passou dele não aparecem."),
)
_EXTERNAL = "O mapa liga só arquivos do projeto entre si: dependência de pacote externo, de biblioteca, de framework ou de serviço não aparece."
_SCAN = "A injeção por varredura não nomeia o tipo no código, então a relação não existe no mapa."
_BY_LANGUAGE: dict[str, tuple[tuple[str, str], ...]] = {
    "csharp": (
        (REFLECTION, "Reflexão (Type.GetType, Activator.CreateInstance) e atributos lidos em tempo de execução não ligam o tipo usado."),
        (ASSEMBLY_SCAN, f"{_SCAN} Vale para registro por varredura de assembly (AddMediatR, Scrutor, RegisterServicesFromAssembly)."),
        (GLOBAL_USING, "global using e ImplicitUsings só valem dentro do projeto do .csproj mais próximo; os declarados em Directory.Build.props ou em outro projeto não chegam."),
    ),
    "typescript": (
        (DYNAMIC_IMPORT, "import() com expressão, require com variável e alias de empacotador que o tsconfig não declara não são ligados."),
    ),
    "javascript": (
        (DYNAMIC_IMPORT, "import() com expressão, require com variável e alias de empacotador que o tsconfig não declara não são ligados."),
    ),
    "python": (
        (DYNAMIC_IMPORT, "importlib.import_module, __import__ e plugin por entry point não são ligados: o nome do módulo está em texto."),
    ),
    "java": (
        (COMPONENT_SCAN, f"{_SCAN} Vale para a busca de componentes do Spring e para Class.forName."),
    ),
    "kotlin": (
        (COMPONENT_SCAN, f"{_SCAN} Vale para a busca de componentes do Spring e para Class.forName."),
    ),
}


@dataclass(frozen=True)
class BlindSpot:
    """``where`` é o arquivo ou a linguagem a que o ponto cego se refere; ``None`` quando vale para a análise inteira."""

    kind: str
    detail: str
    where: str | None = None


@dataclass(frozen=True)
class Observed:
    """O que a consulta viu e que muda o que o mapa deixou de ver."""

    seeds: tuple[FileFacts, ...] = ()
    reached: tuple[FileFacts, ...] = ()
    stale: tuple[str, ...] = ()
    disk_checked: bool = False
    dependents_cut: tuple[str, ...] = ()
    unmapped: tuple[tuple[str, int], ...] = ()
    dropped_files: int = 0
    dropped_edges: int = 0
    ambiguous: int = 0
    # As linguagens dos arquivos que a análise leu sem nomeá-los (a atenção olha o projeto inteiro): cada uma traz a lista fixa dela.
    languages: tuple[str, ...] = ()
    # A análise também seguiu para quem o arquivo depende: as frases que só falam de dependentes mudam e o que é externo ao projeto entra.
    outbound: bool = False


def build(observed: Observed) -> tuple[BlindSpot, ...]:
    return (*from_graph(observed), *from_disk(observed.stale, observed.disk_checked))


def from_graph(observed: Observed) -> tuple[BlindSpot, ...]:
    """Os pontos cegos que só dependem do índice: valem enquanto o índice não muda, então podem ser guardados com a travessia."""
    languages = sorted({facts.language for facts in (*observed.seeds, *observed.reached) if facts.language} | set(observed.languages))
    found = [BlindSpot(kind, text) for kind, text in _GENERAL]
    if observed.outbound:
        found.append(BlindSpot(EXTERNAL_DEPENDENCIES, _EXTERNAL))
    for language in languages:
        found.extend(BlindSpot(kind, text, language) for kind, text in _BY_LANGUAGE.get(language, ()))
    found.extend(_per_file(NOT_INDEXED, [f.path for f in observed.seeds if f.state == graph.NOT_INDEXED],
                           "O arquivo não está no índice: nada foi procurado para ele (índice velho, arquivo novo ou fora das fontes do projeto)."))
    found.extend(_per_file(NO_EXTRACTOR, [f.path for f in observed.seeds if f.state in (graph.UNMAPPED, graph.NO_EXTRACTOR)],
                           "Nenhum extrator lê esta linguagem: o mapa não registra as dependências do arquivo." if observed.outbound
                           else "Nenhum extrator lê esta linguagem: o mapa não registra quem depende do arquivo."))
    if observed.unmapped:
        names = ", ".join(f"{name}: {count}" for name, count in observed.unmapped)
        found.append(BlindSpot(UNMAPPED_LANGUAGES, f"O projeto tem arquivos em linguagem sem extrator ({names}): se algum usa o alvo, o mapa não vê."))
    edges_cut = [f.path for f in (*observed.seeds, *observed.reached) if f.edges_dropped > 0]
    found.extend(_per_file(EDGES_CUT, edges_cut, "O extrator cortou arestas deste arquivo (teto por arquivo): as dependências dele estão incompletas."))
    if observed.dropped_files:
        found.append(BlindSpot(EDGES_CUT, f"{observed.dropped_files} arquivo(s) do projeto tiveram arestas cortadas ({observed.dropped_edges} no total): uma relação com o alvo pode ter caído."))
    found.extend(_per_file(DEPENDENTS_CUT, observed.dependents_cut, f"O índice mostra só os primeiros {graph.MAX_INCOMING} dependentes deste arquivo: há mais."))
    if observed.ambiguous:
        who = "arquivo(s)" if observed.outbound else "dependente(s)"
        found.append(BlindSpot(AMBIGUOUS_EDGES, f"{observed.ambiguous} {who} foram alcançados por uma chave que leva a mais de um arquivo: saem como possible, "
                                                "com os candidatos, e a travessia não segue por eles."))
    return tuple(found)


def from_disk(stale: Iterable[str], checked: bool) -> tuple[BlindSpot, ...]:
    """Os que dependem do disco de hoje: refeitos a cada pergunta, nunca guardados."""
    found = _per_file(STALE_MAP, stale, "O arquivo mudou depois da indexação: a relação que o mapa tem dele pode estar velha.")
    if not checked:
        found.append(BlindSpot(STALE_UNCHECKED, "Sem a pasta do projeto a análise não conferiu o mapa com o disco: arquivos alterados depois da indexação não foram marcados."))
    return tuple(found)


def _per_file(kind: str, files: Iterable[str], detail: str) -> list[BlindSpot]:
    """Um ponto cego por arquivo, até ``MAX_WHERE``; o que passa disso vira uma linha de contagem."""
    unique = list(dict.fromkeys(files))
    found = [BlindSpot(kind, detail, file) for file in unique[:MAX_WHERE]]
    if len(unique) > MAX_WHERE:
        found.append(BlindSpot(MORE, f"Mais {len(unique) - MAX_WHERE} arquivo(s) na situação '{kind}', sem listar."))
    return found
