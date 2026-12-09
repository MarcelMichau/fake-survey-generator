---
name: delete-comment
description: Audit repository source comments, remove redundant or stale comments, capture durable decisions in ADRs, and file follow-ups for implementation workarounds.
---

Run `python -m pip install -r tools/comment-lint/requirements.txt` in a virtual environment and use `python tools/comment-lint/lint.py --inventory` to locate comments. Read the surrounding code before classifying each comment.

- **Tautology** repeats what code, types, or tests already express. Delete it.
- **Stale** describes obsolete behavior or configuration. Verify the current behavior and delete it.
- **Excuse** explains a workaround or papers over implementation debt. File or link a tracker issue with the triggering condition and verification criteria. Remove the comment once the issue captures the context. Follow the current task's authorization for filing issues.
- **Decision Record** explains a consequential choice or constraint. Add or update a numbered ADR in `docs/adr/` with the context and trade-off, then remove the source comment.

Preserve comment-shaped directives that tools consume until a behavior-preserving replacement is verified. Treat generated output as generator-owned. Remove only comment text and any empty wrapper or line it leaves, preserving code and token separation.

Run `python tools/comment-lint/lint.py --prune`, then the normal lint, build, and affected tests. The baseline can only shrink through this command. Report the classifications, issues, ADRs, and deleted versus remaining comment-only lines separately from inline comments.
