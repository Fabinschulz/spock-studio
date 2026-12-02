#!/usr/bin/env python3
"""Minera, do histórico de um repositório git, o conjunto de medição da revisão pelo método do SZZ.

Para cada commit de correção pontual, as linhas que ele removeu são rastreadas (git blame, no pai da correção) até o commit que as
introduziu. O conjunto guarda esses commits introdutores e as linhas, mais commits de controle (sem defeito conhecido) com o mesmo
perfil de tamanho. Só lê o repositório; não escreve nele nem guarda caminho local, mensagem de commit ou conteúdo de código.

Uso:
    python scripts/quality-eval/mine_szz.py --repo . --out intelligence/evaluations/datasets/review-szz-spock.json
"""
from __future__ import annotations

import argparse
import json
import re
import subprocess
import sys
from collections import defaultdict
from datetime import datetime, timezone

CODE_EXTENSIONS = {
    ".cs", ".ts", ".tsx", ".js", ".jsx", ".mjs", ".py", ".rs", ".go", ".java", ".kt", ".rb", ".php", ".scss", ".css", ".html",
}
FIX_SUBJECT = re.compile(r"^(fix|hotfix)(\([^)]*\))?!?:", re.IGNORECASE)
HUNK = re.compile(r"^@@ -(\d+)(?:,(\d+))? \+(\d+)(?:,(\d+))? @@")
BLAME_HEAD = re.compile(r"^([0-9a-f]{40}) (\d+) (\d+)(?: (\d+))?$")


def git(repo: str, *args: str, check: bool = True) -> str:
    result = subprocess.run(["git", "-C", repo, *args], capture_output=True, text=True, encoding="utf-8", errors="replace")
    if check and result.returncode != 0:
        raise RuntimeError(f"git {' '.join(args)}: {result.stderr.strip()}")
    return result.stdout


def is_code(path: str) -> bool:
    lowered = path.lower()
    return any(lowered.endswith(ext) for ext in CODE_EXTENSIONS) and "/node_modules/" not in lowered and "/bin/" not in lowered \
        and "/obj/" not in lowered and not lowered.endswith((".min.js", ".d.ts", ".lock"))


def numstat(repo: str, sha: str) -> list[tuple[str, int, int]]:
    rows = []
    for line in git(repo, "show", "--numstat", "--format=", "--no-renames", sha).splitlines():
        parts = line.split("\t")
        if len(parts) == 3 and parts[0].isdigit() and parts[1].isdigit():
            rows.append((parts[2], int(parts[0]), int(parts[1])))
    return rows


def removed_ranges(repo: str, sha: str, path: str) -> list[tuple[int, int]]:
    out = git(repo, "diff", "-U0", "--no-renames", f"{sha}^", sha, "--", path)
    ranges = []
    for line in out.splitlines():
        match = HUNK.match(line)
        if match and (match.group(2) is None or int(match.group(2)) > 0):
            start = int(match.group(1))
            count = 1 if match.group(2) is None else int(match.group(2))
            ranges.append((start, count))
    return ranges


def blame(repo: str, parent: str, path: str, start: int, count: int) -> list[tuple[str, str, int, str]]:
    """Devolve (commit introdutor, caminho no commit introdutor, linha no commit introdutor, texto da linha)."""
    out = git(repo, "blame", "--porcelain", "-w", "-L", f"{start},+{count}", parent, "--", path, check=False)
    entries: list[tuple[str, str, int, str]] = []
    filenames: dict[str, str] = {}
    current: tuple[str, int] | None = None
    for line in out.splitlines():
        head = BLAME_HEAD.match(line)
        if head:
            current = (head.group(1), int(head.group(2)))
            continue
        if line.startswith("filename "):
            if current:
                filenames[current[0]] = line[len("filename "):]
            continue
        if line.startswith("\t") and current:
            entries.append((current[0], filenames.get(current[0], path), current[1], line[1:]))
            current = None
    return entries


def meaningful(text: str) -> bool:
    stripped = text.strip()
    if len(re.sub(r"[\s{}();,\[\]<>/*#]", "", stripped)) < 4:
        return False
    return not stripped.startswith(("//", "*", "#", "/*", "<!--", "using ", "import "))


