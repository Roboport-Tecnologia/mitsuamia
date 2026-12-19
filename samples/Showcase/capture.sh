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
# open and drive the app from. A display another run holds makes the
# daemon quit, so the next one is tried.
work="$(mktemp -d)"
broadway=
trap 'kill $broadway 2>/dev/null; rm -rf "$work"' EXIT
for n in 0 1 2 3 4 5 6 7 8; do
    display=:$((80 + ($$ + n) % 9))
    gtk4-broadwayd --unixsocket "$work/broadway-$n.http" "$display" >/dev/null 2>&1 &
    broadway=$!
    sleep 1
    kill -0 "$broadway" 2>/dev/null && break
    broadway=
done
[ -n "$broadway" ] || { echo "gtk4-broadwayd didn't start on :80 to :88" >&2; exit 1; }

GDK_BACKEND=broadway BROADWAY_DISPLAY="$display" \
    SHOWCASE_CAPTURE="$folder" SHOWCASE_CAPTURE_ONLY="$2" SHOWCASE_FOLDER="$root" \
    SHOWCASE_CAPTURE_WAIT="${SHOWCASE_CAPTURE_WAIT:-1500}" \
    dotnet "$root/samples/Showcase/bin/Debug/net10.0/Showcase.dll"
