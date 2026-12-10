#!/bin/sh
# Builds both plugin assemblies (into bin/) against a folder holding the game's assemblies.
# Usage: .tools/build.sh <game dir>   (from the mod folder, which is the repository root)
#   <game dir> is a Barotrauma install (Barotrauma.dll, DedicatedServer.dll, ...) or a folder of reference
#   assemblies built from the game's source (see .tools/build-env/README.md).
# Set NUGET_SOURCE to restore from a specific package source (e.g. an empty local folder when offline).
set -e
GAME_DIR="${1:?usage: .tools/build.sh <game dir>}"
cd "$(dirname "$0")/.."
for p in Client Server; do
  if [ -n "$NUGET_SOURCE" ]; then
    dotnet restore "Source/$p/OutpostJanitor$p.csproj" --source "$NUGET_SOURCE" -p:GameDir="$GAME_DIR" >/dev/null
  else
    dotnet restore "Source/$p/OutpostJanitor$p.csproj" -p:GameDir="$GAME_DIR" >/dev/null
  fi
  dotnet build "Source/$p/OutpostJanitor$p.csproj" -c Release --no-restore -p:GameDir="$GAME_DIR"
done
