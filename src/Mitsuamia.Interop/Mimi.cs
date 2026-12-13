using System.Reflection;
using System.Runtime.InteropServices;

// Found beside the app or where the system keeps libraries, never in the
// working directory, where Windows' default search would look.
[assembly: DefaultDllImportSearchPaths(
    DllImportSearchPath.AssemblyDirectory | DllImportSearchPath.SafeDirectories
)]

namespace Mitsuamia.Interop;

/// <summary>
/// mitsuami's C API, as <c>mitsuami/mitsuami.h</c> has it: <c>using static
/// Mitsuamia.Interop.Mimi;</c> and the header's calls and constants read as
/// they do in C. Strings are NUL-terminated UTF-8 (<c>byte*</c>); structs fill
/// their own <c>type</c> when made with <c>new</c>, not with <c>default</c>.
/// </summary>
public static unsafe partial class Mimi
{
    /// <summary>The library's name for <c>DllImport</c>: libmitsuami, whose soname
    /// is the API's major (<c>libmitsuami.so.1</c>).</summary>
    public const string LibraryName = "mitsuami";

    /// <summary>The version these bindings were generated for.</summary>
    public static ulong MIMI_CURRENT_API_VERSION =>
        MIMI_MAKE_VERSION(CurrentMajor, CurrentMinor, CurrentPatch);

    /// <summary>A version from its parts.</summary>
    public static ulong MIMI_MAKE_VERSION(uint major, uint minor, uint patch) =>
        ((ulong)(major & 0xffff) << 48) | ((ulong)(minor & 0xffff) << 32) | patch;

    /// <summary>A version's major.</summary>
    public static ushort MIMI_VERSION_MAJOR(ulong version) => (ushort)(version >> 48);

    /// <summary>A version's minor.</summary>
    public static ushort MIMI_VERSION_MINOR(ulong version) => (ushort)(version >> 32);

    /// <summary>A version's patch.</summary>
    public static uint MIMI_VERSION_PATCH(ulong version) => (uint)version;

    /// <summary>Whether a result succeeded, with something to know or not.</summary>
    public static bool MIMI_SUCCEEDED(MimiResult result) => result >= 0;

    /// <summary>Whether a result failed: the call changed nothing.</summary>
    public static bool MIMI_FAILED(MimiResult result) => result < 0;

    /// <summary>Whether a result is <c>MIMI_SUCCESS</c> itself.</summary>
    public static bool MIMI_UNQUALIFIED_SUCCESS(MimiResult result) => result == 0;

    // The header's inline helpers, which the registry doesn't list.

    /// <summary>A length in points.</summary>
    public static MimiLength mimiLengthPoints(float points) =>
        new() { unit = MimiLengthUnit.MIMI_LENGTH_UNIT_POINTS, value = points };

    /// <summary>One of the platform's spacings.</summary>
    public static MimiLength mimiLengthSpacing(MimiSpacing spacing) =>
        new() { unit = MimiLengthUnit.MIMI_LENGTH_UNIT_SPACING, value = (float)spacing };

    /// <summary>A percentage of the container's length.</summary>
    public static MimiLength mimiLengthPercent(float percent) =>
        new() { unit = MimiLengthUnit.MIMI_LENGTH_UNIT_PERCENT, value = percent };

    /// <summary>A fraction of a grid's free space.</summary>
    public static MimiLength mimiLengthFr(float fraction) =>
        new() { unit = MimiLengthUnit.MIMI_LENGTH_UNIT_FR, value = fraction };

    /// <summary>The same length on every side.</summary>
    public static MimiEdges mimiEdgesAll(MimiLength length) =>
        new()
        {
            top = length,
            end = length,
            bottom = length,
            start = length,
        };

    private static readonly List<Action<MimiInstance>> Loaders = [];
    private static MimiInstance _loaded;

    /// <summary>
    /// Has <see cref="LoadInstanceFunctions"/> run <paramref name="load"/> too: how the
    /// bindings an app generates for an extension Mitsuamia.Interop doesn't have
    /// (mitsuamia-gen) take their functions with the core's. If an instance's functions
    /// are loaded already, it runs now.
    /// </summary>
    public static void RegisterInstanceFunctionLoader(Action<MimiInstance> load)
    {
        ArgumentNullException.ThrowIfNull(load);
        lock (Loaders)
        {
            Loaders.Add(load);
            if (!_loaded.IsNull)
                load(_loaded);
        }
    }

    private static void RunInstanceFunctionLoaders(MimiInstance instance)
    {
        lock (Loaders)
        {
            _loaded = instance;
            foreach (var load in Loaders)
                load(instance);
        }
    }

    static Mimi()
    {
        NativeLibrary.SetDllImportResolver(typeof(Mimi).Assembly, Resolve);
    }

    /// <summary>
    /// Finds libmitsuami: the file <c>MITSUAMI_LIBRARY</c> names, else the
    /// library of this API's major beside the app or installed
    /// (<c>libmitsuami.so.1</c>, <c>libmitsuami.1.dylib</c>, <c>mitsuami.dll</c>),
    /// else <c>libmitsuami.so</c> or <c>libmitsuami.dylib</c>, as a build leaves them.
    /// On Windows that's beside the app or in the system's folders, not on PATH.
    /// A library found by search is taken only if its API's major is this one's: an
    /// unversioned name may be another major's.
    /// </summary>
    private static nint Resolve(string name, Assembly assembly, DllImportSearchPath? path)
    {
        if (name != LibraryName)
            return 0;
        if (Environment.GetEnvironmentVariable("MITSUAMI_LIBRARY") is { Length: > 0 } file)
            return NativeLibrary.Load(file);
        string[] names =
            OperatingSystem.IsWindows() ? ["mitsuami.dll"]
            : OperatingSystem.IsMacOS() ? [$"libmitsuami.{CurrentMajor}.dylib", "libmitsuami.dylib"]
            : [$"libmitsuami.so.{CurrentMajor}", "libmitsuami.so"];
        string? other = null;
        foreach (var candidate in names)
            if (NativeLibrary.TryLoad(candidate, assembly, path, out var handle))
            {
                if (IsCurrentMajor(handle))
                    return handle;
                NativeLibrary.Free(handle);
                other ??= candidate;
            }
        // Returning 0 would let the runtime's own search load it anyway.
        return other is null
            ? 0
            : throw new DllNotFoundException(
                $"{other} isn't libmitsuami {CurrentMajor}.x, which these bindings are for"
            );
    }

    private static bool IsCurrentMajor(nint library) =>
        NativeLibrary.TryGetExport(library, "mimiGetApiVersion", out var version)
        && MIMI_VERSION_MAJOR(((delegate* unmanaged[Cdecl]<ulong>)version)()) == CurrentMajor;
}

/// <summary>A boolean, 32 bits as in C: 0 is false and any other value true.</summary>
[StructLayout(LayoutKind.Sequential)]
public readonly record struct MimiBool32(uint Value)
{
    public static implicit operator bool(MimiBool32 b) => b.Value != 0;

    public static implicit operator MimiBool32(bool b) => new(b ? 1u : 0u);

    public override string ToString() => Value != 0 ? "MIMI_TRUE" : "MIMI_FALSE";
}
