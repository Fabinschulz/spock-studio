"""Os casos do gabarito do impacto: PRs mergeados e commits do próprio Spock, lidos do histórico do git e fixados num arquivo.

Cada caso é ``(base, sementes, verdade)``: a revisão anterior à mudança, os arquivos que a mudança tocou primeiro e os que ela acabou tocando além
deles. Só arquivos de código de linguagem mapeada que **já existiam** na base entram (um arquivo criado pela própria mudança não está no índice
da base e nenhum impacto o preveria), e os gerados e os dados de teste do próprio medidor ficam de fora.

* **PR** (``kind: pr``): um merge de primeiro pai da ``master``. A base é o pai do primeiro commit do PR; as sementes são os arquivos desse
  primeiro commit; a verdade é a união dos arquivos dos commits do PR menos as sementes. O PR de um commit só (a maioria no Spock, que
  costuma fechar com um commit) não tem o que prever e não entra.
* **Commit como proxy** (``kind: commit``): o critério do PoC, commits com 2 a 30 arquivos de código. A base é o pai do commit; a semente é um
  arquivo escolhido por hash do commit e do caminho (sem viés para concentrador), e a verdade são os outros arquivos do commit.

A leitura do git e a regra de elegibilidade são separadas: ``parse_log`` e as funções ``*_case`` são puras sobre texto e registros, o que as
deixa testáveis sem repositório. O arquivo gerado por ``build`` não carrega texto de arquivo, só caminhos e revisões do repositório do Spock.
"""

from __future__ import annotations

import hashlib
import json
import re
import subprocess
from collections.abc import Callable
from dataclasses import dataclass
from pathlib import Path

from evaluations.relations import language_of

SCHEMA = "rag.impact-cases.v1"
PR_MERGE = re.compile(r"^Merge pull request #(\d+) ")
PR_CODE_FILES = (2, 60)
COMMIT_CODE_FILES = (2, 30)
ADDED = "A"
# Um arquivo que o medidor ou a ferramenta geram, ou que é dado de teste do próprio medidor, não revela dependência: mudou junto por consequência.
_GENERATED = re.compile(r"(\.d\.ts|\.g\.cs|\.generated\.\w+|\.designer\.cs|\.min\.js)$|(^|/)(Migrations|datasets|node_modules|bin|obj)/", re.IGNORECASE)
_LOG = ("-c", "core.quotepath=false", "log", "--no-merges", "--no-renames", "--name-status", "--pretty=format:@@%H %P")


@dataclass(frozen=True)
class Commit:
    """Um commit como o git o conta: ``files`` do caminho para a letra do estado (``A`` criado, ``M`` alterado, ``D`` apagado)."""

    sha: str
    parent: str
    files: dict[str, str]


@dataclass(frozen=True)
class Case:
    id: str
    kind: str
    base: str
    seeds: tuple[str, ...]
    truth: tuple[str, ...]

    def as_json(self) -> dict:
        return {"id": self.id, "kind": self.kind, "base": self.base, "seeds": list(self.seeds), "truth": list(self.truth)}

    @staticmethod
    def from_json(item: dict) -> Case:
        return Case(item["id"], item["kind"], item["base"], tuple(item["seeds"]), tuple(item["truth"]))


def is_code(path: str) -> bool:
    """Arquivo de código de linguagem que o mapa lê, fora dos gerados e dos dados do medidor."""
    return language_of(path) != "other" and not _GENERATED.search(path)


def parse_log(text: str) -> list[Commit]:
    """Lê a saída de ``git log --name-status --pretty=format:@@<sha> <pais>``: um bloco por commit, na ordem do git."""
    commits = []
    for block in text.split("@@")[1:]:
        header, *lines = block.strip("\n").split("\n")
        sha, *parents = header.split()
        files = {}
        for line in lines:
            status, _, path = line.partition("\t")
            if path:
                files[path] = status[:1]
        commits.append(Commit(sha, parents[0] if parents else "", files))
    return commits


def pull_request_case(number: int, commits: list[Commit], is_code_file: Callable[[str], bool] = is_code) -> Case | None:
    """O caso de um PR a partir dos commits dele, do mais antigo ao mais novo; ``None`` quando não há o que prever."""
    if len(commits) < 2:
        return None
    first = commits[0]
    created: set[str] = set()
    touched: dict[str, str] = {}
    for commit in commits:
        for path, status in commit.files.items():
            if is_code_file(path) and path not in touched:
                touched[path] = status
                if status == ADDED:
                    created.add(path)
    seeds = sorted(path for path, status in first.files.items() if is_code_file(path) and status != ADDED)
    truth = sorted(set(touched) - created - set(seeds))
    low, high = PR_CODE_FILES
    if not seeds or not truth or not low <= len(touched) <= high:
        return None
    return Case(f"pr-{number}", "pr", first.parent, tuple(seeds), tuple(truth))


