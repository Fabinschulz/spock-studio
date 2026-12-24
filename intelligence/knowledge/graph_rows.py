"""As linhas do grafo (``nodes``, ``graph_edges``, ``edge_evidence``) que cada arquivo possui.

Todas as linhas pertencem ao arquivo que as gerou (``owner_file`` nas arestas, ``file`` nos nós), então reindexar ou remover um
arquivo apaga e regrava só as dele. Por isso a aresta guarda a chave bruta que o arquivo procura (``cs:Pedido``) e não o nó de
destino: a ligação depende dos outros arquivos e continua sendo feita na consulta (``knowledge.graph``). O desenho e as
alternativas estão em ``docs/project-brain/intelligence-2/04_KNOWLEDGE_GRAPH_SPEC.md`` (seção 5).

Cada aresta grava o extrator que a produziu (``nome@versão``), a classe de confiança que a gravação pode afirmar e, onde o extrator sabe,
a posição do trecho em ``edge_evidence`` (arquivo, linhas e hash do trecho, nunca o trecho). Os leitores de ``knowledge.graph``,
``knowledge.activity`` e ``knowledge.releases`` leem ``graph_edges`` direto: a tabela ``edges`` e a visão ``edges_compat`` do esquema
anterior saíram no esquema 11 (documento 4, seção 5).

O que o arquivo declara além dos tipos (``Relations.nodes``: os pontos de entrada e as chamadas externas) vira nó dele, e a aresta cuja chave é a de um
desses nós já aponta para ele: os dois nascem do mesmo arquivo, então não há o que ligar na consulta.

Quem passa um ``timeline.Recorder`` também grava a linha do tempo: as linhas do arquivo ganham ``first_revision`` e ``last_revision``
reais e a diferença de arestas vira ``edge_events`` (``knowledge.timeline``). Sem ele os carimbos são ``NO_REVISION`` e nada é gravado.
"""

from __future__ import annotations

import hashlib
import sqlite3

from knowledge import timeline
from knowledge.structure import Relations

FILE = "file"
SYMBOL = "symbol"
# Os prefixos de ``provides`` cuja chave nomeia um tipo declarado: viram nó ``symbol``. Os demais (``path:``, ``py:``, ``name:``) são
# apelidos do arquivo e ficam só em ``provides``. Um prefixo novo funciona sem entrar aqui; entrar só o faz aparecer como nó.
SYMBOL_PREFIXES = frozenset({"cs", "jvm"})

# As classes que a gravação pode afirmar (documento 4, seção 2). ``resolved``, ``ambiguous`` e ``approved`` dependem de outra coisa que
# não o texto do arquivo (análise semântica, a ligação entre arquivos, a decisão de uma pessoa) e não são gravadas aqui.
EXTRACTED = "extracted"
INFERRED = "inferred"
DECLARED = "declared"
BROKEN = "broken"
# Por tipo de aresta, não por linguagem: a classe diz quão explícita é a relação no texto, e isso é do tipo. Um tipo que ninguém
# registrou aqui sai ``inferred``, que é a afirmação mais fraca entre as que um extrator pode fazer.
CONFIDENCE_BY_KIND = {
    "imports": EXTRACTED,  # a sintaxe diz o caminho ou o pacote
    "exposes": EXTRACTED,  # a declaração da rota ou do endpoint está escrita no arquivo
    "calls_external": INFERRED,  # a chamada está escrita; que o receptor é um cliente HTTP é dedução do leitor
    "uses": INFERRED,  # o tipo citado por nome, com o namespace à vista: o nome parece um tipo, e quem liga é a consulta
    "tests": INFERRED,  # a convenção de nome do arquivo de teste
    "touches": EXTRACTED,  # o commit lista os arquivos que mudou
    "violates": BROKEN,  # a análise de arquitetura diz que o código contradiz a regra
    "changes": DECLARED,  # o pull request e a execução afirmam; o índice não confere o diff
    "includes": DECLARED,
    # ``approved`` exige saber que uma pessoa aprovou, e o índice só vê o documento que aponta para o arquivo.
    "anchors": DECLARED,
}
DEFAULT_CONFIDENCE = INFERRED
# As arestas por caminho (``touches`` e os links) vêm dos documentos que o motor monta, e não de um extrator de ``knowledge.extract``.
ENGINE_EXTRACTOR = "engine-links@1"
# Uma ``Relations`` montada à mão, sem passar por ``knowledge.extract``, não diz quem a produziu.
UNATTRIBUTED_EXTRACTOR = "unattributed@0"
# O carimbo de quem grava sem linha do tempo (``write`` sem ``Recorder``).
NO_REVISION = 0
LIVE = "live"


def file_id(path: str) -> str:
    return f"{FILE}:{path}"


def declared_id(kind: str, path: str, key: str) -> str:
    return f"{kind}:{path}#{key}"


def edge_id(kind: str, source_id: str, target_key: str) -> str:
    """
    Estável entre reindexações do mesmo arquivo: é o que a linha do tempo da 3.7 vai usar para dizer que a aresta é a mesma. O extrator
    não entra: a aresta é uma só por ``(tipo, origem, chave)`` mesmo quando duas camadas a produzem, e subir a versão de um extrator
    não pode fazer todas as arestas dele parecerem removidas e acrescentadas.
    """
    text = "\0".join((kind, source_id, target_key))
    return hashlib.blake2b(text.encode("utf-8"), digest_size=8).hexdigest()


