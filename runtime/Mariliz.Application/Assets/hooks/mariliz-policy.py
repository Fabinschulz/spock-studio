#!/usr/bin/env python3
"""
Spock policy hook for Claude Code (PreToolUse). Managed by Spock Studio.

Deterministic and read-only: standard library only, no network, no writes, never starts another agent, so it
cannot loop or change the repository. It reads the hook payload from stdin and answers with the documented
`hookSpecificOutput.permissionDecision` JSON ("deny" or "ask"); no output means "no objection".

What it enforces:
  - writes outside the project folder are denied;
  - writes to files that normally hold secrets (.env, keys, certificates) are denied;
  - writes to the harness files (.claude/, spock.yaml, spock.lock, .mcp.json, and mariliz.yaml and mariliz.lock in
    projects configured before the rename) ask for confirmation, except the proposal file (.spock/proposal.json or
    .mariliz/proposal.json) and specification feature files under .specs/;
  - catastrophic shell commands are denied; risky ones (force push, hard reset, reading .env) ask;
  - merging is never the agent's call: `gh pr merge` (with any flags, `--auto` included), the merge endpoint of the
    GitHub API and its GraphQL mutations, a push to a protected branch (main, master, develop, development, trunk,
    production, prod, release/*, releases/*, from an explicit target or from the current branch) and a force push to
    one are denied, with a message that sends the agent back to the person.

This is a guard rail, not a security boundary: it matches command text. The merge rules read the command with its
quotes and extra spaces removed, and ignore quoted text with spaces in it (a commit message or a pull request body
that mentions a merge is not a merge) unless it is the argument of `bash -c`, `pwsh -Command` and the like. It only
sees what goes through Claude Code's Bash and PowerShell tools: a command typed in a terminal, a script that runs the
merge from inside, an obfuscated command or another agent (Cursor, Codex) is out of its reach. If this script fails
internally it exits non-zero without blocking (documented hook behavior), and the Spock validation reports missing
protection.
"""

import json
import os
import re
import shlex
import sys
from pathlib import Path

WRITE_TOOLS = {"Write", "Edit", "MultiEdit", "NotebookEdit"}
PROTECTED_PREFIXES = (".claude/", ".agents/")
PROTECTED_FILES = ("spock.yaml", "spock.lock", "mariliz.yaml", "mariliz.lock", ".mcp.json")
ALLOWED_WRITES = (".spock/proposal.json", ".mariliz/proposal.json", ".specs/")

SECRET_FILES = [
    re.compile(r"(^|/)\.env(\.(?!example$|sample$|template$)[^/]+)?$", re.IGNORECASE),
    re.compile(r"\.(pem|pfx|p12|key)$", re.IGNORECASE),
    re.compile(r"(^|/)id_(rsa|dsa|ecdsa|ed25519)$", re.IGNORECASE),
    re.compile(r"(^|/)(credentials|secrets?)\.(json|ya?ml|toml)$", re.IGNORECASE),
]

# Branches nobody pushes to directly. The names are fixed on purpose: the hook does not ask the host which branch is
# protected, so a project that protects another name is not covered.
PROTECTED = r"(?<![\w./-])(?:refs/heads/)?(?:main|master|develop|development|trunk|production|prod|releases?/[\w./-]+)(?![\w./-])"
GIT_PUSH = r"(?<![\w.-])git(?:\.exe)?(?:\s+(?:-[Cc]\s+(?:'[^']*'|\S+)|--[\w-]+(?:=\S+)?))*\s+push\b"
FORCE = r"(?:\s(?:--force(?:-with-lease|-if-includes)?(?:=\S*)?|-[a-zA-Z]*f[a-zA-Z]*)(?=\s|$)|\s\+\S)"
GH = r"(?<![\w.-])gh(?:\.exe)?"
GH_REPO = r"(?:\s+(?:-R|--repo|--hostname)(?:\s+\S+|=\S+))*"
PUT = r"(?:\bPUT\b|(?<=-X)PUT\b)"
FORCE_TO_PROTECTED = GIT_PUSH + r"(?=[^;&|]*" + FORCE + r")[^;&|]*" + PROTECTED
PUSH_TO_PROTECTED = GIT_PUSH + r"[^;&|]*(?:" + PROTECTED + r"|\s--(?:all|mirror)\b)"
GH_PR_MERGE = GH + GH_REPO + r"\s+pr" + GH_REPO + r"\s+merge\b"
API_MERGE = r"/pulls/[^/\s;&|]+/merge\b[^;&|]*" + PUT + r"|" + PUT + r"[^;&|]*/pulls/[^/\s;&|]+/merge\b"
GRAPHQL_MERGE = r"\b(?:mergePullRequest|enablePullRequestAutoMerge|enqueuePullRequest)\b"

