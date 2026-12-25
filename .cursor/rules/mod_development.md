---
alwaysApply: true
---

# Background

https://github.com/Alchyr/ModTemplate-StS2/wiki

# Build vs Workshop

- **Build** (`dotnet build`) copies output to **both** the Steam game `mods\<Mod>\` folder (what the game loads for local testing) and the repo `<Mod>\content\` folder (the Workshop upload payload).
- Workshop uploads are done manually by the user with MegaCrit's external ModUploader tool, which uploads `<Mod>\content\` per `workshop.json`. The agent never uploads.

# ilspycmd

This command is in the Cursor allowlist:
`.\scripts\run_ilspycmd.ps1`

To minimize approvals:
1. Set `working_directory` to this repo (`sts2 mods`).
2. Always start the command with `.\scripts\run_ilspycmd.ps1` (never `foreach`, `cd`, or `& "full\path"`).
3. Do not use outer `foreach` loops — use `-Types` on the script instead.
4. Keep the entire command on **one line** (no line breaks).
5. Pass `-Types` and `-Pattern` as **comma-separated strings** — never `@(...)`, never `|`. Cursor's allowlist parser splits on commas, pipes, and newlines, treating fragments as separate commands.

## Single type

```powershell
.\scripts\run_ilspycmd.ps1 -t "MegaCrit.Sts2.Core.Nodes.Screens.Settings.NBgmVolumeSlider" -Pattern "OnValueChanged,VolumeBgm" -Context 0,8
```

## Multiple types (probe candidate namespaces)

```powershell
.\scripts\run_ilspycmd.ps1 -Types "MegaCrit.Sts2.Core.Nodes.NGlobalUi,MegaCrit.Sts2.Core.Nodes.GlobalUi.NGlobalUi,MegaCrit.Sts2.Core.Nodes.TopBar.NTopBar" -Pattern "^(namespace|public class),Potion,TopBar,Refresh" -First 8
```

## Find which type exists (`-FoundOnly`)

```powershell
.\scripts\run_ilspycmd.ps1 -Types "MegaCrit.Sts2.Core.Nodes.Screens.NTopBar,MegaCrit.Sts2.Core.Nodes.CommonUi.NTopBar" -Pattern "PotionContainer" -First 3 -FoundOnly
```

## Pass-through ilspycmd args

Any unrecognized arguments are forwarded to `ilspycmd` directly (no type filtering):

```powershell
.\scripts\run_ilspycmd.ps1 --help
```

Parameters: `-t` / `-Type` (single type), `-Types` (comma-separated type names), `-Pattern` / `-Patterns` (comma-separated regex terms), `-Context` (default `0,8`), `-First`, `-FoundOnly` (print only successful matches).
