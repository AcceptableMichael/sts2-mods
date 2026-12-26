# STS2 mods

Template and docs: https://github.com/Alchyr/ModTemplate-StS2/wiki

## Build and upload

- `dotnet build` copies the output to the game's `mods\<Mod>\` folder. Some projects (e.g. QuickPlayAgainButton) also copy it to `<Mod>\content\`, the Workshop upload payload. Check the `.csproj`.
- The local copy's manifest is stamped `0.0.0` on purpose, so an enabled Workshop copy wins. To test a local build, disable the Workshop copy in the game's mod menu.
- The user uploads to the Workshop manually with MegaCrit's ModUploader. Never upload.

## Reading game code

`ilspycmd` is useful for decompiling the game. Run it directly (it lives in `%USERPROFILE%\.dotnet\tools` if not on PATH):

```powershell
ilspycmd "C:\Program Files (x86)\Steam\steamapps\common\Slay the Spire 2\data_sts2_windows_x86_64\sts2.dll" -t MegaCrit.Sts2.Core.Nodes.Screens.Settings.NBgmVolumeSlider
```
