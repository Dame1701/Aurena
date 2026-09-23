# Aurena — engineering rules

C#/.NET app: host + plugins sharing one DI container, EF Core per-plugin contexts on one SQLite file, Avalonia UI. These rules apply when writing, reworking, or reviewing code (including cloud reviews).

## Visibility & boundaries

- **`internal` is the default.** Use `public` only when you can name an out-of-assembly consumer — the host, another plugin, a Core-shared event/DI contract, serialization (e.g. a JSON DTO crossing the remote API), or XAML/DataTemplate wiring. No such consumer → `internal`.
- An unjustified `public` usually hides a **boundary leak**: plugin internals escaping into shared surface, or a type reaching across a layer. Treat every `public` as guilty until it names its out-of-assembly caller.
- **Never widen visibility for tests.** `InternalsVisibleTo` already exposes internals to the test projects — test through the public surface, don't make a detail `public` to reach it.
- Visibility matches real consumers: trim interface members nothing consumes polymorphically, and delete methods/returns/capabilities no caller uses (code nothing runs is where latent bugs hide).

## Plugin & workflow boundaries

- **A plugin's absence removes functionality, never correctness.** Features are contributed and *discovered*;
  no contributor means the capability (and its menu entry) simply isn't there. Never hardcode one plugin's
  feature into another's UI.
- **A node's parameter type lives with its node.** It belongs in `Aurena.Workflow.Abstractions` **iff** the
  node it configures lives in the engine (`file-copy`, `verify-sources`). A plugin's node keeps its parameters
  `internal`. The engine is mechanism, not policy — nothing in `Aurena.Workflow*` may name a domain concept
  (album, subsong, episode).
- **A submitter never constructs another plugin's node parameters.** It asks for a contribution and receives a
  built `WorkflowNodeDefinition`. Hoisting a parameter type "so the other plugin can build it" is the drift
  that put albums inside the engine four times — it looks locally reasonable every time.
- **Plugins never reference each other.** What two plugins share sinks below both, in shared vocabulary
  (`TrackCollection`, `ITrack`, primitives) — never a plugin's domain type. Cross-plugin contribution
  contracts live in `Aurena.Extensibility` (contracts only, no behaviour).

> Full rationale, the leak inventory and the refactor sequencing: `docs/workflow-engine-plan.md` §6 and §17.

## Change hygiene

- Prefer changes that make the codebase *smaller*; a change that only adds is suspect.
- When behaviour changes, in the same change delete what it orphans — dead fields, unreachable fallbacks, workarounds for the bug you just fixed.
- One responsibility per method/class; resolve shared/loop-invariant work once at the right scope.
- **When fixing a bug, write the test red first.** Add a test that reproduces the bug and *fails* against the current code, confirm it's red, then apply the fix until it's green — don't just add/update a test after the fix that only ever sees green. A test that has never failed proves nothing; a red-first test is what actually guards the property against future (including AI-authored) regressions.

## Events