# Rules made with words() read the command as words (see normalize); the others read the text as it was written.
WORD_RULES = set()


def words(pattern):
    compiled = re.compile(pattern, re.IGNORECASE)
    WORD_RULES.add(compiled)
    return compiled


DENY_COMMANDS = [
    (re.compile(r"\brm\s+(-[a-z]*r[a-z]*\s+-[a-z]*f|-[a-z]*f[a-z]*\s+-[a-z]*r|-[a-z]*(rf|fr)[a-z]*)\s+(--no-preserve-root\s+)?(/|~|\$HOME|\*|\.)(\s|$|;|&|\|)", re.IGNORECASE),
     "recursive delete of a root, home or working directory"),
    (re.compile(r"\b(curl|wget)\b[^|;&]*\|\s*(sudo\s+)?(ba|z|da)?sh\b", re.IGNORECASE), "piping a download into a shell"),
    (re.compile(r"\b(curl|wget)\b[^|;&]*\|\s*(sudo\s+)?python3?\b", re.IGNORECASE), "piping a download into an interpreter"),
    (re.compile(r"\bmkfs(\.\w+)?\b", re.IGNORECASE), "formatting a filesystem"),
    (re.compile(r"\bdd\b[^;&|]*\bof=/dev/", re.IGNORECASE), "writing directly to a device"),
    (re.compile(r"\bchmod\s+-R\s+0?777\s+/", re.IGNORECASE), "recursive world-writable permissions on /"),
    (re.compile(r":\s*\(\s*\)\s*\{\s*:\s*\|\s*:\s*&\s*\}\s*;\s*:"), "fork bomb"),
    (words(FORCE_TO_PROTECTED),
     "force push to a protected branch. Rewriting shared history is the person's call: ask them to do it themselves"),
    (words(PUSH_TO_PROTECTED),
     "push to a protected branch (main, master, develop, release/* and similar) or to every branch at once. Push a working branch and let the person review and merge the pull request"),
    (words(GH_PR_MERGE),
     "merging a pull request with gh. Merging is the person's decision: ask them to merge in GitHub after reviewing"),
    (words(API_MERGE),
     "merging a pull request through the GitHub API. Merging is the person's decision: ask them to merge in GitHub after reviewing"),
    (re.compile(GRAPHQL_MERGE),
     "merging or auto-merging a pull request through the GitHub GraphQL API. Merging is the person's decision: ask them to merge in GitHub after reviewing"),
]

ASK_COMMANDS = [
    (words(GIT_PUSH + r"[^;&|]*" + FORCE),
     "force push"),
    (re.compile(r"\bgit\s+reset\s+--hard\b", re.IGNORECASE), "git reset --hard discards local work"),
    (re.compile(r"\bgit\s+clean\b[^;&|]*-[a-z]*f", re.IGNORECASE), "git clean deletes untracked files"),
    (re.compile(r"\b(cat|type|more|less|head|tail|grep|rg|sed|awk)\b[^;&|]*\.env(\.(?!example\b|sample\b|template\b)\w+)?(\s|$|\"|')", re.IGNORECASE), "reading an environment file that may hold secrets"),
]


def answer(decision, reason):
    print(json.dumps({
        "hookSpecificOutput": {
            "hookEventName": "PreToolUse",
            "permissionDecision": decision,
            "permissionDecisionReason": "Spock policy: " + reason,
        }
    }))
    sys.exit(0)


def project_root(payload):
    return os.path.realpath(os.environ.get("CLAUDE_PROJECT_DIR") or payload.get("cwd") or os.getcwd())


def relative_to_root(path, root, cwd):
    candidate = path if os.path.isabs(path) else os.path.join(cwd, path)
    resolved = os.path.realpath(candidate)
    if os.path.normcase(resolved) != os.path.normcase(root) and not os.path.normcase(resolved).startswith(os.path.normcase(root) + os.sep):
        return None
    return os.path.relpath(resolved, root).replace(os.sep, "/")


