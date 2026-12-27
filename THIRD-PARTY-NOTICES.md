# Third-party notices

## UI Plus

Task Board began as a feature added to a private copy of [UI Plus](https://github.com/deworadityapanji-ai/UIPlus)
by **deworadityapanji-ai**, version 0.5.0, and was then split into its own mod. These parts come from UI Plus:

| Here | From UI Plus | Changes |
|---|---|---|
| `TaskBoard/Ui.cs` (`Rect`, `Stretch`, `Label`) | `HangarUi` in `UIPlus/Hangar/HangarSearchField.cs` | Class renamed |
| `KeyActions` in `TaskBoard/HelpKey.cs` | `UIPlus/Patches/RewiredActions.cs`, `UIPlus/Helpers/StableActionId.cs` | Four actions, two with default keys, rewritten to fit |
| `TaskBoard/TaskBoard.csproj` | `UIPlus/UIPlus.csproj` | Names, version, fewer references |
| `TaskBoard/GameDir.targets`, `TaskBoard/ReferenceResolution.config`, `NuGet.Config` | Files of the same names | None |
| `Expect` and `Near` in `tests/TaskBoard.Tests/Program.cs` | `tests/UIPlus.Tests/Program.cs` | None |

Everything else was written for this feature and is not in the original UI Plus.

UI Plus is MIT-licensed. It was split out of [ArcadeCam](https://github.com/deworadityapanji-ai/ArcadeCam),
a fork of [ChaseCamPlus by CarloApri](https://github.com/CarloApri/NO-ChaseCamPlus), and carries CarloApri's
original notice, reproduced in full as the licence requires:

> MIT License
>
> Copyright (c) 2026 CarloApri
>
> Permission is hereby granted, free of charge, to any person obtaining a copy
> of this software and associated documentation files (the "Software"), to deal
> in the Software without restriction, including without limitation the rights
> to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
> copies of the Software, and to permit persons to whom the Software is
> furnished to do so, subject to the following conditions:
>
> The above copyright notice and this permission notice shall be included in all
> copies or substantial portions of the Software.
>
> THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
> IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
> FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
> AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
> LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
> OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
> SOFTWARE.

## Nuclear Option

At runtime the TASK screen copies the game's own buttons, panels and icons. No game files or code are included.
