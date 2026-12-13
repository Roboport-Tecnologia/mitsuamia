#!/bin/sh
# mitsuamia's tests: the generated code is fresh, the code is formatted
# (CSharpier), everything builds without a warning (the analyzers included),
# and the test app's checks pass on a private Broadway display (GTK's in-memory one),
# so nothing opens on the desktop.
#
#   MITSUAMI_LIBRARY=/path/to/libmitsuami.so tests/run.sh
#
# Without MITSUAMI_LIBRARY, the installed libmitsuami.so.1 is used.
set -e
root="$(cd "$(dirname "$0")/.." && pwd)"
cd "$root"

dotnet run --project gen/Mitsuamia.Generator -- --check
# The tests' own bindings for extras, as an app makes them (mitsuamia-gen).
dotnet run --project gen/Mitsuamia.Generator -- registry/mimi_rop_extras.xml \
    --namespace Mitsuamia.Tests.AdHoc --out tests/Mitsuamia.Tests/Generated --check
dotnet tool restore >/dev/null
dotnet csharpier check .
dotnet build Mitsuamia.slnx -warnaserror -nologo -v quiet

display=:$((90 + $$ % 9))
gtk4-broadwayd "$display" >/dev/null 2>&1 &
broadway=$!
trap 'kill $broadway 2>/dev/null' EXIT
sleep 1
GDK_BACKEND=broadway BROADWAY_DISPLAY="$display" \
    dotnet tests/Mitsuamia.Tests/bin/Debug/net10.0/Mitsuamia.Tests.dll
