using System.Collections.ObjectModel;

namespace VisualWeb.Engine.Dom;

/// <summary>An element with ordered parser attributes.</summary>
/// <remarks>Spec: dom; <see href="https://dom.spec.whatwg.org/#interface-element">Element</see>.
/// Parser-created foreign elements retain their native namespace identity. Foreign element behavior is deferred.</remarks>
public class DomElement : DomNode
{
    public const string HtmlNamespace = "http://www.w3.org/1999/xhtml";
    public const string SvgNamespace = "http://www.w3.org/2000/svg";
    public const string MathMlNamespace = "http://www.w3.org/1998/Math/MathML";
    private readonly OrderedDictionary<string, string> attributes = new(StringComparer.Ordinal);
    private readonly Dictionary<string, DomAttributeIdentity> attributeIdentities = new(StringComparer.Ordinal);
    private readonly string namespaceUri;
    internal List<DomAttributeObserver.Registration> AttributeObservers { get; } = [];
    public string LocalName { get; }
    public string NamespaceUri => namespaceUri;
    public IReadOnlyDictionary<string, string> Attributes { get; }
    internal IReadOnlyList<DomAttributeIdentity> AttributeIdentities => attributes.Keys
        .Select(name => attributeIdentities.GetValueOrDefault(name, new(name, null, name, null)))
        .ToArray();
    internal DomAttributeIdentity AttributeIdentity(string qualifiedName)
        => attributeIdentities.GetValueOrDefault(qualifiedName, new(qualifiedName, null, qualifiedName, null));
    internal int AdditionalAttributeIdentityCharacters(string qualifiedName)
    {
        if (!attributeIdentities.TryGetValue(qualifiedName, out var identity)) { return 0; }
        return (identity.NamespaceUri?.Length ?? 0) + identity.LocalName.Length + (identity.Prefix?.Length ?? 0);
    }
    public override DomNodeType NodeType => DomNodeType.Element;
    public override string NodeName => string.Create(LocalName.Length, LocalName, (span, name) =>
    {
        for (var index = 0; index < name.Length; index++)
        {
            span[index] = name[index] is >= 'a' and <= 'z' ? (char)(name[index] - 32) : name[index];
        }
    });

    internal DomElement(DomDocument document, string name, string namespaceUri = HtmlNamespace) : base(document)
    {
        LocalName = name;
        this.namespaceUri = namespaceUri;
        Attributes = new ReadOnlyDictionary<string, string>(attributes);
    }

    public string? GetAttribute(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        return attributes.GetValueOrDefault(name) ?? attributes.GetValueOrDefault(DomDocument.AsciiLower(name));
    }

    public void SetAttribute(string name, string value) => SetAttributeCancellable(name, value, default);

    public void SetAttributeCancellable(string name, string value, CancellationToken cancellationToken)
    {
        DomDocument.ValidateAttributeName(name);
        ArgumentNullException.ThrowIfNull(value);
        ChangeAttribute(DomDocument.AsciiLower(name), value, cancellationToken);
    }

    internal void SetAttributeFromParser(string name, string value, CancellationToken cancellationToken = default)
        => ChangeAttribute(name, value, cancellationToken);

    internal void SetAttributeFromParser(string qualifiedName, string localName, string? namespaceUri, string? prefix,
        string value, CancellationToken cancellationToken = default)
    {
        SetAttributeFromParser(qualifiedName, value, cancellationToken);
        attributeIdentities[qualifiedName] = new(qualifiedName, namespaceUri, localName, prefix);
    }

    internal void CopyAttributeIdentitiesTo(DomElement clone)
    {
        foreach (var (name, identity) in attributeIdentities) { clone.attributeIdentities.Add(name, identity); }
    }

    public void RemoveAttribute(string name) => RemoveAttributeCancellable(name, default);

    public void RemoveAttributeCancellable(string name, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(name);
        ChangeAttribute(DomDocument.AsciiLower(name), null, cancellationToken);
    }

