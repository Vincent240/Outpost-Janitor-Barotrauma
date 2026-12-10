# Outpost Janitor: development files

The repository root is the mod folder (`LocalMods/OutpostJanitor`), the folder the game loads and publishes to the
Steam Workshop. The player documentation and changelog are in the mod's [README](../README.md).

Development-only files live in folders whose names start with a dot, which the game leaves out when it publishes to
the Workshop:

- `.tools/`: this folder. `build.sh` builds the plugin DLLs, the `make_*.py` scripts generated the sprites and preview
  image (Python + Pillow), `build-env/` has notes on building without a game install, `refdump/` lists an assembly's
  references.
- `.claude/CLAUDE.md`: notes for Claude Code.

Build (from the mod folder): `.tools/build.sh "<path to Barotrauma>"`
