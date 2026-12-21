"""A conferência por amostragem: extrai de novo alguns arquivos do índice e compara com o que está gravado.

Serve para achar o que a reextração por linguagem não acha: um índice que diverge do que o extrator de hoje produz sem que a versão
do extrator tenha mudado (um defeito na gravação, uma regra que depende de outro arquivo, um banco editado por fora). Não roda sozinha:
quem chama escolhe quando e quantos arquivos, e nada é gravado.

Só se compara o que vale comparar. O arquivo que mudou desde a indexação (o hash do texto de hoje não é o gravado) e o que foi extraído
por uma versão antiga dos extratores da linguagem (a reextração ainda vai refazê-lo) saem em listas à parte, não como divergência.
"""

from __future__ import annotations

import hashlib
import random
from pathlib import Path

from knowledge import index, store
from knowledge.extract import extract, fingerprint

# O motor lê no máximo isto de cada arquivo (``KnowledgeSources.MaxChars``); o hash gravado é o do texto já cortado.
MAX_CHARS = 400_000
MAX_SHOWN = 10


def reconcile(
    index_root: str, project_id: str, root: str | None = None, sample: int = 20, seed: int | None = None,
    texts: dict[str, str] | None = None,
) -> dict:
    """
    Sorteia ``sample`` arquivos do índice (``seed`` fixa o sorteio), extrai de novo e devolve as diferenças. O texto vem de ``texts`` (por
    caminho) ou, faltando, da pasta ``root`` do projeto.

    ``divergent`` traz, por arquivo, o que a extração de hoje tem a mais (``added``) e a menos (``removed``) do que o índice, em ``provides``,
    ``edges`` e ``scopes``, e o corte. ``changed``, ``outdated`` e ``unreadable`` são os caminhos que não entraram na comparação.
    """
    path = store.index_file(index_root, project_id)
    empty = {"sampled": 0, "compared": 0, "divergent": [], "changed": [], "outdated": [], "unreadable": []}
    if not path.exists() or sample <= 0:
        return empty
    base = Path(root).resolve() if root else None
    with store.session(path) as conn:
        rows = conn.execute(
            "SELECT path, content_hash, language, extractor_fp, edges_dropped FROM documents WHERE substr(path, 1, 1) <> '@' ORDER BY path"
        ).fetchall()
        chosen = random.Random(seed).sample(rows, min(sample, len(rows)))
        report = {**empty, "sampled": len(chosen)}
        for document, digest, language, extracted_with, dropped in chosen:
            if extracted_with != fingerprint(language):
                report["outdated"].append(document)
                continue
            text = _text_of(document, texts, base)
            if text is None:
                report["unreadable"].append(document)
                continue
            if hashlib.sha256(text.encode("utf-8")).hexdigest() != digest:
                report["changed"].append(document)
                continue
            report["compared"] += 1
            found = _difference(conn, document, text, dropped)
            if found:
                report["divergent"].append({"path": document, **found})
    return report


def _text_of(document: str, texts: dict[str, str] | None, base: Path | None) -> str | None:
    if texts is not None and document in texts:
        return texts[document][:MAX_CHARS]
    if base is None:
        return None
    try:
        target = (base / document).resolve(strict=True)
        target.relative_to(base)
        data = target.read_bytes()
    except (OSError, ValueError):
        return None
    return data.decode("utf-8-sig", errors="replace")[:MAX_CHARS]


def _difference(conn, document: str, text: str, stored_dropped: int) -> dict:
    # O texto passa pela mesma regra de gravação (o frontmatter de tecnologias de um documento sai antes da extração).
    _, text = index.technologies_of(document, text)
    fresh = extract(document, text)
    stored = {
        "provides": set(conn.execute("SELECT key, scope FROM provides WHERE path = ?", (document,))),
        "edges": set(conn.execute("SELECT kind, target_key FROM graph_edges WHERE owner_file = ?", (document,))),
        "scopes": {row[0] for row in conn.execute("SELECT namespace FROM scopes WHERE path = ?", (document,))},
    }
    now = {"provides": set(fresh.provides), "edges": set(fresh.edges), "scopes": set(fresh.scopes)}
    found: dict = {}
    for name in ("provides", "edges", "scopes"):
        added, removed = sorted(now[name] - stored[name]), sorted(stored[name] - now[name])
        if added or removed:
            found[name] = {"added": [list(item) if isinstance(item, tuple) else item for item in added[:MAX_SHOWN]],
                           "removed": [list(item) if isinstance(item, tuple) else item for item in removed[:MAX_SHOWN]]}
    if fresh.dropped != stored_dropped:
        found["edgesDropped"] = {"stored": stored_dropped, "now": fresh.dropped}
    return found
