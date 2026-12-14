namespace VisualWeb.Engine.Dom;

/// <summary>Mutation record categories supported by the native queue.</summary>
/// <remarks>Spec: dom; <see href="https://dom.spec.whatwg.org/#interface-mutationrecord"/>.</remarks>
public enum DomMutationRecordType
{
    Attributes,
    CharacterData,
    ChildList
}

/// <summary>A mutation record in the native mutation queue.</summary>
/// <remarks>Spec: dom; <see href="https://dom.spec.whatwg.org/#interface-mutationrecord"/>.</remarks>
public sealed record DomMutationRecord
{
    private DomMutationRecord(DomAttributeRecord record)
    {
        Type = DomMutationRecordType.Attributes;
        Target = record.Target;
        AttributeRecord = record;
    }

    private DomMutationRecord(DomCharacterDataRecord record)
    {
        Type = DomMutationRecordType.CharacterData;
        Target = record.Target;
        CharacterDataRecord = record;
    }

    private DomMutationRecord(DomChildListRecord record)
    {
        Type = DomMutationRecordType.ChildList;
        Target = record.Target;
        ChildListRecord = record;
    }

    public DomMutationRecordType Type { get; }
    public DomNode Target { get; }
    public DomAttributeRecord? AttributeRecord { get; }
    public DomCharacterDataRecord? CharacterDataRecord { get; }
    public DomChildListRecord? ChildListRecord { get; }

    internal long RetainedUnits => Type switch
    {
        DomMutationRecordType.Attributes => 1L + AttributeRecord!.AttributeName.Length
            + (AttributeRecord.AttributeNamespace?.Length ?? 0) + (AttributeRecord.OldValue?.Length ?? 0),
        DomMutationRecordType.CharacterData => 1L + (CharacterDataRecord!.OldValue?.Length ?? 0),
        DomMutationRecordType.ChildList => ChildListRecord!.RetainedNodeCount,
        _ => throw new InvalidOperationException("Unknown native mutation record type.")
    };

    internal static DomMutationRecord From(DomAttributeRecord record) => new(record);
    internal static DomMutationRecord From(DomCharacterDataRecord record) => new(record);
    internal static DomMutationRecord From(DomChildListRecord record) => new(record);
}

/// <summary>Native record selection; all kinds and subtree default to false.</summary>
/// <remarks>Spec: dom; <see href="https://dom.spec.whatwg.org/#dictdef-mutationobserverinit"/>.
/// This native options type does not implement Web IDL defaulting.</remarks>
public sealed class DomMutationObserverOptions
{
    public bool Attributes { get; init; }
    public bool CharacterData { get; init; }
    public bool ChildList { get; init; }
    public bool AttributeOldValue { get; init; }
    public bool CharacterDataOldValue { get; init; }
    /// <summary>Include descendants and transiently observed detached descendants.</summary>
    public bool Subtree { get; init; }
    /// <summary>Null selects all names; an empty array selects none. Names are matched ordinally.</summary>
    public string[]? AttributeFilter { get; init; }
}

/// <summary>
/// Bounded native-only observation of attribute, CharacterData and child-list changes,
/// returned in the order their logical mutation records are queued.
/// </summary>
/// <remarks>
/// Spec: dom; <see href="https://dom.spec.whatwg.org/#queue-a-mutation-record"/>.
/// This is not the script <c>MutationObserver</c> API: it has no callbacks, delivery,
/// script exposure or microtasks.
/// </remarks>
public sealed class DomMutationObserver
{
    public const int RegistrationLimit = 64;
    public const int RecordLimit = 256;
    public const int RetainedUnitLimit = 65536;
    public const int AttributeFilterCountLimit = 64;
    public const int AttributeFilterCharacterLimit = 4096;

