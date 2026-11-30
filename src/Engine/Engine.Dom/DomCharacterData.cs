namespace VisualWeb.Engine.Dom;

/// <summary>CharacterData content; edits repair native live ranges without observer/event side effects.</summary>
/// <remarks>Spec: dom; <see href="https://dom.spec.whatwg.org/#interface-characterdata">CharacterData</see>.</remarks>
public abstract class DomCharacterData : DomNode
{
    private string data;
    protected DomCharacterData(DomDocument document, string data) : base(document)
    {
        ArgumentNullException.ThrowIfNull(data);
        this.data = data;
    }

    public string Data
    {
        get => data;
        set
        {
            ArgumentNullException.ThrowIfNull(value);
            ReplaceData(0, uint.MaxValue, value);
        }
    }

    public override string? TextContent { get => data; set => Data = value ?? ""; }

    /// <summary>Number of UTF-16 code units, not Unicode scalar values.</summary>
    /// <remarks>Spec: dom; <see href="https://dom.spec.whatwg.org/#dom-characterdata-length">length</see>.</remarks>
    public int Length => data.Length;

    /// <summary>Copy code units, clamping count at the end of the data.</summary>
    /// <remarks>Spec: dom; <see href="https://dom.spec.whatwg.org/#dom-characterdata-substringdata">substringData</see>.</remarks>
    public string SubstringData(uint offset, uint count)
    {
        var length = CheckedCount(offset, count);
        return data.Substring((int)offset, length);
    }

    /// <summary>Replace code units after validating the offset and preflighting live range repair.</summary>
    /// <remarks>Spec: dom; <see href="https://dom.spec.whatwg.org/#concept-cd-replace">replace data</see>.</remarks>
    public void ReplaceData(uint offset, uint count, string value)
    {
        ArgumentNullException.ThrowIfNull(value);
        var length = CheckedCount(offset, count);
        var plan = new MutationPlan();
        plan.ReplaceData(this, (int)offset, length, value);
        plan.Commit();
    }

    internal void SetDataDirect(string value) => data = value;

    private int CheckedCount(uint offset, uint count)
    {
        if (offset > data.Length) { throw new DomException(DomError.IndexSize, "CharacterData offset exceeds its length."); }
        return (int)Math.Min(count, (uint)data.Length - offset);
    }
}

public sealed class DomText : DomCharacterData
{
    internal DomText(DomDocument document, string data) : base(document, data) { }
    public override DomNodeType NodeType => DomNodeType.Text;
    public override string NodeName => "#text";

    /// <summary>Split at a UTF-16 offset, inserting the remainder immediately after this node.</summary>
    /// <remarks>Spec: dom; <see href="https://dom.spec.whatwg.org/#dom-text-splittext">splitText</see>.
    /// Live ranges are repaired as part of the same bounded mutation plan.</remarks>
    public DomText SplitText(uint offset)
    {
        var plan = new MutationPlan();
        var remainder = SubstringData(offset, uint.MaxValue);
        var prefix = SubstringData(0, offset);
        var created = NodeDocument.CreateTextNode(remainder);
        plan.SplitText(this, created, (int)offset);
        if (plan.Parent(this) is { } parent) { plan.Insert(parent, created, plan.Sibling(this, true)); }
        plan.UpdateText(this, prefix);
        plan.Commit();
        return created;
    }

    /// <summary>Data of contiguous Text siblings in tree order, including empty nodes.</summary>
    /// <remarks>Spec: dom; <see href="https://dom.spec.whatwg.org/#dom-text-wholetext">wholeText</see>.</remarks>
    public string WholeText => string.Concat(GetContiguousTextNodes().Select(node => node.Data));

    /// <summary>Enumerate the contiguous Text run containing this node in tree order.</summary>
    /// <remarks>Spec: dom; <see href="https://dom.spec.whatwg.org/#contiguous-text-nodes">contiguous Text nodes</see>.
    /// Callers must not mutate the tree during enumeration.</remarks>
    public IEnumerable<DomText> GetContiguousTextNodes()
    {
        if (ParentNode is not { } parent) { yield return this; yield break; }
        var index = 0;
        while (parent.ChildNodes[index] != this) { index++; }
        var start = index;
        while (start > 0 && parent.ChildNodes[start - 1] is DomText) { start--; }
        for (var i = start; i < parent.ChildNodes.Count && parent.ChildNodes[i] is DomText text; i++)
        { yield return text; }
    }
}

public sealed class DomComment : DomCharacterData
{
    internal DomComment(DomDocument document, string data) : base(document, data) { }
    public override DomNodeType NodeType => DomNodeType.Comment;
    public override string NodeName => "#comment";
}

public sealed class DomProcessingInstruction : DomCharacterData
{
    internal DomProcessingInstruction(DomDocument document, string target, string data) : base(document, data) => Target = target;
    /// <summary>The case-preserved target supplied at construction.</summary>
    /// <remarks>Spec: dom; <see href="https://dom.spec.whatwg.org/#dom-processinginstruction-target">target</see>.</remarks>
    public string Target { get; }
    public override DomNodeType NodeType => DomNodeType.ProcessingInstruction;
    public override string NodeName => Target;
}

public sealed class DomDocumentType : DomNode
{
    internal DomDocumentType(DomDocument document, string name, string publicId, string systemId) : base(document)
    {
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(publicId);
        ArgumentNullException.ThrowIfNull(systemId);
        Name = name;
        PublicId = publicId;
        SystemId = systemId;
    }

    /// <summary>The case-preserved doctype name.</summary>
    /// <remarks>Spec: dom; <see href="https://dom.spec.whatwg.org/#dom-documenttype-name">name</see>.</remarks>
    public string Name { get; }
    /// <summary>The raw public identifier, or the empty string when absent.</summary>
    /// <remarks>Spec: dom; <see href="https://dom.spec.whatwg.org/#dom-documenttype-publicid">publicId</see>.</remarks>
    public string PublicId { get; }
    /// <summary>The raw system identifier, not a resource to fetch.</summary>
    /// <remarks>Spec: dom; <see href="https://dom.spec.whatwg.org/#dom-documenttype-systemid">systemId</see>.</remarks>
    public string SystemId { get; }
    public override DomNodeType NodeType => DomNodeType.DocumentType;
    public override string NodeName => Name;
}
