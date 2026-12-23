"""A camada dos pontos de entrada: o que ``knowledge.surface`` lê de um arquivo (telas, rotas e endpoints), gravado no índice.

É o mesmo leitor que a avaliação do sistema usa, na fase que olha um arquivo só (``surface.read``): não há segunda leitura de rotas. Cada
declaração vira um nó ``entry_point`` e uma aresta ``exposes`` do arquivo para ele, com a linha onde está escrita. O caminho fica como foi
escrito, porque a constante que o forma costuma estar em outro arquivo: quem o resolve é a consulta (``knowledge.analysis.entry_points``),
com as constantes que esta mesma camada grava de cada arquivo. É o desenho das camadas de ``tsconfig`` e de Dart, pelo mesmo motivo: um
arquivo de constantes editado muda a rota de outro arquivo sem reindexá-lo.

Cobre o que o leitor cobre (React Router, ASP.NET, os verbos de um ``route.ts`` do Next.js e as rotas do Flutter). Arquivo de teste não é lido.
A rota por arquivo não vira nó: ela vem do caminho do arquivo e do ``next.config`` do projeto, e quem a monta é a consulta.
"""

from __future__ import annotations

from knowledge import surface
from knowledge.structure import DeclaredNode, Relations, mark

ENTRY_POINT = "entry_point"
EXPOSES = "exposes"
# A chave da aresta e do nó: nenhuma chave de ``provides`` começa assim, então a consulta do mapa nunca a liga a um arquivo.
KEY_PREFIX = "ep:"
# Um arquivo gerado com milhares de rotas ou de textos não pode encher o índice sozinho. O teto de declarações fica abaixo de
# ``structure.MAX_EDGES``, e a camada vem primeiro em ``LAYERS``: o corte do conjunto nunca tira uma aresta ``exposes``.
MAX_DECLARATIONS = 300
MAX_CONSTANTS = 1000


class EntryPointExtractor:
    name = "entry-points"
    # Sobe quando o que ``surface.read`` devolve muda (um framework novo, uma regra de caminho nova) ou quando a chave da declaração muda.
    # 1: React Router (rotas em objeto e em ``<Route>``) e ASP.NET (Minimal API e controllers), com as constantes de texto de TypeScript e JavaScript.
    # 2: os verbos de ``route.ts`` do Next.js (sem nó: a rota é do caminho do arquivo) e Flutter (rotas nomeadas, go_router, GetX e auto_route), com as constantes de texto de Dart.
    version = 2
    languages = frozenset({"typescript", "javascript", "csharp", "dart"})

    def extract(self, path: str, text: str) -> Relations:
        relations = Relations()
        found = surface.read(path, text)
        if found is None or not (found.declarations or found.constants or found.screens):
            return relations
        kept = surface.FileSurface(
            path, found.declarations[:MAX_DECLARATIONS], dict(list(found.constants.items())[:MAX_CONSTANTS]),
            max(0, len(found.declarations) - MAX_DECLARATIONS), max(0, len(found.constants) - MAX_CONSTANTS), found.screens[:MAX_DECLARATIONS],
        )
        relations.surface = kept
        relations.dropped = kept.declarations_cut
        for name, declaration in zip(surface.keys(kept.declarations), kept.declarations, strict=True):
            # O que um arquivo de rota por arquivo escreve só é ponto de entrada se o projeto confirmar a pasta, e isso nenhum arquivo sozinho
            # sabe: fica na linha ``surface:`` e não vira nó, para o grafo não ganhar rota que a consulta depois não lista.
            if declaration.framework in surface.BY_FILE:
                continue
            key = KEY_PREFIX + name
            relations.nodes.append(DeclaredNode(ENTRY_POINT, key, name, declaration.line))
            relations.edges.append((EXPOSES, key))
            mark(relations, EXPOSES, key, declaration.line)
        return relations
