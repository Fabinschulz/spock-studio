"""O ``global using`` de C#, ligado na consulta ao projeto que ele vale.

``global using Shop.Domain;`` num arquivo vale para todos os arquivos do projeto, e o arquivo de cada um não diz isso. O extrator
lê um arquivo só: quem declara oferece ``csglobal:<namespace>`` (``knowledge.structure``), e esta camada, na consulta, dá a cada
arquivo os namespaces globais do projeto dele. É o desenho do alias de TypeScript (``knowledge.tsalias``): indexar o arquivo de globais
depois, ou editá-lo, muda a ligação dos outros sem reindexá-los.

O projeto de um arquivo é a pasta do ``.csproj`` mais próxima acima dele, como o MSBuild o monta (os ``.cs`` sob a pasta, menos os de um
projeto aninhado). Sem ``.csproj`` indexado acima do arquivo que declara, o global não vale para ninguém: a pasta dele não prova que
é a raiz do projeto, e uma aresta a mais num projeto vizinho custa mais do que a lacuna.

Fora do alcance: ``global using static`` (só os membros do tipo ficam à vista, e sem os nomes dos membros chamados nada prova quem os usa),
``global using Alias = ...``, o ``<Using Include=...>`` do ``.csproj`` e o ``Directory.Build.props``.
"""

from __future__ import annotations

import posixpath
import sqlite3

from knowledge.structure import GLOBAL_USING_PREFIX

_KEY_TO = GLOBAL_USING_PREFIX[:-1] + ";"
_PROJECT_SUFFIX = ".csproj"


class Globals:
    def __init__(self, declared: dict[str, set[str]], folders: set[str]) -> None:
        self._folders = folders
        self._by_project: dict[str, set[str]] = {}
        for path, namespaces in declared.items():
            project = self.project_of(path)
            if project is not None:
                self._by_project.setdefault(project, set()).update(namespaces)

    @classmethod
    def load(cls, conn: sqlite3.Connection) -> "Globals | None":
        """Os globais do índice, ou ``None`` quando nenhum arquivo declara um (quase sempre: a consulta nem olha os ``.csproj``)."""
        declared: dict[str, set[str]] = {}
        rows = conn.execute("SELECT path, key FROM provides WHERE key >= ? AND key < ?", (GLOBAL_USING_PREFIX, _KEY_TO))
        for path, key in rows:
            declared.setdefault(path, set()).add(key[len(GLOBAL_USING_PREFIX):])
        if not declared:
            return None
        folders = {posixpath.dirname(path) for (path,) in conn.execute("SELECT path FROM documents WHERE path LIKE ?", (f"%{_PROJECT_SUFFIX}",))}
        return cls(declared, folders)

    def project_of(self, path: str) -> str | None:
        """A pasta do ``.csproj`` mais próxima acima do arquivo (``""`` é a raiz do índice), ou ``None`` sem nenhum."""
        folder = posixpath.dirname(path)
        while True:
            if folder in self._folders:
                return folder
            if not folder:
                return None
            folder = posixpath.dirname(folder)

    def namespaces(self, path: str) -> set[str]:
        """Os namespaces que um ``global using`` do projeto põe à vista de ``path``."""
        project = self.project_of(path)
        return self._by_project.get(project, set()) if project is not None else set()


__all__ = ["Globals"]