def text_lines(text: str) -> list[str]:
    """As linhas como a evidência as numera: só ``\\n`` separa (o ``\\r`` de um arquivo CRLF fica na linha e sai no hash). Quem lê o disco usa a mesma regra."""
    return text.split("\n")


def snippet_hash(lines: list[str], start: int, end: int) -> str:
    """O hash das linhas ``start`` a ``end`` (a partir de 1, inclusive), sem o ``\\r`` final de cada uma. Mudou o hash, o trecho citado mudou."""
    body = "\n".join(line.rstrip("\r") for line in lines[start - 1 : end])
    return hashlib.blake2b(body.encode("utf-8"), digest_size=8).hexdigest()


def write(
    conn: sqlite3.Connection,
    path: str,
    language: str,
    module: str,
    relations: Relations,
    path_edges: list[tuple[str, str]],
    text: str = "",
    previous: timeline.Previous | None = None,
    recorder: timeline.Recorder | None = None,
) -> None:
    """
    ``relations.edges`` são arestas por chave (``target_id`` nulo, ligadas na consulta, a não ser que a chave seja a de um nó que o
    próprio arquivo declara); ``path_edges`` são as que já apontam para um caminho (commit para arquivo, links do motor), e o destino
    delas é o nó de arquivo, de id determinístico e sem consulta.
    ``text`` é o mesmo texto de onde ``relations`` saiu: é dele que sai o hash do trecho da evidência.
    Chame depois de ``delete``: as linhas antigas do arquivo já saíram, e ``previous`` (de ``timeline.previous_of``, lido antes de apagar)
    diz quais eram.
    """
    source_id = file_id(path)
    nodes: dict[str, tuple] = {source_id: (source_id, FILE, path, path, None, None, module, language)}
    for key, scope in relations.provides:
        prefix, _, name = key.partition(":")
        if prefix not in SYMBOL_PREFIXES:
            continue
        node = f"{SYMBOL}:{path}#{key}@{scope}"
        qualified = f"{scope}.{name}" if scope else name
        nodes.setdefault(node, (node, SYMBOL, qualified, path, None, None, module, language))
    declared: dict[str, str] = {}
    for item in relations.nodes:
        node = declared_id(item.kind, path, item.key)
        declared[item.key] = node
        nodes.setdefault(node, (node, item.kind, item.name, path, item.line, item.line, module, language))

    # A mesma chave pode repetir no arquivo (listas de commits e de links não são deduplicadas na origem): ``weight`` conta.
    weights: dict[tuple[str, str, str | None], int] = {}
    by_key: set[tuple[str, str, str | None]] = set()
    for kind, target in relations.edges:
        key = (kind, target, declared.get(target))
        by_key.add(key)
        weights[key] = weights.get(key, 0) + 1
    for kind, target in path_edges:
        key = (kind, target, file_id(target))
        weights[key] = weights.get(key, 0) + 1
    rows = []
    evidence = []
    identity: dict[str, tuple[str, str, str]] = {}
    lines = text_lines(text) if relations.lines and text else []
    for (kind, target, target_id), weight in weights.items():
        identifier = edge_id(kind, source_id, target)
        identity[identifier] = (kind, source_id, target)
        extracted = (kind, target, target_id) in by_key
        origins = relations.origins.get((kind, target)) if extracted else None
        extractor = ("+".join(origins) if origins else UNATTRIBUTED_EXTRACTOR) if extracted else ENGINE_EXTRACTOR
        rows.append((identifier, kind, source_id, target_id, target, CONFIDENCE_BY_KIND.get(kind, DEFAULT_CONFIDENCE), extractor, weight))
        span = relations.lines.get((kind, target)) if extracted else None
        if span and 1 <= span[0] <= span[1] <= len(lines):
            evidence.append((identifier, path, span[0], span[1], snippet_hash(lines, *span)))
    # Um arquivo que não mudou o grafo (mesmas arestas e mesmos nós) guarda os carimbos de antes; um que mudou carimba tudo com a
    # revisão dele e preserva só o ``first_revision`` do que continua existindo.
    prior = previous or timeline.Previous()
    revision = recorder.settle(path, prior, set(nodes), identity) if recorder is not None else NO_REVISION

    def stamps(known: tuple | None) -> tuple[int, int]:
        if revision is None:
            return known[0], known[1]
        return (known[0] if known else revision), revision

    conn.executemany(
        "INSERT INTO nodes VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?)",
        [(*node, *stamps(prior.nodes.get(node[0])), LIVE) for node in nodes.values()],
    )
    conn.executemany(
        "INSERT INTO graph_edges(id, kind, source_id, target_id, target_key, confidence, extractor, weight, first_revision, last_revision, owner_file) "
        "VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?)",
        [(*row, *stamps(prior.edges.get(row[0])), path) for row in rows],
    )
    conn.executemany("INSERT INTO edge_evidence(edge_id, file, start_line, end_line, snippet_hash) VALUES (?, ?, ?, ?, ?)", evidence)


def delete(conn: sqlite3.Connection, path: str) -> None:
    conn.execute("DELETE FROM edge_evidence WHERE edge_id IN (SELECT id FROM graph_edges WHERE owner_file = ?)", (path,))
    conn.execute("DELETE FROM graph_edges WHERE owner_file = ?", (path,))
    conn.execute("DELETE FROM nodes WHERE file = ?", (path,))
