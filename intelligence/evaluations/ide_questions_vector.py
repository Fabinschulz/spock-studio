"""PoC da PB-8 (docs/project-brain/README.md): um canal vetorial local ganha da busca lexical nas perguntas da IDE?

Fora do produto: nada daqui entra em ``requirements.lock``, no pacote nem no motor. Para cada projeto, o executor embute os MESMOS
trechos que o índice lexical guarda (a tabela ``chunks``) e responde cada pergunta de três jeitos, com as contas de
``ide_questions.py`` (``measure``, ``summarize``):

* ``lexical``: a busca de hoje, ``knowledge.retrieval.search`` (BM25, símbolos, mapa e glossário pt-en);
* ``vector``: só o vetor, cosseno em força bruta com numpy, com os mesmos filtros da busca lexical (commits fora, filtro de stack,
  no máximo ``retrieval.PER_FILE`` trechos por arquivo);
* ``hybrid``: fusão por RRF (``1 / (60 + posição)``, o mesmo k do ``retrieval``) do topo 50 da busca lexical com o topo 50 do vetor,
  pesos iguais. Foi escolhido antes de medir e não foi afinado: com 9 perguntas que a busca erra, afinar um peso mede o acaso.

O modelo é o ``intfloat/multilingual-e5-small`` (MIT, 12 camadas, dimensão 384) em ONNX, na forma da ficha oficial: ``query: `` na
pergunta e ``passage: `` no trecho, média dos vetores das palavras e normalização L2, no máximo 512 tokens.

As dependências são OPCIONAIS e ficam num venv de teste fora do repositório: ``onnxruntime``, ``tokenizers`` e ``numpy``. Sem elas o
módulo importa, a busca lexical roda, e quem pede ``vector`` ou ``hybrid`` recebe uma mensagem que diz o que instalar. Os arquivos do
modelo (``tokenizer.json`` e o ``.onnx``) ficam numa pasta indicada por ``--model-dir`` ou ``MARILIZ_E5_DIR``.

Uso::

    python intelligence/evaluations/ide_questions_vector.py --model-dir PASTA [--projects shop,spock] [--spock-root PASTA]
        [--methods lexical,vector,hybrid] [--model-file model.onnx] [--passage body|path] [--no-expand] [--no-mention] [--json] [--output ARQUIVO]
    python intelligence/evaluations/ide_questions_vector.py --external MEU.json --root PASTA_DO_PROJETO --model-dir PASTA
"""

from __future__ import annotations

import argparse
import json
import math
import os
import platform
import sqlite3
import sys
import tempfile
import time
from collections.abc import Callable, Sequence
from contextlib import closing
from dataclasses import dataclass
from pathlib import Path
from typing import Any

if __package__ in (None, ""):
    sys.path.insert(0, str(Path(__file__).resolve().parents[1]))

from evaluations import ide_questions as ide  # noqa: E402
from evaluations import ide_questions_external as external  # noqa: E402
from evaluations.project_recall import project_sources  # noqa: E402
from knowledge import index as rag  # noqa: E402
from knowledge import store  # noqa: E402
from knowledge import retrieval  # noqa: E402

MODEL_ID = "intfloat/multilingual-e5-small"
MODEL_DIR_ENV = "MARILIZ_E5_DIR"
DEFAULT_MODEL_FILE = "model.onnx"
DIMENSION = 384
MAX_TOKENS = 512
QUERY_PREFIX = "query: "
PASSAGE_PREFIX = "passage: "
RRF_K = retrieval.RRF_K
# O mesmo número de candidatos que a busca de produção junta de cada canal antes de fundir.
CANDIDATES = 50
METHODS = ("lexical", "vector", "hybrid")
PASSAGES = ("body", "path")
SPOCK_PROJECT_ID = "p-5b0c4a7e1d2f"
ACTIVITY = rag.ACTIVITY_PREFIX
INSTALL_HINT = (
    "Instale as dependências opcionais num venv de teste FORA do repositório (nada disto entra em requirements.lock): "
    "uv pip install --no-deps onnxruntime tokenizers numpy flatbuffers protobuf packaging. "
    f"Os arquivos do modelo {MODEL_ID} (licença MIT: onnx/tokenizer.json e onnx/model.onnx) ficam numa pasta indicada por "
    f"--model-dir ou {MODEL_DIR_ENV}."
)


class VectorUnavailable(RuntimeError):
    """O canal vetorial não pode rodar: falta uma dependência opcional ou um arquivo do modelo. A mensagem diz o que fazer."""