    private readonly Dictionary<DomNode, Registration> registrations = [];
    private readonly List<DomMutationRecord> records = [];
    private readonly List<(WeakReference<DomNode> Target, Registration Registration)> transients = [];
    private readonly int maxRegistrations;
    private readonly int maxRecords;
    private readonly int maxRetainedUnits;
    private long retainedUnits;
    internal DomMutationObserverGroup? Group { get; }

    public DomMutationObserver(int maxRegistrations = RegistrationLimit, int maxRecords = RecordLimit,
        int maxRetainedUnits = RetainedUnitLimit)
    {
        if (maxRegistrations is < 0 or > RegistrationLimit) { throw new ArgumentOutOfRangeException(nameof(maxRegistrations)); }
        if (maxRecords is < 0 or > RecordLimit) { throw new ArgumentOutOfRangeException(nameof(maxRecords)); }
        if (maxRetainedUnits is < 0 or > RetainedUnitLimit) { throw new ArgumentOutOfRangeException(nameof(maxRetainedUnits)); }
        this.maxRegistrations = maxRegistrations;
        this.maxRecords = maxRecords;
        this.maxRetainedUnits = maxRetainedUnits;
    }

    internal DomMutationObserver(DomMutationObserverGroup group) : this()
        => Group = group;

    /// <summary>Observe direct mutations to a target; old values are opt-in for attributes and CharacterData.</summary>
    /// <remarks>Spec: dom; <see href="https://dom.spec.whatwg.org/#dom-mutationobserver-observe"/>.</remarks>
    public void Observe(DomNode target, bool includeOldValue = false)
        => ObserveCancellable(target, includeOldValue, default);

    /// <summary>Register with cancellation checked before registration writes.</summary>
    public void ObserveCancellable(DomNode target, bool includeOldValue, CancellationToken cancellationToken)
        => ObserveWithOptionsCancellable(target, new DomMutationObserverOptions
        {
            Attributes = true,
            CharacterData = true,
            ChildList = true,
            AttributeOldValue = includeOldValue,
            CharacterDataOldValue = includeOldValue
        }, cancellationToken);

    /// <summary>Replace or add a registration with a copied, bounded selection.</summary>
    /// <remarks>Spec: dom; <see href="https://dom.spec.whatwg.org/#dom-mutationobserver-observe"/>.</remarks>
    public void ObserveWithOptions(DomNode target, DomMutationObserverOptions options)
        => ObserveWithOptionsCancellable(target, options, default);

    /// <summary>Validate and snapshot options before atomically replacing a registration.</summary>
    public void ObserveWithOptionsCancellable(DomNode target, DomMutationObserverOptions options, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(target);
        ArgumentNullException.ThrowIfNull(options);
        Group?.CheckActive();
        cancellationToken.ThrowIfCancellationRequested();
        if ((!options.Attributes && !options.CharacterData && !options.ChildList)
            || (!options.Attributes && (options.AttributeOldValue || options.AttributeFilter is not null))
            || (!options.CharacterData && options.CharacterDataOldValue))
        {
            throw new ArgumentException("Invalid mutation observer options.", nameof(options));
        }
        string[]? filter = null;
        if (options.AttributeFilter is { } source)
        {
            if (source.Length > AttributeFilterCountLimit) { throw Limit(); }
            filter = new string[source.Length];
            var characters = 0;
            for (var index = 0; index < source.Length; index++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var name = source[index] ?? throw new ArgumentException("Filter names cannot be null.", nameof(options));
                if (name.Length > AttributeFilterCharacterLimit - characters) { throw Limit(); }
                characters += name.Length;
                filter[index] = name;
            }
        }
        var selection = new Selection(options.Attributes, options.CharacterData, options.ChildList,
            options.AttributeOldValue, options.CharacterDataOldValue, options.Subtree, filter);
        cancellationToken.ThrowIfCancellationRequested();
        if (registrations.TryGetValue(target, out var existing))
        {
            RemoveTransients(existing);
            existing.Options = selection;
            return;
        }
        PruneDeadTransients();
        if (registrations.Count + transients.Count >= maxRegistrations) { throw Limit(); }
        target.PruneMutationObservers();
        if (target.MutationObservers.Count >= RegistrationLimit) { throw Limit(); }

        var registration = new Registration(this, selection);
        registrations.EnsureCapacity(registrations.Count + 1);
        target.MutationObservers.EnsureCapacity(target.MutationObservers.Count + 1);
        cancellationToken.ThrowIfCancellationRequested();
        registrations.Add(target, registration);
        target.MutationObservers.Add(registration);
    }

