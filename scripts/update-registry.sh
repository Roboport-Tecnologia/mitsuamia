#!/bin/sh
# Copies mitsuami's registry from a libmitsuami build or install into
# registry/, then regenerates the bindings from it.
#
#   scripts/update-registry.sh ../libmitsuami/target/release/share/mitsuami/registry
#   scripts/update-registry.sh "$(pkg-config --variable=registrydir mitsuami)"
set -e
from="${1:?usage: $0 <registry folder>}"
root="$(cd "$(dirname "$0")/.." && pwd)"
[ -f "$from/mimi.xml" ] || { echo "no mimi.xml in $from" >&2; exit 1; }
rm -f "$root"/registry/*.xml
cp "$from"/*.xml "$root/registry/"
dotnet run --project "$root/gen/Mitsuamia.Generator"
