using System.Xml;

namespace VisualWeb.Engine.Dom;

/// <summary>An HTML document and factory for its renderer-local node objects.</summary>
/// <remarks>Spec: dom; <see href="https://dom.spec.whatwg.org/#interface-document">Document</see>.
/// HTML-only element and attribute names; namespace APIs are deferred.</remarks>
public sealed class DomDocument() : DomNode(null)
{
    private readonly bool isTemplateContentsOwnerDocument;
    private DomDocument? templateContentsOwnerDocument;
    internal DomNodeIterator.IteratorRegistry NodeIterators { get; } = new();
    internal DomRangeRegistry Ranges { get; } = new();

    internal DomDocument(bool isTemplateContentsOwnerDocument) : this()
    {
        this.isTemplateContentsOwnerDocument = isTemplateContentsOwnerDocument;
    }

    public override DomNodeType NodeType => DomNodeType.Document;
    public override string NodeName => "#document";
    public DomElement? DocumentElement => ChildNodes.OfType<DomElement>().FirstOrDefault();
    /// <summary>The doctype child, or null when none is attached.</summary>
    /// <remarks>Spec: dom; <see href="https://dom.spec.whatwg.org/#dom-document-doctype">doctype</see>.</remarks>
    public DomDocumentType? Doctype => ChildNodes.OfType<DomDocumentType>().FirstOrDefault();
    public DomDocumentMode Mode { get; set; } = DomDocumentMode.NoQuirks;
    public DomElement? Head => DocumentElement?.ChildNodes.OfType<DomElement>().FirstOrDefault(e => e.LocalName == "head");
    public DomElement? Body => DocumentElement?.ChildNodes.OfType<DomElement>().FirstOrDefault(e => e.LocalName == "body");

    /// <summary>The first HTML title's text with ASCII whitespace stripped and collapsed.</summary>
    /// <remarks>Spec: html; <see href="https://html.spec.whatwg.org/multipage/dom.html#document.title">document.title</see>.
    /// An absent title is created in the head; without a head the setter does nothing.</remarks>
    public string Title
    {
        get => string.Join(" ", (Descendants().OfType<DomElement>().FirstOrDefault(e => e.LocalName == "title")?.TextContent ?? "")
            .Split([' ', '\t', '\n', '\r', '\f'], StringSplitOptions.RemoveEmptyEntries));
        set
        {
            ArgumentNullException.ThrowIfNull(value);
            var plan = new MutationPlan();
            plan.SetTitle(this, value);
            plan.Commit();
        }
    }

    public DomElement CreateElement(string localName)
    {
        ValidateName(localName);
        var normalized = AsciiLower(localName);
        return normalized == "template"
            ? new DomTemplateElement(this, normalized)
            : new DomElement(this, normalized);
    }

    internal DomElement CreateParserElement(string localName, string namespaceUri)
    {
        ValidateName(localName);
        if (namespaceUri == DomElement.HtmlNamespace) { return CreateElement(localName); }
        return new DomElement(this, localName, namespaceUri);
    }

    /// <summary>Creates a native TreeWalker rooted at the given node.</summary>
    /// <remarks>Spec: dom; <see href="https://dom.spec.whatwg.org/#dom-document-createtreewalker">createTreeWalker()</see>.
    /// The walker retains root identity and begins with that node as its current node. The scripting facade supports
    /// only the null-filter subset.</remarks>
    public DomTreeWalker CreateTreeWalker(DomNode root, uint whatToShow = DomNodeFilter.ShowAll,
        Func<DomNode, DomFilterResult>? filter = null)
    {
        ArgumentNullException.ThrowIfNull(root);
        return new DomTreeWalker(root, whatToShow, filter);
    }

    /// <summary>Creates a native NodeIterator rooted at the given node.</summary>
    /// <remarks>Spec: dom; <see href="https://dom.spec.whatwg.org/#dom-document-createnodeiterator"/>.
    /// The iterator starts before its root; script bindings are not implemented.</remarks>
    public DomNodeIterator CreateNodeIterator(DomNode root, uint whatToShow = DomNodeFilter.ShowAll,
        Func<DomNode, DomFilterResult>? filter = null)
    {
        ArgumentNullException.ThrowIfNull(root);
        return new DomNodeIterator(root, whatToShow, filter);
    }

