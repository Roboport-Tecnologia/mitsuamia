using System.Runtime.InteropServices;
using System.Text;

namespace Mitsuamia;

/// <summary>Strings to and from the C API: NUL-terminated UTF-8.</summary>
internal static unsafe class Utf8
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