# ---------- o modelo ----------

def load_runtime() -> tuple[Any, Any, Any]:
    """``(numpy, onnxruntime, Tokenizer)``. Os imports pesados só acontecem aqui, para o módulo importar sem eles."""
    missing = []
    modules: list[Any] = []
    for name, attribute in (("numpy", None), ("onnxruntime", None), ("tokenizers", "Tokenizer")):
        try:
            module = __import__(name)
        except ImportError:
            missing.append(name)
            continue
        modules.append(getattr(module, attribute) if attribute else module)
    if missing:
        raise VectorUnavailable(f"o canal vetorial precisa de {', '.join(missing)}, que não estão instalados. {INSTALL_HINT}")
    return modules[0], modules[1], modules[2]


class Embedder:
    """O ``multilingual-e5-small`` em ONNX, na CPU. ``embed`` devolve vetores float32 de norma 1, na ordem dos textos."""

    def __init__(
        self, model_dir: str | Path | None = None, model_file: str = DEFAULT_MODEL_FILE, threads: int | None = None,
    ) -> None:
        self._np, ort, tokenizer_class = load_runtime()
        chosen = str(model_dir or os.environ.get(MODEL_DIR_ENV) or "")
        if not chosen or not Path(chosen).is_dir():
            raise VectorUnavailable(f"a pasta do modelo não existe ou não foi indicada ({chosen or '--model-dir'}). {INSTALL_HINT}")
        folder = Path(chosen)
        for name in ("tokenizer.json", model_file):
            if not (folder / name).is_file():
                raise VectorUnavailable(f"falta {name} em {folder}. {INSTALL_HINT}")
        self.model = f"{MODEL_ID}/{model_file}"
        self.dimension = DIMENSION
        self.tokens_embedded = 0
        self._tokenizer = tokenizer_class.from_file(str(folder / "tokenizer.json"))
        self._tokenizer.enable_truncation(max_length=MAX_TOKENS)
        self._tokenizer.enable_padding(pad_id=self._tokenizer.token_to_id("<pad>"), pad_token="<pad>")
        options = ort.SessionOptions()
        if threads:
            options.intra_op_num_threads = threads
        self._session = ort.InferenceSession(str(folder / model_file), sess_options=options, providers=["CPUExecutionProvider"])
        self._inputs = {item.name for item in self._session.get_inputs()}
        self.runtime = f"onnxruntime {ort.__version__}"

    def embed(
        self, texts: Sequence[str], prefix: str, batch_size: int = 32, progress: Callable[[int, int], None] | None = None,
    ) -> Any:
        np = self._np
        out = np.empty((len(texts), self.dimension), dtype=np.float32)
        # Textos de tamanho parecido no mesmo lote: o preenchimento de um lote é o do maior texto dele.
        order = sorted(range(len(texts)), key=lambda at: len(texts[at]))
        for start in range(0, len(order), batch_size):
            picked = order[start : start + batch_size]
            encoded = self._tokenizer.encode_batch([prefix + texts[at] for at in picked])
            ids = np.asarray([item.ids for item in encoded], dtype=np.int64)
            mask = np.asarray([item.attention_mask for item in encoded], dtype=np.int64)
            feeds = {"input_ids": ids, "attention_mask": mask}
            if "token_type_ids" in self._inputs:
                feeds["token_type_ids"] = np.zeros_like(ids)
            hidden = self._session.run(None, feeds)[0]
            weights = mask[..., None].astype(np.float32)
            pooled = (hidden * weights).sum(axis=1) / np.maximum(weights.sum(axis=1), 1.0)
            out[picked] = pooled / np.maximum(np.linalg.norm(pooled, axis=1, keepdims=True), 1e-12)
            self.tokens_embedded += int(mask.sum())
            if progress:
                progress(min(start + batch_size, len(order)), len(order))
        return out


# ---------- os trechos e o vetor ----------

@dataclass
class Chunks:
    """Os trechos do índice lexical, ordenados por id: o desempate do vetor é o mesmo da busca (``(-nota, id)``)."""

    ids: list[str]
    paths: list[str]
    bodies: list[str]
    technologies: list[frozenset[str]]

    def __len__(self) -> int:
        return len(self.ids)


