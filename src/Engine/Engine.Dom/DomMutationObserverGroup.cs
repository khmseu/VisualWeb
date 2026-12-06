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
    internal PublicationScope BeginPublicationScope(bool allowed)
    {
        CheckActive();
        return currentScope = new PublicationScope(this, currentScope, allowed);
    }

    /// <summary>A synchronous publication preflight and primitive dirty-index collector.</summary>
    internal sealed class PublicationScope : IDisposable
    {
        private readonly DomMutationObserverGroup owner;
        private readonly PublicationScope? previous;
        internal bool Allowed { get; }
        internal bool[] Published { get; } = new bool[ObserverLimit];
        internal PublicationScope(DomMutationObserverGroup owner, PublicationScope? previous, bool allowed)
        { this.owner = owner; this.previous = previous; Allowed = allowed; }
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
        => new("DOM shared mutation observer limit exceeded.");

    /// <summary>Disconnect every owned observer and release retained records.</summary>
    public void Dispose()
    {
        if (disposed) { return; }
        disposed = true;
        foreach (var observer in observers) { observer.Disconnect(); }
        observers.Clear();
    }
}
