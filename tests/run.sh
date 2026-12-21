#!/bin/sh
# mitsuamia's tests: the generated code is fresh, the code is formatted
# (CSharpier), everything builds without a warning (the analyzers included),
# the test app's checks pass, and every showcase page shows without throwing,
# on a private Broadway display (GTK's in-memory one), so nothing opens on the
# desktop.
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

# Everything runs on GTK, on Broadway: a library with Kirigami too would start
# on it in a KDE session.
export MITSUAMI_BACKEND=gtk

# Broadway serves its display over HTTP, without a password: on a socket in
# a folder only this user enters, not on a TCP port any local user could
# open and drive the app from. A display another run holds makes the
# daemon quit, so the next one is tried.
work="$(mktemp -d)"
broadway=
trap 'kill $broadway 2>/dev/null; rm -rf "$work"' EXIT
for n in 0 1 2 3 4 5 6 7 8; do
    display=:$((90 + ($$ + n) % 9))
    gtk4-broadwayd --unixsocket "$work/broadway-$n.http" "$display" >/dev/null 2>&1 &
    broadway=$!
    sleep 1
    kill -0 "$broadway" 2>/dev/null && break
    broadway=
done
[ -n "$broadway" ] || { echo "gtk4-broadwayd didn't start on :90 to :98" >&2; exit 1; }
shots="$work/shots"
GDK_BACKEND=broadway BROADWAY_DISPLAY="$display" \
    dotnet tests/Mitsuamia.Tests/bin/Debug/net10.0/Mitsuamia.Tests.dll

# The showcase: every page is built, captured and left, on the same
# display. A page that throws ends it, and this fails. The pictures go;
# samples/Showcase/capture.sh keeps them to look at.
echo "showcase: every page"
GDK_BACKEND=broadway BROADWAY_DISPLAY="$display" \
    SHOWCASE_CAPTURE="$shots" SHOWCASE_CAPTURE_WAIT=300 SHOWCASE_FOLDER="$root" \
    dotnet samples/Showcase/bin/Debug/net10.0/Showcase.dll 2>"$work/log" ||
    { grep -v -e Gtk-WARNING -e Gdk-WARNING "$work/log" >&2; exit 1; }
pages=$(ls "$shots" | wc -l)
[ "$pages" -eq 48 ] || { echo "showcase: $pages of 48 pages captured" >&2; exit 1; }
echo "showcase: 48 pages"

# Quitting with a page shown that undoes what it set outside itself (a menu
# bar, toolbar items, translations) as it goes: its Destroyed runs as the
# run ends, and the app must end cleanly.
for page in Toolbar Menus Shortcuts Languages; do
    GDK_BACKEND=broadway BROADWAY_DISPLAY="$display" \
        SHOWCASE_PAGE="$page" SHOWCASE_EXIT_AFTER=1000 SHOWCASE_FOLDER="$root" \
        dotnet samples/Showcase/bin/Debug/net10.0/Showcase.dll 2>"$work/log" ||
        { echo "showcase: quitting from $page failed" >&2;
          grep -v -e Gtk-WARNING -e Gdk-WARNING "$work/log" >&2; exit 1; }
done
echo "showcase: quits cleanly"

# The showcase driven as its user drives it: each page's flow
# (samples/Showcase.Tests), in English, which Languages' flow starts from.
echo "showcase: every page driven"
LANG=C.UTF-8 LC_ALL= LANGUAGE= \
    GDK_BACKEND=broadway BROADWAY_DISPLAY="$display" SHOWCASE_FOLDER="$root" \
    dotnet samples/Showcase.Tests/bin/Debug/net10.0/Showcase.Tests.dll 2>"$work/log" ||
    { grep -v -e Gtk-WARNING -e Gdk-WARNING "$work/log" >&2; exit 1; }
# The menu bar's shortcuts, on the platform's menus: the scripted ones take no
# keys.
echo "showcase: shortcuts on the platform's menus"
LANG=C.UTF-8 LC_ALL= LANGUAGE= SHOWCASE_MENUS=platform \
    GDK_BACKEND=broadway BROADWAY_DISPLAY="$display" SHOWCASE_FOLDER="$root" \
    dotnet samples/Showcase.Tests/bin/Debug/net10.0/Showcase.Tests.dll 2>"$work/log" ||
    { grep -v -e Gtk-WARNING -e Gdk-WARNING "$work/log" >&2; exit 1; }
