#!/bin/sh
# Tests the built mod on real dedicated servers, using the ClaudeMonitor mod's test server (a sibling folder in LocalMods).
# Usage: .tools/servertests/run.sh [--only Name,Name] [--list] [--verbose] ...   (options: see run.mjs). Build the mod first.
# JANITOR_TEST_SAVE: a multiplayer save parked at a player outpost with a dweller assigned to a Janitor's Station. Only copied.
here="$(cd "$(dirname "$0")" && pwd -W 2>/dev/null || pwd)"
save="${JANITOR_TEST_SAVE:-$LOCALAPPDATA/Daedalic Entertainment GmbH/Barotrauma/Multiplayer/TEST HARBOUR - Janitor.save}"
exec node "$here/../../../ClaudeMonitor/.tools/testserver/run.mjs" --mod "$here/../.." --tests "$here" --save "$save" "$@"
