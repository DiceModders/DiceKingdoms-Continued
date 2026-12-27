# Third-party notices

Code and fonts of other people in this project. "Licence text" says where the text is; paths start at the project folder.

## Code in the project

| Part | Version | Licence | Licence text |
|---|---|---|---|
| Facepunch.Steamworks (`Assets/Scripts/Fivemid.FiveSteam`) | commit 22dc56e (2026-11-25) | MIT | `Assets/Scripts/Fivemid.FiveSteam/LICENSE-Facepunch.Steamworks.txt`, and below |
| MLAPI (`Assets/Scripts/MLAPI.Runtime`), changed for this project | 12.1.7 | MIT | `Assets/Scripts/MLAPI.Runtime/LICENSE-MLAPI.txt`, and below |
| BigInteger by Chew Keong TAN (`Assets/Scripts/MLAPI.Runtime/MLAPI/Security/BigInteger.cs`) | 1.03 | its own free licence | at the top of the file, and below |
| soft-float-starter-pack by Kimbatt (`Assets/Scripts/Utility.SoftFloat`), names changed | commit eb09e0e | MIT | `Assets/Scripts/Utility.SoftFloat/Utility/SoftFloat/LICENSE-SoftFloat.txt`, and below |
| SoftFloat by CodesInChaos (inside `sfloat.cs`) | not stated | MIT | at the top of `sfloat.cs`, and below |
| libm by Jorge Aparicio (inside `mathsf.*.cs`) | not stated | MIT | below, and `licenses/libm-LICENSE.txt` |
| Graphy by Tayx (`Assets/Scripts/Tayx.Graphy`, two shaders in `Assets/Shader`) | 2.1 | MIT, 2018 Martín Pane | `licenses/Graphy-LICENSE.txt` |
| CommandTerminal by stillwwater (`Assets/Scripts/CommandTerminal`) | not stated | MIT, 2018 Lucas | `licenses/CommandTerminal-LICENSE.txt` |
| Steamworks library by Valve (`steam_api64.dll`), only in the finished game, not in the source repository | file version 9.31.86.4 | not open source: Valve's Steamworks SDK Access Agreement | https://partner.steamgames.com/documentation/sdk_access_agreement |

## Files of Unity in the project

| Part | Licence | Licence text |
|---|---|---|
| TextMesh Pro shaders, settings and sprites (`Assets/TextMesh Pro`), one shader changed | as `com.unity.ugui` below | `LICENSE.md` of that package |
| Emoji sprites of TextMesh Pro, by EmojiOne (`Assets/TextMesh Pro/Sprites`) | EmojiOne's terms | `licenses/EmojiOne-Attribution.txt` |

## Unity packages

The project does not contain these; Unity downloads them from `Packages/manifest.json`. Parts of them are in the built game.
Every package has its licence text in its own folder (`LICENSE.md`).

| Package | Version | Licence | Third-party parts, listed in the package's `Third Party Notices.md` |
|---|---|---|---|
| com.unity.addressables | 5.0.0 | Unity Companion License | - |
| com.unity.burst | 1.8.31 | Unity Companion License (source), Unity Package Distribution License (rest) | LLVM, Mono.Cecil, Smash, xxHash, musl, SLEEF, gRPC for .NET, Google.Protobuf, mimalloc |
| com.unity.collections | 2.7.1 | Unity Companion License | - |
| com.unity.inputsystem | 1.20.1 | Unity Companion License | - |
| com.unity.localization | 1.5.14 | Unity Companion License | SmartFormat (MIT), Google.Apis.Sheets.v4 (Apache 2.0), CsvHelper (MS-PL and Apache 2.0) |
| com.unity.mathematics | 1.3.3 | Unity Companion License | - |
| com.unity.nuget.newtonsoft-json | 3.2.2 | Unity Companion License | Newtonsoft.Json, Json.Net.Unity3D, Newtonsoft.Json-for-Unity, com.newtonsoft.json (all MIT) |
| com.unity.render-pipelines.core | 17.3.0 | Unity Companion License | RadeonRays (MIT), Bullet Physics SDK (zlib), Sobol sampler (MIT) |
| com.unity.render-pipelines.universal | 17.3.0 | Unity Companion License | FXAA3_11.h (its own licence) |
| com.unity.shadergraph | 17.3.0 | Unity Companion License | - |
| com.unity.timeline | 1.8.13 | Unity Companion License | - |
| com.unity.ugui | 2.0.0 | Unity Companion License | - |

Installed with them: com.unity.profiling.core 1.0.3, com.unity.nuget.mono-cecil 1.11.6 (Mono.Cecil, MIT),
com.unity.scriptablebuildpipeline 4.0.4, com.unity.searcher 4.9.5, com.unity.render-pipelines.universal-config 17.0.3,
com.unity.test-framework 1.6.0, com.unity.test-framework.performance 3.7.0 (Perfolizer, MIT), com.unity.ext.nunit 2.0.5
(NUnit, MIT). Each has its `LICENSE.md` in its folder.

## Fonts

Version, licence and copyright are the ones written in the font files.

