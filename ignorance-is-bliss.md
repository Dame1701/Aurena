# Ignorance is Bliss

In the case of Aurena's architecture, that is exactly what we are aiming for. It sounds a bit dumb when you say it out loud, but that really is the point. The less any one part of the system knows about the rest of it, the simpler everything gets. Knowledge is coupling, and coupling is the wall of constraints you eventually hit — the one that makes a feature that should take an afternoon take a fortnight, because touching it means touching everything it knew about.

So Aurena is built the other way around. No module has a hard reference to any other module. Nothing imports its neighbour. Plugins talk to the rest of the platform through generic interfaces that describe a *behaviour* without naming anyone concrete, and the host wires the concrete implementations together at startup. A plugin asks for "something that can do X" and the dependency-injection container hands it one, without either side ever learning the other's name.

There are two ways things talk in Aurena, and it's worth keeping them straight because they solve different problems.

## Push: the message bus

The first is a shared in-process message bus, `IMemoryMessageBus`. Something happens, you publish a message, and whoever cares is listening. The publisher never holds a list of subscribers; it just throws the fact out into the room.

Messages come in two flavours, and the distinction is enforced at build time, not left to good intentions:

- **Domain events** (`IDomainEvent`) are private. They are published and consumed entirely inside a single plugin, kept `internal`, and live in that plugin's own `Events/` folder. Nobody outside can even see the type, let alone subscribe to it. A plugin's internal chatter stays internal.
- **Integration events** (`IIntegrationEvent`) are the platform's shared vocabulary. They are `public`, they live in one place (`Aurena.Core/Events/Integration/`), and they are the *only* thing one module is allowed to hear from another. If you want to talk across a boundary, you say it in this shared language or you don't say it at all.

Because an integration event might be heard by anyone, it has to be safe to hand around: it carries IDs, value-type DTOs, enums, primitives — never a live, mutable object that a listener could reach back through to poke at your internals. When a track starts playing, the bus publishes a `MediaEngineTrackChangedEvent` carrying an immutable `TrackCollectionSnapshot` — a frozen copy of the collection. A dozen things react to it (the now-playing display, the remote clients, the scrobbler), and not one of them can mutate the thing that's playing, because what they were handed is a photograph, not the object itself.

## Pull: the interface seams

The second way is a plain old interface, resolved from the container. This is for "give me what you have" rather than "here's what just happened."

Take the embedded music server. It needs to answer a remote client asking for the library and the playlists. It has no idea the Album plugin or the Playlists plugin exist — there is no reference, no `using`, nothing. What it has is a couple of generic seams:

```csharp
public interface IPlaylistSource
{
    Task<IReadOnlyList<PlaylistSummary>> GetPlaylistsAsync();
    Task<PlaylistDetail?> GetPlaylistAsync(string playlistId);
    ...
}
```

The server resolves an `IPlaylistSource` and asks it what it's got. Behind that interface, the Playlists plugin has quietly registered its implementation; the Album plugin has registered an `ILibrarySource` the same way. Neither plugin knows it's being consumed by a music server, and the server doesn't know which plugin answered. And the data that comes back over the seam is deliberately neutral — `PlaylistDetail`, `LibrarySong`, `LibraryAlbum` — DTOs that belong to nobody, not the plugins' own database entities. The boundary stays a boundary.

The same trick runs the other direction for live updates. A plugin that wants to push something to connected remote clients resolves an `IRemoteBroadcaster`:

```csharp
public interface IRemoteBroadcaster
{
    Task BroadcastAsync(string eventName, string json);
}
```

It hands over an event name and some JSON and walks away. It has no notion of how many clients are connected, how they're connected, or what the server does with it. It knows there is *a thing that broadcasts*, and that is all the knowledge it is permitted.

## Settings, the same idea wearing a hat

The settings screen is the purest example of the whole philosophy, so it's worth ending there.

Every plugin that has settings contributes an `ISettingsSection`. They all get slotted into one shared settings editor, and the host's involvement in any individual section is almost comically thin. It doesn't know what a section contains. It doesn't know how to draw one — that's handled by an Avalonia `DataTemplate` that maps the section to its view, so the host renders something it has never seen the shape of. The interface the host actually depends on is this, in full:

```csharp
public interface ISettingsSection
{
    void Initialise();
}
```

That's it. "Wake up, we're opening." Nothing about layout, nothing about content.

Saving is the part I like best, because it's where you'd expect the coupling to sneak back in — surely *something* has to know how to save the crossfade settings? But no. The host never asks a section to save itself. When you change the crossfade, that section publishes a `CrossfadeSettingsChangedEvent` onto the bus and forgets about it. Elsewhere, a completely generic persistence service is listening for settings-changed events and writing them to disk as JSON. The thing that changed the setting doesn't know how it's stored. The thing that stores it doesn't know what crossfade *is*. They never meet. They just both happen to speak the same little event, and the file gets written.

## The bill for all this bliss

It would be dishonest to stop there, because ignorance has a price, and it's worth knowing what you've signed up for. Decoupling doesn't *remove* complexity — it relocates it, out of the modules and into the spaces between them, where the compiler can't see it.