def commit_meta(repo: str, sha: str) -> tuple[list[str], str]:
    out = git(repo, "show", "-s", "--format=%P%n%s", sha).splitlines()
    parents = out[0].split() if out and out[0] else []
    return parents, out[1] if len(out) > 1 else ""


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("--repo", default=".")
    parser.add_argument("--out", required=True)
    parser.add_argument("--max-files", type=int, default=6, help="no máximo, quantos arquivos de código uma correção pontual muda")
    parser.add_argument("--max-removed", type=int, default=80, help="no máximo, quantas linhas de código uma correção pontual remove")
    parser.add_argument("--max-intro-files", type=int, default=40, help="descarta commits introdutores maiores que isto")
    parser.add_argument("--controls", type=int, default=60)
    args = parser.parse_args()

    log = git(args.repo, "log", "--no-merges", "--format=%H%x09%s").splitlines()
    commits = [line.split("\t", 1) for line in log if "\t" in line]
    fixes = [sha for sha, subject in commits if FIX_SUBJECT.match(subject)]
    fix_set = set(fixes)

    stats = defaultdict(int)
    stats["commits"] = len(commits)
    stats["fix_commits"] = len(fixes)
    defects: dict[str, dict[tuple[str, int], str]] = defaultdict(dict)

    for fix in fixes:
        rows = [row for row in numstat(args.repo, fix) if is_code(row[0])]
        removed = sum(row[2] for row in rows)
        if not rows or len(rows) > args.max_files or removed == 0 or removed > args.max_removed:
            stats["fix_skipped_size"] += 1
            continue
        parents, _ = commit_meta(args.repo, fix)
        if len(parents) != 1:
            stats["fix_skipped_parents"] += 1
            continue
        traced = False
        for path, _, _ in rows:
            for start, count in removed_ranges(args.repo, fix, path):
                for intro, intro_path, intro_line, text in blame(args.repo, parents[0], path, start, count):
                    if not meaningful(text) or not is_code(intro_path):
                        continue
                    defects[intro].setdefault((intro_path, intro_line), fix[:12])
                    traced = True
        stats["fix_traced" if traced else "fix_untraced"] += 1

    cases = []
    for intro, lines in defects.items():
        parents, _ = commit_meta(args.repo, intro)
        if len(parents) != 1:
            stats["intro_skipped_parents"] += 1
            continue
        code_files = [row for row in numstat(args.repo, intro) if is_code(row[0])]
        if len(code_files) > args.max_intro_files:
            stats["intro_skipped_size"] += 1
            continue
        cases.append({
            "id": intro[:12],
            "commit": intro,
            "defects": [{"path": path, "line": line, "fix": fix} for (path, line), fix in sorted(lines.items())],
        })
    cases.sort(key=lambda item: item["commit"])
    stats["cases"] = len(cases)
    stats["defect_lines"] = sum(len(item["defects"]) for item in cases)

    introducing = {item["commit"] for item in cases}
    candidates = []
    for sha, _ in commits:
        if sha in introducing or sha in fix_set:
            continue
        parents, _ = commit_meta(args.repo, sha)
        if len(parents) != 1:
            continue
        rows = [row for row in numstat(args.repo, sha) if is_code(row[0])]
        if 1 <= len(rows) <= args.max_files and sum(row[1] for row in rows) >= 3:
            candidates.append(sha)
    step = max(1, len(candidates) // max(1, args.controls))
    controls = [{"id": sha[:12], "commit": sha} for sha in candidates[::step][: args.controls]]
    stats["control_candidates"] = len(candidates)
    stats["controls"] = len(controls)

    dataset = {
        "schema": "review-measure.v1",
        "method": "szz",
        "generatedAt": datetime.now(timezone.utc).strftime("%Y-%m-%d"),
        "params": {"maxFiles": args.max_files, "maxRemoved": args.max_removed, "maxIntroFiles": args.max_intro_files},
        "stats": dict(sorted(stats.items())),
        "cases": cases,
        "controls": controls,
    }
    with open(args.out, "w", encoding="utf-8", newline="\n") as handle:
        json.dump(dataset, handle, ensure_ascii=False, indent=2)
        handle.write("\n")
    print(json.dumps(dataset["stats"], indent=2))
    return 0


if __name__ == "__main__":
    sys.exit(main())
