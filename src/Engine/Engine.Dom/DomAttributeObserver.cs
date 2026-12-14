namespace VisualWeb.Engine.Dom;

/// <summary>A bounded, native-only observer of direct attribute changes on registered elements.</summary>
/// <remarks>Spec: dom; <see href="https://dom.spec.whatwg.org/#queue-a-mutation-record"/>.
/// This is not MutationObserver: no callbacks, delivery, filters, subtree or other mutation types.</remarks>
public sealed class DomAttributeObserver
{
    public const int RegistrationLimit = 64;
    public const int RecordLimit = 256;
    public const int RetainedCharacterLimit = 65536;
    private readonly Dictionary<DomElement, Registration> registrations = [];
    private readonly List<DomAttributeRecord> records = [];
    private readonly int maxRegistrations;
    private readonly int maxRecords;
    private readonly int maxRetainedCharacters;
    private int retainedCharacters;

    public DomAttributeObserver(int maxRegistrations = RegistrationLimit, int maxRecords = RecordLimit,
        int maxRetainedCharacters = RetainedCharacterLimit)
    {
        if (maxRegistrations is < 0 or > RegistrationLimit) { throw new ArgumentOutOfRangeException(nameof(maxRegistrations)); }
        if (maxRecords is < 0 or > RecordLimit) { throw new ArgumentOutOfRangeException(nameof(maxRecords)); }
        if (maxRetainedCharacters is < 0 or > RetainedCharacterLimit) { throw new ArgumentOutOfRangeException(nameof(maxRetainedCharacters)); }
        this.maxRegistrations = maxRegistrations;
        this.maxRecords = maxRecords;
        this.maxRetainedCharacters = maxRetainedCharacters;
    }

    public void Observe(DomElement target, bool includeOldValue = false)
        => ObserveCancellable(target, includeOldValue, default);

    public void ObserveCancellable(DomElement target, bool includeOldValue, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(target);
        cancellationToken.ThrowIfCancellationRequested();
        if (registrations.TryGetValue(target, out var existing))
        {
            existing.IncludeOldValue = includeOldValue;
            return;
        }
        if (registrations.Count >= maxRegistrations) { throw Limit(); }
        target.PruneAttributeObservers();
        if (target.AttributeObservers.Count >= RegistrationLimit) { throw Limit(); }
        var registration = new Registration(this, includeOldValue);
        registrations.EnsureCapacity(registrations.Count + 1);
        target.AttributeObservers.EnsureCapacity(target.AttributeObservers.Count + 1);
        cancellationToken.ThrowIfCancellationRequested();
        registrations.Add(target, registration);
        target.AttributeObservers.Add(registration);
    }

    /// <summary>Remove registrations and discard queued records.</summary>
    public void Disconnect()
    {
        foreach (var (target, registration) in registrations) { target.AttributeObservers.Remove(registration); }
        registrations.Clear();
        records.Clear();
        retainedCharacters = 0;
    }

    /// <summary>Return and clear a stable snapshot of queued records.</summary>
    public IReadOnlyList<DomAttributeRecord> TakeRecords() => TakeRecordsCancellable(default);

    public IReadOnlyList<DomAttributeRecord> TakeRecordsCancellable(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var result = Array.AsReadOnly(records.ToArray());
        cancellationToken.ThrowIfCancellationRequested();
        records.Clear();
        retainedCharacters = 0;
        return result;
    }

    internal DomAttributeRecord Prepare(DomElement target, DomAttributeIdentity identity, string? oldValue)
    {
        var characters = (long)identity.LocalName.Length + (identity.NamespaceUri?.Length ?? 0) + (oldValue?.Length ?? 0);
        if (records.Count >= maxRecords || characters > maxRetainedCharacters - retainedCharacters) { throw Limit(); }
        var record = new DomAttributeRecord(target, identity, oldValue);
        records.EnsureCapacity(records.Count + 1);
        return record;
    }

    internal void Publish(DomAttributeRecord record)
    {
        records.Add(record);
        retainedCharacters += record.AttributeName.Length + (record.AttributeNamespace?.Length ?? 0)
            + (record.OldValue?.Length ?? 0);
    }

    internal static DomAttributeObserverLimitException Limit()
        => DomNodeIterator.ReportMutationFailure(new DomAttributeObserverLimitException("DOM attribute observer limit exceeded."));

    internal sealed class Registration(DomAttributeObserver observer, bool includeOldValue)
    {
        internal WeakReference<DomAttributeObserver> Observer { get; } = new(observer);
        internal bool IncludeOldValue { get; set; } = includeOldValue;
    }
}

/// <summary>One direct attribute change.</summary>
public sealed record DomAttributeRecord(DomElement Target, string AttributeName, string? OldValue)
{
    internal DomAttributeRecord(DomElement target, DomAttributeIdentity identity, string? oldValue)
        : this(target, identity.LocalName, oldValue) => AttributeNamespace = identity.NamespaceUri;

    public string? AttributeNamespace { get; private init; }
}

/// <summary>A bounded attribute-observer registration or queue limit was exceeded.</summary>
public sealed class DomAttributeObserverLimitException(string message) : InvalidOperationException(message);