| Font | Version | Licence | Copyright | Licence text |
|---|---|---|---|---|
| Yusei Magic (`Main-Font.ttf`) | 1.000 | SIL Open Font License 1.1 | 2020 The Yusei Magic Project Authors (https://github.com/tanukifont/YuseiMagic) | `licenses/YuseiMagic-OFL.txt` |
| Go Noto Kurrent, a merged Noto font (`Fallback-Font.ttf`) | 2.012 | SIL Open Font License 1.1 | 2022 The Noto Project Authors (https://github.com/notofonts/latin-greek-cyrillic) | the general OFL text: `licenses/LiberationSans-OFL.txt` |
| Fira Code Medium (`Console-Font.ttf`) | 5.002 | SIL Open Font License 1.1 | 2014-2020 The Fira Code Project Authors (https://github.com/tonsky/FiraCode) | the general OFL text: `licenses/LiberationSans-OFL.txt` |
| Liberation Sans (`LiberationSans.ttf`) | 2.00.1 | SIL Open Font License 1.1 | 2010 Google Corporation, 2012 Red Hat, Inc. | `licenses/LiberationSans-OFL.txt` |
| Roboto Regular and Bold (`Roboto-*.ttf`) | 2.137 | Apache License 2.0 | 2011 Google Inc. | `licenses/Roboto-LICENSE.txt` |

## Licence texts

### Facepunch.Steamworks

```text
Copyright (c) 2016 Facepunch Studios LTD

Permission is hereby granted, free of charge, to any person obtaining a copy of this software and associated documentation files (the "Software"), to deal in the Software without restriction, including without limitation the rights to use, copy, modify, merge, publish, distribute, sublicense, and/or sell copies of the Software, and to permit persons to whom the Software is furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY, FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM, OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE SOFTWARE.
```

### MLAPI

```text
MIT License

Copyright (c) 2018, 2019 Albin Corén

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

### BigInteger (in MLAPI)

```text
BigInteger Class Version 1.03

Copyright (c) 2002 Chew Keong TAN All rights reserved.

Permission is hereby granted, free of charge, to any person obtaining a copy of
this software and associated documentation files (the "Software"), to deal in
the Software without restriction, including without limitation the rights to
use, copy, modify, merge, publish, distribute, and/or sell copies of the
Software, and to permit persons to whom the Software is furnished to do so,
provided that the above copyright notice(s) and this permission notice appear in
all copies of the Software and that both the above copyright notice(s) and this
permission notice appear in supporting documentation.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY, FITNESS
FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT OF THIRD PARTY RIGHTS. IN NO EVENT
SHALL THE COPYRIGHT HOLDER OR HOLDERS INCLUDED IN THIS NOTICE BE LIABLE FOR ANY
CLAIM, OR ANY SPECIAL INDIRECT OR CONSEQUENTIAL DAMAGES, OR ANY DAMAGES
WHATSOEVER RESULTING FROM LOSS OF USE, DATA OR PROFITS, WHETHER IN AN ACTION OF
CONTRACT, NEGLIGENCE OR OTHER TORTIOUS ACTION, ARISING OUT OF OR IN CONNECTION
WITH THE USE OR PERFORMANCE OF THIS SOFTWARE.
```

### soft-float-starter-pack

```text
MIT License

Copyright (c) 2021 Kimbatt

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

### SoftFloat by CodesInChaos (in soft-float-starter-pack)

```text
Copyright (c) 2011 CodesInChaos

Permission is hereby granted, free of charge, to any person obtaining a copy of this software
and associated documentation files (the "Software"), to deal in the Software without restriction,
including without limitation the rights to use, copy, modify, merge, publish, distribute, sublicense,
and/or sell copies of the Software, and to permit persons to whom the Software is furnished to do so,
subject to the following conditions:

The above copyright notice and this permission notice shall be included in all copies
or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR IMPLIED,
INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT.
IN NO EVENT SHALL THE AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER LIABILITY,
WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE SOFTWARE.

The MIT License (MIT) - http://www.opensource.org/licenses/mit-license.php
```

### libm (in soft-float-starter-pack)

```text
Copyright (c) 2018 Jorge Aparicio

Permission is hereby granted, free of charge, to any
person obtaining a copy of this software and associated
documentation files (the "Software"), to deal in the
Software without restriction, including without
limitation the rights to use, copy, modify, merge,
publish, distribute, sublicense, and/or sell copies of
the Software, and to permit persons to whom the Software
is furnished to do so, subject to the following
conditions:

The above copyright notice and this permission notice
shall be included in all copies or substantial portions
of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF
ANY KIND, EXPRESS OR IMPLIED, INCLUDING BUT NOT LIMITED
TO THE WARRANTIES OF MERCHANTABILITY, FITNESS FOR A
PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT
SHALL THE AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY
CLAIM, DAMAGES OR OTHER LIABILITY, WHETHER IN AN ACTION
OF CONTRACT, TORT OR OTHERWISE, ARISING FROM, OUT OF OR
IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER
DEALINGS IN THE SOFTWARE.
```