    /// <summary>Create a live native Range initially collapsed at this document's start.</summary>
    /// <remarks>Spec: dom; <see href="https://dom.spec.whatwg.org/#dom-document-createrange"/>.
    /// Content operations and scripting bindings are not implemented.</remarks>
    public DomRange CreateRange() => new(this);

    internal DomDocument TemplateContentsOwnerDocument =>
        isTemplateContentsOwnerDocument ? this : templateContentsOwnerDocument ??= new DomDocument(true);

    public DomText CreateTextNode(string data) => new(this, data);
    /// <summary>Create a detached comment with raw UTF-16 data.</summary>
    /// <remarks>Spec: dom; <see href="https://dom.spec.whatwg.org/#dom-document-createcomment">createComment</see>.</remarks>
    public DomComment CreateComment(string data) => new(this, data);
    /// <summary>Create a detached processing instruction with a checked XML Name target and initial data.</summary>
    /// <remarks>Spec: dom; <see href="https://dom.spec.whatwg.org/#dom-document-createprocessinginstruction">createProcessingInstruction</see>.
    /// Pseudoattribute parsing and reactions are deferred.</remarks>
    public DomProcessingInstruction CreateProcessingInstruction(string target, string data)
    {
        ArgumentNullException.ThrowIfNull(target);
        if (target.Length == 0)
        {
            throw new DomException(DomError.InvalidCharacter, "Processing instruction target must be an XML Name.");
        }
        try
        {
            XmlConvert.VerifyName(target);
        }
        catch (XmlException exception)
        {
            throw new DomException(DomError.InvalidCharacter, exception.Message);
        }
        ArgumentNullException.ThrowIfNull(data);
        if (data.Contains("?>", StringComparison.Ordinal))
        {
            throw new DomException(DomError.InvalidCharacter, "Processing instruction data cannot contain '?>'.");
        }

        return new(this, target, data);
    }
    public DomDocumentFragment CreateDocumentFragment() => new(this);
    public DomDocumentType CreateDocumentType(string name, string publicId = "", string systemId = "")
    {
        ArgumentNullException.ThrowIfNull(name);
        if (name.Any(c => c is '\0' or '\t' or '\n' or '\f' or '\r' or ' ' or '>'))
        {
            throw new DomException(DomError.InvalidCharacter, "Name is not a valid doctype name.");
        }

        return new(this, name, publicId, systemId);
    }

    public DomNode AdoptNode(DomNode node)
    {
        ArgumentNullException.ThrowIfNull(node);
        if (node is DomDocument)
        {
            throw new DomException(DomError.NotSupported, "Documents cannot be adopted.");
        }

        node.Adopt(this);
        return node;
    }

    public DomElement? GetElementById(string id)
    {
        ArgumentNullException.ThrowIfNull(id);
        return id.Length == 0 ? null : Descendants().OfType<DomElement>().FirstOrDefault(e => e.GetAttribute("id") == id);
    }

    internal static void ValidateName(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        var valid = name.Length > 0 && (char.IsAsciiLetter(name[0])
            ? !name.Any(c => c is '\0' or '\t' or '\n' or '\f' or '\r' or ' ' or '/' or '>')
            : (name[0] is ':' or '_' or >= '\u0080') && name.Skip(1).All(c =>
                char.IsAsciiLetterOrDigit(c) || c is '-' or '.' or ':' or '_' or >= '\u0080'));
        if (!valid)
        {
            throw new DomException(DomError.InvalidCharacter, "Name is not a valid HTML local name.");
        }
    }

    internal static void ValidateAttributeName(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        if (name.Length == 0 || name.Any(c => c is '\0' or '\t' or '\n' or '\f' or '\r' or ' ' or '/' or '=' or '>'))
        {
            throw new DomException(DomError.InvalidCharacter, "Name is not a valid attribute local name.");
        }
    }

    internal static string AsciiLower(string value) =>
        string.Create(value.Length, value, (span, source) =>
        {
            for (var index = 0; index < source.Length; index++)
            {
                span[index] = source[index] is >= 'A' and <= 'Z' ? (char)(source[index] + 32) : source[index];
            }
        });
}

public enum DomDocumentMode { NoQuirks, LimitedQuirks, Quirks }

public sealed class DomDocumentFragment : DomNode
{
    internal DomDocumentFragment(DomDocument document) : base(document) { }
    public override DomNodeType NodeType => DomNodeType.DocumentFragment;
    public override string NodeName => "#document-fragment";
}
