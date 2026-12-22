# CI (GitHub Actions)

`.github/workflows/build.yml` replaces `azure-pipelines.yml` once the repo moves to GitHub.

## The private guard

Every job has `if: ${{ !github.event.repository.private || github.event_name == 'workflow_dispatch' }}`.
While the repository is private, pushes and pull requests run nothing and bill nothing (Azure
Pipelines keeps building them); only a manual "Run workflow" runs. When the repository becomes public
the condition is true for every trigger, so the workflow switches itself on with no edit.

## Secrets (repository settings, Secrets and variables, Actions)

- `NOSTALGIC_PLAYER_TOKEN`: read access to the private `Dame1701/nostalgic-player-aurena` (contents: read).
  Pull requests from forks never receive secrets, so a contributor's PR can only check the fork out once it is
  public; the workflow then falls back to the default token and this secret can be deleted.
  It is checked out as a sibling of the aurena checkout.
- `SHOWCASE_TOKEN`: contents read/write on `Dame1701/aurena-showcase`. Used to check whether
  `v<version>` exists and to create the release.

## Jobs

- `version`: reads `<Version>` from `Directory.Build.props`. `release=true` only on `main`, not a dry
  run, and no `v<version>` release yet in aurena-showcase. A hyphen in the version marks a pre-release.
- `build-and-test`: Ubuntu, macOS, Windows. Restore, build, `dotnet test` with `--blame-hang`, then
  the separate `Aurena.UI.Tests` step (xunit v3 on Microsoft.Testing.Platform, which VSTest skips).
  GStreamer is installed on Linux (apt), macOS (brew, `DYLD_FALLBACK_LIBRARY_PATH=/opt/homebrew/lib`) and
  Windows (the official MSVC runtime installer, checksum-verified, its `bin` added to `PATH`) so the
  real-pipeline tests run everywhere. Where GStreamer cannot load anyway, those tests skip rather than fail.
  The macOS runner pool is small: a job can wait 15 minutes for a runner and be cancelled with no
  runner ever assigned. That is not a test failure; re-run it with `gh run rerun --failed` (or "Re-run
  failed jobs" in the UI).
- `publish`: macOS DMG (GStreamer.framework cached on the fetch script's hash), Windows zip
  (cross-built on Ubuntu with pwsh), Linux AppImage (Ubuntu 22.04 container). Runs when releasing or
  on any manual run, in parallel with the tests rather than after them, so a red test or a macOS job
  that never got a runner cannot stop the packages being built. Artifacts are kept 14 days.
- `release`: `gh release create` in aurena-showcase with the source commit in the notes. It needs
  every `build-and-test` leg as well as `publish`, so nothing ships unless all the tests passed.

## Cutting a release

1. Bump `<Version>` in `Directory.Build.props` and merge to `main`. That run releases it.
2. To rehearse: Actions, Build, Run workflow, leave `dry_run` ticked (builds and packages, releases nothing).
3. To release from a manual run, untick `dry_run` and run it on `main`.
