"""O que mudou, como sementes da travessia: os arquivos pedidos mais os arquivos de código de cada módulo pedido.

Só abre o índice para expandir módulos; com arquivos apenas, nada é lido aqui. Não decide o que é impacto (isso é de ``reach``) e não grava nada. Um módulo que
o índice não conhece, ou que só existe sem índice, sai dito em ``unknown_modules``; o que passou do teto de sementes sai contado em ``cut``.
"""

from __future__ import annotations

from dataclasses import dataclass

from contracts.impact_flow import MAX_SEEDS, Change
from knowledge.analysis import slice as graph_slice


@dataclass(frozen=True)
class Scope:
    seeds: tuple[str, ...]
    from_modules: int = 0
    unknown_modules: tuple[str, ...] = ()
    cut: int = 0


def resolve(index_root: str, project_id: str, change: Change) -> Scope:
    expanded: list[str] = []
    unknown: list[str] = []
    if change.modules:
        expanded, unknown = _expand(index_root, project_id, change.modules)
    asked = set(change.files)
    added = [path for path in dict.fromkeys(expanded) if path not in asked]
    everything = [*change.files, *added]
    return Scope(tuple(everything[:MAX_SEEDS]), len(added), tuple(unknown), max(0, len(everything) - MAX_SEEDS))


def _expand(index_root: str, project_id: str, modules: tuple[str, ...]) -> tuple[list[str], list[str]]:
    with graph_slice.open_slice(index_root, project_id) as found:
        if found is None:
            return [], list(modules)
        by_module = found.module_files(modules)
    files = [path for module in modules for path in by_module.get(module, ())]
    return files, [module for module in modules if module not in by_module]