- **Every `AppEvent` is classified as exactly one of `IDomainEvent` / `IIntegrationEvent`** (build-checked by `EventClassificationAssert` in `Aurena.Testing`, run from each test project). Adding an unclassified event fails the suite.
- **Domain event** = published and consumed within one module/assembly. Keep it `internal`, in that module's `Events/` folder. A *generic* host subscriber (e.g. `AddSettingsPersistence<T>` named by the plugin itself) does **not** make an event integration — only a *concrete* cross-assembly subscriber does.
- **Integration event** = a concrete subscriber in another assembly, or the host names the type concretely (e.g. `SettingsPersistenceService.Register<T>`), or ≥2 modules share the contract. Make it `public`, in `Aurena.Core/Events/Integration/`.
- **A module subscribes to other modules' `IIntegrationEvent`s only — never their `IDomainEvent`s** (the `internal` visibility enforces this for free).
- **Every bus payload is deeply immutable** — domain and integration events alike (a domain event stays on one lane, but is still never mutated by a handler; an integration event crosses lanes/threads where immutability is the *only* guard). Carry IDs / value-type DTOs / enums / primitives; collections use `ImmutableArray<T>` with immutable elements — never a mutable aggregate or live EF entity. By role: a **notification** carries a `…Snapshot` of state, a **command** a `…Write` of intent (or just an id + explicit value edits). A play/collection-distribution event that must carry the whole collection carries an immutable `TrackCollectionSnapshot` (see `MediaEngineTrackChangedEvent`, published via `IMemoryMessageBus.PublishTrackChange`, which freezes the live collection) — there is no live-aggregate exception. Build-checked for the `TrackCollection` family by `BusEventImmutabilityAnalyzer` (`AUREVT001`): it forbids a live `TrackCollection`/`Album`/`Playlist`/`RetroTrackCollection` on **any** `AppEvent`, looking through arrays/generic wrappers. That family is the one with a clean immutable marker (`TrackCollectionSnapshot`); other mutable payloads without one (e.g. a live `RetroTrack`, a raw settings array) get their own per-family snapshot + guard when that plugin's slice lands — the immutability target is global, the *enforced* surface grows per family.
- **Command vs notification is a second, orthogonal axis** to domain/integration. A **command** (request to *do* something, one intended owner acting on it) is marked `IAppCommand` *in addition to* its scope marker; the outcome comes back as a separate notification. A **notification** (a fact that already happened — anything past-tense, `…Added`/`…Changed`/`…Completed`) is the default and carries **no** marker. Only mark explicit imperatives `IAppCommand`. (Same bus for both — the marker is intent metadata, not a routing key.) Note: the marker is `IAppCommand`, not `ICommand`, to avoid colliding with the MVVM `System.Windows.Input.ICommand`.

## Conventions

- Repository write methods **stage only**; the caller that owns the scope commits once via `IUnitOfWork<TContext>`.
- **A bus subscriber's shared state is owned by its serial lane.** Mutate that state only inside the subscriber's own handlers. An entry point reached from another thread (UI, remote API, assistant, another service) must **publish an event and let a handler apply the change**, never touch the state directly — an off-lane write interleaves with an in-flight handler (torn read / lost update). A method already running on the lane (one handler calling another's body) mutates directly. Build-checked by `BusLaneOwnershipAnalyzer` (`AURBUS002`), the caller-side complement to `AURBUS001`. See `docs/message-bus.md`.
- **A handler that starts async work is registered with `SubscribeAsync`, never `Subscribe`.** The sync overload returns `void`, so the bus has no `Task` to hold the next event against and the work escapes the lane — whether the discarded `Task` is written into the lambda or hidden a helper away. Build-checked by `AURBUS003`, which unlike `AURBUS001` **does** cover ViewModels: `AURUI001` polices which *thread* a ViewModel writes on, but nothing else polices whether two of its handlers *overlap*. An unawaited `RunOnUi` is exempt — a dispatcher post is a thread hop onto another ordered queue, not an escape.
- **ViewModels derive from `ViewModelBase` and marshal UI writes through it** (`OnUi` / `RunOnUi` / `SubscribeOnUi`), never static `Dispatcher.UIThread` — bus handlers arrive off the UI thread, so an un-marshalled `ObservableCollection`/bound-property write races Avalonia. Views, controls, dialog code-behind and design-time ctors may use `Dispatcher.UIThread`. See `docs/ui-threading.md` (build-checked by `UiThreadMarshallingAnalyzer`).

> Fuller rationale and worked examples live in the `writing-clean-code` skill (local sessions only).

## Project context & decisions

Durable design decisions, deferrals, constraints, and status that aren't derivable from the code live in
`.claude/memory/` (indexed by `.claude/memory/MEMORY.md`) — read it for the *why* behind deferred work
(library export, playlist delta-save, SID seek snapshots), the platform-support and macOS-bundling status,
the planned node-based workflow-system V2, the vendored-NostalgicPlayer constraint, and the refactoring
backlog. Project-scoped Claude skills live in `.claude/skills/`.
