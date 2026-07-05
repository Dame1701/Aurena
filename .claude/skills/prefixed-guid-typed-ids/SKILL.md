---
name: prefixed-guid-typed-ids
description: Apply when adding or reviewing a typed identifier in Aurena (a value struct standing in for an entity/source id — TrackId, AlbumId, SourceId, …), or when a struct wraps a System.Guid to act as an id. Ensures the id uses the [PrefixedGuidId] source generator instead of being hand-rolled. Paired with analyzer AURID001.
user-invocable: false
---

# Prefixed-Guid typed ids

Aurena has **one** way to declare a typed identifier: a `readonly partial struct` annotated with
`[PrefixedGuidId("xx-")]`. A Roslyn source generator (`Aurena.CodeGeneration/PrefixedGuidIdSourceGenerator`)
emits the whole value object from that one line — a private `Guid` backing field, value equality
(`IEquatable`, `==`/`!=`, `GetHashCode`), explicit `Guid` conversions, `Empty`, `Generate()`,
`Parse`/`TryParse` (prefix-aware), a prefixed `ToString` (`tr-<guid>`), and a `System.Text.Json` converter.

Typing ids this way means the compiler rejects passing an `AlbumId` where a `TrackId` is expected, and EF
value-converts each to a `Guid`/TEXT column via the matching `*IdValueConverter` in
`Aurena.Infrastructure/Data/TypedIdValueConverters.cs`.

**Build-enforced by `AURID001` (Error):** a struct named `*Id` that carries its own `Guid` field but lacks
`[PrefixedGuidId]` fails the build. Don't hand-roll — the generator is the paved path.

---

## The paved path — adding a new id

1. Add a prefix constant to `TypedIdPrefixes` in `Aurena.Core/TypedIds/TypedIds.cs` (2–4 chars, `xx-`).
2. Declare the struct next to the others:

```csharp
[PrefixedGuidId(TypedIdPrefixes.Widget)]   // "wg-"
[ExcludeFromCodeCoverage]
public readonly partial struct WidgetId
{
}
```

3. Add a converter in `TypedIdValueConverters.cs` and register it in the owning `DbContext`'s
   `ConfigureConventions` (see `AurenaContext` / `PlaylistContext`):

```csharp
public class WidgetIdValueConverter() : ValueConverter<WidgetId, Guid>(v => (Guid)v, v => (WidgetId)v);
```

That's it — no equality, no parsing, no JSON, no ctor to write.

---

## Constructing a value

- **A fresh id:** `WidgetId.Generate()`.
- **A fixed, known id** (e.g. a plugin's own `SourceId` constant): cast a literal `Guid` through the
  generated explicit operator — the generated `Guid` ctor is private on purpose:

```csharp
public static readonly SourceId Source = (SourceId)new Guid("4acbfecd-1114-4813-afeb-220fc1ab263f");
```

- **From its string form:** `WidgetId.Parse("wg-…")` / `TryParse`.

`SourceId` is the one id that isn't generated per row — each owning plugin declares its identity as a fixed
constant this way — but it is still a `[PrefixedGuidId]` struct like every other id (it was hand-rolled
once; that drift is exactly what `AURID001` now prevents).

---

## The anti-pattern (what AURID001 catches)

```csharp
// ⚠️ Hand-rolled — duplicates the generator, and silently loses the prefix, Parse and JSON converter.
public readonly struct WidgetId : IEquatable<WidgetId>
{
    private readonly Guid _value;
    public WidgetId(Guid value) => _value = value;
    // … equality, operators, conversions copied by hand …
}
```

Beyond the boilerplate, a hand-rolled id with only a private field and **no JSON converter** serialises to
`{}` if it ever reaches `System.Text.Json` — a foot-gun the generated converter removes.

**Fix:** delete the body, add `[PrefixedGuidId("wg-")]`, make it `partial`, and update any
`new WidgetId(guid)` call sites to `(WidgetId)guid`.

---

## Suppressing

There is no expected legitimate exception — if you think you need one, the id probably isn't Guid-backed
(a composite key or an int id is a different shape, and won't trip the rule because it has no `Guid`
field). If you genuinely must, suppress per-site with `#pragma warning disable AURID001` and a comment
naming why, as with the other house analyzers.