def check_write(payload):
    tool_input = payload.get("tool_input") or {}
    target = tool_input.get("file_path") or tool_input.get("notebook_path")
    if not target:
        return
    root = project_root(payload)
    rel = relative_to_root(target, root, payload.get("cwd") or root)
    if rel is None:
        answer("deny", "writing outside the project folder is not allowed.")
    if any(p.search(rel) for p in SECRET_FILES):
        answer("deny", "writing to a file that normally holds secrets is not allowed (" + os.path.basename(rel) + ").")
    if any(rel == a or rel.startswith(a) for a in ALLOWED_WRITES):
        return
    if rel in PROTECTED_FILES or any(rel.startswith(p) for p in PROTECTED_PREFIXES):
        answer("ask", "this file belongs to the managed harness. Change it through Spock Studio so it stays reviewable and reversible.")


def check_bash(payload):
    command = (payload.get("tool_input") or {}).get("command") or ""
    as_words = expand_implicit_push(normalize(command), current_branch(payload.get("cwd") or os.getcwd()))
    for rules, decision in ((DENY_COMMANDS, "deny"), (ASK_COMMANDS, "ask")):
        for pattern, reason in rules:
            if pattern.search(as_words if pattern in WORD_RULES else command):
                answer(decision, reason + ".")


SHELLS = {"bash", "sh", "zsh", "dash", "ksh", "fish", "pwsh", "powershell", "cmd"}
INLINE_FLAGS = {"-c", "-lc", "-cl", "-ic", "-command", "/c", "/k"}


def basename(token):
    return re.sub(r"\.exe$", "", re.split(r"[\\/]", token)[-1].lower())


def tokenize(command, depth=0):
    # Quotes and escapes are removed; ; && | ( ) stay apart so a rule never reads across two commands.
    text = command.replace("\r\n", "\n")
    text = re.sub(r"[\\`]\n", " ", text).replace("\n", " ; ")
    try:
        lexer = shlex.shlex(text, posix=True, punctuation_chars=True)
        lexer.whitespace_split = True
        lexer.commenters = ""
        tokens = list(lexer)
    except ValueError:
        return text.split()
    out = []
    for index, token in enumerate(tokens):
        if not re.search(r"\s", token):
            out.append(token)
            continue
        flag = tokens[index - 1].lower() if index else ""
        shell_before = any(basename(t) in SHELLS for t in tokens[max(0, index - 4):index - 1])
        runs_it = flag == "eval" or flag in ("-command", "/c", "/k") or (flag in INLINE_FLAGS and shell_before)
        if runs_it and depth < 3:
            out += [";"] + tokenize(token, depth + 1) + [";"]
        else:
            out.append("_")  # text with spaces is data (a message, a body, a query), not a command
    return out


def normalize(command):
    return " ".join(tokenize(command))


def current_branch(cwd):
    # Reads .git/HEAD as text: no git process, so nothing here can change the repository.
    try:
        folder = Path(cwd).resolve()
        for candidate in (folder, *folder.parents):
            git = candidate / ".git"
            if git.is_file():
                text = git.read_text(encoding="utf-8", errors="replace").strip()
                if not text.startswith("gitdir:"):
                    return None
                git = (candidate / text[len("gitdir:"):].strip()).resolve()
            if git.is_dir():
                head = (git / "HEAD").read_text(encoding="utf-8", errors="replace").strip()
                return head[len("ref: refs/heads/"):] if head.startswith("ref: refs/heads/") else None
    except OSError:
        return None
    return None


PUSH_SEGMENT = re.compile("(" + GIT_PUSH + r")([^;&|]*)", re.IGNORECASE)
PUSH_OPTIONS_WITH_VALUE = {"-o", "--push-option", "--repo", "--receive-pack", "--exec"}


def expand_implicit_push(text, branch):
    # `git push` and `git push origin` push the current branch, and HEAD is the current branch: say its name, so the
    # rules for protected branches see where the push really goes.
    if branch is None or not re.fullmatch(PROTECTED, branch):
        return text

    def fill(match):
        positional, skip = [], False
        for arg in match.group(2).split():
            if skip:
                skip = False
            elif arg in PUSH_OPTIONS_WITH_VALUE:
                skip = True
            elif not arg.startswith("-"):
                positional.append(arg)
        rest = re.sub(r"(?<![\w./-])HEAD(?![\w./-])", branch, match.group(2))
        return match.group(1) + rest + (" " + branch if len(positional) < 2 else "")

    return PUSH_SEGMENT.sub(fill, text)


def main():
    try:
        payload = json.load(sys.stdin)
    except (ValueError, OSError):
        sys.exit(1)
    if payload.get("hook_event_name") not in (None, "PreToolUse"):
        return
    tool = payload.get("tool_name")
    if tool in WRITE_TOOLS:
        check_write(payload)
    elif tool in ("Bash", "PowerShell"):
        check_bash(payload)


if __name__ == "__main__":
    main()
