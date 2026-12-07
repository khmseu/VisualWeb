namespace VisualWeb.Engine.Dom;

/// <summary>A bounded native-only observer of direct CharacterData changes.</summary>
/// <remarks>Spec: dom; <see href="https://dom.spec.whatwg.org/#queue-a-mutation-record"/>.
/// No callbacks, delivery, subtree observation, or other mutation types are supported.</remarks>
public sealed class DomCharacterDataObserver
{
    public const int RegistrationLimit = 64;
    public const int RecordLimit = 256;
    public const int RetainedCharacterLimit = 65536;
    private readonly Dictionary<DomCharacterData, Registration> registrations = [];
    private readonly List<DomCharacterDataRecord> records = [];
    private readonly int maxRegistrations;
    private readonly int maxRecords;
    private readonly int maxRetainedCharacters;
    private int retainedCharacters;

    public DomCharacterDataObserver(int maxRegistrations = RegistrationLimit, int maxRecords = RecordLimit,
        int maxRetainedCharacters = RetainedCharacterLimit)
    {
        if (maxRegistrations is < 0 or > RegistrationLimit) { throw new ArgumentOutOfRangeException(nameof(maxRegistrations)); }
        if (maxRecords is < 0 or > RecordLimit) { throw new ArgumentOutOfRangeException(nameof(maxRecords)); }
        if (maxRetainedCharacters is < 0 or > RetainedCharacterLimit) { throw new ArgumentOutOfRangeException(nameof(maxRetainedCharacters)); }
        this.maxRegistrations = maxRegistrations;
        this.maxRecords = maxRecords;
        this.maxRetainedCharacters = maxRetainedCharacters;
    }

    public void Observe(DomCharacterData target, bool includeOldValue = false)
        => ObserveCancellable(target, includeOldValue, default);

    public void ObserveCancellable(DomCharacterData target, bool includeOldValue, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(target);
        cancellationToken.ThrowIfCancellationRequested();
        if (registrations.TryGetValue(target, out var existing)) { existing.IncludeOldValue = includeOldValue; return; }
        if (registrations.Count >= maxRegistrations) { throw Limit(); }
        target.CharacterDataObservers.RemoveAll(registration => !registration.Observer.TryGetTarget(out _));
        if (target.CharacterDataObservers.Count >= RegistrationLimit) { throw Limit(); }
        var registration = new Registration(this, includeOldValue);
        registrations.EnsureCapacity(registrations.Count + 1);
        target.CharacterDataObservers.EnsureCapacity(target.CharacterDataObservers.Count + 1);
        cancellationToken.ThrowIfCancellationRequested();
        registrations.Add(target, registration);
        target.CharacterDataObservers.Add(registration);
    }

    public void Disconnect()
    {
        foreach (var (target, registration) in registrations) { target.CharacterDataObservers.Remove(registration); }
        registrations.Clear();
        records.Clear();
        retainedCharacters = 0;
    }

    public IReadOnlyList<DomCharacterDataRecord> TakeRecords() => TakeRecordsCancellable(default);

    public IReadOnlyList<DomCharacterDataRecord> TakeRecordsCancellable(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var result = Array.AsReadOnly(records.ToArray());
        cancellationToken.ThrowIfCancellationRequested();
        records.Clear();
        retainedCharacters = 0;
        return result;
    }

    internal void Check(int addedRecords, long addedCharacters)
    {
        if (addedRecords > maxRecords - records.Count || addedCharacters > maxRetainedCharacters - retainedCharacters)
        { throw Limit(); }
    }

    internal void Prepare(int addedRecords, long addedCharacters)
    {
        Check(addedRecords, addedCharacters);
        records.EnsureCapacity(records.Count + addedRecords);
    }

    internal void Publish(DomCharacterDataRecord record)
    {
        records.Add(record);
        retainedCharacters += record.OldValue?.Length ?? 0;
    }

    private static DomCharacterDataObserverLimitException Limit()
        => DomNodeIterator.ReportMutationFailure(new DomCharacterDataObserverLimitException("DOM CharacterData observer limit exceeded."));

    internal sealed class Registration(DomCharacterDataObserver observer, bool includeOldValue)
    {
        internal WeakReference<DomCharacterDataObserver> Observer { get; } = new(observer);
        internal bool IncludeOldValue { get; set; } = includeOldValue;
    }
}

/// <summary>One direct CharacterData change and its optional old value.</summary>
public sealed record DomCharacterDataRecord(DomCharacterData Target, string? OldValue);

/// <summary>A CharacterData observer registration or queue limit was exceeded.</summary>
public sealed class DomCharacterDataObserverLimitException(string message) : InvalidOperationException(message);
