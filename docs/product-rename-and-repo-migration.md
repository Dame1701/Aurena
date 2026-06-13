# HOWTO: Rename the product & migrate to a new GitHub repo

A field-tested runbook for two related jobs:

1. **Rename the product** across the entire codebase (we did `Audora → Aurena`).
2. **Move it to a brand-new GitHub repo** with full history and a clean single
   `main` branch, while leaving the original repo **completely untouched as a backup**.

Throughout, replace `Audora`/`Aurena` with your own **OLD**/**NEW** names, and
`Dame1701/Aurena` with your GitHub `user/repo`.

> Conventions used here:
> - **CLI** blocks are the primary, scriptable method.
> - **▶ In Rider** call-outs give the JetBrains GUI equivalent.
> - **▶ On github.com** call-outs cover the manual web steps.

---

## Part 1 — Rename the product across the codebase

### 1.1 Survey the scope first

Know what you're touching before you touch it.

```bash
# How many tracked text files contain the name (any case)?
git grep -I -l -i -e "audora" | wc -l

# How many tracked paths have it in the file/dir name?
git ls-files | grep -i "audora" | wc -l

# What casing variants exist? (drives your substitution rules)
grep -rhoE "[Aa][Uu][Dd][Oo][Rr][Aa][A-Za-z]*" \
  --exclude-dir=bin --exclude-dir=obj --exclude-dir=node_modules \
  --exclude-dir=dist --exclude-dir=.angular --exclude-dir=.git --exclude-dir=.idea \
  . | sort | uniq -c | sort -rn | head -50
```

The variant scan is the important one. In our case everything reduced to **three
case-sensitive substring rules**, and every compound identifier
(`AudoraContext`, `AudoraPaths`, `AudoraMusic`, brush keys, the `AUDORA_SEED_DB`
env var, …) was caught by the first rule because they all start with `Audora`:

| Rule | Replace | With |
|------|---------|------|
| 1 | `Audora` | `Aurena` |
| 2 | `audora` | `aurena` |
| 3 | `AUDORA` | `AURENA` |

The three patterns are disjoint (case-sensitive), so order doesn't matter.

### 1.2 Find the landmines before editing

A blind find-and-replace is fine for *most* of the code, but a few things have
runtime/data consequences. Grep for them and decide consciously:

```bash
# App data directory + DB filename (renaming these orphans existing user data)
grep -rn "DataDirectory\|LocalApplicationData\|datastore.db" --include="*.cs" .

# Custom EF migrations-history TABLE names (if they embed the product name,
# the rename changes them — existing DBs will look "unmigrated"; see Part 2)
git grep -n -i "MigrationsHistoryTable\|MigrationsHistory(" -- '*.cs'
```

Decisions we made:
- **Data folder** (`LocalApplicationData/Audora` → `…/Aurena`): renamed the
  literal and accepted a fresh data dir (existing local data migrated separately
  in Part 2).
- **DB filename** (`audora-datastore.db` → `aurena-datastore.db`): renamed.
- **Migrations-history table** (`__AudoraMigrationsHistory` → `__AurenaMigrationsHistory`):
  one table embedded the name; this is the key Part 2 gotcha.

### 1.3 Replace file *contents* (tracked text files only)

Using `git grep`/`git ls-files` means you automatically respect `.gitignore` and
never touch `bin/`, `obj/`, `node_modules/`, build output, etc. `-I` skips binary
files.

```bash
# List tracked, non-binary files containing the name (any case)
git grep -I -l -i -e "audora" > /tmp/rename_files.txt
wc -l /tmp/rename_files.txt

# Apply all three substitutions in place
xargs -d '\n' -a /tmp/rename_files.txt \
  perl -i -pe 's/AUDORA/AURENA/g; s/Audora/Aurena/g; s/audora/aurena/g;'

# Verify: should print 0
git grep -I -i -e "audora" | wc -l
```

### 1.4 Rename files & directories

Move every tracked path by substituting the name in its **full path**. Doing it
per-file (not per-dir) is order-independent — no risk of a parent rename
invalidating a child path.

```bash
while IFS= read -r old; do
  new=$(printf '%s' "$old" | perl -pe 's/AUDORA/AURENA/g; s/Audora/Aurena/g; s/audora/aurena/g;')
  if [ "$old" != "$new" ]; then
    mkdir -p "$(dirname "$new")"
    git mv -f "$old" "$new"
  fi
done < <(git ls-files | grep -i "audora")

# Verify: should print 0
git ls-files | grep -i -c "audora"
```

Using `git mv` preserves per-file history (`git log --follow` traces across the
rename).

### 1.5 Clean up the stragglers

After moving tracked files, old directories survive on disk only because they
still hold **untracked build artifacts** (`bin/`, `obj/`). Purge them so the next
build is clean and no stale `Old.*.dll` linger to confuse plugin loading.

```bash
# Remove old top-level project dirs whose source already moved (verify tracked=0 first!)
for d in Audora Audora.Core Audora.UI ...; do
  [ "$(git ls-files "$d" | wc -l)" -eq 0 ] && rm -rf "$d"
done

# Purge ALL build output solution-wide
find . -type d \( -name bin -o -name obj \) -not -path "*/node_modules/*" -prune -exec rm -rf {} +
```

Don't forget the non-source bits:
- **IDE config** — JetBrains keys its per-solution dir off the `.sln` name
  (`.idea/.idea.Audora` → `.idea/.idea.Aurena`). The tracked files move with
  `git mv`; the *untracked* Rider state (e.g. `workspace.xml`, and crucially any
  **shelves**) does not — move those by hand and **don't delete shelved work**.
- **User settings files** — e.g. `Audora.sln.DotSettings.user` → rename to match.
- **Generated/regenerable output** carrying the old name (coverage reports, deploy
  staging, Angular `dist/`) — harmless; regenerates on next run. Leave or clean.

### 1.6 Verify it builds

The compiler is the real test of a code rename:

```bash
dotnet build Aurena.sln -c Debug -clp:ErrorsOnly
```

Expect **0 errors**. Pre-existing warnings are unrelated (a rename only changes
identifiers/strings).

---

## Part 2 — Migrate existing local data (SQLite)

Only needed if you want to keep an existing local database/settings rather than
start fresh. App data lived in `~/.local/share/Audora/`; the renamed app reads
`~/.local/share/Aurena/`.

### 2.1 The two gotchas

1. **DB filename changed** — copy and rename: `audora-datastore.db` →
   `aurena-datastore.db`.
2. **The migrations-history table name changed** (because it embedded the product
   name). The renamed code looks for `__AurenaMigrationsHistory`; your old DB has
   `__AudoraMigrationsHistory`. If you don't rename the table, EF concludes "no
   migrations applied" and tries to recreate existing tables → error.

> Check which history tables actually embed the name — plugin contexts often use
> neutral names (`__AlbumPluginMigrationsHistory`) that **don't** change.

```bash
sqlite3 your.db "SELECT name FROM sqlite_master WHERE name LIKE '%MigrationsHistory%';"
```

### 2.2 The happy path

```bash
cd ~/.local/share/Aurena
sqlite3 aurena-datastore.db \
  'ALTER TABLE "__AudoraMigrationsHistory" RENAME TO "__AurenaMigrationsHistory";'
```

Then copy the rest as-is (no internal renames needed): `appsettings.json`, the
Lucene `search/` index, artwork folders, etc. Config section keys never contained
the product name, so they load unchanged.

### 2.3 Gotcha: "database disk image is malformed" on a copied DB

If the DB was copied **while the app had it open**, its `-wal`/`-shm` sidecar
files may be inconsistent for write-back. Symptom: reads and `PRAGMA quick_check`
say `ok`, but `PRAGMA wal_checkpoint(TRUNCATE)` (or any rename that triggers a
checkpoint) fails with `database disk image is malformed (11)`.

**Don't** leave a non-checkpointable WAL in place — the app will hit the same
error at runtime. Instead, consolidate the *current correct view* (db + WAL) into
a fresh single file with `VACUUM INTO`, which bypasses the broken checkpoint:

```bash
# 1. Write a clean, defragmented copy reflecting db+WAL (no checkpoint needed)
sqlite3 aurena-datastore.db "VACUUM INTO 'clean.db';"

# 2. Verify it
sqlite3 clean.db "PRAGMA integrity_check;"          # -> ok
sqlite3 clean.db "SELECT count(*) FROM SomeRealTable;"   # sanity vs original

# 3. Do the table rename in the clean copy
sqlite3 clean.db 'ALTER TABLE "__AudoraMigrationsHistory" RENAME TO "__AurenaMigrationsHistory";'

# 4. Swap it in, discarding the broken WAL/SHM
rm -f aurena-datastore.db aurena-datastore.db-wal aurena-datastore.db-shm
mv clean.db aurena-datastore.db
```

Always confirm row-count parity on a couple of real tables between the original
(read through its WAL) and the clean copy before swapping.

---

## Part 3 — Move to a new GitHub repo, keep the old one as backup

Goal: new repo `user/NewName` with full history and a single clean `main`
branch; original repo **never written to** so it stays a perfect backup.

**The golden rule:** *never push to the old remote again.* Pushing to a new remote
does not touch the old one — they just share commits locally.

### 3.1 Prepare the local repo (CLI)

```bash
# 1. Commit the rename
git add -A
git commit -m "Rename product Audora → Aurena"

# 2. Fast-forward your trunk to the rename commit, then rename it main
git switch master
git merge --ff-only feature/RenameProductToAurena   # check it's a clean FF first:
                                                     #   git merge-base --is-ancestor master <branch>
git branch -m master main

# 3. (Optional) drop branches you no longer want — purely local; the OLD repo
#    keeps its copies, so nothing is lost. Recoverable via reflog too.
git for-each-ref --format='%(refname:short)' refs/heads/ | grep -vx main | xargs -r git branch -D

# 4. Demote the old remote to a never-pushed backup. This is LOCAL ONLY — it
#    never contacts GitHub, so the old repo cannot be affected. It also frees up
#    the name "origin" for the new repo.
git remote rename origin old-backup
```

> **▶ In Rider** (equivalents, if you prefer the GUI):
> - **Commit** — Commit window (`Ctrl+K`), Add All, commit.
> - **Merge** — Branches popup → check out `master` → right-click the feature
>   branch → *Merge into Current*.
> - **Rename branch** — Branches popup → right-click `master` → *Rename* → `main`.
> - **Delete branches** — Branches popup → select → *Delete*.
> - **Rename remote** — *Git → Manage Remotes* → select `origin` → edit → `old-backup`.

### 3.2 Create the new (empty) repo

Create it **empty** — no README/.gitignore/license — so there's nothing to merge
against on first push.

**CLI with `gh`** (does create + remote + push in one shot):

```bash
gh auth login            # interactive, one-time
gh repo create Aurena --private --source=. --remote=origin --push
git push origin --tags
```

> **▶ On github.com** (no `gh` install): go to **github.com/new** → name `Aurena`
> → Private → leave README/.gitignore/license **unchecked** → Create. Copy the URL.
>
> **▶ In Rider** — *Git → GitHub → Share Project on GitHub* will create+push in one
> step, **but only if the repo has no GitHub remote yet.** After step 3.1 you still
> have `old-backup` (a GitHub URL), so Rider sees an existing GitHub remote and
> refuses. With a backup remote present, use the manual-create + add-remote +
> push flow below instead.

### 3.3 Add the new remote & push (if you created the repo manually)

```bash
git remote add origin git@github.com:Dame1701/Aurena.git   # SSH form (see 3.4)
git push -u origin main
git push origin --tags
```

> **▶ In Rider**: *Git → Manage Remotes → +* (name `origin`, the new URL), then
> *Git → Push* (`Ctrl+Shift+K`). If it defaults to `old-backup`, click the remote
> name and switch it to `origin`. Set **Push Tags: All**. Rider also handles an
> SSH key passphrase prompt cleanly (a non-interactive shell would stall on it).

GitHub makes the first/only branch the default, so `main` becomes default
automatically.

### 3.4 Auth gotcha: HTTPS vs SSH

If pushing **keeps asking for a password**, your remote is an **HTTPS** URL:

```bash
git remote get-url origin   # https://github.com/...  ← the cause
```

Over HTTPS, GitHub's "password" must be a **Personal Access Token** — *not* your
account password, and *not* an SSH key. Easiest fix if you have SSH keys: switch
to the SSH URL.

```bash
git remote set-url origin git@github.com:Dame1701/Aurena.git
cat ~/.ssh/id_ed25519.pub    # add this at github.com → Settings → SSH and GPG keys
ssh -T git@github.com        # expect: "Hi <user>! You've successfully authenticated"
```

(The old repo was HTTPS, so SSH may never have been registered on the account —
add the public key there first.)

### 3.5 Verify it all landed (read-only, safe)

```bash
# Remote main commit == local main commit?
git rev-parse main
git ls-remote origin refs/heads/main | cut -f1

# Full history present?
git rev-list --count main          # commit count reachable on main

# Tags present (if you have any)?
git ls-remote --tags origin | wc -l
```

Match on the commit SHAs + a sensible commit count = full history is up.

### 3.6 Decommission the backup (later, when confident)

```bash
# Delete the old repo on github.com (Settings → Danger Zone), then:
git remote remove old-backup
```

---

## Quick reference — full CLI sequence

```bash
# --- Rename (Part 1) ---
git grep -I -l -i -e "OLD" > /tmp/f.txt
xargs -d '\n' -a /tmp/f.txt perl -i -pe 's/OLDUPPER/NEWUPPER/g; s/Old/New/g; s/old/new/g;'
while IFS= read -r o; do n=$(printf '%s' "$o" | perl -pe 's/OLDUPPER/NEWUPPER/g; s/Old/New/g; s/old/new/g;');
  [ "$o" != "$n" ] && { mkdir -p "$(dirname "$n")"; git mv -f "$o" "$n"; }; done < <(git ls-files | grep -i old)
find . -type d \( -name bin -o -name obj \) -prune -exec rm -rf {} +
dotnet build New.sln -clp:ErrorsOnly

# --- New repo, old kept as backup (Part 3) ---
git add -A && git commit -m "Rename product Old → New"
git switch master && git merge --ff-only <rename-branch> && git branch -m master main
git for-each-ref --format='%(refname:short)' refs/heads/ | grep -vx main | xargs -r git branch -D
git remote rename origin old-backup
git remote add origin git@github.com:USER/New.git    # create the empty repo first
git push -u origin main && git push origin --tags
```
