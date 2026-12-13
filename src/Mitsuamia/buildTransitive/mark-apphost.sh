#!/bin/sh
# Marks a .NET app host as linked against the installed macOS SDK, and
# signs it again ad hoc: see Mitsuamia.targets.
set -e
host="$1"
minimum="$2"
[ -f "$host" ] || exit 0
# A host for another platform (dotnet publish -r linux-x64 on a Mac) isn't
# a Mach-O file, and has nothing to mark.
build=$(vtool -show-build "$host" 2>/dev/null) || exit 0
sdk=$(xcrun --show-sdk-version)
if printf '%s\n' "$build" | grep -q "sdk $sdk\$"; then
  exit 0
fi
# Signed before it takes the host's place: a host marked but not signed
# wouldn't run, and the check above would leave it so.
vtool -set-build-version macos "$minimum" "$sdk" -replace -output "$host.marked" "$host" 2>/dev/null
codesign --sign - --force "$host.marked" 2>/dev/null
mv "$host.marked" "$host"
