using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace Mitsuamia;

/// <summary>A property of a kind of node, to bind: <c>TextInput.TextProperty</c>.
/// A property every node has binds on any (<c>Node.ToolTipProperty</c>).</summary>
public interface IProperty<in TNode, T>
    where TNode : Node
{
    string Name { get; }
    T GetValue(TNode node);
    void SetValue(TNode node, T value);
}

/// <summary>A property of a kind of node, generated with it.</summary>
public sealed class NodeProperty<TNode, T>(string name, Func<TNode, T> get, Action<TNode, T> set)
    : IProperty<TNode, T>
    where TNode : Node
{
    public string Name { get; } = name;

    public T GetValue(TNode node) => get(node);

    public void SetValue(TNode node, T value) => set(node, value);

    public override string ToString() => $"{typeof(TNode).Name}.{Name}";
}

/// <summary>
/// Binds nodes to view models that raise <see cref="INotifyPropertyChanged"/>, as
/// CommunityToolkit.Mvvm's do. The view model's property is named by the getter
/// itself (<c>() =&gt; vm.Title</c>), read from the call's source, so a binding needs no
/// strings and no reflection. Changes raised on other threads are brought to the
/// app's. A binding ends when its node is destroyed, or when it's disposed.
/// </summary>
public static class Binding
{
    /// <summary>Keeps a node's property at a view model's value: one way.</summary>
    public static IDisposable Bind<TNode, T>(
        this TNode node,
        IProperty<TNode, T> property,
        INotifyPropertyChanged source,
        Func<T> get,
        [CallerArgumentExpression(nameof(get))] string? path = null
    )
        where TNode : Node =>
        new Link<TNode, T>(node, property, source, get, null, MemberName(path));

    /// <summary>Keeps a node's property and a view model's in step: two way. What the
    /// user changes (a field's text, a checkbox) is set on the view model.</summary>
    public static IDisposable Bind<TNode, T>(
        this TNode node,
        IProperty<TNode, T> property,
        INotifyPropertyChanged source,
        Func<T> get,
        Action<T> set,
        [CallerArgumentExpression(nameof(get))] string? path = null
    )
        where TNode : Node =>
        new Link<TNode, T>(node, property, source, get, set, MemberName(path));

    /// <summary>The member a getter reads last: <c>() =&gt; vm.Repo.Name</c> is <c>Name</c>.
    /// Anything else (a call, a sum) is null, and every change of the source updates it.</summary>
    internal static string? MemberName(string? path)
    {
        if (path is null)
            return null;
        var arrow = path.IndexOf("=>", StringComparison.Ordinal);
        var body = (arrow >= 0 ? path[(arrow + 2)..] : path).Trim().TrimEnd('!');
        var dot = body.LastIndexOf('.');
        var name = dot >= 0 ? body[(dot + 1)..] : body;
        return
            name.Length > 0
            && (char.IsLetter(name[0]) || name[0] == '_')
            && name.All(c => char.IsLetterOrDigit(c) || c == '_')
            ? name
            : null;
    }

    private sealed class Link<TNode, T> : IDisposable
        where TNode : Node
    {
        private readonly TNode _node;
        private readonly IProperty<TNode, T> _property;
        private readonly INotifyPropertyChanged _source;
        private readonly Func<T> _get;
        private readonly Action<T>? _set;
        private readonly string? _name;
        private bool _updating;
        private bool _disposed;

        public Link(
            TNode node,
            IProperty<TNode, T> property,
            INotifyPropertyChanged source,
            Func<T> get,
            Action<T>? set,
            string? name
        )
        {
            _node = node;
            _property = property;
            _source = source;
            _get = get;
            _set = set;
            _name = name;
            _source.PropertyChanged += OnSourceChanged;
            _node.Destroyed += Dispose;
            if (set is not null)
                _node.PropertyChanged += OnNodeChanged;
            Update();
        }

        private void OnSourceChanged(object? sender, PropertyChangedEventArgs e)
        {
            if (
                _name is not null
                && !string.IsNullOrEmpty(e.PropertyName)
                && e.PropertyName != _name
            )
                return;
            if (Application.IsUiThread)
                Update();
            else
                Application.Post(Update);
        }

        private void Update()
        {
            if (_disposed || _node.IsDestroyed)
                return;
            _updating = true;
            try
            {
                _property.SetValue(_node, _get());
            }
            finally
            {
                _updating = false;
            }
        }

        private void OnNodeChanged(object? sender, PropertyChangedEventArgs e)
        {
            if (_updating || e.PropertyName != _property.Name)
                return;
            _set!(_property.GetValue(_node));
        }

        public void Dispose()
        {
            if (_disposed)
                return;
            _disposed = true;
            _source.PropertyChanged -= OnSourceChanged;
            _node.PropertyChanged -= OnNodeChanged;
            _node.Destroyed -= Dispose;
        }
    }
}
