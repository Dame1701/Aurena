# Handoff: Aurena on GitHub (2026-12-23)

**Goal:** finish getting CI reliably green on Windows, then ship the first GitHub release (v1.1.0, with SAP/ASAP support), then tidy up.

**State**
- GitHub (`Dame1701/Aurena`, public, GPL-3.0-or-later) is the primary repo; Azure repos are locked read-only and Azure pipelines are disabled. Local `main` = `b11158a3`; uncommitted: `Aurena.Tests/UI/AudioProcessingEditorViewModelTests.cs` (Damien's own edit, never stage it).
- Done and merged: per-platform heads; GitHub workflow; GStreamer own-binding migration phases 0-3 (PRs #6 #8 #14 #16), Windows ships the official GStreamer 1.28.4; Inno Setup installer (#13); manual-only releases (#17); flaky-test fixes #19 #20 #21.
- Windows flaky tests fixed and merged as #23 (`5a572137`, superseded #22): crossfade test, album picker, encoder stall, encode leak. All test timing on starved runners, none product bugs. No open PRs. All four required checks green on #23.
- Nothing has been published from GitHub yet; the showcase still has only v1.0.0.0-beta (June).

**Decisions**
- Releases: only via Actions → Build → Run workflow on `main` with `release` ticked. Pushes never publish.
- Required checks: build-and-test ubuntu-latest, ubuntu-22.04 (GStreamer 1.20 floor), ubuntu-24.04-arm, windows-latest. macOS is not required (hosted runners often never arrive). Fallback: `~/actions-runner/run.sh` on Damien's Mac plus `mac_runner: self`. Manual runs only, never PRs.
- Never loosen assertions without evidence. Split negative and positive wait budgets as in #19.
- Windows packages are CI-only; they can't be cross-built on a Mac.

**Next**
1. Confirm `main` stays green on a couple of pushes (`gh run list -R Dame1701/Aurena --workflow build.yml --branch main --limit 3`).
2. Release rehearsal DONE (run 51586767989, fully green, all three packages; DMG built on the self-hosted Mac). Damien to test the downloads: the DMG on a second Mac and `Setup.exe` on a Windows PC. Then run the workflow on `main` with `release` ticked (mac_runner=self if hosted macOS doesn't turn up). Was: run the workflow on `main` with `release` unticked. Test the DMG on a second Mac and `Setup.exe` on a Windows PC (the wizard pages are untested). Then run again with `release` ticked. Update the README's "Downloads coming soon".
3. Housekeeping:
   - Delete `~/AzureProjects/{aurena-clean.git,nostalgic-clean.git,aurena-switch-backup}`.
   - Delete the agent clones `~/AzureProjects/aurena-{flaky,phase1,phase2,phase3,leak,installer,aiff,arm,uaf,handles,albums-win,at-win}` and `aurena/.claude/worktrees/*`.
   - Prune ~140 old local branches.
   - Bump the GitHub actions off Node 20.
4. Backlog (not urgent):
   - Velopack auto-update.
   - Code signing (a paid decision).
   - System.Reactive 7, so the Windows head can target 19041.
   - Upstream GStreamer AIFF issue/MR.
   - Optional forced-mpg123 CI run on ARM.
   - Pi 5 hardware test.
   - Flathub.

**Run/verify**
- CI: `gh pr checks <n> -R Dame1701/Aurena --required`. Logs lock until the whole run finishes, including a queued macOS job.
- Local tests: `DYLD_FALLBACK_LIBRARY_PATH=/opt/homebrew/lib dotnet test Aurena.sln` (last known: all green on main).
- Workflow lint: `actionlint .github/workflows/build.yml`.

**Gotchas**
- A push to a non-`main` branch doesn't trigger CI. Open a PR or use `gh workflow run build.yml --ref <branch>`.
- Agent worktrees under `aurena/.claude/worktrees` break the build (NU1008). Agents work in plain clones beside `../nostalgic-player-aurena`.
- Windows GIO does a one-off app-info scan on first load (~400 registry handles); handle-count tests must call `GioApplicationScan.WaitUntilDone()` first.
- An unreproduced Windows 0xC0000005 in `AlbumPcmProvider.Dispose` (31 runs, 0 repros) is guarded by the fatal-criticals CI step. Notes: `/tmp/org/shared/provider-uaf-2026-12-22.md`.
- Processes started from Claude's shell can't reach the display; Damien runs the app in Rider.

**Pointers**
- `.github/workflows/build.yml`, `docs/ci.md`, `docs/gstreamer-binding-plan.md`
- `Aurena.Audio/GStreamer/Native/` (own binding)
- `Aurena.Testing/GioApplicationScan.cs`
- Memory: `~/.claude/projects/-Users-damien-AzureProjects-aurena/memory/{github-public-migration,gstreamer-own-binding-plan}.md`
