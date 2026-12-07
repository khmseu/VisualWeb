using System.Collections.ObjectModel;

namespace VisualWeb.Engine.Dom;

/// <summary>An HTML-namespace element with ordered, case-insensitive attribute names.</summary>
/// <remarks>Spec: dom; <see href="https://dom.spec.whatwg.org/#interface-element">Element</see>.
/// Namespace-aware attributes and element-specific behavior are deferred.</remarks>
public class DomElement : DomNode
{
    public const string HtmlNamespace = "http://www.w3.org/1999/xhtml";
    private readonly OrderedDictionary<string, string> attributes = new(StringComparer.Ordinal);
    internal List<DomAttributeObserver.Registration> AttributeObservers { get; } = [];
    public string LocalName { get; }
    public string NamespaceUri => HtmlNamespace;
    public IReadOnlyDictionary<string, string> Attributes { get; }
    public override DomNodeType NodeType => DomNodeType.Element;
    public override string NodeName => string.Create(LocalName.Length, LocalName, (span, name) =>
    {
        for (var index = 0; index < name.Length; index++)
        {
            span[index] = name[index] is >= 'a' and <= 'z' ? (char)(name[index] - 32) : name[index];
        }
    });

    internal DomElement(DomDocument document, string name) : base(document)
    {
        LocalName = name;
        Attributes = new ReadOnlyDictionary<string, string>(attributes);
    }

    public string? GetAttribute(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        return attributes.GetValueOrDefault(DomDocument.AsciiLower(name));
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
                var record = observer.Prepare(this, name, registration.IncludeOldValue ? oldValue : null);
                (pending ??= []).Add((observer, record));
            }
        }
        var budget = new DomNodeIterator.MutationBudget(cancellationToken);
        budget.ChargeText(name.Length);
        budget.ChargeText(value?.Length ?? 0);
        var matches = new Dictionary<DomMutationObserver, bool>();
        DomMutationObserver.MatchRegistrations(Ancestors(), null, DomMutationRecordType.Attributes,
            name, budget, matches);
        foreach (var (observer, includeOldValue) in matches)
        {
            budget.Consume();
            var attributeRecord = new DomAttributeRecord(this, name, includeOldValue ? oldValue : null);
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
        if (value is null) { attributes.Remove(name); }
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
