# Boarding Parties for Sea Power

Boarding and capturing ships in Sea Power: grappling hooks for galleys and sailing ships, helicopters and boats for modern ones.

- **Steam Workshop:** https://steamcommunity.com/sharedfiles/filedetails/?id=3841038570
- **Version:** 2.1.0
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

Both run the mod's own files outside the game:

- `tests/HaulBench`: ships hauled together by the hooks; no ship is pushed or turned.
- `tests/TeamBench`: modern boardings - crews, fights, the flight of the helicopter over the deck, the run of the boat and of small craft.

```
dotnet run --project tests/HaulBench -c Release
dotnet run --project tests/TeamBench -c Release
```

## Published builds

The DLL on the Workshop is the one this source gives. Its SHA-256:

| Version | File | SHA-256 |
|---|---|---|
| 2.1.0 | `BoardingParties.dll` | `af6a7b7b6d2d896b035e12901db7d5fa9d7c0f70a89d95f2343d61dc24d917a7` |

## License

[MIT](LICENSE). Sea Power is by Triassic Games and published by MicroProse; this is an unofficial mod.
