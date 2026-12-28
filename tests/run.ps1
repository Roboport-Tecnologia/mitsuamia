# mitsuamia's tests on Windows, as tests/run.sh is on Linux and macOS: the
# generated code is fresh, the code is formatted (CSharpier), everything builds
# without a warning, the test app's checks pass, and every showcase page shows
# without throwing and is driven as its user does. It stops at the first failure.
#
#   $env:MITSUAMI_LIBRARY = 'C:\path\to\mitsuami.dll'; tests\run.ps1
#
# On WinUI, or on Win32 with MITSUAMI_BACKEND=win32 and a library that has it.
# Windows has no private display: the apps' windows open on the desktop, for
# about a minute. Leave the mouse and the keyboard alone meanwhile. The flows
# read English, so Windows' display language must be English.
$ErrorActionPreference = 'Stop'
if (-not $env:MITSUAMI_LIBRARY) { throw 'MITSUAMI_LIBRARY must name the mitsuami.dll to test' }
$root = Split-Path $PSScriptRoot
$work = Join-Path ([IO.Path]::GetTempPath()) "mitsuamia-tests-$PID"
$output = 'bin\Debug\net10.0'
$tests = "tests\Mitsuamia.Tests\$output\Mitsuamia.Tests.dll"
$showcase = "samples\Showcase\$output\Showcase.dll"
$flows = "samples\Showcase.Tests\$output\Showcase.Tests.dll"

# Runs a dotnet command, and stops here if it fails.
function Invoke-Dotnet {
    & dotnet @args
    if ($LASTEXITCODE -ne 0) { throw "dotnet $args failed ($LASTEXITCODE)" }
}

# Runs an app with some variables set, and stops here if it fails or hangs. Its
# error output is shown only then.
function Invoke-App([string] $dll, [hashtable] $variables = @{}) {
    $log = Join-Path $work 'log'
    $before = @{}
    foreach ($name in $variables.Keys) {
        $before[$name] = [Environment]::GetEnvironmentVariable($name)
        [Environment]::SetEnvironmentVariable($name, $variables[$name])
    }
    try {
        $app = Start-Process dotnet "`"$dll`"" -NoNewWindow -PassThru -RedirectStandardError $log
        # Windows PowerShell only knows the exit code of a process whose handle was read.
        $null = $app.Handle
        $ended = $app.WaitForExit(300000)
        if (-not $ended) {
            $app.Kill()
            $app.WaitForExit()
        }
        if (-not $ended -or $app.ExitCode -ne 0) {
            Get-Content $log | Out-Host
            if (-not $ended) { throw "${dll}: ended, it ran for over 5 minutes" }
            throw "${dll} failed ($($app.ExitCode))"
        }
    } finally {
        foreach ($name in $before.Keys) {
            [Environment]::SetEnvironmentVariable($name, $before[$name])
        }
    }
}

Push-Location $root
New-Item -ItemType Directory $work | Out-Null
try {
    Invoke-Dotnet run --project gen/Mitsuamia.Generator -- --check
    # The tests' own bindings for extras, as an app makes them (mitsuamia-gen).
    Invoke-Dotnet run --project gen/Mitsuamia.Generator -- registry/mimi_rop_extras.xml `
        --namespace Mitsuamia.Tests.AdHoc --out tests/Mitsuamia.Tests/Generated --check
    Invoke-Dotnet tool restore | Out-Null
    Invoke-Dotnet csharpier check .
    Invoke-Dotnet build Mitsuamia.slnx -warnaserror -nologo -v quiet

    Invoke-App $tests

    # The showcase: every page is built, captured and left.
    'showcase: every page'
    $shots = Join-Path $work 'shots'
    Invoke-App $showcase @{
        SHOWCASE_CAPTURE = $shots; SHOWCASE_CAPTURE_WAIT = '300'; SHOWCASE_FOLDER = $root
    }
    $pages = @(Get-ChildItem $shots).Count
    if ($pages -ne 48) { throw "showcase: $pages of 48 pages captured" }
    'showcase: 48 pages'

    # Quitting with a page shown that undoes what it set outside itself.
    foreach ($page in 'Toolbar', 'Menus', 'Shortcuts', 'Languages') {
        Invoke-App $showcase @{
            SHOWCASE_PAGE = $page; SHOWCASE_EXIT_AFTER = '1000'; SHOWCASE_FOLDER = $root
        }
    }
    'showcase: quits cleanly'

    'showcase: every page driven'
    Invoke-App $flows @{ SHOWCASE_FOLDER = $root }
    # The menu bar's shortcuts: the scripted menus take no keys.
    "showcase: shortcuts on the platform's menus"
    Invoke-App $flows @{ SHOWCASE_MENUS = 'platform'; SHOWCASE_FOLDER = $root }
} finally {
    Pop-Location
    Remove-Item -Recurse -Force $work
}
