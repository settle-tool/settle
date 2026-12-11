# CLAUDE.md

settle applies a sparse, intentional set of Windows and browser settings from JSON files. Read DESIGN.md before starting any work; it is the source of truth for every decision.

## Working agreements

Decisions live in DESIGN.md. When a session settles an open question, update DESIGN.md as part of that work: move the item out of Open questions into the right section, with a one-line rationale. A decision that exists only in a chat transcript is lost.

The Principles section, and anything DESIGN.md records as decided, changes only with the maintainer's explicit agreement. Propose changes; don't make them unilaterally.

Push back when something seems wrong, including the maintainer's own suggestions. When proposing designs, prefer concrete examples (sample settings files, sample code) over abstract descriptions.

Don't adopt Microsoft DSC conventions beyond get/test/set unless explicitly agreed. Keep the engine simple, and call out generality creep (dependsOn, variables, expressions, runtime plugins) when it appears.

## Safety

Never run `settle apply`, `settle restore`, or any test that changes settings on the host machine. Use Windows Sandbox or a VM.

Never commit raw research artifacts: Process Monitor captures, registry exports, screenshots, logs, or settle state files. Record findings as short summaries in `x-settle` sources.

Everything committed must be publishable. That means no usernames, machine names, SIDs, personal paths, or email addresses in code, docs, test data, or verification records.

## Repository layout

- `DESIGN.md` — design, principles, and decisions
- `docs/notes/` — the original setup notes the first settings come from
