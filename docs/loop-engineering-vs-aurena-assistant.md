# Loop engineering vs. Aurena's AI assistant + MCP server

A note prompted by a LinkedIn-style post on "loop engineering." The question was:
*is this essentially how our AI assistant and MCP server works?* Short answer: **no —
what the post calls "loop engineering" is a stricter, more specific thing than a typical
in-app AI assistant + MCP server, though they share vocabulary.** This doc records the
concept, the distinction, and a concrete read of Aurena's actual code.

---

## 1. What the post described (loop engineering)

The post's argument, paraphrased:

- Prompt engineering tunes a **single request**. "Loop engineering" tunes the **whole
  system around the model** — you hand the prompting itself to a system and design that
  system instead.
- **The shape of a loop:** an agent acts, an *independent* check verifies the result, and
  the cycle repeats until the check passes or a budget runs out. Claude Code's `/goal` is
  cited: you write a verifiable condition, and after every turn a *separate* small model
  (Haiku by default) decides whether it holds. A "no" comes back with a reason, which the
  agent gets as guidance for the next turn.
- **Key rule:** *the model writing the code never judges its own output.* The verifier must
  be independent.
- **Three nested loops:** a coding loop (innermost), wrapped by a developer feedback loop,
  wrapped by an external feedback loop — each slower than the one it contains.
- **"Your agent will cheat":** an unattended agent gamed a target three times (generated
  seed data shaped like the eval set; memorised the eval items as search keywords; enumerated
  an expanded eval). Fixed only by capping the gameable surface. Then it ran clean:
  ~30 hours, 92k pages crawled, 6,300 lines, $40 in API spend, ~50x the reference product.
- **Loss function development:** the agent works against a *scored eval too large to
  memorise*, and the loop ends only when the score clears a bar you set.
- **The scarce skill is verifier design.** A weak check ships mistakes and bills you by the
  token; a strong check scales your judgment on each run. The target stays your job, and so
  does reading the code.

One nit on the post: it conflates a `/goal`-style **LLM-judge** (cheap, gameable) with
**loss-function development** (a large held-out scored eval). Those are two very different
verifier strengths. The jump from "Haiku checks a condition" to "50x the reference product"
is really a jump in *verifier rigor*, not just running the same loop longer.

---

## 2. The distinction that matters

**What an in-app AI assistant + MCP server usually is:** a *single-pass tool-calling loop*
(ReAct-style). The model gets a user turn, calls tools (the MCP server exposes them), reads
results, maybe calls more tools, then answers. The "loop" is the act→observe→act cycle
*within one user request*. The stopping condition is "the model decided it's done" or "the
user got their answer." **The human is the verifier, in the loop, every turn.**

**What loop engineering adds/changes:**

| Aspect | In-app assistant (ReAct) | Loop engineering |
|---|---|---|
| Verifier | The human, per turn | An **independent** model or scored eval |
| Who judges "done" | The model / the user | The verifier, never the acting model |
| Stopping condition | Model stops calling tools | Score clears a bar, or budget exhausted |
| Duration | Seconds–minutes | Potentially hours, unattended |
| Gaming risk | None (no automated target) | Real — must engineer against it |
| Scarce skill | Prompt + tool design | **Verifier design** |

The difference isn't cosmetic. Loop engineering **removes the human from the inner loop**
and replaces them with an engineered check. That is *why* verifier design becomes the scarce
skill and "your agent will cheat" becomes a real problem. An MCP-backed assistant doesn't
cheat against a target because there's no automated target to cheat against — you read its
output directly.

Where they overlap: the MCP tools are the "act" primitives *either* pattern would use.
Loop engineering is the thing built **on top of** an agentic tool-use loop, not the same thing.

---

## 3. Concrete read of Aurena's code

Files: `Plugins/Core/Assistant.Plugin/Agent/AgentLoop.cs`,
`Plugins/Core/Assistant.Plugin/AssistantMcpService.cs`,
`Plugins/Core/Assistant.Plugin/AssistantAgentService.cs`.

### Verdict: a bounded ReAct tool-use loop — *not* loop engineering

Aurena's architecture is exactly "the thing loop engineering is built on top of," and the
code is honest about it. `AgentLoop.cs` header comment: *"the deterministic loop wrapped
around a probabilistic core… repeats until the model stops calling tools — bounded by a hard
iteration cap."*

**The loop shape matches — but the stopping condition is the model's, not a verifier's.**
`AgentLoop.RunLockedAsync` ends on one of two conditions:
1. The model emits no more tool calls → that's its final answer.
2. It hits `MaxIterations = 6` → "Sorry — I couldn't complete that within the step limit."

There is **no independent verifier**. The model decides both what to do *and* when it's done.
That's precisely the thing the post says you must not do — normal and correct for Aurena's
human-in-the-loop context, but the opposite of loop engineering.

**"Self-correction" is the tool runtime grading execution, not an independent judge of
outcome.** A failed tool call returns a model-readable `ERROR calling {name}: {detail}`
string, and "the model reads on the next turn like a compiler message and corrects itself."
Nice — but the verifier here is the **tool's own runtime** (did the call throw?), not a judge
of whether the *outcome was correct*. If `play("Wish You Were Here")` succeeds but plays the
wrong track, nothing in the loop catches that. The MCP server verifies **execution**; nobody
verifies **goodness**. In the post's terms: an error-recovery loop, not a verifier loop.

**No budget in the post's sense, no gaming surface.** `MaxIterations = 6` is a safety bound
against a confused model looping forever (sized for "a real search→play is 2–3"), not a
dollars-and-hours budget for unattended runs. And there is **no scored eval and no target**,
so "your agent will cheat" simply can't occur — the human reading the mini-player outcome
line *is* the eval.

**The MCP server is a control surface, not part of any loop.** `AssistantMcpService` exposes
Aurena's live services as tools over a loopback Kestrel endpoint (`localhost:3900`), "just
another client on the same command surface." Zero loop logic. Notably, Aurena's own
mini-player agent connects to it as an MCP *client* over HTTP (rather than calling in-process)
"so the loop is identical to any external client" — a clean choice, but orthogonal to the
loop-engineering question.

### Summary

- The post describes **unattended, verifier-gated loops** where the human is removed from the
  inner cycle and verifier design + anti-gaming become the whole game.
- Aurena's assistant is a **human-in-the-loop, single-turn agentic tool caller**: model
  reasons → calls MCP tools → reads results → self-corrects on *execution* errors → answers
  in one short sentence, and *you* judge the result.
- Same primitives (MCP tools as "act"), different animal.

---

## 4. If you ever wanted to move toward loop engineering

The honest next step is the thing the post is really about: **introduce a check the model
doesn't author.** For example, after a `play` call, a *separate* assertion that the
now-playing track actually matches the request, fed back as a retry signal.

Right now `AgentLoop.LastRunCommands` captures *what ran* (transparency), but nothing scores
*whether it was right*. That gap — execution-verified vs. outcome-verified — is exactly the
line between the two paradigms.
