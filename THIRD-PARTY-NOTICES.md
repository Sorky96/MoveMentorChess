# Third-party notices for the Windows x64 package

The application's license is in `LICENSE.txt`. Third-party terms are separate.
The package includes the license texts in `LICENSES/`. The resolved software
versions are listed in `MoveMentorChess.App.deps.json` in the same archive.

## UI, graphics, and text rendering

- **Avalonia**, including the Fluent theme and the Inter font integration:
  [MIT](LICENSES/Avalonia.txt). The license is identical at the resolved source
  revisions for [12.2.0](https://github.com/AvaloniaUI/Avalonia/blob/5d9e6d1b0e87337f74f233bead580db186412357/licence.md),
  [12.1.4](https://github.com/AvaloniaUI/Avalonia/blob/2d79ba55fae1b1e71c69f93a668080c9029e6a31/licence.md),
  and [12.1.6](https://github.com/AvaloniaUI/Avalonia/blob/cf8e564674700348947e93ab19105f27afe859a9/licence.md).
- **Inter** is embedded in `Avalonia.Fonts.Inter`. The shipped fonts are under
  [SIL Open Font License 1.1](LICENSES/Inter-OFL.txt), not the MIT license of
  the integration code. See the [font source and license](https://github.com/rsms/inter/blob/0a5106e0b/LICENSE.txt).
- **ANGLE**, **SkiaSharp/Skia**, and **HarfBuzzSharp/HarfBuzz**: see the license
  and third-party notice files copied from the exact resolved NuGet packages
  into their versioned subdirectories under `LICENSES/`.
- **MicroCom.Runtime**: [MIT](LICENSES/MicroCom.txt); [upstream text](https://github.com/kekekeks/MicroCom/blob/cd2fa3c89525fbe7b46bd13f9ec8c77bd829e815/LICENSE).
- **Tmds.DBus.Protocol**: [MIT](LICENSES/Tmds.DBus.txt); [upstream text](https://github.com/tmds/Tmds.DBus/blob/b4a7fed0b878f74cb54f7cca84d2889af4e596ba/COPYING).

## Optical character recognition

- The [Tesseract .NET wrapper 5.2.0](https://www.nuget.org/packages/Tesseract/5.2.0),
  its [native Tesseract 5.2.0 engine](https://github.com/tesseract-ocr/tesseract/blob/5.2.0/LICENSE),
  and the English language model use the [Apache License 2.0](LICENSES/Apache-2.0.txt).
  The [wrapper license](https://github.com/charlesw/tesseract/blob/2c993543f7fa66576a8890a6c4ab053c4598aaed/LICENSE.txt)
  has the same text.
- The Tesseract wrapper also incorporates **InteropDotNet** by Andrey Akinshin.
  See the [MIT notice](LICENSES/InteropDotNet.txt), its
  [upstream text](https://github.com/AndreyAkinshin/InteropDotNet/blob/06e625b1bb0b7fd56fd58b9bb8d6d633cfd6eaf4/LICENSE.md),
  and the [vendored source](https://github.com/charlesw/tesseract/blob/2c993543f7fa66576a8890a6c4ab053c4598aaed/src/Tesseract/Internal/InteropDotNet/LibraryLoader.cs).
- The package contains `tessdata/eng.traineddata`, an unmodified
  [tessdata_fast English model](https://github.com/tesseract-ocr/tessdata_fast/blob/87416418657359cb625c412a48b6e1d6d41c29bd/eng.traineddata)
  from revision `87416418657359cb625c412a48b6e1d6d41c29bd`. Its
  [license at that revision](https://github.com/tesseract-ocr/tessdata_fast/blob/87416418657359cb625c412a48b6e1d6d41c29bd/LICENSE)
  is the Apache text included here. SHA-256:
  `7d4322bd2a7749724879683fc3912cb542f19906c83bcc1a52132556427170b2`.
- **Leptonica 1.82.0** is included in the Tesseract NuGet package.
  See [its license](LICENSES/Leptonica.txt) and the [upstream text](https://github.com/DanBloomberg/leptonica/blob/1.82.0/leptonica-license.txt).

## .NET and platform-provided software

The self-contained ZIP includes the .NET runtime and Windows Desktop runtime.
See the files copied from the resolved runtime packs under
`LICENSES/Microsoft.*.Runtime.win-x64-*/`. A framework-dependent ZIP does not
redistribute those runtime packs. SQLite is accessed through Windows'
`winsqlite3.dll`; no separate SQLite binary is included. Stockfish and local
LLM executables and models are not bundled.

## Assets awaiting redistribution verification

This notice is not a clearance to publish the ZIP.

| Package path | What is still needed |
| --- | --- |
| `OpeningSeed/opening-seed.db` | Identify the source corpus, its version and redistribution terms, and the generation command, or replace it with a reproducible seed from verified data. Current SHA-256: `0e2fb6b36a04752c9118f6c7d21a97977033c3b520c805507eb00cdbd2d68823`. |
| `Images/*.png` | Confirm the source and redistribution terms for all 12 tracking piece templates, or replace them. They are separate from the glyphs rendered on the app's main board. |
| `TrackingTemplates/ChessComReference_*.png` | Confirm the source and redistribution terms for both reference captures, or replace them. Identical images also exist in the source tree's test fixtures. |

The copyright line in the project's `LICENSE.txt` still needs the actual year
and holder confirmed by the project owner. Do not infer the copyright holder
from a GitHub username.
