---
description: "Chainer — lite mode runs the segments with gate approvals; strict mode refuses and redirects"
---
Read AGENTS.md and workflows/segments.md ("The chainer"). Determine the Mode line first.

Rule: Segments always stop; /new-feature flows only as far as the mode allows.

- **strict** — refuse before any stage (in the chat language, command names verbatim): "Mode is strict: stages are role-owned. Analyst starts
  with /analyze; subsequent roles run /plan, /build, /review, /verify in their own chats."
- **unset** — stop; bootstrap has not run (paste prompts/bootstrap.md).
- **lite** — chain /analyze → /plan → /build → /review → /verify for ${input:target}, entry
  checks included. Stop at the human gates (spec approval, ship; plan approval and triage only where the Approvals rule in AGENTS.md leaves them to the human — under auto, record them with ./scripts/gate … --auto and go on),
  one decision per gate message (workflows/segments.md, Contract, Gate). After a human's decision is
  recorded, hand over to a new session with the one command `/new-feature NNNN` and stop, unless the
  human says to go on here; a four-digit number never opens a new spec, even when it is not in
  specs/active/ (workflows/segments.md, "The chainer"). If a
  matching spec exists in specs/active/, resume from its next gate — never a twin spec. For
  REVIEW, hand off to the `reviewer` custom agent (or a fresh chat) and bring the findings back
  for triage before any fixes. One-pass review (workflows/segments.md, "The chainer") may join
  /review and /verify there when its conditions hold.
