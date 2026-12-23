# Boarding Parties for Sea Power

Marines who board and capture ships in Sea Power.

- **Steam Workshop:** https://steamcommunity.com/sharedfiles/filedetails/?id=3841038570
- **Version:** 1.3.0
- **Requires:** Anchor Chain
- **Manual:** [docs/MANUAL.md](docs/MANUAL.md)

This repository holds the source code of `BoardingParties.dll`. To play, subscribe on the Workshop: you do not need anything from here.

## Building

You need the .NET SDK 8 (see `global.json`), Sea Power with BepInEx 5, and Anchor Chain from the Workshop.

```
dotnet build src/BoardingParties/BoardingParties.csproj -c Release
```

If the game is not in the default Steam folder:

```
dotnet build src/BoardingParties/BoardingParties.csproj -c Release /p:GameDir="D:\SteamLibrary\steamapps\common\Sea Power"
```

The result is in `src/<project>/bin/Release/netstandard2.1/`. The build is deterministic: the same source, the same game and Anchor Chain versions and the same SDK give the same file. No game, BepInEx or Anchor Chain files are included here; they are read from your own installation.

## Bench

`tests/HaulBench` runs the hauling code of the mod outside the game and checks that no ship is pushed or turned:

```
dotnet run --project tests/HaulBench -c Release
```

## License

[MIT](LICENSE). Sea Power is by Triassic Games and published by MicroProse; this is an unofficial mod.
