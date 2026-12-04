"""O índice num projeto grande, com o SQLite de verdade: quanto custa a primeira indexação em rodadas, quanto custa a rodada em
que nada mudou, quanto leva a busca com o índice cheio e de que tamanho fica o pedido que o motor manda.

O projeto é sintético e gerado em memória (o Python nunca lê o projeto: o texto chega do motor), na mesma proporção do gerador
de ``KnowledgeRefreshTimingTests``: código, documentação e configuração, de 2 a 6 mil caracteres por arquivo. As rodadas
seguem o motor (``KnowledgeSources.Batch``): a lista inteira a cada rodada, com texto só do que o índice não tem, até 1,5
milhão de caracteres.

Uso: ``python intelligence/evaluations/index_scale.py [arquivos] [--json] [--rounds]`` (padrão: 10000, o teto de arquivos do motor;
``--rounds`` mostra cada rodada).
"""

from __future__ import annotations

import hashlib
import json
import random
import sqlite3
import statistics
import sys
import tempfile
import time
from pathlib import Path
from typing import Any

if __package__ in (None, ""):
    sys.path.insert(0, str(Path(__file__).resolve().parents[1]))

from knowledge import index as rag  # noqa: E402
from knowledge import retrieval  # noqa: E402
from knowledge.chunking import MAX_CHUNKS  # noqa: E402

_PROJECT = "p-5b0c4a7e1d2f"
# O orçamento de texto de uma rodada no motor (KnowledgeSources.MaxTextChars).
ROUND_CHARS = 1_500_000
_WORDS = (
    "pedido cliente estoque frete pagamento nota fiscal entrega prazo desconto cupom carrinho produto preço imposto cálculo "
    "regra validação serviço repositório consulta relatório auditoria permissão sessão usuário endereço transportadora "
    "devolução reembolso cobrança assinatura plano fatura integração fila evento mensagem tentativa limite configuração "
    "ambiente versão migração índice busca filtro página ordenação resumo histórico situação"
).split()
_QUERIES = (
    "como é feito o cálculo do frete do pedido", "onde fica a validação do cupom de desconto", "regra de reembolso da devolução",
    "relatório de auditoria por usuário", "tentativa de cobrança da assinatura", "limite de estoque do produto",
    "integração com a transportadora", "configuração do ambiente de migração", "histórico de situação da entrega",
    "permissão de sessão do cliente", "Classe0123 Calcular03", "item0042Passo01", "consulta paginada com ordenação",
    "fila de eventos de pagamento", "nota fiscal e imposto", "prazo de entrega por endereço", "resumo do carrinho",
    "plano da fatura mensal", "mensagem de erro da validação", "versão do índice de busca",
)


def synthetic_sources(count: int) -> list[dict]:
    """Na ordem em que o motor manda: documentação, C#, o resto do código e configuração."""
    plan = (
        ("docs/area{group:02d}/guia{i:05d}.md", 0.20, _markdown, 10),
        ("backend/src/App/Modulo{group:02d}/Classe{i:05d}.cs", 0.40, _csharp, 30),
        ("web/src/feature{group:02d}/item{i:05d}.ts", 0.20, _typescript, 20),
        ("jobs/tarefa{group:02d}/rotina{i:05d}.py", 0.10, _python, 20),
        ("config/grupo{group:02d}/dados{i:05d}.json", 0.10, _json, 10),
    )
    sources: list[dict] = []
    for position, (pattern, share, render, groups) in enumerate(plan):
        amount = count - len(sources) if position == len(plan) - 1 else round(count * share)
        for i in range(amount):
            text = render(i)
            sources.append({
                "path": pattern.format(group=i % groups, i=i),
                "hash": hashlib.sha256(text.encode("utf-8")).hexdigest(),
                "text": text,
            })
    return sources


