namespace VisualWeb.Engine.Dom;

/// <summary>A bounded, native-only observer of direct child-list mutations.</summary>
/// <remarks>
/// Spec: dom; <see href="https://dom.spec.whatwg.org/#mutation-observers"/>.
/// This facility is not the script <c>MutationObserver</c> API: it has no filters,
/// subtree observation, callbacks, delivery or microtasks.
/// </remarks>
public sealed class DomChildListObserver
{
    public const int RegistrationLimit = 64;
    public const int RecordLimit = 256;
    public const int RetainedNodeLimit = 65536;

    private readonly Dictionary<DomNode, Registration> registrations = [];
    private readonly List<DomChildListRecord> records = [];
    private readonly int maxRegistrations;
    private readonly int maxRecords;
    private readonly int maxRetainedNodes;
    private long retainedNodes;

    public DomChildListObserver(int maxRegistrations = RegistrationLimit, int maxRecords = RecordLimit,
        int maxRetainedNodes = RetainedNodeLimit)
    {
        if (maxRegistrations is < 0 or > RegistrationLimit) { throw new ArgumentOutOfRangeException(nameof(maxRegistrations)); }
        if (maxRecords is < 0 or > RecordLimit) { throw new ArgumentOutOfRangeException(nameof(maxRecords)); }
        if (maxRetainedNodes is < 0 or > RetainedNodeLimit) { throw new ArgumentOutOfRangeException(nameof(maxRetainedNodes)); }
        this.maxRegistrations = maxRegistrations;
        this.maxRecords = maxRecords;
        this.maxRetainedNodes = maxRetainedNodes;
    }

    /// <summary>Observe direct child-list changes to <paramref name="target"/>.</summary>
    /// <remarks>Spec: dom; <see href="https://dom.spec.whatwg.org/#dom-mutationobserver-observe"/>.</remarks>
    public void Observe(DomNode target) => ObserveCancellable(target, default);

    /// <summary>Register with cancellation checked before registration writes.</summary>
    public void ObserveCancellable(DomNode target, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(target);
        cancellationToken.ThrowIfCancellationRequested();
        if (registrations.ContainsKey(target)) { return; }
        if (registrations.Count >= maxRegistrations) { throw Limit(); }
        target.PruneChildListObservers();
        if (target.ChildListObservers.Count >= RegistrationLimit) { throw Limit(); }

        var registration = new Registration(this);
        registrations.EnsureCapacity(registrations.Count + 1);
        target.ChildListObservers.EnsureCapacity(target.ChildListObservers.Count + 1);
        cancellationToken.ThrowIfCancellationRequested();
        registrations.Add(target, registration);
        target.ChildListObservers.Add(registration);
    }

    /// <summary>Remove registrations and discard queued records.</summary>
    public void Disconnect()
    {
        foreach (var (target, registration) in registrations)
        {
            target.ChildListObservers.Remove(registration);
        }
        registrations.Clear();
        records.Clear();
        retainedNodes = 0;
    }

    /// <summary>Return and clear a stable snapshot of queued records.</summary>
    public IReadOnlyList<DomChildListRecord> TakeRecords() => TakeRecordsCancellable(default);

    /// <summary>Drain queued records with cancellation checked before clearing them.</summary>
    public IReadOnlyList<DomChildListRecord> TakeRecordsCancellable(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var result = Array.AsReadOnly(records.ToArray());
        cancellationToken.ThrowIfCancellationRequested();
        records.Clear();
        retainedNodes = 0;
        return result;
    }

    internal void Check(int addedRecords, long addedNodes)
    {
        if (addedRecords > maxRecords - records.Count || addedNodes > maxRetainedNodes - retainedNodes)
        {
            throw Limit();
        }
    }

    internal void Prepare(int addedRecords, long addedNodes)
    {
        Check(addedRecords, addedNodes);
        records.EnsureCapacity(records.Count + addedRecords);
    }

    internal void Publish(DomChildListRecord record)
    {
        records.Add(record);
        retainedNodes += record.RetainedNodeCount;
    }

    private static DomChildListObserverLimitException Limit()
        => DomNodeIterator.ReportMutationFailure(new DomChildListObserverLimitException("DOM child-list observer limit exceeded."));

    internal sealed class Registration(DomChildListObserver observer)
    {
        internal WeakReference<DomChildListObserver> Observer { get; } = new(observer);
    }
}

/// <summary>One direct child-list mutation and its logical tree snapshot.</summary>
public sealed record DomChildListRecord(
    DomNode Target,
    IReadOnlyList<DomNode> AddedNodes,
    IReadOnlyList<DomNode> RemovedNodes,
    DomNode? PreviousSibling,
    DomNode? NextSibling)
{
    internal long RetainedNodeCount => 1L + AddedNodes.Count + RemovedNodes.Count
        + (PreviousSibling is null ? 0 : 1) + (NextSibling is null ? 0 : 1);
}

/// <summary>A child-list observer registration, queue or retention limit was exceeded.</summary>
public sealed class DomChildListObserverLimitException(string message) : InvalidOperationException(message);
