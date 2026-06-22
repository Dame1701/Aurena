# Project skills

Aurena-scoped Claude Code skills live here, one directory per skill containing a `SKILL.md`.
Because this folder is committed to the repo, every machine (and teammate) gets these skills on
`git pull` — this is the canonical way to share project-specific skills.

Keep **cross-project / personal** skills out of here — those belong in `~/.claude/skills/` and should
be synced via a private dotfiles repo, not the Aurena repo.

## To merge in from another machine

The `writing-clean-code` skill referenced by `CLAUDE.md` is not yet in the repo — it currently lives
only in a local session on whichever machine created it. On that machine, copy it into
`.claude/skills/writing-clean-code/` and commit, so it syncs here like everything else.