    /// <summary>Toggle a checked HTML attribute, optionally forcing its presence.</summary>
    /// <remarks>Spec: dom; <see href="https://dom.spec.whatwg.org/#dom-element-toggleattribute">toggleAttribute</see>.
    /// Existing values remain unchanged when force is true.</remarks>
    public bool ToggleAttribute(string name, bool? force = null) => ToggleAttributeCancellable(name, force, default);

    public bool ToggleAttributeCancellable(string name, bool? force, CancellationToken cancellationToken)
    {
        DomDocument.ValidateAttributeName(name);
        cancellationToken.ThrowIfCancellationRequested();
        var normalized = DomDocument.AsciiLower(name);
        var present = attributes.ContainsKey(normalized);
        var wanted = force ?? !present;
        if (wanted && !present) { ChangeAttribute(normalized, "", cancellationToken); }
        else if (!wanted && present) { ChangeAttribute(normalized, null, cancellationToken); }
        return wanted;
    }

    internal void PruneAttributeObservers()
        => AttributeObservers.RemoveAll(registration => !registration.Observer.TryGetTarget(out _));

    private void ChangeAttribute(string name, string? value, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var present = attributes.TryGetValue(name, out var oldValue);
        if (!present && value is null) { return; }
        List<(DomAttributeObserver Observer, DomAttributeRecord Record)>? pending = null;
        List<(DomMutationObserver Observer, DomMutationRecord Record)>? pendingUnified = null;
        foreach (var registration in AttributeObservers)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (registration.Observer.TryGetTarget(out var observer))
            {
                var identity = attributeIdentities.GetValueOrDefault(name, new(name, null, name, null));
                var record = observer.Prepare(this, identity, registration.IncludeOldValue ? oldValue : null);
                (pending ??= []).Add((observer, record));
            }
        }
        var budget = new DomNodeIterator.MutationBudget(cancellationToken);
        budget.ChargeText(name.Length);
        budget.ChargeText(value?.Length ?? 0);
        budget.ChargeText(AdditionalAttributeIdentityCharacters(name));
        var matches = new Dictionary<DomMutationObserver, bool>();
        DomMutationObserver.MatchRegistrations(Ancestors(), null, DomMutationRecordType.Attributes,
            name, budget, matches);
        foreach (var (observer, includeOldValue) in matches)
        {
            budget.Consume();
            var identity = attributeIdentities.GetValueOrDefault(name, new(name, null, name, null));
            var attributeRecord = new DomAttributeRecord(this, identity, includeOldValue ? oldValue : null);
            var record = DomMutationRecord.From(attributeRecord);
            observer.Prepare(record);
            (pendingUnified ??= []).Add((observer, record));
        }

        if (pendingUnified is not null)
        {
            DomMutationObserverGroup.CheckShared(pendingUnified.Select(entry => (entry.Observer, entry.Record.RetainedUnits)));
        }
        if (!present && value is not null) { attributes.EnsureCapacity(attributes.Count + 1); }
        var publication = pendingUnified is null ? [] : DomMutationObserverGroup.PreparePublication(pendingUnified);
        budget.CheckCancellation();
        foreach (var commit in publication) { commit(); }
        if (value is null) { attributes.Remove(name); attributeIdentities.Remove(name); }
        else { attributes[name] = value; }
        if (pending is not null)
        {
            foreach (var (observer, record) in pending) { observer.Publish(record); }
        }
        if (pendingUnified is not null)
        {
            foreach (var (observer, record) in pendingUnified) { observer.Publish(record); }
        }

        IEnumerable<DomNode> Ancestors()
        {
            for (DomNode? current = this; current is not null; current = current.ParentNode)
            {
                yield return current;
            }
        }
    }
}

internal sealed record DomAttributeIdentity(string QualifiedName, string? NamespaceUri, string LocalName, string? Prefix);
