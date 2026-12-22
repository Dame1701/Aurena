# Third-Party Licenses

Aurena bundles or vendors the third-party assets listed below. Each retains its
original license; this file reproduces the relevant notices.

| Asset | Use in Aurena | License |
|-------|---------------|---------|
| Inter | Default UI font (`Aurena.App/Assets/Inter.ttf`) | SIL Open Font License 1.1 |
| IBM Plex Mono | Monospace/numeric font (`Aurena.App/Assets/IBMPlexMono-Light.ttf`) | SIL Open Font License 1.1 |
| Phosphor Icons | Icon path data rendered by `AppIcon` | MIT |
| IconPacks.Avalonia | Vendored icon enum + path-data source (`Avalonia/IconPacks.Avalonia-main/`) | MIT |
| Git Credential Manager | OS credential-store interop derived under `Aurena.Infrastructure/Security/` | MIT |
| Material Design Icons | Remaining play/pause + geometry icons | Apache License 2.0 |
| Chromaprint (`fpcalc`) | Bundled binary shelled out to for acoustic fingerprinting | GNU LGPL v2.1 or later |
| ASAP | Atari 8-bit POKEY playback, vendored as generated C# (`Plugins/Feature/RetroFormats.Plugin/Asap/asap.cs`; notice in `COPYING` beside it) | GNU GPL v2 or later |
| NostalgicPlayer | Retro module playback agents (fork `Dame1701/nostalgic-player-aurena`) | MIT |

---

## GNU LGPL v2.1 or later — Chromaprint (`fpcalc`)

