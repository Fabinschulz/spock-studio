"""A atenção: a lista ordenada de arquivos que merecem olhar primeiro, com o motivo de cada posição (documento 6, seção 4).

Junta os sinais que as outras análises medem (centralidade, ciclo, churn, mudança conjunta, violação de arquitetura, ausência de teste direto, tamanho e
complexidade do código, esses dois de ``quality``) e diz,
por arquivo, **quais sinais valem e por quê**. Não há nota nem probabilidade, de propósito: a faixa (``baixa``, ``média``, ``alta atenção``) sai de
regras escritas aqui, em constantes com o motivo, e cada resposta leva o texto da regra que a produziu. Função pura sobre o que ``slice`` leu e
``cycles``, ``centrality`` e ``history`` calcularam: não lê banco nem disco.

**Hubs.** Um arquivo que o projeto inteiro usa ocuparia sozinho o topo de qualquer lista por centralidade. Aqui a centralidade nunca basta para a
faixa mais alta (só com ciclo, violação, mudança recente ou mudança conjunta junto), e os hubs saem resumidos à parte, com o corte dito.
Arquivos de teste não entram na lista: a pergunta é o que revisar no código.
"""

from __future__ import annotations

import math
from collections.abc import Mapping
from dataclasses import dataclass, field

from knowledge.analysis import digraph, quality
from knowledge.analysis.centrality import Profile
from knowledge.analysis.cycles import Component, Cycles
from knowledge.analysis.history import BULK_FILES, MIN_TOGETHER, WINDOW_DAYS, History
from knowledge.analysis.quality import COMPLEXITY, SIZE
from knowledge.analysis.records import ProjectGraph
from knowledge.chunking import is_test_path
from knowledge.code_metrics import FileMetrics
from knowledge.structure import TESTS

CENTRALITY = "centrality"
CYCLE = "cycle"
CHURN = "churn"
COCHANGE = "cochange"
VIOLATION = "violation"
UNTESTED = "untested"
SIGNALS = (CENTRALITY, CYCLE, CHURN, COCHANGE, VIOLATION, UNTESTED, SIZE, COMPLEXITY)
# Os sinais que dizem algo sobre o estado do código hoje: sem um deles, só centralidade e falta de teste nunca chegam à faixa mais alta.
ACTIVE = frozenset({CYCLE, VIOLATION, CHURN, COCHANGE})
# Os sinais que aparecem na lista e na ordem dentro da faixa, mas **não mudam a faixa**: só entram como gatilho depois de medido o ganho (documento 6, seção 7.5).
INFORMATIVE = frozenset({SIZE, COMPLEXITY})

LOW = "baixa"
MEDIUM = "média"
HIGH = "alta atenção"
BANDS = (LOW, MEDIUM, HIGH)

# Dez dependentes diretos: a partir daí a lista de quem depende deixa de caber numa revisão de uma pessoa, olhada um por um. O valor foi conferido
# contra a distribuição do próprio repositório do Spock (documento 6, seção 4).
HIGH_IN_DEGREE = 10
# O topo de PageRank e de betweenness que conta como central: 2% dos arquivos ligados. Uma fatia relativa acompanha o tamanho do projeto, onde um corte
# em número absoluto marcaria tudo num projeto grande e nada num pequeno.
CENTRAL_TOP_SHARE = 0.02
# O topo relativo só vale com alguns dependentes: num projeto pequeno ou raso o primeiro lugar de PageRank pode ser um arquivo que quase ninguém usa.
CENTRAL_MIN_DEPENDENTS = 3
# Acima disto o arquivo é hub: o alcance dele é o projeto, e listar quem depende não ajuda ninguém.
HUB_IN_DEGREE = 100
# Quantos hubs a resposta lista pelo nome; o resto vira contagem.
MAX_HUBS_LISTED = 10
# Cinco mudanças num trimestre é mais que uma mudança por quinzena: um arquivo que pede revisão de novo antes de a anterior ser esquecida.
CHURN_MIN_COMMITS = 5
# Mudar junto em metade ou mais das vezes em que o arquivo muda: abaixo disso o par mudou junto por acaso de calendário.
COCHANGE_MIN_SHARE = 0.5

