"""Os dois lados de um par, lidos cada um do seu índice e somente para leitura.

A leitura é a de ``knowledge.analysis.slice`` (a fatia somente leitura): não há segunda forma de ler o banco. De cada lado sai o estado do
índice, a revisão do grafo e o que muda o que a comparação consegue ver (arquivos, linguagens sem extrator, arestas cortadas). Um índice que
não existe, que é de outra versão do esquema ou que o SQLite não abre vira estado, nunca exceção nem lado vazio.
"""

from __future__ import annotations

from dataclasses import dataclass

from knowledge import store
from knowledge.analysis import capabilities
from knowledge.analysis import slice as graph_slice

READ = "read"
MISSING = "missing"
SCHEMA_MISMATCH = "schema_mismatch"
UNAVAILABLE = "unavailable"
# O lado não foi aberto porque a operação não precisa dele (apagar o espaço).
SKIPPED = "skipped"


@dataclass(frozen=True)
class Side:
    role: str
    project_id: str
    index: str
    graph_revision: int | None = None
    schema_version: int | None = None
    files: int = 0
    unmapped: tuple[tuple[str, int], ...] = ()
    dropped_files: int = 0
    dropped_edges: int = 0

    @property
    def comparable(self) -> bool:
        """Só um lado lido e com revisão do grafo registrada pode ancorar uma comparação."""
        return self.index == READ and self.graph_revision is not None


def read(root: str, role: str, project_id: str) -> Side:
    try:
        with graph_slice.open_readonly_slice(root, project_id) as found:
            if found is None:
                return Side(role, project_id, MISSING)
            dropped_files, dropped_edges = found.dropped()
            return Side(
                role, project_id, READ, found.revision, store.SCHEMA_VERSION, len(found.inventory()),
                tuple(sorted(found.unmapped_languages().items())), dropped_files, dropped_edges,
            )
    except store.SchemaMismatch as ex:
        return Side(role, project_id, SCHEMA_MISMATCH, schema_version=ex.found)
    except store.KnowledgeError:
        return Side(role, project_id, UNAVAILABLE)


def skipped(role: str, project_id: str) -> Side:
    return Side(role, project_id, SKIPPED)


def survey(root: str, side: Side) -> dict | None:
    """
    O levantamento das capacidades do lado (o mesmo de ``spock_capabilities``), na revisão em que ``side`` foi lido. ``None`` quando o índice mudou
    ou deixou de abrir entre uma leitura e outra: comparar revisões diferentes das que o espaço guarda daria um casamento que não vale.
    """
    try:
        with graph_slice.open_readonly_slice(root, side.project_id) as found:
            if found is None or found.revision != side.graph_revision:
                return None
            return capabilities.surveyed(found)
    except store.KnowledgeError:
        return None
