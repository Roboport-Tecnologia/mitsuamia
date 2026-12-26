#!/bin/sh
# Builds the showcase and shows every page in turn on a private Broadway
# display (GTK's in-memory one, so nothing opens on the desktop), writing
# each to <folder>/NN.png, NN its place in the sidebar. Fails if a page
# throws: the app ends, and the showcase exits non-zero.
#
#   MITSUAMI_LIBRARY=/path/to/libmitsuami.so samples/Showcase/capture.sh <folder> [title]
#
# With a title, only that page. The File icon page shows the checkout, not
# the home folder, so captures don't list the user's files. SHOWCASE_CAPTURE_WAIT is the wait for a
# page to settle before it's captured, in milliseconds (200; on Broadway,
# whose frames are slow, 1500 shows tables' final widths).
set -e
folder="${1:?usage: $0 <folder> [title]}"
root="$(cd "$(dirname "$0")/../.." && pwd)"
dotnet build "$root/samples/Showcase" -warnaserror -nologo -v quiet >/dev/null
mkdir -p "$folder"

# Broadway serves its display over HTTP, without a password: on a socket in
# a folder only this user enters, not on a TCP port any local user could
# open and drive the app from. The display's own socket is in the runtime
# folder, where a second daemon on one display takes the first's place and
# both go on: a folder of this run's own keeps other runs' displays, on this
# number too, apart from it.
work="$(mktemp -d)"
runtime="$work/runtime"
mkdir -m 700 "$runtime"
XDG_RUNTIME_DIR="$runtime" gtk4-broadwayd --unixsocket "$work/http" :5 >/dev/null 2>&1 &
broadway=$!
trap 'kill $broadway 2>/dev/null || true; rm -rf "$work"' EXIT
# Display :5's socket is broadway6.socket.
for _ in 1 2 3 4 5 6 7 8 9 10; do
    [ -S "$runtime/broadway6.socket" ] && break
    sleep 0.5
done
[ -S "$runtime/broadway6.socket" ] || { echo "gtk4-broadwayd didn't start" >&2; exit 1; }

XDG_RUNTIME_DIR="$runtime" GDK_BACKEND=broadway BROADWAY_DISPLAY=:5 \
    SHOWCASE_CAPTURE="$folder" SHOWCASE_CAPTURE_ONLY="$2" SHOWCASE_FOLDER="$root" \
    SHOWCASE_CAPTURE_WAIT="${SHOWCASE_CAPTURE_WAIT:-1500}" \
    dotnet "$root/samples/Showcase/bin/Debug/net10.0/Showcase.dll"