    /// <summary>Remove registrations and discard queued records.</summary>
    public void Disconnect()
    {
        RemoveTransients(null);
        foreach (var (target, registration) in registrations) { target.MutationObservers.Remove(registration); }
        registrations.Clear();
        records.Clear();
        Group?.Release(retainedUnits);
        retainedUnits = 0;
    }

    /// <summary>Copy the current queue without draining it or removing transient registrations.</summary>
    /// <remarks>Spec: dom; <see href="https://dom.spec.whatwg.org/#mutation-observers"/>.
    /// The caller can preflight a transfer before performing a separate drain.</remarks>
    public IReadOnlyList<DomMutationRecord> SnapshotRecords() => SnapshotRecordsCancellable(default);

    /// <summary>Copy the queue with cancellation checked before returning.</summary>
    public IReadOnlyList<DomMutationRecord> SnapshotRecordsCancellable(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var result = Array.AsReadOnly(records.ToArray());
        cancellationToken.ThrowIfCancellationRequested();
        return result;
    }

    /// <summary>Return and clear a stable snapshot of all record types in their shared queue order.</summary>
    public IReadOnlyList<DomMutationRecord> TakeRecords() => TakeRecordsCancellable(default);

    /// <summary>Drain queued records with cancellation checked before clearing them.</summary>
    public IReadOnlyList<DomMutationRecord> TakeRecordsCancellable(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var result = Array.AsReadOnly(records.ToArray());
        cancellationToken.ThrowIfCancellationRequested();
        records.Clear();
        Group?.Release(retainedUnits);
        retainedUnits = 0;
        return result;
    }

    /// <summary>Perform an explicit native notification boundary for this observer.</summary>
    /// <remarks>
    /// Spec: dom; <see href="https://dom.spec.whatwg.org/#notify-mutation-observers"/>.
    /// Returns and drains a stable queue snapshot, even when empty. Unlike
    /// <see cref="TakeRecords"/>, this removes transient registrations, even
    /// when the queue is empty.
    /// It does not invoke callbacks or schedule microtasks.
    /// </remarks>
    public IReadOnlyList<DomMutationRecord> NotificationCheckpoint()
        => NotificationCheckpointCancellable(default);

    /// <summary>Perform a notification boundary with cancellation before publication.</summary>
    /// <remarks>Spec: dom; <see href="https://dom.spec.whatwg.org/#notify-mutation-observers"/>.</remarks>
    public IReadOnlyList<DomMutationRecord> NotificationCheckpointCancellable(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var result = Array.AsReadOnly(records.ToArray());
        cancellationToken.ThrowIfCancellationRequested();
        RemoveTransients(null);
        records.Clear();
        Group?.Release(retainedUnits);
        retainedUnits = 0;
        return result;
    }

    private void RemoveTransients(Registration? source)
    {
        for (var index = transients.Count - 1; index >= 0; index--)
        {
            var (target, registration) = transients[index];
            if (source is not null && !ReferenceEquals(source, registration.Source)) { continue; }
            if (target.TryGetTarget(out var node)) { node.MutationObservers.Remove(registration); }
            transients.RemoveAt(index);
        }
    }

    private void PruneDeadTransients()
        => transients.RemoveAll(entry => !entry.Target.TryGetTarget(out _));

    internal void PrepareTransients(int count, DomNodeIterator.MutationBudget budget)
    {
        var live = 0;
        foreach (var entry in transients)
        {
            budget.Consume();
            if (entry.Target.TryGetTarget(out _)) { live++; }
        }
        if (count > maxRegistrations - registrations.Count - live) { throw Limit(); }
        transients.EnsureCapacity(transients.Count + count);
    }

