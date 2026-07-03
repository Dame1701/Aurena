---
name: ui-thread-marshalling
description: Apply when writing or reviewing an Aurena ViewModel that handles a bus event, a Task continuation, or a timer callback and mutates UI-bound state (an ObservableCollection or a bound property), or that reaches for static Dispatcher.UIThread inside a ViewModel. Catches UI writes made off the UI thread, which race Avalonia's binding and only fail intermittently.
user-invocable: false
---

# UI-thread marshalling in ViewModels

Aurena's `IMemoryMessageBus` has **no UI-thread affinity** — it delivers events on thread-pool threads.
So a ViewModel's bus handler (and any `Task` continuation or timer callback) runs *off* the UI thread.
Mutating UI-bound state from there — `ObservableCollection.Add/Clear/ReplaceWith`, or setting a bound
property — races Avalonia's binding layer: it throws, or corrupts the collection, under a race that
only surfaces occasionally. The UI thread is a ViewModel's serialization domain (as the bus lane is a
service's); every off-thread UI write must be marshalled onto it. See `docs/ui-threading.md`.

---

## The bug pattern

A ViewModel handler that arrives off the UI thread mutates bound state directly:

```csharp
internal sealed class ThingsViewModel : ViewModelBase
{
    public ObservableCollection<Thing> Things { get; } = [];

    public ThingsViewModel(IMemoryMessageBus bus, IDispatcher dispatcher) : base(dispatcher, bus)
    {
        bus.Subscribe<ThingsChangedEvent>(OnThingsChanged);   // handler runs on a thread-pool thread
    }

    private void OnThingsChanged(ThingsChangedEvent e)
    {
        Things.Clear();                       // ⚠️ off-thread mutation of a bound collection
        Things.AddRange(e.Things);            //    — races the UI, fails intermittently
    }
}
```

Equally wrong: reaching for `Dispatcher.UIThread.Post(...)` inside a ViewModel — it bypasses the
injected dispatcher seam, so the code can't run under `ImmediateDispatcher` in tests and the race hides
from the suite.

---

## The three ways to get it right

`ViewModelBase` provides the vocabulary. Pick by what the handler does:

1. **Light handler** (flag flip, collection replace, progress update) — subscribe with **`SubscribeOnUi`**;
   the delivery is marshalled for you, so the body is correct by construction:
   ```csharp
   SubscribeOnUi<ThingsChangedEvent>(OnThingsChanged);   // in the ctor (base bus helper)
   ...
   private void OnThingsChanged(ThingsChangedEvent e)
   {
       Things.Clear();
       Things.AddRange(e.Things);   // now on the UI thread
   }
   ```

2. **Handler that does off-thread work first** (DB / IO / hydration) then updates the UI — subscribe with
   **`Subscribe`/`SubscribeAsync`** and marshal *only the write* with `OnUi`:
   ```csharp
   private async Task OnThingsChanged(ThingsChangedEvent e)
   {
       var hydrated = await _store.LoadAsync(e.Id);   // off-thread — must NOT be forced onto the UI thread
       OnUi(() => { Things.Clear(); Things.AddRange(hydrated); });
   }
   ```
   Do **not** use `SubscribeOnUi` here — it would drag the DB/IO onto the UI thread.

3. **Need to await the UI work / return a value** — `await RunOnUi(() => ...)`.

---

## Required checks

When reviewing a ViewModel that mutates UI-bound state:

1. **Where does the enclosing method run?** A bus handler, `Task.ContinueWith`, `async` continuation after
   an `await`, or timer callback is **off the UI thread**. A ReactiveUI command handler or a `[CallerMemberName]`
   UI-event path is already on it.

2. **If off-thread, is every UI-bound write marshalled?** Each `ObservableCollection` mutation and bound-property
   set must be inside `OnUi`/`RunOnUi`, or reached via a `SubscribeOnUi` subscription. An un-marshalled write is
   the defect.

3. **Static `Dispatcher.UIThread` inside a ViewModel is wrong.** Replace with `OnUi`/`RunOnUi`. (It is
   allowed in Views, custom `Control`s, dialog `*.axaml.cs`, app startup, and design-time ctors — those
   aren't ViewModels.)

4. **New ViewModel?** It derives from `ViewModelBase`, not `ReactiveObject` directly (the only exceptions are
   pure bindable value/model types that never marshal — e.g. `SortOption`, `MediaPoolItem`).

---

## Why the compiler won't catch it

Nothing stops `Things.Add(x)` off-thread from compiling. `ViewModelBase` makes the right path convenient
and `SubscribeOnUi` makes the common case correct by construction, but a direct off-thread write still
builds. This skill (and the `UiThreadMarshallingAnalyzer`) is the check for that gap — apply it when you
write an off-thread handler that touches UI state, not just in review.
