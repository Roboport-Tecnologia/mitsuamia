using System.Runtime.InteropServices;
using System.Text;

namespace Mitsuamia;

/// <summary>Strings to and from the C API: NUL-terminated UTF-8.</summary>
public static unsafe class Utf8
{
    /// <summary>A string's bytes with its NUL, to pin with <c>fixed</c>; null stays
    /// null, which the C API reads as empty.</summary>
    public static byte[]? Bytes(string? s)
    {
        if (s is null)
            return null;
        var bytes = new byte[Encoding.UTF8.GetByteCount(s) + 1];
        Encoding.UTF8.GetBytes(s, bytes);
        return bytes;
    }

    public static string Read(byte* s) => s is null ? "" : Marshal.PtrToStringUTF8((nint)s) ?? "";

    // Paths are the platform's own bytes, not UTF-8 (mitsuami-ffi's
    // docs/paths-and-fatal-errors.md). On Windows that's WTF-8, which keeps a
    // name's lone surrogates. On Unix it's the name as it is, which a string
    // holds as UTF-8: .NET's own file APIs read names the same way, so a name
    // that isn't UTF-8 is as out of reach here as it is to File.Open.

    /// <summary>A path's bytes with its NUL, as <see cref="Bytes"/> is for a string.</summary>
    public static byte[]? PathBytes(string? path)
    {
        if (path is null)
            return null;
        // C would read the path only up to a NUL: a different path from the one
        // the app checked. .NET's own file APIs refuse it too.
        if (path.Contains('\0', StringComparison.Ordinal))
            throw new ArgumentException("A path can't hold a NUL.", nameof(path));
        if (!OperatingSystem.IsWindows())
            return Bytes(path);
        var bytes = new List<byte>(path.Length + 1);
        for (var i = 0; i < path.Length; i++)
        {
            int c = path[i];
            if (
                char.IsHighSurrogate(path[i])
                && i + 1 < path.Length
                && char.IsLowSurrogate(path[i + 1])
            )
                c = char.ConvertToUtf32(path[i], path[++i]);
            // A lone surrogate is encoded as any other code point: WTF-8.
            if (c < 0x80)
                bytes.Add((byte)c);
            else if (c < 0x800)
                bytes.AddRange([(byte)(0xC0 | (c >> 6)), (byte)(0x80 | (c & 0x3F))]);
            else if (c < 0x10000)
                bytes.AddRange([
                    (byte)(0xE0 | (c >> 12)),
                    (byte)(0x80 | ((c >> 6) & 0x3F)),
                    (byte)(0x80 | (c & 0x3F)),
                ]);
            else
                bytes.AddRange([
                    (byte)(0xF0 | (c >> 18)),
                    (byte)(0x80 | ((c >> 12) & 0x3F)),
                    (byte)(0x80 | ((c >> 6) & 0x3F)),
                    (byte)(0x80 | (c & 0x3F)),
                ]);
        }
        bytes.Add(0);
        return [.. bytes];
    }

    /// <summary>A path the platform gave, as a string.</summary>
    public static string ReadPath(byte* p)
    {
        if (p is null)
            return "";
        if (!OperatingSystem.IsWindows())
            return Read(p);
        var length = 0;
        while (p[length] != 0)
            length++;
        var text = new System.Text.StringBuilder(length);
        for (var i = 0; i < length; )
        {
            int b = p[i];
            int c,
                n;
            if (b < 0x80)
                (c, n) = (b, 1);
            else if (b < 0xE0)
                (c, n) = (b & 0x1F, 2);
            else if (b < 0xF0)
                (c, n) = (b & 0x0F, 3);
            else
                (c, n) = (b & 0x07, 4);
            for (var k = 1; k < n && i + k < length; k++)
                c = (c << 6) | (p[i + k] & 0x3F);
            i += n;
            // A surrogate, lone or not, goes back as the UTF-16 unit it was.
            if (c >= 0x10000)
                text.Append(char.ConvertFromUtf32(c));
            else
                text.Append((char)c);
        }
        return text.ToString();
    }

    public static string[] ReadPaths(byte** p, uint count)
    {
        var result = new string[count];
        for (var i = 0; i < count; i++)
            result[i] = ReadPath(p[i]);
        return result;
    }

    public static string[] Read(byte** s, uint count)
    {
        var result = new string[count];
        for (var i = 0; i < count; i++)
            result[i] = Read(s[i]);
        return result;
    }
}

/// <summary>Strings as a C array of UTF-8 strings, for as long as a call takes.</summary>
internal unsafe struct Utf8Array : IDisposable
{
    public byte** Pointer { get; private set; }
    public int Count { get; }

    public Utf8Array(IReadOnlyCollection<string?> strings)
    {
        Count = strings.Count;
        Pointer = (byte**)NativeMemory.AllocZeroed((nuint)Math.Max(Count, 1), (nuint)sizeof(byte*));
        var i = 0;
        foreach (var s in strings)
            Pointer[i++] = Alloc(s);
    }

    /// <summary>A string copied into native memory, which <see cref="Free"/> releases.</summary>
    public static byte* Alloc(string? s)
    {
        if (s is null)
            return null;
        var length = Encoding.UTF8.GetByteCount(s);
        var p = (byte*)NativeMemory.Alloc((nuint)length + 1);
        Encoding.UTF8.GetBytes(s, new Span<byte>(p, length));
        p[length] = 0;
        return p;
    }

    public static void Free(byte* p) => NativeMemory.Free(p);

    public void Dispose()
    {
        if (Pointer is null)
            return;
        for (var i = 0; i < Count; i++)
            NativeMemory.Free(Pointer[i]);
        NativeMemory.Free(Pointer);
        Pointer = null;
    }
}

/// <summary>Native memory a call's structs point into, freed together after it.</summary>
internal sealed unsafe class Arena : IDisposable
{
    private readonly List<nint> _blocks = [];

    public byte* String(string? s)
    {
        var p = Utf8Array.Alloc(s);
        if (p is not null)
            _blocks.Add((nint)p);
        return p;
    }

    /// <summary>A path in native memory, in the platform's encoding.</summary>
    public byte* Path(string? path)
    {
        if (Utf8.PathBytes(path) is not { } bytes)
            return null;
        var p = Array<byte>(bytes.Length);
        bytes.CopyTo(new Span<byte>(p, bytes.Length));
        return p;
    }

    public byte** Paths(IReadOnlyCollection<string> paths)
    {
        var array = Array<nint>(paths.Count);
        var i = 0;
        foreach (var path in paths)
            array[i++] = (nint)Path(path);
        return (byte**)array;
    }

    public byte** Strings(IReadOnlyCollection<string> strings)
    {
        var array = Array<nint>(strings.Count);
        var i = 0;
        foreach (var s in strings)
            array[i++] = (nint)String(s);
        return (byte**)array;
    }

    public T* Array<T>(int count)
        where T : unmanaged
    {
        var p = (T*)NativeMemory.AllocZeroed((nuint)Math.Max(count, 1), (nuint)sizeof(T));
        _blocks.Add((nint)p);
        return p;
    }

    public void Dispose()
    {
        foreach (var p in _blocks)
            NativeMemory.Free((void*)p);
        _blocks.Clear();
    }
}
