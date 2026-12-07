namespace VisualWeb.Engine.Dom;

/// <summary>Shared native queue retention budget for a bounded set of observers.</summary>
/// <remarks>
/// Spec: dom; <see href="https://dom.spec.whatwg.org/#mutation-observers"/>.
/// This native helper does not schedule notifications or expose script callbacks.
/// Observers remain owned by the group until it is disposed.
/// </remarks>
public sealed class DomMutationObserverGroup : IDisposable
{
    public const int ObserverLimit = 64;

    private readonly List<DomMutationObserver> observers = [];
    private readonly int maxRetainedUnits;
    private long retainedUnits;
    private bool disposed;
    private PublicationScope? currentScope;

    public DomMutationObserverGroup(int maxRetainedUnits = DomMutationObserver.RetainedUnitLimit)
    {
        if (maxRetainedUnits is < 0 or > DomMutationObserver.RetainedUnitLimit)
        { throw new ArgumentOutOfRangeException(nameof(maxRetainedUnits)); }
        this.maxRetainedUnits = maxRetainedUnits;
    }

    /// <summary>Create an observer retained for the lifetime of this group.</summary>
    public DomMutationObserver CreateObserver()
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        if (observers.Count == ObserverLimit) { throw Limit(); }
        var observer = new DomMutationObserver(this);
        observers.Add(observer);
        return observer;
    }

    internal static void CheckShared(IEnumerable<(DomMutationObserver Observer, long Units)> additions)
    {
        Dictionary<DomMutationObserverGroup, long>? totals = null;
        foreach (var (observer, units) in additions)
        {
            if (observer.Group is not { } group) { continue; }
            totals ??= [];
            totals.TryGetValue(group, out var current);
            totals[group] = checked(current + units);
        }
        if (totals is null) { return; }
        foreach (var (group, units) in totals)
        {
            if (group.currentScope is { Allowed: false }) { throw Limit(); }
            if (units > group.maxRetainedUnits - group.retainedUnits) { throw Limit(); }
        }
    }

    internal void Add(DomMutationObserver observer, long units)
    {
        retainedUnits += units;
        if (currentScope is { } scope) { scope.Published[observers.IndexOf(observer)] = true; }
    }

    /// <summary>Scope publication to a caller-provided scheduling availability decision.</summary>
    /// <remarks>Unscoped native operations retain their original behavior. Scopes are synchronous and nestable.</remarks>
    internal PublicationScope BeginPublicationScope(bool allowed,
        Func<IEnumerable<DomMutationRecord>, Func<DomNode, DomDocument>, Action>? prepareRecords = null)
    {
        CheckActive();
        return currentScope = new PublicationScope(this, currentScope, allowed, prepareRecords);
    }

    // Stage each complete plan before any managed identity/storage commit.
    // These private hooks never invoke observer callbacks or enter JavaScript.
    internal static Action[] PreparePublication(IEnumerable<(DomMutationObserver Observer, DomMutationRecord Record)> records,
        Func<DomNode, DomDocument>? projectedDocument = null, bool validateQueuedRecords = false)
    {
        var pending = records.Where(entry => entry.Observer.Group?.currentScope?.PrepareRecords is not null)
            .ToLookup(entry => entry.Observer.Group!);
        var groups = pending.Select(group => group.Key).ToList();
        if (validateQueuedRecords && DomNodeIterator.ActiveMutationObserverGroup is { } active
            && active.currentScope?.PrepareRecords is not null && !groups.Contains(active))
        { groups.Add(active); }
        var commits = new List<Action>();
        foreach (var group in groups)
        {
            var candidates = pending[group].Select(entry => entry.Record);
            if (validateQueuedRecords) { candidates = group.QueuedRecords().Concat(candidates); }
            commits.Add(group.currentScope!.PrepareRecords!(candidates,
                projectedDocument ?? (node => node.NodeDocument)));
        }
        return commits.ToArray();
    }

    private IEnumerable<DomMutationRecord> QueuedRecords()
    {
        var budget = new DomNodeIterator.MutationBudget();
        foreach (var observer in observers)
        {
            budget.Consume();
            foreach (var record in observer.SnapshotRecords())
            {
                budget.Consume();
                yield return record;
            }
        }
    }

    /// <summary>A synchronous publication preflight and primitive dirty-index collector.</summary>
    internal sealed class PublicationScope : IDisposable
    {
        private readonly DomMutationObserverGroup owner;
        private readonly PublicationScope? previous;
        internal bool Allowed { get; }
        internal Func<IEnumerable<DomMutationRecord>, Func<DomNode, DomDocument>, Action>? PrepareRecords { get; }
        internal bool[] Published { get; } = new bool[ObserverLimit];
        internal PublicationScope(DomMutationObserverGroup owner, PublicationScope? previous, bool allowed,
            Func<IEnumerable<DomMutationRecord>, Func<DomNode, DomDocument>, Action>? prepareRecords)
        { this.owner = owner; this.previous = previous; Allowed = allowed; PrepareRecords = prepareRecords; }
        public string PublishedIndices()
            => string.Join(',', Enumerable.Range(0, Published.Length).Where(index => Published[index]));
        public void Dispose()
        {
            if (!ReferenceEquals(owner.currentScope, this)) { throw new InvalidOperationException("Publication scopes must be nested."); }
            owner.currentScope = previous;
        }
    }
    internal void Release(long units) => retainedUnits -= units;
    internal void CheckActive() => ObjectDisposedException.ThrowIf(disposed, this);

    private static DomMutationObserverLimitException Limit()
        => DomNodeIterator.ReportMutationFailure(new DomMutationObserverLimitException("DOM shared mutation observer limit exceeded."));

    /// <summary>Disconnect every owned observer and release retained records.</summary>
    public void Dispose()
    {
        if (disposed) { return; }
        disposed = true;
        foreach (var observer in observers) { observer.Disconnect(); }
        observers.Clear();
    }
}