_PERCENT = f"{CENTRAL_TOP_SHARE:.0%}"
SIGNAL_RULES = {
    CENTRALITY: (
        f"{HIGH_IN_DEGREE} ou mais dependentes diretos; ou, com ao menos {CENTRAL_MIN_DEPENDENTS} dependentes, estar entre os {_PERCENT} primeiros do projeto em PageRank; "
        f"ou estar entre os {_PERCENT} primeiros em betweenness (ponte entre partes do projeto). Com mais de {HUB_IN_DEGREE} dependentes o arquivo é um hub."
    ),
    CYCLE: (
        "O arquivo está num grupo de arquivos que se alcançam uns aos outros por dependência estrutural (imports e uses, sem relação ambígua: um componente fortemente conexo) "
        "ou, entre módulos, depende de um módulo do mesmo grupo cíclico de módulos. O exemplo é um ciclo curto do grupo, não necessariamente por este arquivo."
    ),
    CHURN: (
        f"{CHURN_MIN_COMMITS} ou mais commits tocaram o arquivo nos {WINDOW_DAYS} dias até o commit mais novo do índice; commit que toca mais de {BULK_FILES} arquivos não conta."
    ),
    COCHANGE: (
        f"O arquivo mudou junto de outro em ao menos {MIN_TOGETHER} commits e em {COCHANGE_MIN_SHARE:.0%} ou mais das vezes em que mudou, sem dependência direta entre os dois."
    ),
    VIOLATION: "Uma análise de arquitetura registrada no índice aponta o arquivo com uma relação violates (o código contradiz a regra).",
    UNTESTED: (
        "O arquivo tem dependentes e nenhum arquivo de teste aponta para ele por relação tests (convenção de nome do teste somada a importação ou uso). "
        "Não é cobertura de linhas."
    ),
    SIZE: quality.RULES[SIZE],
    COMPLEXITY: quality.RULES[COMPLEXITY],
}
_INFORMATIVE_NAMES = " e ".join(sorted(INFORMATIVE))
BAND_RULES = {
    HIGH: "3 ou mais sinais, com ao menos um de ciclo, violação, mudança recente ou mudança conjunta; ou violação somada a qualquer outro sinal.",
    MEDIUM: "2 sinais; ou 1 sinal de ciclo, violação ou mudança recente.",
    LOW: "nenhum sinal, ou 1 só de centralidade, sem teste direto ou mudança conjunta.",
}
# O que a regra de faixa deixa de fora, dito em toda resposta junto das faixas (``survey`` o acrescenta à lista de regras).
INFORMATIVE_RULE = f"Os sinais {_INFORMATIVE_NAMES} são informativos: aparecem no arquivo e na ordem dentro da faixa, mas não contam para a faixa."


@dataclass(frozen=True)
class Signal:
    """``value`` é o fato em texto legível (o que foi visto neste arquivo); ``rule`` é a regra que o torna um sinal."""

    name: str
    value: str
    rule: str


@dataclass(frozen=True)
class Attention:
    file: str
    module: str
    band: str
    signals: tuple[Signal, ...]
    rule_text: str


@dataclass(frozen=True)
class Evidence:
    """Tudo o que as análises mediram do projeto, para ``assess`` cruzar. ``violations`` conta, por arquivo, as análises de arquitetura que o apontam."""

    project: ProjectGraph
    structure: digraph.Digraph
    file_cycles: Cycles
    module_cycles: Cycles
    centrality: Profile
    history: History
    violations: Mapping[str, int]
    quality: Mapping[str, FileMetrics] = field(default_factory=dict)


@dataclass(frozen=True)
class Hubs:
    """Os arquivos com mais de ``threshold`` dependentes diretos: ``total`` deles e os ``listed`` primeiros, com a contagem de dependentes de cada um."""

    threshold: int
    total: int
    listed: tuple[tuple[str, int], ...]


def classify(names: set[str]) -> str:
    """A faixa pelo conjunto de sinais, na regra de ``BAND_RULES``. Os informativos não contam."""
    names = names - INFORMATIVE
    if (len(names) >= 3 and names & ACTIVE) or (VIOLATION in names and len(names) >= 2):
        return HIGH
    if len(names) >= 2 or names & {CYCLE, VIOLATION, CHURN}:
        return MEDIUM
    return LOW


def assess(evidence: Evidence) -> tuple[Attention, ...]:
    """Cada arquivo de código (menos os de teste) com os sinais que valem, em ordem: faixa mais alta, mais sinais, mais sinais de estado, mais dependentes, caminho."""
    lens = _Lens(evidence)
    found = []
    for path in evidence.project.files:
        if is_test_path(path):
            continue
        signals = tuple(signal for signal in lens.signals(path) if signal is not None)
        band = classify({signal.name for signal in signals})
        names = ", ".join(signal.name for signal in signals) or "nenhum"
        rule = f"{band}: {BAND_RULES[band]} Neste arquivo: {names}."
        found.append(Attention(path, evidence.project.modules[path], band, signals, rule))
    found.sort(key=lambda item: (
        -BANDS.index(item.band), -sum(s.name not in INFORMATIVE for s in item.signals), -sum(s.name in ACTIVE for s in item.signals), -len(item.signals),
        -lens.dependents(item.file), item.file,
    ))
    return tuple(found)


def hubs(evidence: Evidence) -> Hubs:
    degree = evidence.centrality.in_degree
    found = sorted(((path, degree[index]) for index, path in enumerate(evidence.structure.nodes) if degree[index] > HUB_IN_DEGREE), key=lambda item: (-item[1], item[0]))
    return Hubs(HUB_IN_DEGREE, len(found), tuple(found[:MAX_HUBS_LISTED]))


