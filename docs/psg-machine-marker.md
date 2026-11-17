# The PSG machine marker

A `.psg` file is a recording of what a tune wrote to an AY-3-8910, frame by frame. It records
**nothing about the machine it was recorded on** — no fields for it, and no replay code to infer one
from the way a `.ay` file has. That matters twice over:

- **Pitch.** The AY divides its input clock, so a tone period means different notes on different
  machines: on a ZX Spectrum (1 773 400 Hz) period 200 is 554 Hz, on an Amstrad CPC (1 000 000 Hz) the
  same period is 312 Hz — 9.9 semitones apart. A dump played at the wrong clock is in the wrong key.
- **The badge.** Aurena shows the source machine beside the format, and has nothing to read it from.

So Aurena reads an optional marker out of the header's reserved bytes. A dumper that knows which
machine it is watching writes it, and then nothing is guessed. This note is the spec for both sides.

## Layout

The PSG header is 16 bytes, of which **0x06-0x0F are reserved**: zero in every file in the wild, and
skipped by every player. The marker lives there.

| Offset | Size | Contents |
| --- | --- | --- |
| 0x00 | 4 | `"PSG"` then 0x1A — the format signature |
| 0x04 | 1 | File version |
| 0x05 | 1 | Player frequency in Hz; 0 means the 50 Hz default |
| 0x06 | 3 | Machine tag, ASCII — `"CPC"` (43 50 43) |
| 0x09 | 1 | Tag version — 1 |
| 0x0A | 4 | AY clock in Hz, little-endian `uint32`; 0 means the machine's standard clock |
| 0x0E | 2 | Reserved, zero |

The Amstrad is the only tag defined, because an Amstrad dumper is the only thing writing one. A tag
Aurena doesn't know, or a **tag version of 0**, is treated as no marker rather than guessed at — the
version byte doubles as the "is there a marker here at all" flag, since an unmarked file's reserved
block is zero. A version *above* 1 is still read for the fields above, which is what a versioned
prefix is for; if a later revision moves them, the reader has to move with it.

Other PSG players ignore the whole block, so a stamped file stays playable everywhere.

## What Aurena does with it

- **Marked** — the declared clock drives playback (or the machine's standard clock when the field is
  0), and the declared machine is the badge.
- **Unmarked** — the **ZX Spectrum**, for both: it is the clock PSG tooling has always assumed, and
  therefore the one an unmarked dump's periods were most likely computed against, so badge and pitch
  agree.

Clock and badge are nonetheless separate fields, deliberately. A dumper that **rescales periods** to
the PSG convention as it writes — so its files play in tune in players that only know the Spectrum
clock — wants the CPC badge with the Spectrum clock, and that is only sayable if the two travel apart.
Such a writer must stamp the clock it scaled *to* (1 773 400) rather than leaving the field 0, because
0 asks for the machine's own clock and would retune the file by 9.9 semitones.

## Two things worth getting right in the writer

**Write the real update rate into 0x05.** If the player being recorded drives the AY faster than the
screen refresh — CPC music under interrupts often runs at 300 Hz — then dumping one frame per 50 Hz
loses the writes in between, and the recording is a coarser tune than the original. Aurena honours
whatever rate 0x05 declares, so record at the rate the player actually writes at and say so.

**R13 writes matter even when the value is unchanged.** Rewriting the envelope-shape register restarts
the envelope, so a writer must emit the register write it saw rather than diffing register state and
dropping the ones that "didn't change".

## Can you tell what clock an existing dump was written for?

Only partly, and it is worth knowing why before trusting an answer.

A player's note table is computed for its own machine's clock, so you can take every tone period the
dump uses (weighted by how long it is held), turn each into a frequency at a candidate clock
(`f = clock / (16 * period)`), and measure how far each lands from the nearest equal-tempered
semitone. The catch is that the two clocks are **9.918 semitones** apart — so changing clock shifts
every deviation by the same 8.2 cents, and leaves the spread identical. Clock and tuning reference are
mathematically the same knob: a wrong clock looks exactly like a correctly-clocked tune tuned to a
different concert A.

What the fit does give is that implied concert pitch, and that is suggestive, because composers tuned
to A = 440. Run against `ShortCircuit.psg`, the committed fixture:

| Clock | Implied concert A | Residual spread (median) |
| --- | --- | --- |
| 1 773 400 Hz (Spectrum) | 440.3 Hz | 1.8 cents |
| 1 000 000 Hz (CPC) | 442.6 Hz | 2.4 cents |

Equally tight either way, as the maths says it must be. So the fixture is *consistent* with a Spectrum
note table at A = 440, and also with a CPC note table tuned 10 cents sharp — the data cannot settle
it. Where a dumper knows the machine, its marker is the authority; this test is only for files that
never said.
