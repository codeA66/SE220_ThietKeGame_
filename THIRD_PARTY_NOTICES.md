# Third-Party Notices & Academic Study Compliance — Bellwell

- **Official Game Title:** **Bellwell** (`SE220_ThietKeGame_`)
- **Context:** University of Information Technology (UIT) — **SE220 Game Design** academic course project.
- **Distribution Scope:** **Strictly non-commercial / educational.** Not published commercially, not distributed on Steam, itch.io, GitHub Pages, or public storefronts.
- **Target Platform:** Windows x64 (`StandaloneWindows64`, Direct3D 11) local academic builds only.

---

## 1. SE220 Academic / Non-Commercial Educational Study Notice (Dead Cells Reference Assets)

This repository is a student coursework project built to study 2D roguelite action-platformer architecture, URP 2D normal-mapped lighting, combat kinesthetics, and game-feel engineering inspired by ***Dead Cells*** (© **Motion Twin** / **Evil Empire**).

- **Local Git-Ignored Reference Extracts:** `Assets/_ThirdParty/DeadCells/` is explicitly excluded from version control (`.gitignore:72-73`) and exists strictly for local offline academic reference.
- **Tracked Study-Reference Assets:** Select extracted sprite sequences, enemy animations, prison masonry tiles, weapon/item sprites, VFX sequences, and combat feedback audio clips tracked under `Assets/_Project/Art/` and `Assets/_Project/Audio/ReferenceFeedback/` (detailed with exact provenance in [design/assets/asset-manifest.md](design/assets/asset-manifest.md) and [design/audio/sound-bible.md](design/audio/sound-bible.md)) are retained solely for non-commercial classroom demonstration and grading under SE220.
- **Strict Non-Distribution Covenant:** All Motion Twin intellectual property remains the sole property of its respective rights holders. No builds containing study-reference assets are authorized for commercial release, monetization, public web hosting, or third-party redistribution. Before any future public or commercial release outside SE220, every `Study Reference` entry in [design/assets/asset-manifest.md](design/assets/asset-manifest.md) must be replaced with 100% original or appropriately licensed assets.
- **Intentional Easter Egg Tribute (`WallTapestry_04.png`):** `Assets/_Project/Art/Environment/Prison/Sprites/WallTapestry_04.png` is preserved unmodified inside the hidden `VaultA` sanctuary as an intentional non-commercial academic Easter Egg tribute, documented in [design/art/art-bible.md](design/art/art-bible.md) and [design/assets/asset-manifest.md](design/assets/asset-manifest.md).

---

## 2. Open-Source Typography (SIL Open Font License 1.1)

All runtime UI, HUD, menu, and world-space typography in **Bellwell** uses curated Vietnamese-capable open-source fonts stored in `Assets/_Project/Art/Fonts/` (wired via `HudFontCatalog.asset` and locked in [design/art/style-bible.yaml](design/art/style-bible.yaml)). Embedded OpenType `name` table metadata was verified directly from each `.ttf` binary:

| File Path | Font Family & Version | Copyright & Authors | License |
| :--- | :--- | :--- | :--- |
| `Assets/_Project/Art/Fonts/crimson_pro_bold.ttf` (`107,352 B`) | **Crimson Pro Bold** (`Version 1.003`) | Copyright 2018 The Crimson Pro Project Authors (`https://github.com/Fonthausen/CrimsonPro`) — Designer: Jacques Le Bailly (Baron von Fonthausen) | SIL Open Font License 1.1 |
| `Assets/_Project/Art/Fonts/crimson_pro_regular.ttf` (`106,696 B`) | **Crimson Pro Regular** (`Version 1.003`) | Copyright 2018 The Crimson Pro Project Authors (`https://github.com/Fonthausen/CrimsonPro`) — Designer: Jacques Le Bailly (Baron von Fonthausen) | SIL Open Font License 1.1 |
| `Assets/_Project/Art/Fonts/jetbrains_mono_regular.ttf` (`114,904 B`) | **JetBrains Mono Regular** (`Version 2.211`) | Copyright 2020 The JetBrains Mono Project Authors (`https://github.com/JetBrains/JetBrainsMono`) — Designers: Philipp Nurullin, Konstantin Bulenkov (JetBrains) | SIL Open Font License 1.1 |

### SIL OPEN FONT LICENSE Version 1.1 — 26 February 2007