def read_chunks(index_root: str, project_id: str) -> Chunks:
    # O arquivo do índice é uma decisão de ``knowledge.index``: aqui só se lê o que ele gravou.
    with closing(sqlite3.connect(store.index_file(index_root, project_id))) as conn:
        rows = conn.execute(
            "SELECT c.chunk_id, c.path, c.body, d.technologies FROM chunks c JOIN documents d ON d.path = c.path ORDER BY c.chunk_id"
        ).fetchall()
    return Chunks(
        [row[0] for row in rows], [row[1] for row in rows], [row[2] for row in rows],
        [frozenset(item for item in row[3].split(",") if item) for row in rows],
    )


def passage_text(path: str, body: str, passage: str) -> str:
    """O que se embute de um trecho: o corpo, o mesmo texto que a busca lexical indexa; ou o caminho e o corpo."""
    return f"{path}\n{body}" if passage == "path" else body


def index_bytes(index_root: str, project_id: str) -> int:
    return store.index_file(index_root, project_id).stat().st_size


def peak_memory_mb() -> float | None:
    """O pico da memória física do processo até agora, sem dependência extra."""
    if sys.platform == "win32":
        import ctypes
        from ctypes import wintypes

        class Counters(ctypes.Structure):
            _fields_ = [("cb", wintypes.DWORD), ("PageFaultCount", wintypes.DWORD), ("PeakWorkingSetSize", ctypes.c_size_t),
                        ("WorkingSetSize", ctypes.c_size_t), ("QuotaPeakPagedPoolUsage", ctypes.c_size_t),
                        ("QuotaPagedPoolUsage", ctypes.c_size_t), ("QuotaPeakNonPagedPoolUsage", ctypes.c_size_t),
                        ("QuotaNonPagedPoolUsage", ctypes.c_size_t), ("PagefileUsage", ctypes.c_size_t),
                        ("PeakPagefileUsage", ctypes.c_size_t)]

        counters = Counters()
        counters.cb = ctypes.sizeof(counters)
        process = ctypes.c_void_p(ctypes.windll.kernel32.GetCurrentProcess())
        ok = ctypes.windll.psapi.GetProcessMemoryInfo(process, ctypes.byref(counters), counters.cb)
        return round(counters.PeakWorkingSetSize / 1048576, 1) if ok else None
    try:
        import resource
    except ImportError:
        return None
    peak = resource.getrusage(resource.RUSAGE_SELF).ru_maxrss
    return round(peak / (1048576 if sys.platform == "darwin" else 1024), 1)


# ---------- a busca ----------

def fuse(rankings: Sequence[Sequence[str]], k: int = RRF_K) -> list[tuple[str, float]]:
    """Reciprocal Rank Fusion: cada lista dá ``1 / (k + posição)`` a cada item, e as notas se somam. Empate pelo id."""
    scores: dict[str, float] = {}
    for ranking in rankings:
        for position, item in enumerate(ranking, start=1):
            scores[item] = scores.get(item, 0.0) + 1.0 / (k + position)
    return sorted(scores.items(), key=lambda entry: (-entry[1], entry[0]))


def cap_per_file(ids: Sequence[str], path_of: dict[str, str], limit: int, per_file: int = retrieval.PER_FILE) -> list[str]:
    """Os ``limit`` primeiros, com no máximo ``per_file`` trechos de cada arquivo: a regra da busca de produção."""
    kept: list[str] = []
    seen: dict[str, int] = {}
    for chunk_id in ids:
        if len(kept) == limit:
            break
        path = path_of[chunk_id]
        if seen.get(path, 0) == per_file:
            continue
        seen[path] = seen.get(path, 0) + 1
        kept.append(chunk_id)
    return kept


class VectorSearch:
    """Cosseno em força bruta sobre todos os trechos que a busca lexical deixaria passar (sem commits, com o filtro de stack)."""

    def __init__(self, chunks: Chunks, matrix: Any, technologies: Sequence[str], np: Any) -> None:
        wanted = set(technologies)
        self._np = np
        self._chunks = chunks
        self._matrix = matrix
        self._eligible = np.array(
            [not path.startswith(ACTIVITY) and (not wanted or not tech or bool(wanted & tech)) for path, tech in zip(chunks.paths, chunks.technologies, strict=True)],
            dtype=bool,
        )

    def rank(self, query_vector: Any, top: int = CANDIDATES) -> list[str]:
        np = self._np
        scores = np.where(self._eligible, self._matrix @ query_vector, -np.inf)
        # Os trechos já estão em ordem de id: o desempate estável é o da busca lexical.
        order = np.argsort(-scores, kind="stable")[:top]
        return [self._chunks.ids[at] for at in order if np.isfinite(scores[at])]


