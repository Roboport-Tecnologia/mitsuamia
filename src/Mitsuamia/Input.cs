using Mitsuamia.Interop;

namespace Mitsuamia;

// Keys and dropped files, for the kinds that take them: the generated
// members (Keys, KeyPressed, AcceptFiles…) call these.
public abstract unsafe partial class Node
{
    private protected IReadOnlyList<Shortcut> KeysCore
    {
        get => _keys;
        set
        {
            var keys = value.Select(k => k.ToNative()).ToArray();
            fixed (MimiShortcut* k = keys)
                Check(Mimi.mimiSetKeys(Handle, (uint)keys.Length, k));
            _keys = value;
        }
    }
    private IReadOnlyList<Shortcut> _keys = [];

    // Handlers of the events the generated members of the kinds that take them add to.
    private protected Action<Shortcut>? _keyPressed;
    private protected Action<IReadOnlyList<string>>? _filesDropped;
    private protected Action<bool>? _fileDropHoverChanged;

    private protected void AcceptFilesCore(FileDropFlags flags, IReadOnlyList<string> extensions)
    {
        using var arena = new Arena();
        var info = new MimiFileDropInfo
        {
            flags = (MimiFileDropFlags)flags,
            extensions = arena.Strings(extensions, out var extensionCount),
            extensionCount = extensionCount,
        };
        Check(Mimi.mimiSetFileDrop(Handle, &info));
    }

    private protected void RefuseFilesCore() => Check(Mimi.mimiSetFileDrop(Handle, null));
}
