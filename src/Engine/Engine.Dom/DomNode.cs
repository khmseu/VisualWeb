using System.Collections.ObjectModel;

namespace VisualWeb.Engine.Dom;

/// <summary>Renderer-local nodes with checked, adopting tree mutations.</summary>
/// <remarks>Spec: dom; <see href="https://dom.spec.whatwg.org/#concept-node-pre-insert">pre-insert</see>
/// and <see href="https://dom.spec.whatwg.org/#concept-node-adopt">adopt</see>.
/// Mutations repair the supported native live Range subset and synchronously queue
/// bounded native direct-target child-list records; script MutationObserver delivery,
/// events, shadow DOM and custom-element reactions are not implemented.</remarks>
public abstract partial class DomNode
{
    private readonly List<DomNode> children = [];
    internal List<DomChildListObserver.Registration> ChildListObservers { get; } = [];
    internal List<DomMutationObserver.Registration> MutationObservers { get; } = [];
    public IReadOnlyList<DomNode> ChildNodes { get; }
    public DomNode? ParentNode { get; private set; }
    /// <summary>The owning document, or null for a Document node.</summary>
    /// <remarks>Spec: dom; <see href="https://dom.spec.whatwg.org/#dom-node-ownerdocument">ownerDocument</see>.</remarks>
    public DomDocument? OwnerDocument { get; private set; }
    public abstract DomNodeType NodeType { get; }
    /// <summary>The interface-specific name, with ASCII-uppercase HTML element names.</summary>
    /// <remarks>Spec: dom; <see href="https://dom.spec.whatwg.org/#dom-node-nodename">nodeName</see>.</remarks>
    public abstract string NodeName { get; }
    public DomNode? FirstChild => children.FirstOrDefault();
    public DomNode? LastChild => children.LastOrDefault();
    public DomNode? PreviousSibling => ParentNode is { } parent && parent.children.IndexOf(this) is > 0 and var index
        ? parent.children[index - 1] : null;
    public DomNode? NextSibling => ParentNode is { } parent && parent.children.IndexOf(this) + 1 is var index
        && index < parent.children.Count ? parent.children[index] : null;
    public bool IsConnected
    {
        get
        {
            var root = this;
            while (root.ParentNode is { } parent)
            {
                root = parent;
            }

            return root is DomDocument;
        }
    }

    protected DomNode(DomDocument? ownerDocument)
    {
        OwnerDocument = ownerDocument;
        ChildNodes = new ReadOnlyCollection<DomNode>(children);
    }

    internal void PruneChildListObservers()
        => ChildListObservers.RemoveAll(registration => !registration.Observer.TryGetTarget(out _));

    internal void PruneMutationObservers()
        => MutationObservers.RemoveAll(registration => !registration.Observer.TryGetTarget(out _));

    /// <summary>Descendant text, excluding comments; null for Document and DocumentType.</summary>
    /// <remarks>Spec: dom; <see href="https://dom.spec.whatwg.org/#dom-node-textcontent">textContent</see>.</remarks>
    public virtual string? TextContent
    {
        get => this is DomDocument or DomDocumentType ? null
            : string.Concat(Descendants().OfType<DomText>().Select(text => text.Data));
        set
        {
            if (this is DomDocument or DomDocumentType)
            {
                return;
            }

            var plan = new MutationPlan();
            plan.SetText(this, value);
            plan.Commit();
        }
    }

    public DomNode AppendChild(DomNode node) => InsertBefore(node, null);

    public DomNode InsertBefore(DomNode node, DomNode? referenceChild)
    {
        ArgumentNullException.ThrowIfNull(node);
        var plan = new MutationPlan();
        plan.Insert(this, node, referenceChild);
        plan.Commit();
        return node;
    }

    public DomNode ReplaceChild(DomNode node, DomNode child)
    {
        ArgumentNullException.ThrowIfNull(node);
        ArgumentNullException.ThrowIfNull(child);
        var plan = new MutationPlan();
        plan.Replace(this, node, child);
        plan.Commit();
        return child;
    }

    public DomNode RemoveChild(DomNode child)
    {
        ArgumentNullException.ThrowIfNull(child);
        if (child.ParentNode != this)
        {
            throw new DomException(DomError.NotFound, "Removed node is not a child of this node.");
        }

        var plan = new MutationPlan();
        plan.RemoveAndJournal(child);
        plan.Commit();
        return child;
    }

    /// <summary>Atomically replaces this node's children with a document fragment's children.</summary>
    /// <remarks>Spec: dom; <see href="https://dom.spec.whatwg.org/#concept-node-replace-all">replace all</see>
    /// (local ID <c>dom</c>). The fragment is checked as one insertion before any existing child is removed.</remarks>
    internal void ReplaceAll(DomDocumentFragment fragment)
    {
        ArgumentNullException.ThrowIfNull(fragment);
        var plan = new MutationPlan();
        plan.ReplaceAll(this, fragment);
        plan.Commit();
    }

    /// <summary>Remove this ChildNode from its parent, or do nothing when detached.</summary>
    /// <remarks>Spec: dom; <see href="https://dom.spec.whatwg.org/#dom-childnode-remove">remove</see>.
    /// Only Element, CharacterData and DocumentType implement this mixin.
    /// Ownership and descendant links are retained; registered native direct-target child-list observers
    /// are updated transactionally, while custom-element reactions remain deferred.</remarks>
    public void Remove()
    {
        if (this is not (DomElement or DomCharacterData or DomDocumentType))
        { throw new DomException(DomError.NotSupported, "This node does not implement ChildNode."); }
        ParentNode?.RemoveChild(this);
    }

    public IEnumerable<DomNode> Descendants()
    {
        var pending = new Stack<DomNode>(children.AsEnumerable().Reverse());
        while (pending.TryPop(out var node))
        {
            yield return node;
            for (var index = node.children.Count - 1; index >= 0; index--)
            {
                pending.Push(node.children[index]);
            }
        }
    }

    internal DomDocument NodeDocument => this as DomDocument ?? OwnerDocument
        ?? throw new InvalidOperationException("Node has no document.");

    internal void Adopt(DomDocument document)
    {
        var plan = new MutationPlan();
        plan.Adopt(this, document);
        plan.Commit();
    }

    private static DomException Hierarchy(string message) => new(DomError.HierarchyRequest, message);
}

public enum DomNodeType { Element = 1, Text = 3, ProcessingInstruction = 7, Comment = 8, Document = 9, DocumentType = 10, DocumentFragment = 11 }
public enum DomError
{
    HierarchyRequest,
    NotFound,
    InvalidCharacter,
    NotSupported,
    IndexSize,
    InvalidState,
    WrongDocument,
    InvalidNodeType
}
public sealed class DomException(DomError error, string message) : InvalidOperationException(message)
{
    public DomError Error { get; } = error;
}