def sign_test(wins: int, losses: int) -> float:
    """Valor p exato (dois lados) de que ganhos e perdas vêm de uma moeda justa: ``wins`` e ``losses`` são as perguntas que diferem."""
    total = wins + losses
    if total == 0:
        return 1.0
    tail = sum(math.comb(total, count) for count in range(0, min(wins, losses) + 1)) / 2**total
    return round(min(1.0, 2 * tail), 4)


# ---------- as medições ----------

@dataclass
class Corpus:
    name: str
    project_id: str
    technologies: tuple[str, ...]
    cases: list[dict]
    sources: Callable[[], tuple[list[dict], list[dict]]]


def corpora(document: dict, projects: Sequence[str], spock_root: Path) -> list[Corpus]:
    manifest = ide.load_manifest()
    found = []
    for project in projects:
        cases = [case for case in document["cases"] if case["project"] == project]
        if not cases:
            continue
        if project == "shop":
            files, activity = ide.shop_sources(manifest, stale=False)
            found.append(Corpus("shop", manifest["projectId"], tuple(manifest["stacks"]), cases, lambda f=files, a=activity: (f, a)))
        else:
            found.append(Corpus("spock", SPOCK_PROJECT_ID, (), cases, lambda root=spock_root: (project_sources(root), [])))
    return found


def external_corpus(document: dict, root: Path) -> Corpus:
    cases = [{**case, "project": "external"} for case in document["cases"]]
    return Corpus(document["project"]["name"], external.PROJECT_ID, external.stacks_of(document), cases, lambda: (project_sources(root), []))