def run(count: int, *, verbose: bool = False) -> dict[str, Any]:
    sources = synthetic_sources(count)
    listing = [{"path": source["path"], "hash": source["hash"]} for source in sources]
    with tempfile.TemporaryDirectory(ignore_cleanup_errors=True) as index_root:
        rounds: list[dict[str, Any]] = []
        started = time.perf_counter()
        while True:
            indexed = {item["path"]: item["hash"] for item in rag.manifest(index_root, _PROJECT)}
            request = _round(sources, indexed)
            body = engine_body_bytes(request)
            before = time.perf_counter()
            stats = rag.sync(index_root, _PROJECT, request)
            rounds.append({"seconds": time.perf_counter() - before, "bodyBytes": body, "updated": stats["updated"]})
            if verbose:
                print(f"rodada {len(rounds)}: {rounds[-1]['seconds']:.2f} s, {stats['updated']} gravados, {stats['pending']} pendentes",
                      file=sys.stderr, flush=True)
            if stats["pending"] == 0 or stats["updated"] == 0:
                break
        total = time.perf_counter() - started
        seconds = [item["seconds"] for item in rounds]
        edge = max(1, len(rounds) // 10)
        # A última rodada leva só a sobra: fica de fora da comparação entre o começo e o fim.
        full = seconds[:-1] or seconds
        index_file = Path(index_root) / "projects" / _PROJECT / "knowledge" / "index.sqlite"
        report = {
            "files": count,
            "chars": sum(len(source["text"]) for source in sources),
            "documents": stats["documents"],
            "chunks": stats["chunks"],
            "valid": stats["valid"],
            "pending": stats["pending"],
            "rounds": len(rounds),
            "firstIndexSeconds": round(total, 2),
            "roundSecondsFirst": round(statistics.median(full[:edge]), 3),
            "roundSecondsLast": round(statistics.median(full[-edge:]), 3),
            "roundSecondsMax": round(max(seconds), 3),
            "roundBodyBytesMax": max(item["bodyBytes"] for item in rounds),
            "listBodyBytes": engine_body_bytes(listing),
            "unchangedRoundSeconds": _median(lambda: rag.sync(index_root, _PROJECT, listing)),
            "manifestSeconds": _median(lambda: rag.manifest(index_root, _PROJECT)),
            "indexBytes": index_file.stat().st_size,
            "fixedSteps": _fixed_steps(index_file),
        }
        report.update(_search_latency(index_root))
    return report


def _round(sources: list[dict], indexed: dict[str, str]) -> list[dict]:
    budget = ROUND_CHARS
    request = []
    for source in sources:
        item = {"path": source["path"], "hash": source["hash"]}
        if indexed.get(source["path"]) != source["hash"] and len(source["text"]) <= budget:
            budget -= len(source["text"])
            item["text"] = source["text"]
        request.append(item)
    return request


def engine_body_bytes(sources: list[dict]) -> int:
    """
    O tamanho do pedido como o motor o escreve (``JsonNode.ToJsonString()`` do .NET): além do que o ``ensure_ascii`` já faz
    (\\uXXXX para o que não é ASCII), ele troca aspas e os sinais ``< > & ' +`` e a crase por \\uXXXX.
    """
    body = json.dumps({"schema": "ai.knowledge.sync.v1", "projectId": _PROJECT, "knowledgeRoot": "C:/dados", "sources": sources},
                      separators=(",", ":"), ensure_ascii=True)
    extra = 0
    for source in sources:
        for value in (source["path"], source.get("text", "")):
            extra += 4 * value.count('"') + 5 * sum(value.count(sign) for sign in "<>&'+`")
    return len(body) + extra


def _median(action, repeats: int = 5) -> float:
    samples = []
    for _ in range(repeats):
        before = time.perf_counter()
        action()
        samples.append(time.perf_counter() - before)
    return round(statistics.median(samples), 4)


def _fixed_steps(index_file: Path) -> dict[str, float]:
    """O que a sincronização faz toda vez, mude o que mudar: as consultas que não dependem da lista."""
    steps = {
        "documents": "SELECT path, content_hash, version FROM documents",
        "countDocuments": "SELECT COUNT(*) FROM documents",
        "countChunks": "SELECT COUNT(*) FROM chunks",
        "orphans": "SELECT COUNT(*) FROM documents d WHERE NOT EXISTS (SELECT 1 FROM chunks c WHERE c.path = d.path)",
        "truncated": f"SELECT COUNT(*) FROM (SELECT path FROM chunks GROUP BY path HAVING COUNT(*) >= {MAX_CHUNKS})",
    }
    conn = sqlite3.connect(index_file)
    try:
        return {name: _median(lambda sql=sql: conn.execute(sql).fetchall()) for name, sql in steps.items()}
    finally:
        conn.close()


def _search_latency(index_root: str) -> dict[str, float]:
    fused, lexical = [], []
    for query in _QUERIES:
        before = time.perf_counter()
        retrieval.search(index_root, _PROJECT, query)
        fused.append(time.perf_counter() - before)
        before = time.perf_counter()
        rag.lexical(index_root, _PROJECT, query)
        lexical.append(time.perf_counter() - before)
    return {
        "searchSecondsMedian": round(statistics.median(fused), 4),
        "searchSecondsMax": round(max(fused), 4),
        "lexicalSecondsMedian": round(statistics.median(lexical), 4),
        "lexicalSecondsMax": round(max(lexical), 4),
    }


def _size(seed: int) -> int:
    return 2_000 + seed * 7919 % 4_001


def _phrase(rng: random.Random, words: int) -> str:
    return " ".join(rng.choice(_WORDS) for _ in range(words))


def _csharp(i: int) -> str:
    rng = random.Random(1_000 + i)
    parts = [f"namespace Loja.Modulo{i % 30:02d};\n\npublic class Classe{i:05d}\n{{\n"]
    length, member = len(parts[0]), 0
    while length < _size(i):
        piece = (f"    // {_phrase(rng, 9)}\n    public decimal Calcular{member:02d}(decimal valor) => "
                 f"valor * {rng.randint(2, 89)}m + {rng.randint(1, 499)}m;\n\n")
        parts.append(piece)
        length += len(piece)
        member += 1
    return "".join(parts) + "}\n"


def _typescript(i: int) -> str:
    rng = random.Random(20_000 + i)
    parts = [f"// {_phrase(rng, 8)}\n"]
    length, member = len(parts[0]), 0
    while length < _size(i + 1):
        piece = (f"export function item{i:05d}Passo{member:02d}(valor: number): number {{\n  // {_phrase(rng, 9)}\n"
                 f"  return valor * {rng.randint(2, 89)} + {rng.randint(1, 499)};\n}}\n\n")
        parts.append(piece)
        length += len(piece)
        member += 1
    return "".join(parts)


def _python(i: int) -> str:
    rng = random.Random(30_000 + i)
    parts = [f'"""{_phrase(rng, 8)}."""\n\n']
    length, member = len(parts[0]), 0
    while length < _size(i + 4):
        piece = (f"def rotina_{i:05d}_passo_{member:02d}(valor: float) -> float:\n    # {_phrase(rng, 9)}\n"
                 f"    return valor * {rng.randint(2, 89)} + {rng.randint(1, 499)}\n\n\n")
        parts.append(piece)
        length += len(piece)
        member += 1
    return "".join(parts)


def _markdown(i: int) -> str:
    rng = random.Random(40_000 + i)
    parts = [f"# Guia {i:05d}: {_phrase(rng, 4)}\n\n"]
    length, section = len(parts[0]), 1
    while length < _size(i + 2):
        piece = f"## Seção {section}: {_phrase(rng, 3)}\n\n{_phrase(rng, 40)}.\n\n{_phrase(rng, 35)}.\n\n"
        parts.append(piece)
        length += len(piece)
        section += 1
    return "".join(parts)


def _json(i: int) -> str:
    rng = random.Random(60_000 + i)
    items: list[dict] = []
    length = 0
    while length < _size(i + 3):
        phrase = _phrase(rng, 10)
        items.append({"id": len(items) + 1, "descricao": phrase, "peso": rng.randint(1, 899)})
        length += len(phrase) + 40
    return json.dumps({"grupo": i % 10, "nome": f"dados{i:05d}", "itens": items}, ensure_ascii=False, indent=2) + "\n"


if __name__ == "__main__":
    args = [arg for arg in sys.argv[1:] if not arg.startswith("-")]
    result = run(int(args[0]) if args else 10_000, verbose="--rounds" in sys.argv[1:])
    if "--json" in sys.argv[1:]:
        print(json.dumps(result, ensure_ascii=False))
    else:
        for key, value in result.items():
            print(f"{key}: {value}")