    internal void PublishTransient(WeakReference<DomNode> target, Registration registration)
        => transients.Add((target, registration));

    internal void PruneTransientsForCommit() => PruneDeadTransients();

    internal void Check(int addedRecords, long addedUnits)
    {
        if (addedRecords > maxRecords - records.Count || addedUnits > maxRetainedUnits - retainedUnits)
        { throw Limit(); }
    }

    internal void Prepare(int addedRecords, long addedUnits)
    {
        Check(addedRecords, addedUnits);
        records.EnsureCapacity(records.Count + addedRecords);
    }

    internal void Prepare(DomMutationRecord record)
    {
        var units = record.RetainedUnits;
        Check(1, units);
        records.EnsureCapacity(records.Count + 1);
    }

    internal void Publish(DomMutationRecord record)
    {
        records.Add(record);
        retainedUnits += record.RetainedUnits;
        Group?.Add(this, record.RetainedUnits);
    }

    private static DomMutationObserverLimitException Limit()
        => DomNodeIterator.ReportMutationFailure(new DomMutationObserverLimitException("DOM unified mutation observer limit exceeded."));

    internal sealed record Selection(bool Attributes, bool CharacterData, bool ChildList,
        bool AttributeOldValue, bool CharacterDataOldValue, bool Subtree, string[]? AttributeFilter)
    {
        internal bool MatchesAttribute(string name, DomNodeIterator.MutationBudget budget)
        {
            if (!Attributes) { return false; }
            if (AttributeFilter is null) { return true; }
            foreach (var candidate in AttributeFilter)
            {
                budget.Consume();
                if (candidate.Length == name.Length)
                {
                    for (var index = 0; index < candidate.Length; index++) { budget.Consume(); }
                }
                if (string.Equals(candidate, name, StringComparison.Ordinal)) { return true; }
            }
            return false;
        }
    }

    internal sealed class Registration(DomMutationObserver observer, Selection options, Registration? source = null)
    {
        internal WeakReference<DomMutationObserver> Observer { get; } = new(observer);
        internal Selection Options { get; set; } = options;
        internal Registration? Source { get; } = source;
    }

    internal static void MatchRegistrations(
        IEnumerable<DomNode> ancestors,
        Dictionary<DomNode, List<Registration>>? projected,
        DomMutationRecordType type,
        string? attributeName,
        DomNodeIterator.MutationBudget budget,
        Dictionary<DomMutationObserver, bool> matches)
    {
        var target = true;
        foreach (var node in ancestors)
        {
            budget.Consume();
            Match(node.MutationObservers);
            if (projected is not null && projected.TryGetValue(node, out var additions)) { Match(additions); }
            target = false;
        }

        void Match(List<Registration> registrations)
        {
            foreach (var registration in registrations)
            {
                budget.Consume();
                var options = registration.Options;
                if (!target && !options.Subtree) { continue; }
                if (!registration.Observer.TryGetTarget(out var observer)) { continue; }
                var selected = type switch
                {
                    DomMutationRecordType.Attributes => options.MatchesAttribute(attributeName!, budget),
                    DomMutationRecordType.CharacterData => options.CharacterData,
                    DomMutationRecordType.ChildList => options.ChildList,
                    _ => false
                };
                if (!selected) { continue; }
                var oldValue = type switch
                {
                    DomMutationRecordType.Attributes => options.AttributeOldValue,
                    DomMutationRecordType.CharacterData => options.CharacterDataOldValue,
                    _ => false
                };
                matches.TryGetValue(observer, out var existing);
                matches[observer] = existing || oldValue;
            }
        }
    }
}

/// <summary>A bounded registration, queue or retention limit was exceeded.</summary>
public sealed class DomMutationObserverLimitException(string message) : InvalidOperationException(message);
