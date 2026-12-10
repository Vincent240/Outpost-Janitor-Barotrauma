# Building without a game install

The plugin projects compile against the game's own assemblies (`-p:GameDir=...`). On a machine with Barotrauma
installed, point `GameDir` at the install folder and you're done.

Without an install (for example in a cloud session), reference assemblies can be built from the game's source,
which FakeFishGames publishes at https://github.com/FakeFishGames/Barotrauma (the Home & Harbor source is in its
`DLC/Home & Harbor` folder). Version 1.6.1 of the mod was built against commit
`7a1781da463d2cb955f56aa212e5ae047459745f` (game 1.15.38.1, Home & Harbor 1.29.3.1).

- `LinuxClientRef.csproj` / `LinuxServerRef.csproj`: copies of the game's `LinuxClient.csproj` / `LinuxServer.csproj`,
  changed to compile the stand-ins in `stubs/` (and `stubs_client/` for the client) instead of a few NuGet packages that
  weren't reachable when the mod was first built. Drop them next to the originals
  (`Barotrauma/BarotraumaClient/`, `Barotrauma/BarotraumaServer/`) and build with `-p:StubsDir=<path to .tools/build-env/stubs>`.
  If NuGet is reachable, building the game's own project files works too.
- Collect `Barotrauma.dll`, `BarotraumaCore.dll`, `DedicatedServer.dll` and the libraries next to them
  (Farseer, Lidgren, MonoGame, XNATypes, ...) into one folder and pass that folder to `.tools/build.sh`.
- `../refdump/` is a small tool that lists an assembly's references (handy when a build complains about a missing one).

The stubs are only for compiling; nothing from them is shipped with the mod.
