namespace VisualWeb.Engine.Dom;

/// <summary>Mutation record categories supported by the native direct-target queue.</summary>
/// <remarks>Spec: dom; <see href="https://dom.spec.whatwg.org/#interface-mutationrecord"/>.</remarks>
public enum DomMutationRecordType
{
    Attributes,
    CharacterData,
    ChildList
}

/// <summary>A direct-target mutation record in the native mutation queue.</summary>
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
            + (AttributeRecord.OldValue?.Length ?? 0),
        DomMutationRecordType.CharacterData => 1L + (CharacterDataRecord!.OldValue?.Length ?? 0),
        DomMutationRecordType.ChildList => ChildListRecord!.RetainedNodeCount,
        _ => throw new InvalidOperationException("Unknown native mutation record type.")
    };

    internal static DomMutationRecord From(DomAttributeRecord record) => new(record);
    internal static DomMutationRecord From(DomCharacterDataRecord record) => new(record);
    internal static DomMutationRecord From(DomChildListRecord record) => new(record);
}

/// <summary>
/// Bounded native-only observation of direct attribute, CharacterData and child-list
/// changes, returned in the order their logical mutation records are queued.
/// </summary>
/// <remarks>
/// Spec: dom; <see href="https://dom.spec.whatwg.org/#queue-a-mutation-record"/>.
/// This is not the script <c>MutationObserver</c> API: it has no callbacks, delivery,
/// filters, subtree observation or microtasks.
/// </remarks>
public sealed class DomMutationObserver
{
    public const int RegistrationLimit = 64;
    public const int RecordLimit = 256;
    public const int RetainedUnitLimit = 65536;

    private readonly Dictionary<DomNode, Registration> registrations = [];
    private readonly List<DomMutationRecord> records = [];
    private readonly int maxRegistrations;
    private readonly int maxRecords;
    private readonly int maxRetainedUnits;
    private long retainedUnits;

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

    /// <summary>Observe direct mutations to a target; old values are opt-in for attributes and CharacterData.</summary>
    /// <remarks>Spec: dom; <see href="https://dom.spec.whatwg.org/#dom-mutationobserver-observe"/>.</remarks>
    public void Observe(DomNode target, bool includeOldValue = false)
        => ObserveCancellable(target, includeOldValue, default);

    /// <summary>Register with cancellation checked before registration writes.</summary>
    public void ObserveCancellable(DomNode target, bool includeOldValue, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(target);
        cancellationToken.ThrowIfCancellationRequested();
        if (registrations.TryGetValue(target, out var existing))
        {
            existing.IncludeOldValue = includeOldValue;
            return;
        }
        if (registrations.Count >= maxRegistrations) { throw Limit(); }
        target.PruneMutationObservers();
        if (target.MutationObservers.Count >= RegistrationLimit) { throw Limit(); }

        var registration = new Registration(this, includeOldValue);
        registrations.EnsureCapacity(registrations.Count + 1);
        target.MutationObservers.EnsureCapacity(target.MutationObservers.Count + 1);
        cancellationToken.ThrowIfCancellationRequested();
        registrations.Add(target, registration);
        target.MutationObservers.Add(registration);
    }

    /// <summary>Remove registrations and discard queued records.</summary>
    public void Disconnect()
    {
        foreach (var (target, registration) in registrations) { target.MutationObservers.Remove(registration); }
        registrations.Clear();
        records.Clear();
        retainedUnits = 0;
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
        retainedUnits = 0;
        return result;
    }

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
    }

    private static DomMutationObserverLimitException Limit()
        => new("DOM unified mutation observer limit exceeded.");

    internal sealed class Registration(DomMutationObserver observer, bool includeOldValue)
    {
        internal WeakReference<DomMutationObserver> Observer { get; } = new(observer);
        internal bool IncludeOldValue { get; set; } = includeOldValue;
    }
}

/// <summary>A bounded registration, queue or retention limit was exceeded.</summary>
public sealed class DomMutationObserverLimitException(string message) : InvalidOperationException(message);
