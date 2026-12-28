#!/bin/sh
# mitsuamia's tests: the generated code is fresh, the code is formatted
# (CSharpier), everything builds without a warning (the analyzers included),
# the test app's checks pass, and every showcase page shows without throwing
# and is driven as its user does, on each of Linux's toolkits: GTK on a private
# Broadway display (GTK's in-memory one), Kirigami offscreen, so nothing opens
# on the desktop. Linux's library is libmitsuami's default, which has both.
# On macOS they run on AppKit, whose windows do open on the desktop: keep it
# unlocked, and don't type or click meanwhile.
#
#   MITSUAMI_LIBRARY=/path/to/libmitsuami.so tests/run.sh
#
# Without MITSUAMI_LIBRARY, the installed libmitsuami.so.1 is used. The apps
# target .NET 10: with a later runtime alone, set DOTNET_ROLL_FORWARD=Major.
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

work="$(mktemp -d)"
trap 'rm -rf "$work"' EXIT

# timeout(1), which macOS lacks: perl's alarm ends the app there.
limited() {
    if command -v timeout >/dev/null; then
        timeout 300 "$@"
    else
        perl -e 'alarm 300; exec @ARGV or die "$ARGV[0]: $!"' "$@"
    fi
}

# Runs an app, its stderr kept to show if it fails, but for GTK's and Qt's
# warnings. A GLib critical fails it too, though the app went on: it's a call
# that broke GTK's rules. So does an app that hangs.
quiet() {
    status=0
    limited "$@" 2>"$work/log" || status=$?
    if [ "$status" -eq 0 ] && ! grep -q -e '-CRITICAL' "$work/log"; then
        return 0
    fi
    # timeout's status, and SIGALRM's.
    [ "$status" -ne 124 ] && [ "$status" -ne 142 ] || echo "ended: it ran for over 5 minutes" >&2
    grep -v -e Gtk-WARNING -e Gdk-WARNING -e '^qt\.' "$work/log" >&2 || true
    return 1
}

# Runs a project's app. On macOS its own program, as users start it: AppKit
# gives an app the current controls by its program's SDK, and the dotnet
# command's is older (Mitsuamia.targets).
app() {
    built="$1/bin/Debug/net10.0/$(basename "$1")"
    if [ "$(uname -s)" = Darwin ]; then
        quiet "$built"
    else
        quiet dotnet "$built.dll"
    fi
}

# Everything, on the toolkit $toolkit: what MITSUAMI_BACKEND names on Linux.
on_toolkit() {
    echo "== $toolkit"
    app tests/Mitsuamia.Tests

    # The showcase: every page is built, captured and left. A page that
    # throws ends it, and this fails. The pictures go;
    # samples/Showcase/capture.sh keeps them to look at.
    echo "showcase: every page"
    shots="$work/shots-$toolkit"
    SHOWCASE_CAPTURE="$shots" SHOWCASE_CAPTURE_WAIT=300 SHOWCASE_FOLDER="$root" \
        app samples/Showcase
    pages=$(ls "$shots" | wc -l)
    [ "$pages" -eq 48 ] || { echo "showcase: $pages of 48 pages captured" >&2; return 1; }
    echo "showcase: 48 pages"

    # Quitting with a page shown that undoes what it set outside itself (a
    # menu bar, toolbar items, translations) as it goes: its Destroyed runs
    # as the run ends, and the app must end cleanly.
    for page in Toolbar Menus Shortcuts Languages; do
        SHOWCASE_PAGE="$page" SHOWCASE_EXIT_AFTER=1000 SHOWCASE_FOLDER="$root" \
            app samples/Showcase ||
            { echo "showcase: quitting from $page failed" >&2; return 1; }
    done
    echo "showcase: quits cleanly"

    # The showcase driven as its user drives it: each page's flow
    # (samples/Showcase.Tests), in English, which Languages' flow starts
    # from.
    echo "showcase: every page driven"
    LANG=C.UTF-8 LC_ALL= LANGUAGE= SHOWCASE_FOLDER="$root" \
        app samples/Showcase.Tests

    # The menu bar's shortcuts, on the platform's menus: the scripted ones
    # take no keys.
    echo "showcase: shortcuts on the platform's menus"
    LANG=C.UTF-8 LC_ALL= LANGUAGE= SHOWCASE_MENUS=platform SHOWCASE_FOLDER="$root" \
        app samples/Showcase.Tests
}

if [ "$(uname -s)" = Darwin ]; then
    toolkit=appkit
    on_toolkit
    exit
fi

# Linux's library has two toolkits (libmitsuami's gtk-kde): everything runs
# on each. GTK on Broadway, Kirigami offscreen (Qt's in-memory platform),
# so nothing opens on the desktop.

# Broadway serves its display over HTTP, without a password: on a socket in
# a folder only this user enters, not on a TCP port any local user could
# open and drive the app from. The display's own socket is in the runtime
# folder, where a second daemon on one display takes the first's place and
# both go on: a folder of this run's own keeps other runs' displays, on this
# number too, apart from it.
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

(
    toolkit=gtk
    export MITSUAMI_BACKEND=gtk GDK_BACKEND=broadway BROADWAY_DISPLAY=:5
    export XDG_RUNTIME_DIR="$runtime"
    on_toolkit
)
(
    toolkit=kirigami
    export MITSUAMI_BACKEND=kirigami QT_QPA_PLATFORM=offscreen
    on_toolkit
)
