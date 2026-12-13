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

# Broadway serves its display over HTTP, without a password: only to this
# machine. A display another run holds makes the daemon quit, so the next
# one is tried.
broadway=
for n in 0 1 2 3 4 5 6 7 8; do
    display=:$((90 + ($$ + n) % 9))
    gtk4-broadwayd --address 127.0.0.1 "$display" >/dev/null 2>&1 &
    broadway=$!
    sleep 1
    kill -0 "$broadway" 2>/dev/null && break
    broadway=
done
[ -n "$broadway" ] || { echo "gtk4-broadwayd didn't start on :90 to :98" >&2; exit 1; }
trap 'kill $broadway 2>/dev/null' EXIT
GDK_BACKEND=broadway BROADWAY_DISPLAY="$display" \
    dotnet tests/Mitsuamia.Tests/bin/Debug/net10.0/Mitsuamia.Tests.dll
