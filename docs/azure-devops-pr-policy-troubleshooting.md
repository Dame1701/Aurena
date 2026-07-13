# Azure DevOps — PR blocked by "reviewer must approve" on a solo repo

> Audience: whoever is trying to complete a pull request and keeps having to **Override
> branch policies** to do it. This is Azure Repos (`dev.azure.com`), not GitHub — none of
> this is controlled by a YAML file in the repo; it's all **branch policy** configuration
> on the target branch.

## Symptom

Completing a PR to `main` is blocked with one or both of:

- **"Build in progress."**
- **"At least 1 reviewer besides most recent pusher must approve the most recent iteration."**

…and because this is a one-developer repo, there is no "someone besides the pusher" to
approve, so the only way through is **Override branch policies** on every PR.

## What each message actually means

| Message | Policy | Normal meaning |
|---|---|---|
| `Build in progress` | **Build Validation** | The validation build is still running; it clears **by itself** when the build *completes successfully*. You don't approve it — you wait. A *failed* build says "Build failed", not "in progress". |
| `…reviewer besides most recent pusher must approve…` | **Minimum number of reviewers** | Requires an approval vote. The wording depends on sub-settings (see below). |

**"Build in progress" that never finishes** is a different problem: our pipeline runs on a
**self-hosted agent** (`azure-pipelines.yml` → `pool: 'Local Agents'`, agent
`Local-MacBook-Pro`). If that agent is offline, the build **queues forever** and the policy
never clears. Check the agent is online before assuming it's a policy bug:

```bash
ORG=https://dev.azure.com/damiencgreen
POOLID=$(az pipelines pool list --org $ORG --query "[?name=='Local Agents'].id | [0]" -o tsv)
az pipelines agent list --org $ORG --pool-id "$POOLID" \
  --query "[].{name:name, enabled:enabled, status:status}" -o table
# status must be 'online'
```

## The reviewer-policy glitch (what bit us, 2026-07-12)

The **Minimum number of reviewers** policy on `main` had these settings:

- `minimumApproverCount = 1`
- `creatorVoteCounts = true`  → the author's *own* approval is supposed to count
- `blockLastPusherVote = false` → the most-recent pusher is *not* prohibited from approving
- `requireVoteOnLastIteration = true` / `requireVoteOnEachIteration = true` → approval must
  be on the latest pushed iteration

By that saved config you **should** be able to approve your own PR and complete it. But the
PR UI enforced *"besides most recent pusher"* anyway — i.e. the **enforced behaviour did not
match the stored policy**. That's a genuine Azure DevOps stale-evaluation glitch. Re-saving
the policy and refreshing the PR did **not** clear the evaluation already attached to the
open PR.

## Diagnosis — commands to confirm what's really set

`az` with the `azure-devops` extension is required, and it needs auth first
(`az login`, or `az devops login` for a PAT).

```bash
ORG=https://dev.azure.com/damiencgreen
RID=$(az repos show --repository aurena --org $ORG --project Aurena --query id -o tsv)

# All blocking policies on main, with the settings that matter:
az repos policy list --org $ORG --project Aurena --branch main --repository-id "$RID" -o json \
| python3 -c "
import json,sys
for p in json.load(sys.stdin):
    if p['type']['displayName']=='Minimum number of reviewers':
        print('policyId:', p['id']); print(json.dumps(p['settings'], indent=2))
"
```

Key fields to read: `minimumApproverCount`, `creatorVoteCounts`, `blockLastPusherVote`,
`requireVoteOnLastIteration`, `requireVoteOnEachIteration`. If the printed config says you
*should* be able to self-approve but the UI won't let you, it's the glitch.

## Fixes, least invasive first

### 1. Jog the evaluation (may not work)

Re-save the policy (a no-op PUT) to force a fresh evaluation, then refresh the PR. Also try
pushing any trivial commit — a new iteration re-triggers evaluation. In our case this did
**not** clear the already-stuck PR, but it's cheap to try first.

### 2. One-time unblock for the stuck PR

Just use **Override branch policies** on that one PR (or temporarily disable the policy,
complete, re-enable). The stale evaluation is bound to that PR; a *new* PR evaluates fresh.

### 3. Durable fix for a solo workflow (what we did)

A "must be approved" rule on a one-person repo is only satisfiable by the author's own vote,
so the per-iteration re-vote requirements are what keep tripping it. Relax the policy so the
author's approval always counts and doesn't reset on every push — **keeping** a minimum of 1
so there's still a deliberate "yes, merge" gate:

```bash
ORG=https://dev.azure.com/damiencgreen
SP="$TMPDIR/policy5_relax.json"
# configurationId=5 is the Minimum-number-of-reviewers policy on main (confirm via the list above)
az devops invoke --org $ORG --area policy --resource configurations \
  --route-parameters project=Aurena configurationId=5 --api-version 7.1 -o json > "$SP"

python3 -c "
import json
d=json.load(open('$SP')); s=d['settings']
d['isEnabled']=True; d['isBlocking']=True
s['minimumApproverCount']=1
s['creatorVoteCounts']=True          # author's own vote satisfies the minimum
s['requireVoteOnLastIteration']=False # drop the 'most recent iteration' clause
s['requireVoteOnEachIteration']=False
s['blockLastPusherVote']=False        # don't exclude the (only) pusher
json.dump(d, open('$SP','w'))
"

az devops invoke --org $ORG --area policy --resource configurations \
  --route-parameters project=Aurena configurationId=5 --api-version 7.1 \
  --http-method PUT --in-file "$SP"
```

Result: PR workflow becomes **open PR → click Approve once → wait for build → Complete**,
with no re-approval needed after further pushes and no override. To make it *zero*-approval,
set `minimumApproverCount=0` instead (removes the approval gate entirely).

The equivalent in the web UI: **Project Settings → Repositories → aurena → Policies →**
branch `main` **→ Minimum number of reviewers**, then untick *"Require a new vote / on last
iteration"* and *"Prohibit the most recent pusher from approving"*, leaving *"Allow the
requester to approve their own changes"* ticked.

## Related

- Repo **default target branch** (the branch the "New PR" screen pre-selects) is a separate
  repo setting, not a policy: `az repos update --repository aurena --default-branch main
  --org $ORG --project Aurena`. We set this to `main` on 2026-07-12.
- Pipeline PR trigger lives in `azure-pipelines.yml`; note the YAML `pr:` trigger only
  controls which branches run CI — it does **not** control the PR-completion policies above.