Every Aurena distributable ships the official, **unmodified** `fpcalc` executable from
[Chromaprint](https://github.com/acoustid/chromaprint) beside the app, and runs it as a separate
process to fingerprint tracks for AcoustID / MusicBrainz lookup. The binary is fetched from the
upstream GitHub release at publish time (`StageBundledFpcalc` in `Aurena.Linux/Aurena.Linux.csproj`) and
checksum-verified; Aurena links against no part of it.

Chromaprint is licensed under the GNU Lesser General Public License, version 2.1 or later, and the
upstream builds statically link FFmpeg (also LGPL). Rather than reproduce the ~26 KB licence here,
the full text is checked in at `build/fpcalc-LICENSE.txt` and staged next to the binary in every
distributable, together with `build/fpcalc-NOTICE.txt` naming the exact release the binary came from.
Corresponding source is at https://github.com/acoustid/chromaprint.

---

## SIL Open Font License 1.1 — Inter and IBM Plex Mono

The following fonts are licensed under the SIL Open Font License, Version 1.1:

- **Inter** — Copyright (c) 2016–present The Inter Project Authors
  (https://github.com/rsms/inter)
- **IBM Plex Mono** — Copyright (c) 2017 IBM Corp. with Reserved Font Name "Plex"
  (https://github.com/IBM/plex)

This license is also available with a FAQ at: https://openfontlicense.org

```
SIL OPEN FONT LICENSE Version 1.1 - 26 February 2007

PREAMBLE
The goals of the Open Font License (OFL) are to stimulate worldwide
development of collaborative font projects, to support the font creation
efforts of academic and linguistic communities, and to provide a free and
open framework in which fonts may be shared and improved in partnership
with others.

The OFL allows the licensed fonts to be used, studied, modified and
redistributed freely as long as they are not sold by themselves. The
fonts, including any derivative works, can be bundled, embedded,
redistributed and/or sold with any software provided that any reserved
names are not used by derivative works. The fonts and derivatives,
however, cannot be released under any other type of license. The
requirement for fonts to remain under this license does not apply to any
document created using the fonts or their derivatives.

DEFINITIONS
"Font Software" refers to the set of files released by the Copyright
Holder(s) under this license and clearly marked as such. This may include
source files, build scripts and documentation.

"Reserved Font Name" refers to any names specified as such after the
copyright statement(s).

"Original Version" refers to the collection of Font Software components as
distributed by the Copyright Holder(s).

"Modified Version" refers to any derivative made by adding to, deleting,
or substituting -- in part or in whole -- any of the components of the
Original Version, by changing formats or by porting the Font Software to a
new environment.

"Author" refers to any designer, engineer, programmer, technical writer or
other person who contributed to the Font Software.

PERMISSION & CONDITIONS
Permission is hereby granted, free of charge, to any person obtaining a
copy of the Font Software, to use, study, copy, merge, embed, modify,
redistribute, and sell modified and unmodified copies of the Font
Software, subject to the following conditions:

1) Neither the Font Software nor any of its individual components, in
Original or Modified Versions, may be sold by itself.

2) Original or Modified Versions of the Font Software may be bundled,
redistributed and/or sold with any software, provided that each copy
contains the above copyright notice and this license. These can be
included either as stand-alone text files, human-readable headers or in
the appropriate machine-readable metadata fields within text or binary
files as long as those fields can be easily viewed by the user.

3) No Modified Version of the Font Software may use the Reserved Font
Name(s) unless explicit written permission is granted by the corresponding
Copyright Holder. This restriction only applies to the primary font name
as presented to the users.

4) The name(s) of the Copyright Holder(s) or the Author(s) of the Font
Software shall not be used to promote, endorse or advertise any Modified
Version, except to acknowledge the contribution(s) of the Copyright
Holder(s) and the Author(s) or with their explicit written permission.

5) The Font Software, modified or unmodified, in part or in whole, must be
distributed entirely under this license, and must not be distributed under
any other license. The requirement for fonts to remain under this license
does not apply to any document created using the Font Software.

TERMINATION
This license becomes null and void if any of the above conditions are not
met.

DISCLAIMER
THE FONT SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND,
EXPRESS OR IMPLIED, INCLUDING BUT NOT LIMITED TO ANY WARRANTIES OF
MERCHANTABILITY, FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT OF
COPYRIGHT, PATENT, TRADEMARK, OR OTHER RIGHT. IN NO EVENT SHALL THE
COPYRIGHT HOLDER BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER LIABILITY,
INCLUDING ANY GENERAL, SPECIAL, INDIRECT, INCIDENTAL, OR CONSEQUENTIAL
DAMAGES, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF THE USE OR INABILITY TO USE THE FONT SOFTWARE OR FROM OTHER DEALINGS
IN THE FONT SOFTWARE.
```

---

## MIT License — Phosphor Icons

Phosphor Icons — Copyright (c) 2023 Phosphor Icons (https://phosphoricons.com)

```
MIT License

Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all
copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
SOFTWARE.
```

---

## MIT License — IconPacks.Avalonia

IconPacks.Avalonia — Copyright (c) MahApps, Jan Karger
(https://github.com/MahApps/IconPacks.Avalonia)

The Phosphor enum and JSON path data vendored under
`Avalonia/IconPacks.Avalonia-main/` is redistributed under the same MIT terms
reproduced above for Phosphor Icons.

---

## MIT License — Git Credential Manager

Git Credential Manager — Copyright (c) GitHub, Inc. and contributors
(https://github.com/git-ecosystem/git-credential-manager)

Aurena reaches the OS credential stores (Windows Credential Manager, the macOS
Keychain, libsecret) through its own interop, whose native entry points and
struct layouts are derived from GCM's. The derived files carry a pointer back to
their upstream original; they are redistributed under the MIT terms below.

```
MIT License

Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all
copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
SOFTWARE
```

---

## Apache License 2.0 — Material Design Icons

Material Design Icons — Copyright Pictogrammers (https://pictogrammers.com/library/mdi/)

The icon set is licensed under the Apache License, Version 2.0. The
`Material.Icons` / `Material.Icons.Avalonia` packages that render them are
consumed via NuGet (not vendored in this repository); their package metadata
carries the authoritative license.

Full license text: https://www.apache.org/licenses/LICENSE-2.0

```
Licensed under the Apache License, Version 2.0 (the "License");
you may not use this file except in compliance with the License.
You may obtain a copy of the License at

    https://www.apache.org/licenses/LICENSE-2.0

Unless required by applicable law or agreed to in writing, software
distributed under the License is distributed on an "AS IS" BASIS,
WITHOUT WARRANTIES OR CONDITIONS OF ANY KIND, either express or implied.
See the License for the specific language governing permissions and
limitations under the License.
```
