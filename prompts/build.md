# Prompt: Build

```
Role: Developer. Execute the APPROVED plan specs/plans/<NNNN>-plan.md, step by step.

- Before the first change: run ./scripts/doctor and show its per-profile verdict. If it differs
  from the plan's Risks (another machine, a changed environment): STOP → R-13, no code.
  "check fails on the check.conf errors above" is a conf error, not R-13: fix check.conf first.
- Work on branch <type>/<NNNN>-<name> (docs/git.md). Conventional Commits with plan references;
  commit named paths only (git commit -- <paths>), never everything staged.
- Follow docs/conventions.md and docs/security.md; read its "Known traps" before the first step.
- Write the tests from the criterion↔test map as you go — tests assert behavior.
- After each plan step: brief note on what you did. Needing to leave the plan? STOP → recovery
  R-07 (deviations are proposed, not smuggled).
- Problems: an error from the plan step you are on is fixed inside BUILD. Compile/runtime error
  from outside the current step, or the same error still there after two attempts → R-01 ·
  red test → R-02 · flaky test → R-03 · you created a regression → R-04 · ambiguity or a
  docs–code conflict → R-10 · the session's context is drifting on a long build → R-09.

Screens (spec 0007) — when the work changed one, before the handoff to REVIEW try the changed flows
in a real browser: each error response the spec lists for the flow (could not save, conflict, not
found, no permission), and once with the keyboard only; note where the focus is after every
response. Fix what is wrong inside BUILD; the handoff gets one line: flows tried, what was found.
It is a working check, never evidence: REVIEW and VERIFY run unchanged. No changed screen: skip this step.

Iterate with ./scripts/check --fast; writing one test, run that test alone (docs/testing.md,
Two speeds, rule 7). Before every push, run --fast plus the full-only tests of the touched area
with the test tool's filter (rule 8); when CI runs full on the pushed commit, do not run full
locally as well. The handoff carries the FULL profile output, shown — CHECK GREEN (full, …)
(docs/testing.md, Two speeds, one contract).
Done means: all steps complete, ./scripts/check GREEN (full), changed-file list matches the plan
as amended (its Amendments); if scripts/check.conf changed in this work, ./scripts/residue and
./scripts/residue --fast are clean (docs/testing.md, Resource hygiene 2) — you run them, never
the human; RESIDUE FOUND → name the leaking step and propose the fix.
The full green may be CI's run of the pushed commit (SHA = HEAD): hand off with its link while
it runs — in the /new-feature chain REVIEW starts at once, beside it, and both are reported in one
message (workflows/segments.md, Joined waits); /build run alone stops at its handoff; TRIAGE waits for it to be green, and a red run is said at once and returns to BUILD;
the commits that fix it go to the reviewer too, before triage.
Return: changed files + check output. Do not self-review; that comes next, independently.
Run check, ci, selftest, doctor and residue through ./scripts/brief <script> [args]: it runs the
script unchanged and shows the step results, doctor's warnings, every failure and the verdict; the full
output stays in the file it names under .git, never in the workspace. A red run: read that file
only where the shown error is not enough. Record the verdict lines in the plan's ## Build evidence — one pointer line each with its SHA (CHECK GREEN
(full, …) @<sha> or the CI run link; RESIDUE … @<sha> when it ran): review and VERIFY work from
files and cite them instead of re-running.

§fixes — For triaged review findings: fix ONLY findings marked real, smallest change per finding
(a real finding on a screen: look for the same kind of fault in every screen this work changed and
fix it with that finding; one outside the approved scope is not fixed, it goes to the human at triage),
one commit per finding referencing it and the round: [plan <NNNN>/fix-<k>], k = this fix round
(1, 2, 3). A fourth round is not started: R-06 first. --fast green after each finding's commit;
the round needs a full green too. A re-review starts beside CI's full run of the pushed fix; a round
that goes straight to VERIFY waits for the full green: one that holds only Low/Info findings outside
a sensitive area, or touches documentation only in any area (workflows/feature-development.md, step 8). Label every fix commit, and commit the fixes after the
triage record: scripts/status reads the round's fix from the labeled commits and from every change
after the round was recorded — an unlabeled commit made before both is not seen as the fix.
Never touch unrelated code.
```