```text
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
requirement for fonts to remain under this license does not apply
to any document created using the fonts or their derivatives.

DEFINITIONS
"Font Software" refers to the set of files released by the Copyright
Holder(s) under this license and clearly marked as such. This may
include source files, build scripts and documentation.

"Reserved Font Name" refers to any names specified as such after the
copyright statement(s).

"Original Version" refers to the collection of Font Software components as
distributed by the Copyright Holder(s).

"Modified Version" refers to any derivative made by adding to, deleting,
or substituting -- in part or in whole -- any of the components of the
Original Version, by changing formats or by porting the Font Software to a
new environment.

"Author" refers to any designer, engineer, programmer, technical
writer or other person who contributed to the Font Software.

PERMISSION & CONDITIONS
Permission is hereby granted, free of charge, to any person obtaining
a copy of the Font Software, to use, study, copy, merge, embed, modify,
redistribute, and sell modified and unmodified copies of the Font
Software, subject to the following conditions:

1) Neither the Font Software nor any of its individual components,
in Original or Modified Versions, may be sold by itself.

2) Original or Modified Versions of the Font Software may be bundled,
redistributed and/or sold with any software, provided that each copy
contains the above copyright notice and this license. These can be
included either as stand-alone text files, human-readable headers or
in the appropriate machine-readable metadata fields within text or
binary files as long as those fields can be easily viewed by the user.

3) No Modified Version of the Font Software may use the Reserved Font
Name(s) unless explicit written permission is granted by the Copyright
Holder. This restriction only applies to the primary font name as
presented to the users.

4) The name(s) of the Copyright Holder(s) or the Author(s) of the Font
Software shall not be used to promote, endorse or advertise any
Modified Version, except to acknowledge the contribution(s) of the
Copyright Holder(s) or the Author(s) or with their explicit written
permission.

5) The Font Software, modified or unmodified, in part or in whole,
must be distributed entirely under this license, and must not be
distributed under any other license. The requirement for fonts to
remain under this license does not apply to any document created
using the Font Software.

TERMINATION
This license becomes null and void if any of the above conditions are
not met.

DISCLAIMER
THE FONT SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND,
EXPRESS OR IMPLIED, INCLUDING BUT NOT LIMITED TO ANY IMPLIED WARRANTIES
OF MERCHANTABILITY, FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT
OF COPYRIGHT, PATENT, TRADE SECRET, OR OTHER RIGHTS. IN NO EVENT SHALL
THE COPYRIGHT HOLDER BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER LIABILITY,
INCLUDING ANY GENERAL, SPECIAL, INDIRECT, INCIDENTAL, SPECIAL, EXEMPLARY,
OR CONSEQUENTIAL DAMAGES, WHETHER IN AN ACTION OF CONTRACT, TORT OR
OTHERWISE, ARISING FROM, OUT OF OR IN CONNECTION WITH THE USE OR INABILITY
TO USE THE FONT SOFTWARE OR FROM OTHER DEALINGS IN THE FONT SOFTWARE.
```

---

## 3. Original Music Sample Libraries (VaultA Sanctuary)

As recorded in [design/audio/sound-bible.md](design/audio/sound-bible.md) (`Section 6`), the original VaultA sanctuary music stems (`Assets/_Project/Features/NhaGiamGiengChuong/Audio/music_vaulta_sanctuary_intro.ogg` and `music_vaulta_sanctuary_loop.ogg`) were composed for this project using open-licensed sample instruments:

- **Salamander Grand Piano** (Alexander Holm) — Creative Commons Attribution 3.0 Unported (**CC-BY-3.0**).
- **MuseScore General SoundFont** — **MIT / CC0**.

---

## 4. Unity Engine & Package Manager Attributions

Engine version verified from `ProjectSettings/ProjectVersion.txt`: **Unity `6000.6.9f1` (`8c45277fb9c5`)**.

### Direct Dependencies (`Packages/manifest.json`)
All non-module packages below are distributed by Unity Technologies under the Unity Companion License / Unity Terms of Service (alongside standard `com.unity.modules.*` engine modules):

- `com.unity.2d.animation` (`16.0.1`)
- `com.unity.2d.aseprite` (`6.0.0`)
- `com.unity.2d.psdimporter` (`15.0.1`)
- `com.unity.2d.sprite` (`1.0.0`)
- `com.unity.2d.spriteshape` (`16.0.0`)
- `com.unity.2d.tilemap` (`1.0.0`)
- `com.unity.2d.tilemap.extras` (`9.0.1`)
- `com.unity.2d.tooling` (`4.0.1`)
- `com.unity.ai.assistant` (`2.20.0-pre.2`) — Editor-only tooling
- `com.unity.collab-proxy` (`2.14.0`) — Editor-only tooling
- `com.unity.ide.rider` (`3.1.0`) — Editor-only tooling
- `com.unity.ide.visualstudio` (`2.0.26`) — Editor-only tooling
- `com.unity.inputsystem` (`1.20.1`)
- `com.unity.pipeline` (`1.0.0`)
- `com.unity.render-pipelines.universal` (`17.6.0`)
- `com.unity.test-framework` (`1.8.0`) — Editor/Test tooling
- `com.unity.ugui` (`2.6.0`)

### Notable Transitive Open-Source Dependencies (`Packages/packages-lock.json`)
- **Newtonsoft.Json** (`com.unity.nuget.newtonsoft-json` `3.2.2`) — MIT License (© James Newton-King).
- **Mono.Cecil** (`com.unity.nuget.mono-cecil` `1.11.6`) — MIT License (© Jb Evain).
- **NUnit** (`com.unity.ext.nunit` `2.1.0`) — MIT License (Test framework dependency).

---

## 5. Development-Only Workflow Licenses (Not Shipped in Builds)

The following license notices exist under `.claude/` strictly for local developer documentation/workflow tooling and are excluded from Unity runtime builds:

- `.claude/licenses/awesome-gamedev.LICENSE` — Apache License 2.0
- `.claude/licenses/unity-ai-workflow.LICENSE` — MIT License (© 2026 David-GD13)
- `.claude/skills/uw-skill-creator/LICENSE.txt` — Apache License 2.0