def evaluate(
    corpus: Corpus, embedder: Any | None, methods: Sequence[str], *, passage: str = "body", expand_query: bool = True,
    mention: bool = True, log: Callable[[str], None] = lambda message: None,
) -> dict[str, Any]:
    """Mede um projeto: ``{"rows": {método: [linhas de measure]}, "stats": {...}}``."""
    wants_vector = any(method in ("vector", "hybrid") for method in methods)
    if wants_vector and embedder is None:
        raise VectorUnavailable(f"o canal vetorial precisa do modelo carregado. {INSTALL_HINT}")
    stats: dict[str, Any] = {"project": corpus.name, "questions": len(corpus.cases)}
    with tempfile.TemporaryDirectory(ignore_cleanup_errors=True) as root:
        files, activity = corpus.sources()
        started = time.perf_counter()
        rag.sync(root, corpus.project_id, files)
        if activity:
            rag.sync(root, corpus.project_id, activity, scope="activity")
        chunks = read_chunks(root, corpus.project_id)
        stats.update(files=len(files), chunks=len(chunks), lexicalIndexSeconds=round(time.perf_counter() - started, 2),
                     lexicalIndexBytes=index_bytes(root, corpus.project_id), peakMbAfterLexicalIndex=peak_memory_mb())
        path_of = dict(zip(chunks.ids, chunks.paths, strict=True))
        body_of = dict(zip(chunks.ids, chunks.bodies, strict=True))
        search = None
        if wants_vector:
            texts = [passage_text(path, body, passage) for path, body in zip(chunks.paths, chunks.bodies, strict=True)]
            tokens_before = embedder.tokens_embedded
            started = time.perf_counter()
            matrix = embedder.embed(texts, PASSAGE_PREFIX, progress=_progress(log, corpus.name))
            elapsed = time.perf_counter() - started
            search = VectorSearch(chunks, matrix, corpus.technologies, embedder._np)
            stats.update(
                embedSeconds=round(elapsed, 1), embedChunksPerSecond=round(len(chunks) / elapsed, 1),
                embedTokens=embedder.tokens_embedded - tokens_before, vectorBytesFp32=int(matrix.nbytes), vectorBytesFp16=int(matrix.nbytes // 2),
                bytesPerChunkFp32=embedder.dimension * 4, peakMbAfterEmbedding=peak_memory_mb(),
            )
        rows: dict[str, list[dict]] = {method: [] for method in methods}
        timing: dict[str, list[float]] = {"lexical": [], "embedQuery": [], "vectorSearch": [], "fusion": []}
        for case in corpus.cases:
            started = time.perf_counter()
            lexical = retrieval.search(root, corpus.project_id, case["question"], CANDIDATES, corpus.technologies, expand_query=expand_query, mention=mention)
            timing["lexical"].append(time.perf_counter() - started)
            lexical_ids = [hit["chunkId"] for hit in lexical]
            vector_ids: list[str] = []
            if search is not None:
                started = time.perf_counter()
                query_vector = embedder.embed([case["question"]], QUERY_PREFIX)[0]
                timing["embedQuery"].append(time.perf_counter() - started)
                started = time.perf_counter()
                vector_ids = search.rank(query_vector)
                timing["vectorSearch"].append(time.perf_counter() - started)
            for method in methods:
                if method == "lexical":
                    ranked = lexical_ids
                elif method == "vector":
                    ranked = vector_ids
                else:
                    started = time.perf_counter()
                    ranked = [chunk_id for chunk_id, _ in fuse([lexical_ids, vector_ids])]
                    timing["fusion"].append(time.perf_counter() - started)
                top = cap_per_file(ranked, path_of, ide.DEPTH)
                rows[method].append(ide.measure(case, [{"filePath": path_of[item], "chunkId": item, "body": body_of[item]} for item in top]))
        stats["queryMs"] = {name: round(1000 * sum(values) / len(values), 2) for name, values in timing.items() if values}
    return {"rows": rows, "stats": stats}


def _progress(log: Callable[[str], None], name: str) -> Callable[[int, int], None]:
    state = {"at": time.perf_counter()}

    def report(done: int, total: int) -> None:
        now = time.perf_counter()
        if now - state["at"] >= 30 or done == total:
            state["at"] = now
            log(f"  {name}: {done}/{total} trechos embutidos")

    return report


def first_rank(row: dict) -> int:
    return min((rank for rank in row["ranks"].values() if rank), default=0)


def compare(rows: dict[str, list[dict]]) -> dict[str, Any]:
    """Contra a busca lexical, por pergunta: quem foi resgatado (hit@5 de 0 para 1), quem foi perdido e o valor p do teste do sinal."""
    base = {row["id"]: row for row in rows["lexical"]}
    result: dict[str, Any] = {"lexicalFailures": sorted(case_id for case_id, row in base.items() if not row["hit@5"])}
    for method in ("vector", "hybrid"):
        if method not in rows:
            continue
        rescued, lost = [], []
        for row in rows[method]:
            before, after = base[row["id"]]["hit@5"], row["hit@5"]
            if after > before:
                rescued.append(row["id"])
            elif after < before:
                lost.append(row["id"])
        result[method] = {
            "rescued": sorted(rescued), "lost": sorted(lost), "signTestP": sign_test(len(rescued), len(lost)),
            "ranks": {row["id"]: [first_rank(base[row["id"]]), first_rank(row)] for row in rows[method] if first_rank(base[row["id"]]) != first_rank(row)},
        }
    return result


def summarize_method(rows: list[dict]) -> dict[str, Any]:
    return {"overall": ide.summarize(rows), "byProject": ide._by(rows, "project"), "byType": ide._by(rows, "type")}


def machine() -> dict[str, Any]:
    return {"platform": platform.platform(), "processor": platform.processor(), "cpus": os.cpu_count(), "python": platform.python_version()}


def run(
    corpora_list: Sequence[Corpus], embedder: Any | None, methods: Sequence[str], *, passage: str = "body", expand_query: bool = True,
    mention: bool = True, log: Callable[[str], None] = lambda message: None,
) -> dict[str, Any]:
    all_rows: dict[str, list[dict]] = {method: [] for method in methods}
    stats = []
    for corpus in corpora_list:
        log(f"{corpus.name}: {len(corpus.cases)} perguntas")
        measured = evaluate(corpus, embedder, methods, passage=passage, expand_query=expand_query, mention=mention, log=log)
        for method in methods:
            all_rows[method] += measured["rows"][method]
        stats.append(measured["stats"])
    report: dict[str, Any] = {
        "model": embedder.model if embedder is not None else None, "runtime": embedder.runtime if embedder is not None else None,
        "passage": passage, "expandQuery": expand_query, "mention": mention, "rrfK": RRF_K, "candidates": CANDIDATES, "machine": machine(),
        "peakMb": peak_memory_mb(), "projects": stats, "methods": {method: summarize_method(all_rows[method]) for method in methods},
    }
    if "lexical" in all_rows:
        report["comparison"] = compare(all_rows)
    report["cases"] = {method: all_rows[method] for method in methods}
    return report


def _print(report: dict[str, Any]) -> None:
    print(f"modelo {report['model']} ({report['runtime']}), trechos com {report['passage']}, k do RRF {report['rrfK']}, pico {report['peakMb']} MB")
    for stat in report["projects"]:
        print("projeto", json.dumps(stat, ensure_ascii=False))
    for method, summary in report["methods"].items():
        for label, block in (("geral", {"": summary["overall"]}), ("projeto", summary["byProject"]), ("tipo", summary["byType"])):
            for name, values in block.items():
                shown = {key: values[key] for key in ("questions", "recall@1", "recall@3", "recall@5", "recall@10", "hit@5", "hit@10", "mrr")}
                print(f"{method:>8} {label:>8} {name:<11} " + json.dumps(shown))
    for method, values in report.get("comparison", {}).items():
        print(f"comparação {method}: {json.dumps(values, ensure_ascii=False)}" if isinstance(values, dict) else f"{method}: {values}")


def _parse(argv: Sequence[str] | None) -> argparse.Namespace:
    parser = argparse.ArgumentParser(description="PoC da PB-8: busca lexical, só vetor e híbrido nas perguntas da IDE.")
    parser.add_argument("--projects", default=",".join(ide.PROJECTS), help="shop,spock (padrão: os dois)")
    parser.add_argument("--spock-root", type=Path, default=ide.REPO, help="a pasta do repositório do Spock a medir")
    parser.add_argument("--external", type=Path, help="o dataset de um projeto qualquer (formato em ide_questions_external.py)")
    parser.add_argument("--root", type=Path, help="a pasta do projeto do --external (um repositório git)")
    parser.add_argument("--methods", default=",".join(METHODS), help="lexical,vector,hybrid (sem vector nem hybrid, não precisa do modelo)")
    parser.add_argument("--model-dir", help=f"a pasta com tokenizer.json e o .onnx (ou {MODEL_DIR_ENV})")
    parser.add_argument("--model-file", default=DEFAULT_MODEL_FILE, help="model.onnx (fp32) ou model_qint8_avx512_vnni.onnx (int8)")
    parser.add_argument("--passage", choices=PASSAGES, default="body", help="o que se embute do trecho: só o corpo ou o caminho e o corpo")
    parser.add_argument("--threads", type=int, help="threads do onnxruntime (padrão: o do runtime)")
    parser.add_argument("--no-expand", action="store_true", help="a busca lexical sem o glossário pt-en")
    parser.add_argument("--no-mention", action="store_true", help="a busca lexical sem o canal de menção (as tabelas de antes de 2026-12-06)")
    parser.add_argument("--json", action="store_true", help="imprime o relatório completo em JSON")
    parser.add_argument("--output", type=Path, help="grava o relatório completo em JSON neste arquivo")
    return parser.parse_args(argv)


def main(argv: Sequence[str] | None = None) -> int:
    args = _parse(argv)
    methods = tuple(method for method in args.methods.split(",") if method)
    unknown = [method for method in methods if method not in METHODS]
    if unknown or not methods:
        print(f"método desconhecido: {', '.join(unknown) or 'nenhum'}; use {', '.join(METHODS)}", file=sys.stderr)
        return 2
    embedder = None
    memory = {"atStart": peak_memory_mb()}
    if any(method in ("vector", "hybrid") for method in methods):
        try:
            embedder = Embedder(args.model_dir, args.model_file, args.threads)
        except VectorUnavailable as ex:
            print(f"erro: {ex}", file=sys.stderr)
            return 2
        memory["afterModelLoad"] = peak_memory_mb()
    if args.external:
        if args.root is None:
            print("erro: --external pede --root com a pasta do projeto", file=sys.stderr)
            return 2
        found = external.validate(args.external, args.root)
        if found:
            print("\n".join(f"erro: {problem}" for problem in found), file=sys.stderr)
            return 2
        selected = [external_corpus(external.load(args.external), args.root)]
    else:
        selected = corpora(ide.load_dataset(), tuple(args.projects.split(",")), args.spock_root)
    def log(message: str) -> None:
        print(message, file=sys.stderr, flush=True)

    report = run(selected, embedder, methods, passage=args.passage, expand_query=not args.no_expand, mention=not args.no_mention, log=log)
    report["peakMbStages"] = memory
    if args.output:
        args.output.write_text(json.dumps(report, ensure_ascii=False, indent=2) + "\n", encoding="utf-8", newline="\n")
    if args.json:
        print(json.dumps(report, ensure_ascii=False, indent=2))
    else:
        _print(report)
    return 0


if __name__ == "__main__":
    sys.exit(main())