class _Lens:
    """Os índices que cada sinal consulta, montados uma vez: posição do arquivo no grafo, quem tem teste, quantos arquivos estão ligados e até que posição vai o topo."""

    def __init__(self, evidence: Evidence) -> None:
        self._evidence = evidence
        self._position = evidence.structure.position()
        self._tested = {edge.target for edge in evidence.project.edges if edge.kind == TESTS}
        profile = evidence.centrality
        connected = sum(1 for index in range(len(evidence.structure)) if profile.in_degree[index] or profile.out_degree[index])
        self._connected = connected
        self._top = max(1, math.ceil(CENTRAL_TOP_SHARE * connected))

    def dependents(self, path: str) -> int:
        return self._evidence.centrality.in_degree[self._position[path]]

    def signals(self, path: str) -> tuple[Signal | None, ...]:
        return (
            self._centrality(path), self._cycle(path), self._churn(path), self._cochange(path), self._violation(path), self._untested(path),
            self._quality(path, SIZE, quality.size), self._quality(path, COMPLEXITY, quality.complexity),
        )

    def _centrality(self, path: str) -> Signal | None:
        profile, index = self._evidence.centrality, self._position[path]
        dependents = profile.in_degree[index]
        many = dependents >= HIGH_IN_DEGREE
        top_pagerank = dependents >= CENTRAL_MIN_DEPENDENTS and profile.pagerank_position[index] <= self._top
        bridge = profile.betweenness[index] > 0 and profile.betweenness_position[index] <= self._top
        if not (many or top_pagerank or bridge):
            return None
        parts = [f"{dependents} dependentes diretos"]
        if top_pagerank:
            parts.append(f"PageRank na posição {profile.pagerank_position[index]} de {self._connected} arquivos ligados")
        if bridge:
            parts.append(f"ponte entre partes do projeto (betweenness na posição {profile.betweenness_position[index]} de {self._connected})")
        if dependents > HUB_IN_DEGREE:
            parts.append(f"hub: acima de {HUB_IN_DEGREE} dependentes, que não são listados aqui")
        return Signal(CENTRALITY, "; ".join(parts), SIGNAL_RULES[CENTRALITY])

    def _cycle(self, path: str) -> Signal | None:
        parts = []
        component = self._evidence.file_cycles.of(path)
        if component is not None:
            parts.append(f"faz parte de um grupo de {component.size} arquivos que dependem uns dos outros em ciclo (exemplo de ciclo do grupo: {_loop(component.example)})")
        crossing = self._module_crossing(path)
        if crossing is not None:
            module, other, component = crossing
            parts.append(f"o módulo {module} faz parte de um grupo de {component.size} módulos que dependem uns dos outros em ciclo (exemplo: {_loop(component.example)}) e este arquivo depende do módulo {other}")
        return Signal(CYCLE, "; ".join(parts), SIGNAL_RULES[CYCLE]) if parts else None

    def _module_crossing(self, path: str) -> tuple[str, str, Component] | None:
        """O módulo do arquivo, o módulo de dentro do mesmo ciclo a que ele chega e o ciclo, quando este arquivo é uma das pontas do ciclo entre módulos."""
        modules = self._evidence.project.modules
        cycles = self._evidence.module_cycles
        own = cycles.of(modules[path])
        if own is None:
            return None
        structure = self._evidence.structure
        reached = sorted({modules[structure.nodes[target]] for target in structure.successors[self._position[path]]
                          if modules[structure.nodes[target]] != modules[path] and cycles.of(modules[structure.nodes[target]]) is own})
        return (modules[path], reached[0], own) if reached else None

    def _churn(self, path: str) -> Signal | None:
        history = self._evidence.history
        count = history.churn.get(path, 0)
        if count < CHURN_MIN_COMMITS:
            return None
        return Signal(CHURN, f"alterado {count} vezes em {WINDOW_DAYS} dias (até {history.until})", SIGNAL_RULES[CHURN])

    def _cochange(self, path: str) -> Signal | None:
        structure = self._evidence.structure
        index = self._position[path]
        linked = set(structure.successors[index]) | set(structure.predecessors[index])
        found = [partner for partner in self._evidence.history.partners.get(path, ())
                 if partner.together >= COCHANGE_MIN_SHARE * partner.of and self._position[partner.file] not in linked]
        if not found:
            return None
        first = found[0]
        more = f" (e mais {len(found) - 1} arquivo(s) na mesma situação)" if len(found) > 1 else ""
        value = f"muda junto de {first.file} em {first.together} de {first.of} commits, sem dependência direta entre eles{more}"
        return Signal(COCHANGE, value, SIGNAL_RULES[COCHANGE])

    def _violation(self, path: str) -> Signal | None:
        count = self._evidence.violations.get(path, 0)
        return Signal(VIOLATION, f"contradiz regra de arquitetura em {count} análise(s) registrada(s)", SIGNAL_RULES[VIOLATION]) if count else None

    def _quality(self, path: str, name: str, fact) -> Signal | None:
        value = fact(self._evidence.quality.get(path))
        return Signal(name, value, SIGNAL_RULES[name]) if value else None

    def _untested(self, path: str) -> Signal | None:
        dependents = self.dependents(path)
        if not dependents or path in self._tested:
            return None
        return Signal(UNTESTED, f"nenhum teste aponta para ele; {dependents} dependentes diretos", SIGNAL_RULES[UNTESTED])


def _loop(example: tuple[str, ...]) -> str:
    return " -> ".join((*example, example[0]))
