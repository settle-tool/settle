# CLAUDE.md

settle applies a sparse, intentional set of Windows and browser settings from JSON files. Read DESIGN.md before starting any work; it is the source of truth for every decision.

## Working agreements

Decisions live in DESIGN.md. When a session settles an open question, update DESIGN.md as part of that work: move the item out of Open questions into the right section, with a one-line rationale. A decision that exists only in a chat transcript is lost.

The Principles section, and anything DESIGN.md records as decided, changes only with the maintainer's explicit agreement. Propose changes; don't make them unilaterally.

Push back when something seems wrong, including the maintainer's own suggestions. When proposing designs, prefer concrete examples (sample settings files, sample code) over abstract descriptions.

Work on a branch, never directly on master, and commit there as you go without asking; the branch and its commits are what the maintainer reviews. Ask before merging into master or pushing.

Keep a branch's history as one commit per logical change, as if the work had gone straight to its final form. When a later edit revises a change already committed on the branch, fold it into that commit (a fixup commit and an autosquash rebase) instead of adding a new one, and update the commit message to match. Rewriting an unmerged branch needs no permission; ask before force-pushing one that has been pushed.

Red first, then green. When implementing a feature or fixing a bug, first write tests that show what should work, run them, and watch them fail for the expected reason; only then write the implementation that makes them pass. A test that has never failed proves nothing. The tests and the implementation are one logical change and land in one commit. Tests that change settings take their red run in Windows Sandbox or CI, like any other run of them.

Commit messages start with a short subject line written as a sentence, ending with a period. Credit Claude's contributions to code with a `Co-Authored-By` trailer, and to design with a plain sentence in the body (for example, "Drafted in a design discussion with Claude."). Other changes, such as edits to CLAUDE.md, get no credit.

Don't adopt Microsoft DSC conventions beyond get/test/set unless explicitly agreed. Keep the engine simple, and call out generality creep (dependsOn, variables, expressions, runtime plugins) when it appears.

## Safety

Never run `settle apply`, `settle restore`, or any test that changes settings on the host machine. Use Windows Sandbox or a VM.

Never commit raw research artifacts: Process Monitor captures, registry exports, screenshots, logs, or settle state files. Record findings as short summaries in `x-settle` sources.

Everything committed must be publishable. That means no usernames, machine names, SIDs, personal paths, or email addresses in code, docs, test data, or verification records. The one exception is the maintainer's name in LICENSE. Git commit metadata (author name and GitHub no-reply email) is public by nature and outside this rule.

## Repository layout

- `DESIGN.md` — design, principles, and decisions
- `docs/notes/` — the original setup notes the first settings come from
- `src/Settle/` — the product binary
- `tests/Settle.Tests/` — its tests
