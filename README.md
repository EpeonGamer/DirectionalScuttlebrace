# Directional Scuttlebrace

A small BepInEx mod for **Hollow Knight: Silksong** that lets you choose which way Scuttlebrace sends Hornet.

In the base game, Scuttlebrace always throws you backwards, away from the way you're facing. With this mod, hold a direction while you scuttle and that's the way you go.

[![ko-fi](https://ko-fi.com/img/githubbutton_sm.svg)](https://ko-fi.com/D7W427A51H)

---

## Controls

With **Scuttlebrace** equipped:

| Hold                         | Result                                           |
| ---------------------------- | ------------------------------------------------ |
| **Down + Dash**              | Vanilla scuttle, backwards from where you face   |
| **Down + Left + Dash**       | Scuttle to the **left**                          |
| **Down + Right + Dash**      | Scuttle to the **right**                         |

Hornet turns to face away from the direction you chose, just as she does in a normal scuttle, so the move looks and plays the same as vanilla.

Without Scuttlebrace equipped, nothing changes.

---

## Installation

### With a mod manager (recommended)

Install **Directional Scuttlebrace** from Thunderstore through [Gale](https://github.com/Kesomannen/gale) or r2modman. BepInEx is installed for you as a dependency.

### Manually

1. Install [BepInExPack Silksong](https://thunderstore.io/c/hollow-knight-silksong/p/BepInEx/BepInExPack_Silksong/) into your Silksong folder.
2. Copy `DirectionalScuttlebrace.dll` into `BepInEx\plugins\`.
3. Launch the game. `BepInEx\LogOutput.log` should contain:
   `Directional Scuttlebrace loaded. Hold Left/Right + Down + Sprint to choose the scuttle direction.`

---

## Compatibility

- Built for BepInEx 5 (BepInExPack Silksong 5.4.2304).
- The mod patches `HeroController.HeroDashPressed`. If a game update changes that method, the mod refuses to install its patch, logs an error and leaves the game playing as vanilla. It never applies a half-working patch.
- Mods that also change how Scuttlebrace or the dash input works may conflict.

---

## Building from source

Requires the .NET SDK (any version that can build `netstandard2.1`), plus a Silksong install and a BepInEx 5 install to reference.

```powershell
dotnet build src -c Release
```

By default the project looks for BepInEx in Gale's `Default` Silksong profile and for the game in the standard Steam folder. Point it elsewhere if needed:

```powershell
dotnet build src -c Release -p:BepInExCore="D:\path\to\BepInEx\core" -p:GameManaged="D:\path\to\Hollow Knight Silksong_Data\Managed"
```

To make a Thunderstore upload (uses the 256×256 `icon.png` in the repo root), run:

```powershell
.\package.ps1
```

The zip lands in `dist\`.

---

## How it works

Vanilla `HeroDashPressed` only fires the scuttle when Down is held and neither Left nor Right is. The mod:

1. **Prefix:** if Down, exactly one of Left/Right, and Scuttlebrace are all active, turns Hornet to face away from the chosen direction.
2. **Transpiler:** makes the method's two Left/Right checks read as "not pressed" for that one call, so the vanilla scuttle path runs untouched.
3. **Postfix:** clears the override.

Everything else, including the scuttle itself, is the game's own code.
