using System.Collections.ObjectModel;
using WinTv.Models;

namespace WinTv.ViewModels;

public sealed class CategoryNode : ObservableObject
{
    private bool _isExpanded;
    private bool _isSelected;
    private readonly List<Channel> _channels = new();

    public CategoryNode(string name, CategoryNode? parent)
    {
        Name = name;
        Parent = parent;
        PathKey = parent is null ? name : parent.PathKey + "\u001f" + name;
    }

    public string Name { get; }
    public CategoryNode? Parent { get; }
    public string PathKey { get; }

    public ObservableCollection<CategoryNode> Children { get; } = new();

    /// <summary>Itens diretamente nesta categoria (sem as subcategorias).</summary>
    public IReadOnlyList<Channel> Channels => _channels;

    public int TotalCount { get; private set; }

    public string Display => $"{Name} ({TotalCount})";

    public string AutomationName => Children.Count > 0
        ? $"{Name}, {Describe(TotalCount)}, {Children.Count} subcategorias"
        : $"{Name}, {Describe(TotalCount)}";

    public bool IsExpanded
    {
        get => _isExpanded;
        set => Set(ref _isExpanded, value);
    }

    public bool IsSelected
    {
        get => _isSelected;
        set => Set(ref _isSelected, value);
    }

    internal void AddChannel(Channel channel) => _channels.Add(channel);

    internal CategoryNode GetOrAddChild(string name, Dictionary<string, CategoryNode> index)
    {
        var key = PathKey + "\u001f" + name;
        if (!index.TryGetValue(key, out var child))
        {
            child = new CategoryNode(name, this);
            index[key] = child;
            Children.Add(child);
        }
        return child;
    }

    internal int ComputeTotals()
    {
        var total = _channels.Count;
        foreach (var child in Children)
            total += child.ComputeTotals();
        TotalCount = total;
        return total;
    }

    /// <summary>Todos os itens desta categoria e das subcategorias, na ordem da lista.</summary>
    public IEnumerable<Channel> AllChannels()
    {
        foreach (var c in _channels)
            yield return c;
        foreach (var child in Children)
            foreach (var c in child.AllChannels())
                yield return c;
    }

    public IEnumerable<CategoryNode> SelfAndDescendants()
    {
        yield return this;
        foreach (var child in Children)
            foreach (var d in child.SelfAndDescendants())
                yield return d;
    }

    private static string Describe(int count) => count == 1 ? "1 item" : $"{count} itens";

    public override string ToString() => AutomationName;

    /// <summary>Monta a árvore de categorias. Pode ser chamado fora da thread da interface.</summary>
    public static List<CategoryNode> BuildTree(IReadOnlyList<Channel> channels)
    {
        var roots = new List<CategoryNode>();
        var rootIndex = new Dictionary<string, CategoryNode>();
        var index = new Dictionary<string, CategoryNode>();
        var multipleKinds = channels.Select(c => KindGroup(c.Kind)).Distinct().Count() > 1;

        foreach (var channel in channels)
        {
            var path = channel.CategoryPath;
            CategoryNode? node = null;

            if (multipleKinds)
                node = GetRoot(KindRootName(channel.Kind));

            foreach (var part in path)
                node = node is null ? GetRoot(part) : node.GetOrAddChild(part, index);

            (node ?? GetRoot(Services.M3uParser.Uncategorized)).AddChannel(channel);
        }

        foreach (var root in roots)
            root.ComputeTotals();
        return roots;

        CategoryNode GetRoot(string name)
        {
            if (!rootIndex.TryGetValue(name, out var root))
            {
                root = new CategoryNode(name, null);
                rootIndex[name] = root;
                roots.Add(root);
            }
            return root;
        }
    }

    private static int KindGroup(ContentKind kind) => kind switch
    {
        ContentKind.Live => 0,
        ContentKind.Movie => 1,
        _ => 2,
    };

    private static string KindRootName(ContentKind kind) => kind switch
    {
        ContentKind.Live => "TV ao vivo",
        ContentKind.Movie => "Filmes",
        _ => "Séries",
    };
}