def commit_case(commit: Commit, is_code_file: Callable[[str], bool] = is_code) -> Case | None:
    """O caso de um commit como proxy de PR; ``None`` fora de 2 a 30 arquivos de código existentes na base."""
    existing = sorted(path for path, status in commit.files.items() if is_code_file(path) and status != ADDED)
    low, high = COMMIT_CODE_FILES
    if not low <= len(existing) <= high or not commit.parent:
        return None
    seed = min(existing, key=lambda path: hashlib.sha256(f"{commit.sha}:{path}".encode()).hexdigest())
    return Case(f"commit-{commit.sha[:10]}", "commit", commit.parent, (seed,), tuple(path for path in existing if path != seed))


def spread(items: list, count: int) -> list:
    """``count`` itens espaçados por igual, em ordem: o recorte não depende de onde a lista começa nem do tamanho do histórico."""
    if len(items) <= count:
        return list(items)
    return [items[(index * len(items)) // count] for index in range(count)]


def build(root: Path, pinned: str, *, pull_requests: int, commits: int, scan_merges: int = 400, scan_commits: int = 1200) -> dict:
    """Monta o gabarito a partir do histórico até ``pinned``: os ``pull_requests`` PRs mais recentes que servem e ``commits`` commits espaçados."""
    prs: list[Case] = []
    for merge, number in _merges(root, pinned, scan_merges):
        found = pull_request_case(number, _pull_request_commits(root, merge))
        if found:
            prs.append(found)
        if len(prs) == pull_requests:
            break
    candidates = [found for commit in parse_log(git(root, *_LOG, "-n", str(scan_commits), pinned)) if (found := commit_case(commit))]
    chosen = spread(sorted(candidates, key=lambda case: case.id), commits)
    return {
        "schema": SCHEMA,
        "description": (
            "Gabarito do impacto: PRs mergeados e commits do repositório do Spock, para medir o que o impacto prevê (reach e o 1 salto) contra o que a "
            "mudança de fato alterou. Cada caso tem a revisão anterior à mudança (base), os arquivos tocados primeiro (seeds) e os que a mudança tocou "
            "além deles (truth). Co-alteração é proxy de dependência, não verdade: mistura acoplamento real com hábito de commit."
        ),
        "pinned": pinned,
        "rules": {
            "pr": f"merge de primeiro pai com mais de um commit; sementes do primeiro commit; verdade do resto; {PR_CODE_FILES[0]} a {PR_CODE_FILES[1]} arquivos de código",
            "commit": f"commit sem merge com {COMMIT_CODE_FILES[0]} a {COMMIT_CODE_FILES[1]} arquivos de código existentes; uma semente por hash; verdade do resto",
        },
        "cases": [case.as_json() for case in [*prs, *chosen]],
    }


def load(path: Path) -> tuple[dict, list[Case]]:
    document = json.loads(path.read_text(encoding="utf-8"))
    return document, [Case.from_json(item) for item in document["cases"]]


def save(document: dict, path: Path) -> None:
    path.write_text(json.dumps(document, ensure_ascii=False, indent=1) + "\n", encoding="utf-8", newline="\n")


def _merges(root: Path, pinned: str, limit: int) -> list[tuple[str, int]]:
    """Os merges de PR do primeiro pai a partir de ``pinned``, do mais novo ao mais antigo: ``(commit do merge, número do PR)``."""
    log = git(root, "log", "--first-parent", "--merges", "--pretty=format:%H|%s", "-n", str(limit), pinned)
    found = []
    for line in log.splitlines():
        sha, _, subject = line.partition("|")
        match = PR_MERGE.match(subject)
        if match:
            found.append((sha, int(match.group(1))))
    return found


def _pull_request_commits(root: Path, merge: str) -> list[Commit]:
    """Os commits do PR (o que o ramo trouxe e a ``master`` ainda não tinha), do mais antigo ao mais novo."""
    return parse_log(git(root, *_LOG, "--reverse", "--topo-order", f"{merge}^1..{merge}^2"))


def git(root: Path, *args: str) -> str:
    return subprocess.run(["git", "-C", str(root), *args], capture_output=True, text=True, encoding="utf-8", check=True).stdout
