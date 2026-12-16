import argparse
import hashlib
import json
import re
import subprocess
from collections import Counter
from dataclasses import dataclass
from functools import cache
from pathlib import Path

from tree_sitter import Parser
from tree_sitter_language_pack import get_language


ROOT = Path(__file__).resolve().parents[2]
BASELINE = Path(__file__).with_name("baseline.json")
LANGUAGES = {
    ".bicep": "bicep", ".bicepparam": "bicep", ".bru": "javascript",
    ".config": "xml", ".cs": "csharp", ".csproj": "xml", ".css": "css",
    ".html": "html", ".js": "javascript", ".json": "json", ".jsonc": "json",
    ".jsx": "javascript",
    ".mjs": "javascript", ".props": "xml", ".ps1": "powershell",
    ".py": "python", ".sh": "bash", ".slnx": "xml", ".svg": "xml",
    ".targets": "xml", ".ts": "typescript", ".tsx": "tsx",
    ".xml": "xml", ".yaml": "yaml", ".yml": "yaml",
}
GENERATED = {
    "src/client/ui/src/api/generated.d.ts",
    "src/server/FakeSurveyGenerator.Application/Infrastructure/Migrations/20231021132053_CleanState.cs",
    "src/server/FakeSurveyGenerator.Application/Infrastructure/Migrations/20231021132053_CleanState.Designer.cs",
    "src/server/FakeSurveyGenerator.Application/Infrastructure/Migrations/SurveyContextModelSnapshot.cs",
}


@dataclass(frozen=True)
class Comment:
    path: str
    start: int
    end: int
    line: int
    content: bytes

    @property
    def fingerprint(self):
        return hashlib.sha256(self.content).hexdigest()


@cache
def parser(language):
    return Parser(get_language(language))


def comment_spans(path, source):
    name = Path(path).name
    if name in {".gitattributes", ".gitignore", ".dockerignore", ".editorconfig"}:
        prefix = {
            ".editorconfig": rb"[ \t]*[#;]",
            ".dockerignore": rb"#",
            ".gitattributes": rb"[ \t]*#",
            ".gitignore": rb"#",
        }[name]
        for match in re.finditer(rb"(?m)^(?P<comment>" + prefix + rb"[^\n]*)", source):
            yield match.span("comment")
        return

    language = "dockerfile" if name == "Dockerfile" else LANGUAGES.get(Path(path).suffix)
    if language is None:
        return

    if Path(path).suffix == ".bru":
        source = re.sub(
            rb"(?m)^([ \t]*[\w-]+:[ \t]*)(https?://\S+)",
            lambda match: match[1] + b"x" * len(match[2]),
            source,
        )
    yield from parsed_comments(language, source, workflows=path.startswith((".azdo/", ".github/workflows/")))


def parsed_comments(language, source, *, workflows=False):
    nodes = [parser(language).parse(source).root_node]
    while nodes:
        node = nodes.pop()
        if node.type.lower() in {"comment", "line_comment", "block_comment"}:
            if not (node.start_byte == 0 and source.startswith(b"#!")):
                yield node.start_byte, node.end_byte
        elif workflows and node.type == "block_scalar":
            pair = node.parent.parent
            key = pair.child_by_field_name("key")
            if key is not None and key.text in {b"run", b"script", b"bash", b"inlineScript"}:
                start = source.find(b"\n", node.start_byte, node.end_byte) + 1
                if start:
                    for first, last in parsed_comments("bash", source[start:node.end_byte]):
                        yield start + first, start + last
        else:
            nodes.extend(reversed(node.children))


def inventory(include_generated=False):
    paths = subprocess.check_output(
        ["git", "ls-files", "-z", "--cached", "--others", "--exclude-standard"], cwd=ROOT
    ).decode("utf-8").split("\0")
    for path in sorted(set(paths) - {""}):
        file = ROOT / path
        if not file.is_file() or (path in GENERATED and not include_generated):
            continue
        if Path(path).suffix not in LANGUAGES and Path(path).name not in {
            "Dockerfile", ".gitattributes", ".gitignore", ".dockerignore", ".editorconfig"
        }:
            continue
        source = file.read_bytes().replace(b"\r\n", b"\n")
        for start, end in comment_spans(path, source):
            yield Comment(path, start, end, source.count(b"\n", 0, start) + 1, source[start:end])


def main():
    cli = argparse.ArgumentParser(description="Ban new comments in repository source files.")
    mode = cli.add_mutually_exclusive_group()
    mode.add_argument("--inventory", action="store_true")
    mode.add_argument("--prune", action="store_true", help="Drop baseline entries for removed comments.")
    mode.add_argument("--base", help="Reject baseline entries absent from this Git revision.")
    args = cli.parse_args()
    comments = list(inventory(include_generated=args.inventory))
    if args.inventory:
        for comment in comments:
            print(f"{comment.path}:{comment.line}: {comment.content.decode('utf-8')}")
        return 0

    baseline = json.loads(BASELINE.read_text(encoding="utf-8"))
    if args.base:
        previous_files = subprocess.check_output(
            ["git", "ls-tree", "--name-only", args.base, "--", BASELINE.relative_to(ROOT).as_posix()],
            cwd=ROOT,
        )
        if previous_files:
            previous = json.loads(subprocess.check_output(
                ["git", "show", f"{args.base}:{BASELINE.relative_to(ROOT).as_posix()}"], cwd=ROOT
            ))
            for path, hashes in baseline.items():
                if Counter(hashes) - Counter(previous.get(path, [])):
                    print(f"{path}: the comment baseline may only shrink")
                    return 1

    remaining = {path: Counter(hashes) for path, hashes in baseline.items()}
    unexpected = False
    for comment in comments:
        if remaining.get(comment.path, {}).get(comment.fingerprint, 0):
            remaining[comment.path][comment.fingerprint] -= 1
        else:
            print(f"{comment.path}:{comment.line}: new source comment")
            unexpected = True
    if unexpected:
        return 1

    if any(count for hashes in remaining.values() for count in hashes.values()):
        if not args.prune:
            print("Comments were removed. Run python tools/comment-lint/lint.py --prune.")
            return 1
        pruned = {}
        for path, hashes in baseline.items():
            kept = sorted((Counter(hashes) - remaining[path]).elements())
            if kept:
                pruned[path] = kept
        BASELINE.write_text(json.dumps(pruned, indent=2) + "\n", encoding="utf-8")
    print(f"Comment lint passed ({len(comments)} grandfathered comments).")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
