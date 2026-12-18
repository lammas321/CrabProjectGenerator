## What is this for?
It turns your own Crab Game install into a Unity project with the game's scenes, prefabs, meshes, materials, sounds and script definitions, for making asset bundles (maps, items and so on) or exporting map data. The scripts have fields but no code, so the project can't be played or built into the game.

Bundles that use the game's scripts or shaders need [CrabDevKit](https://thunderstore.io/c/crab-game/p/lammas123/CrabDevKit/) 1.5.0 or newer in game.

## Making a project
You need:

- Crab Game, installed through Steam. A modded install works too: only the game's own files are read.
- Unity 2020.3.21f1, installed through Unity Hub (Installs > Install Editor > Archive).
- The [.NET Desktop Runtime](https://dotnet.microsoft.com/download/dotnet), version 9 or newer.

Download `CrabProjectGenerator.exe` from the [latest release](https://github.com/lammas321/CrabProjectGenerator/releases/latest) and run it, pick the Crab Game folder, then pick an empty folder for the project. It takes a minute or two, and downloads [AssetRipper](https://github.com/AssetRipper/AssetRipper) into a `Tools` folder next to it the first time. Then add the project folder in Unity Hub and open it.

In Unity, **Tools > Crab Game > Check project** looks for missing scripts and references in every scene, prefab and asset, and logs what it finds.

To build asset bundles, select the assets or scenes you want in one, give them a bundle name under **AssetBundle** at the bottom of the Inspector, then use **Tools > Crab Game > Build bundles**. They end up in the project's `AssetBundles` folder. A bundle can hold scenes or other assets, not both. Give your own maps scene names the game doesn't have. The game loads a map by the `mapName` of its `Map`, so a mod that sets it to your scene's name makes the game load your scene once its bundle is loaded.

Don't share the generated project: it holds the game's assets. Share this tool, or the asset bundles you make.

## What's different from the game
`Report.txt` in the project lists everything below by name.

- **Scripts** are in `Assets/Scripts/CrabGame`, under their CrabDevKit (Intermediary) names, because the real names are obfuscated. Bundles that use them need CrabDevKit loaded in game, which points them at the real classes.
- **Eight custom shaders** (water, grass, force fields, outlines, the skybox and the projected circle) only exist compiled, and have `Crab Game/` in front of their names. They look right in the editor (the first frame after one loads can be wrong, such as clouds instead of fog in a sky), but Unity can't put them in an asset bundle. CrabDevKit gives materials that use them the game's own shaders when a bundle loads; without it, those materials are invisible in game.
- **Merged meshes are split again.** Unity combined the static meshes of eight maps when the game was built (most of all Dorm and Blueline). The project gives each object its own mesh back. Colliders were never merged.
- **Textures, sounds and sprites import the way the game has them.** Textures keep the game's format and exact colours, sounds aren't compressed harder than Unity's default, and sprites cover their whole texture instead of being cropped to what's visible.
- **Fog is always kept in shaders.** Unity would otherwise leave it out of bundles without a foggy scene, and prefabs from them would ignore the game's fog.
- **Components and assets whose script the game doesn't have** are removed.
- **Text, UI, post processing and ProBuilder** use Unity's own packages instead of ripped copies.

Assets keep the same GUIDs every time a project is generated, so your own scenes and prefabs can move to a newly generated project. Keep everything you make in a folder of its own, such as `Assets/Custom`, so that moving is copying that folder and its `.meta`. Packages you've added are in `Packages/manifest.json`, and need adding again.

## Supporting a new build of the game
The obfuscated names are different in every build, so each build needs a table of them in `Names`. With CrabDevKit's [Intermediary.cs](https://github.com/lammas321/CrabDevKit/blob/main/CrabDevKit/Intermediary/Intermediary.cs) updated for the build, and the `Assembly-CSharp.dll` that BepInEx unhollowed from it:

```
CrabProjectGenerator names <Crab Game folder> <unhollowed Assembly-CSharp.dll> <Intermediary.cs> Names\<build>.txt
```

Then rebuild the tool with `dotnet publish -c Release`. CrabDevKit's `BundleScriptTable.cs`, the game's classes that the stubs stand in for, needs writing again for the build too:

```
CrabProjectGenerator table <Crab Game folder> CrabDevKit\Utilities\BundleScriptTable.cs
```

Run it with any other arguments to see the rest of its usage.

## How it works
1. `GameInstall` copies the game's own files to a temporary folder.
2. `AssetRipper` runs a pinned, hash-checked release without its window, which exports a project and rebuilds the game's assemblies with empty methods.
3. `StubBuilder` and `StubWriter` turn the scripts in `Assembly-CSharp` and `Assembly-CSharp-firstpass` into source files with the fields Unity saves. `DataOnlyAssembly` cuts ACTk and Dissonance down to the same, but keeps them as DLLs, because their obfuscated names can't be written in C#.
4. `PackageAssets` works out which ripped scripts and shaders come from Unity packages, from the packages that ship with the editor.
5. `ProjectConverter` copies the export into the project, points every reference at those scripts and shaders, and gives every asset a GUID made from its path. `MergedMesh` splits the merged meshes, and `ImportSettings` and `CroppedSprite` correct what AssetRipper leaves to Unity's defaults. It stops with an error if a reference leads nowhere.

## Found a problem?
Let me know by opening an issue on [GitHub](https://github.com/lammas321/CrabProjectGenerator/issues), or by reaching out to me (`@lammas123`) in the [CrabGame+ Discord](https://discord.gg/jBGMZqndT3), with what happened and everything it wrote in its window. That can contain your Windows username, so send it to me privately on Discord if you'd rather not post it.

Most of CrabProjectGenerator's code was written with the help of AI (Claude). I decide what it does and how it should work, review the code myself, and test it thoroughly before releasing it.