Each of these has a mitigation, and the mitigations are the interesting part — because most of them are not a tool you switch on, they're a discipline you have to actually understand. Used carelessly, the same tool hands the problem straight back.

**You lose the compiler as a map.** Not all of it — the structure is still checked. Remove or rename a field on an event and every subscriber that reads it fails to compile, right across the solution, exactly as a direct call would. What you lose is the *navigation*: with a method call, "who does this?" is a single click to the one implementation. With a bus, "who handles this event?" and "who supplies this interface?" are find-usages plus a read through the DI wiring, never a single edge you can follow. The compiler will tell you a subscriber is broken; it won't draw you the graph of who's even involved.

The quiet failure is worse than a missing field: it's a field whose *meaning* drifts while its name and type sit still. A `DurationSeconds` that starts carrying milliseconds; a string that can now be empty where it never used to be. Everyone compiles clean and everyone is now subtly wrong. The mitigation is to drag that meaning back into the type, so that a change of meaning *becomes* a change of shape — which is the half the compiler still checks. Two levers do most of it. **Nullability:** model "this can now be absent" as `string?`, and every consumer is forced to handle the null before it builds. **Domain types over primitives:** a bare `int` of seconds carries no unit, so the milliseconds drift slides through; a `TimeSpan` makes that same drift a type error.

But — and this is the whole point — those safeguards only exist if you wield them *precisely*. A non-nullable field is a promise the compiler enforces on every reader; a `string?` sprinkled everywhere "to be safe" is a promise you've quietly declined to make, and with it goes the exact check that would have caught the empty-string drift. Marking everything nullable isn't caution, it's surrender — you've turned the compiler's strongest guarantee into a shrug. Same with reaching for `int` and `string` for everything: every primitive you don't give a real type to is a unit the compiler can no longer police. The residual gap, once you've done this properly, is small and honest — two values of the same type and nullability that mean different things (a count versus an index), or a field whose frame of reference shifts under a stable type. That's the genuinely uncatchable part, and it's a far smaller surface than "any field, any time."

**Nothing guarantees anyone is listening.** A publish to a bus with no subscribers succeeds and does precisely nothing. A section fires its settings-changed event, the persistence subscription was never registered, and the setting simply never saves — no error, no stack trace, no clue. The mitigation is built into the design: this is *why* Aurena has two mechanisms and not one. A published event is the right tool for "this happened, react if you care," and the wrong tool for "this must happen." When you need a guaranteed outcome you reach for the pull seam — an interface call that won't compile without something to call — not a published event. Choosing push versus pull by whether the outcome is *required* is the safeguard; a startup check that the critical subscriptions are actually wired turns a silent miss into a loud boot failure.

**Control flow scatters.** "What happens when crossfade changes?" can no longer be read top to bottom. You publish and walk away, and causality jumps off to handlers you can't see from where you're standing. A chain where one handler publishes another event, which triggers a third, is genuinely harder to follow than a call stack. The mitigation isn't to restore the stack — you can't — it's to keep the room's vocabulary small and named: the build-checked split between private domain events and shared integration events, past-tense names for things that *happened* versus an explicit marker for things being *asked for*, and a rule that a handler shouldn't quietly fan out into a fresh chain of its own. Legible names won't draw you the graph, but they stop it turning into soup.

**Correctness leaks out of the type system and into convention.** The bus guarantees each subscriber sees its events one at a time, in order — which is exactly what lets a handler safely load, mutate and save without a lock. But nothing *enforces* it. A handler that quietly offloads its work onto a background task defeats that guarantee and reintroduces the race, and the type system can't stop it. This is the weakest spot, and it's worth admitting the mitigation is weaker too: what the compiler can't hold, the documented invariant, code review and the test suite have to — including a build-time check that every event is correctly classified in the first place. There's even a faster, ordering-free publish path that exists only because the clean route was too slow for audio-rate callers. The pattern isn't free, and here it says so out loud.

**Every seam charges a translation tax.** Because anything crossing a boundary has to be safe to hand around, you can't pass the real object — you freeze a copy, and you maintain neutral DTOs that shadow each plugin's own entities. That's allocation, mapping code, and two models that can drift apart if you let them. There's no clever fix for this one; the only mitigation is to not pay it where it isn't owed. A seam earns its tax at a real boundary between plugins and wastes it inside a single feature, which is the same judgement the next paragraph turns on.

So it isn't free, and it isn't always right. At a genuine plugin boundary, all of this is a bargain. Applied to something that was never going to cross a boundary in the first place, it's just ceremony. The skill — the only real skill in this whole approach — is telling the two apart.

That, with eyes open, is the game. Every part of Aurena is kept deliberately, blissfully ignorant of every other part, and they cooperate anyway — through frozen messages thrown into a shared room, and through generic seams that promise a behaviour and name no one. You pay for it in indirection you can't always see. But drawn in the right places, those lines are what keep a feature that should take an afternoon from taking a fortnight. It feels almost too simple. That's how you know it's working.
