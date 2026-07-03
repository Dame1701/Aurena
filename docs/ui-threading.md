# UI-thread marshalling

Aurena ViewModels are decoupled from the rest of the app through `IMemoryMessageBus`. The bus has **no
UI-thread affinity** — it delivers events on thread-pool threads (see `docs/message-bus.md`). So a
ViewModel handler runs *off* the UI thread, and every mutation of UI-bound state it makes must be
marshalled onto the UI thread or Avalonia will throw (or, worse, corrupt a bound collection under a
race that only shows up occasionally).

This note exists because — like the bus's serial dispatch — this is **load-bearing and not enforced by
the compiler**. `ViewModelBase` (the paved path) plus a Roslyn analyzer (the guard rail) make it hard to
get wrong, but the rule itself has to be understood.

## The rule

> **The UI thread is a ViewModel's serialization domain, exactly as the serial lane is a service's.**
> A ViewModel mutates UI-bound state (`ObservableCollection`s, bound properties) **only** on the UI
> thread. Any code reached off the UI thread — a bus handler, a `Task` continuation, a timer callback —
> must marshal its UI writes through the ViewModel's dispatcher.

Marshalling to the UI thread serialises those writes the way the bus lane serialises a service's
handlers: two marshalled callbacks can't overlap, because the UI message loop runs them one at a time.

## `ViewModelBase` — the vocabulary

Every ViewModel derives from `Aurena.UI.ViewModelBase` (`Aurena.UI/ViewModelBase.cs`). It holds an
injected `IDispatcher` (defaulting to the ambient `Dispatcher.UIThread`) and exposes:

| Member | Use it for |
|---|---|
| `OnUi(action)` | Fire-and-forget UI write from off-thread code. Marshals + logs (doesn't throw) on failure. |
| `OnUi(action, priority)` | Same, at an explicit `DispatcherPriority` (e.g. `Background` to defer). |
| `RunOnUi(action)` / `RunOnUi(func)` | Marshal **and await** the UI work (exceptions propagate to the caller). |
| `SubscribeOnUi<T>(handler)` | Subscribe to a bus event with delivery **auto-marshalled** — the correct-by-construction path. |
| `Subscribe<T>` / `SubscribeAsync<T>` | Subscribe on the bus lane **without** auto-marshalling — see below. |

Subscriptions registered through the base are tracked in `Disposables` and torn down on `Dispose`.

### `SubscribeOnUi` vs `Subscribe` + `OnUi`

- **Light handler** (flips a flag, replaces a collection, updates a progress value) → **`SubscribeOnUi`**.
  The whole handler runs on the UI thread; you can't forget to marshal because you never touch the
  dispatcher yourself.
- **Handler that does off-thread work first** (DB / IO / hydration) then updates the UI → **`Subscribe`**
  and marshal *only the write* with `OnUi`. Do **not** use `SubscribeOnUi` here — it would drag the DB/IO
  onto the UI thread. Example: `TrackListViewModel` fetches the hydrated album off-thread, then
  `OnUi(() => Tracks.AddRange(...))`.

## The layer boundary

- **ViewModels** (anything deriving from `ViewModelBase`) marshal via `OnUi`/`RunOnUi`/`SubscribeOnUi`.
  They **never** call static `Dispatcher.UIThread` — that bypasses the injected seam, so the code can't
  run under `ImmediateDispatcher` in tests and a marshalling race hides from the suite.
- **Views, custom `Control`s, dialog code-behind (`*.axaml.cs`), and app startup** may use static
  `Dispatcher.UIThread` directly. They are inherently on the UI thread, aren't unit-tested, and have no
  injected dispatcher.
- **Design-time constructors** (a VM's parameterless ctor that feeds a design stub) may pass
  `Dispatcher.UIThread` to `base(...)` — design-time never runs under test.

## Testability

`ViewModelBase` takes its `IDispatcher` via `base(...)`, so a test substitutes
`Aurena.Testing.ImmediateDispatcher`, which runs `Post` inline. A dispatcher-marshalled write therefore
completes **synchronously** the moment the ViewModel's async method returns — so tests can assert on
`ObservableCollection`/property state deterministically, with no UI message loop.

A ViewModel that never marshals (a pure data/item VM) needs nothing: it derives from `ViewModelBase`
with a one-line base change and lets the dispatcher default to the ambient `Dispatcher.UIThread`.

> See also `docs/message-bus.md` — the off-UI-thread delivery this note marshals around is a direct
> consequence of the bus's per-subscriber serial dispatch.
