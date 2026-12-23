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
  On Windows the install step also runs `gst-inspect-1.0` once, to build the plugin registry with the
  scanner in its own process: `GStreamerRuntime` sets `GST_REGISTRY_FORK=no`, so otherwise every test
  process that finds no registry scans all ~270 plugins in-process (7-10 s each, several at once),
  stalling pipelines past their timeouts and leaving every plugin loaded for the handle-leak tests to count.
  The macOS runner pool is small: a job can wait 15 minutes for a runner and be cancelled with no
  runner ever assigned. That is not a test failure; re-run it with `gh run rerun --failed` (or "Re-run
  failed jobs" in the UI).
  A second step reruns `AlbumEngineFailureTests`, `AlbumPcmProviderSourceFormatTests` and
  `AlbumEngineExtensionsTests` with `G_DEBUG=fatal-criticals` (that step only), so a dropped GStreamer
  reference crashes at the CRITICAL, on the thread that drops it, rather than later in
  `AlbumPcmProvider.Dispose` (the Windows 0xC0000005 seen before phase 3). Not suite-wide: other tests
  provoke harmless CRITICALs on purpose.
- `publish`: macOS DMG (GStreamer.framework cached on the fetch script's hash), Windows zip and Inno Setup
  installer (built on windows-latest, where ISCC is preinstalled; the official GStreamer installer that
  publish unpacks into the zip is cached on `Aurena.Windows.csproj`'s hash and is the same version as the
  Windows test leg; the Aurena installer is installed, checked for the bundled GStreamer and uninstalled
  silently as a smoke test), Linux AppImage (Ubuntu 22.04 container). Runs when releasing or
  on any manual run, in parallel with the tests rather than after them, so a red test or a macOS job
  that never got a runner cannot stop the packages being built. Artifacts are kept 14 days.
- `release`: `gh release create` in aurena-showcase with the source commit in the notes. It needs
  every `build-and-test` leg as well as `publish`, so nothing ships unless all the tests passed.

## Windows installer

`Aurena.Windows/Aurena.iss` wraps the same trimmed publish folder as the zip. It installs per user by
default (no administrator; the dialog can switch to all users), shows the GPL licence, and asks for a
running Aurena to be closed. Uninstalling leaves `%LOCALAPPDATA%\Aurena` (settings and library) alone.
The installer is not code-signed, so SmartScreen shows "Windows protected your PC" on first run: click
More info, then Run anyway. Keep the `AppId` GUID fixed, or upgrades stop recognising the old install.

## Cutting a release

Releasing is a deliberate act: nothing is ever published by a push or a pull request.

1. Make sure `<Version>` in `Directory.Build.props` is the version you want and has no release in
   aurena-showcase yet (bump it in a normal PR if needed).
2. Rehearse: Actions, Build, Run workflow on `main` with `release` unticked. It builds, tests and
   packages everything and publishes nothing; check the artifacts (the DMG on a second Mac, the
   Windows installer by hand).
3. Release: Run workflow on `main` with `release` ticked. It publishes `v<version>` to
   aurena-showcase only if every build-and-test leg and every package succeeds. If GitHub's macOS
   runners do not turn up, start the self-hosted Mac and set `mac_runner` to `self`.

## The self-hosted Mac (fallback for the macOS jobs)

GitHub's hosted macOS runners often fail to arrive, and a job with no runner is dropped after 15
minutes. The maintainer's Mac can stand in, for manual runs only.

**Safety.** A self-hosted runner runs whatever the workflow tells it to, so on a public repository it
must never see a pull request from a fork. The workflow routes macOS jobs to it only on a manual run
(Run workflow, `mac_runner: self`), which needs write access to start. Pull request and push runs
always use GitHub's runners. In addition, every outside contributor's pull request needs approval
before any workflow runs (Settings, Actions, "Require approval for all external contributors").
Start the runner when you want it and stop it afterwards; while it is stopped nothing can use it.

**One-time setup** (in Terminal, on the Mac; needs `gh` signed in as the repository owner):

```sh
mkdir -p ~/actions-runner && cd ~/actions-runner
v=$(gh api repos/actions/runner/releases/latest --jq '.tag_name' | sed 's/^v//')
curl -fsSL -o runner.tar.gz "https://github.com/actions/runner/releases/download/v$v/actions-runner-osx-arm64-$v.tar.gz"
tar xzf runner.tar.gz && rm runner.tar.gz
./config.sh --unattended --url https://github.com/Dame1701/Aurena \
  --name "$(scutil --get LocalHostName)" --labels aurena-mac \
  --token "$(gh api -X POST repos/Dame1701/Aurena/actions/runners/registration-token --jq .token)"
```

The registration token is fetched inline and lasts an hour, so it never has to be copied anywhere.
The Mac also needs what the macOS jobs use: Xcode command-line tools, Homebrew GStreamer and
`create-dmg` (both `brew install`ed by the jobs if missing).

**Using it:** `cd ~/actions-runner && ./run.sh`, then Actions, Build, Run workflow with `mac_runner`
set to `self`. Stop it with Ctrl-C when the run finishes. To remove it for good:
`./config.sh remove --token "$(gh api -X POST repos/Dame1701/Aurena/actions/runners/remove-token --jq .token)"`.
