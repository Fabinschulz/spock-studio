"""Extratores de relações em camadas: cada linguagem pode ter mais de um extrator, e as linhas de um arquivo são a união delas.

``extract(path, text)`` é a porta única do índice. Uma camada nova entra em ``LAYERS`` sem mudar o índice, e o resultado de
um arquivo continua sendo só dele.

A união lembra de quem veio cada aresta (``Relations.origins``, com ``nome@versão``) e onde ela aparece (``Relations.lines``). Se duas
camadas produzem a mesma aresta, ela é uma só, com as duas origens em ordem alfabética (não depende da ordem de ``LAYERS``) e a
posição mais acima das duas.
"""

from __future__ import annotations

import hashlib

from knowledge import structure
from knowledge.chunking import language_of
from knowledge.extract.base import Extractor
from knowledge.extract.dart import DartExtractor, DartPackageExtractor
from knowledge.extract.entry_points import EntryPointExtractor
from knowledge.extract.external_calls import ExternalCallExtractor
from knowledge.extract.lexical import LexicalExtractor
from knowledge.extract.manifest import ManifestExtractor
from knowledge.extract.quality import QualityExtractor
from knowledge.extract.tsconfig import TsconfigExtractor
from knowledge.structure import MAX_EDGES, Relations

# A ordem importa só para quem lê o resultado: a união é feita sem repetir e o corte de ``MAX_EDGES`` vale para o conjunto. As camadas dos pontos de
# entrada e das bordas vêm primeiro porque o que um arquivo declara e chama para fora (no máximo ``entry_points.MAX_DECLARATIONS`` mais
# ``external_calls.MAX_CALLS``) não pode sair no corte das dependências dele.
LAYERS: tuple[Extractor, ...] = (
    EntryPointExtractor(), ExternalCallExtractor(), LexicalExtractor(), DartExtractor(), DartPackageExtractor(), TsconfigExtractor(), ManifestExtractor(), QualityExtractor(),
)


def extract(path: str, text: str, layers: tuple[Extractor, ...] | None = None) -> Relations:
    language = language_of(path)
    merged = Relations()
    for layer in LAYERS if layers is None else layers:
        if language in layer.languages:
            found = layer.extract(path, text)
            origin = f"{layer.name}@{layer.version}"
            merged.provides.extend(found.provides)
            merged.edges.extend(found.edges)
            merged.scopes.extend(found.scopes)
            merged.dropped += found.dropped
            merged.metrics = found.metrics or merged.metrics
            merged.nodes.extend(found.nodes)
            merged.surface = found.surface or merged.surface
            merged.external = found.external or merged.external
            for edge in found.edges:
                if origin not in merged.origins.setdefault(edge, []):
                    merged.origins[edge].append(origin)
            for edge, span in found.lines.items():
                structure.mark(merged, *edge, *span)
    merged.provides = list(dict.fromkeys(merged.provides))
    distinct = list(dict.fromkeys(merged.edges))
    # Soma o que cada camada já cortou e o que o corte do conjunto tira; só uma camada produz arestas por linguagem hoje, então não há
    # aresta contada duas vezes.
    merged.dropped += max(0, len(distinct) - MAX_EDGES)
    merged.edges = distinct[:MAX_EDGES]
    merged.scopes = list(dict.fromkeys(merged.scopes))
    # Só as arestas que ficaram depois do corte têm origem e posição.
    kept = set(merged.edges)
    kept_keys = {key for _, key in kept}
    merged.nodes = [node for node in merged.nodes if node.key in kept_keys]
    merged.origins = {edge: sorted(origins) for edge, origins in merged.origins.items() if edge in kept}
    merged.lines = {edge: span for edge, span in merged.lines.items() if edge in kept}
    return merged


def describe(layers: tuple[Extractor, ...] | None = None) -> list[dict]:
    """Quem extrai o quê, em ordem estável: é o que a revisão do grafo e a reextração por linguagem vão ler."""
    return [
        {"name": layer.name, "version": layer.version, "languages": sorted(layer.languages)}
        for layer in sorted(LAYERS if layers is None else layers, key=lambda item: item.name)
    ]


def fingerprint(language: str | None = None, layers: tuple[Extractor, ...] | None = None) -> str:
    """Um resumo curto dos extratores (de uma linguagem, ou de todos): muda quando um extrator entra, sai ou muda de versão."""
    chosen = [item for item in describe(layers) if language is None or language in item["languages"]]
    text = "|".join(f"{item['name']}@{item['version']}" for item in chosen)
    return hashlib.sha256(text.encode("utf-8")).hexdigest()[:12]


# O ``fingerprint()`` de todas as camadas, escrito à mão porque o motor C# o repete (``KnowledgeRefreshService.ExtractorRevision``) e entra no
# resumo das fontes dele: é o que faz a atualização rodar de novo quando uma camada muda de versão, sem esperar um arquivo mudar. Um teste
# compara este valor com o calculado, e outro o compara com o do motor; subir a versão de uma camada obriga a atualizar os dois.
REVISION = "5eee8d349706"

__all__ = ["LAYERS", "REVISION", "DartExtractor", "DartPackageExtractor", "EntryPointExtractor", "ExternalCallExtractor", "Extractor", "LexicalExtractor", "ManifestExtractor", "QualityExtractor", "TsconfigExtractor", "describe", "extract", "fingerprint"]
