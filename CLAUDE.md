# Aurena — engineering rules

C#/.NET app: host + plugins sharing one DI container, EF Core per-plugin contexts on one SQLite file, Avalonia UI. These rules apply when writing, reworking, or reviewing code (including cloud reviews).

## Visibility & boundaries

- **`internal` is the default.** Use `public` only when you can name an out-of-assembly consumer — the host, another plugin, a Core-shared event/DI contract, serialization (`[MessagePackObject]`), or XAML/DataTemplate wiring. No such consumer → `internal`.
- An unjustified `public` usually hides a **boundary leak**: plugin internals escaping into shared surface, or a type reaching across a layer. Treat every `public` as guilty until it names its out-of-assembly caller.
- **Never widen visibility for tests.** `InternalsVisibleTo` already exposes internals to the test projects — test through the public surface, don't make a detail `public` to reach it.
- Visibility matches real consumers: trim interface members nothing consumes polymorphically, and delete methods/returns/capabilities no caller uses (code nothing runs is where latent bugs hide).

## Change hygiene

- Prefer changes that make the codebase *smaller*; a change that only adds is suspect.
- When behaviour changes, in the same change delete what it orphans — dead fields, unreachable fallbacks, workarounds for the bug you just fixed.
- One responsibility per method/class; resolve shared/loop-invariant work once at the right scope.

## Conventions

- Repository write methods **stage only**; the caller that owns the scope commits once via `IUnitOfWork<TContext>`.

> Fuller rationale and worked examples live in the `writing-clean-code` skill (local sessions only).
