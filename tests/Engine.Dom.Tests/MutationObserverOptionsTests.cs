using VisualWeb.Engine.Dom;
using Xunit;

namespace VisualWeb.Engine.Dom.Tests;

public sealed class MutationObserverOptionsTests
{
    [Fact]
    public void SelectionAndCopiedCaseSensitiveFilterPreserveQueueOrder()
    {
        var document = new DomDocument();
        var element = document.CreateElement("div");
        var text = document.CreateTextNode("a");
        var filter = new[] { "title", "ID" };
        var observer = new DomMutationObserver();
        observer.ObserveWithOptions(element, new DomMutationObserverOptions { Attributes = true, ChildList = true, AttributeFilter = filter });
        observer.ObserveWithOptions(text, new DomMutationObserverOptions { CharacterData = true });
        filter[0] = "other";

        element.SetAttribute("TITLE", "one");
        element.SetAttribute("id", "ignored");
        text.Data = "b";
        element.AppendChild(text);

        var records = observer.TakeRecords();
        Assert.Equal([DomMutationRecordType.Attributes, DomMutationRecordType.CharacterData, DomMutationRecordType.ChildList],
            records.Select(record => record.Type));
        Assert.Equal("title", records[0].AttributeRecord!.AttributeName);
    }

    [Fact]
    public void EmptyFilterAndUnselectedKindsDoNotConsumeQuota()
    {
        var document = new DomDocument();
        var element = document.CreateElement("div");
        var text = document.CreateTextNode("a");
        var observer = new DomMutationObserver(maxRecords: 0, maxRetainedUnits: 0);
        observer.ObserveWithOptions(element, new DomMutationObserverOptions { Attributes = true, AttributeFilter = [] });
        observer.ObserveWithOptions(text, new DomMutationObserverOptions { ChildList = true });
        element.SetAttribute("id", "x");
        element.AppendChild(text);
        text.Data = "b";
        Assert.Empty(observer.TakeRecords());
    }

    [Fact]
    public void OldValueSettingsAreIndependentPerRegistration()
    {
        var document = new DomDocument();
        var element = document.CreateElement("div");
        var text = document.CreateTextNode("before");
        element.SetAttribute("id", "before");
        var observer = new DomMutationObserver();
        observer.ObserveWithOptions(element, new DomMutationObserverOptions { Attributes = true, AttributeOldValue = true });
        observer.ObserveWithOptions(text, new DomMutationObserverOptions { CharacterData = true });
        element.SetAttribute("id", "after");
        text.Data = "after";
        var records = observer.TakeRecords();
        Assert.Equal("before", records[0].AttributeRecord!.OldValue);
        Assert.Null(records[1].CharacterDataRecord!.OldValue);

        observer.ObserveWithOptions(element, new DomMutationObserverOptions { Attributes = true });
        observer.ObserveWithOptions(text, new DomMutationObserverOptions { CharacterData = true, CharacterDataOldValue = true });
        element.SetAttribute("id", "last");
        text.Data = "last";
        records = observer.TakeRecords();
        Assert.Null(records[0].AttributeRecord!.OldValue);
        Assert.Equal("after", records[1].CharacterDataRecord!.OldValue);
    }

    [Fact]
    public void ReobserveReplacesOptionsWithoutDiscardingQueuedRecords()
    {
        var element = new DomDocument().CreateElement("div");
        var observer = new DomMutationObserver();
        observer.ObserveWithOptions(element, new DomMutationObserverOptions { Attributes = true, AttributeFilter = ["id"] });
        element.SetAttribute("id", "one");
        observer.ObserveWithOptions(element, new DomMutationObserverOptions { Attributes = true, AttributeFilter = ["title"] });
        element.SetAttribute("id", "two");
        element.SetAttribute("title", "three");
        Assert.Equal(["id", "title"], observer.TakeRecords().Select(r => r.AttributeRecord!.AttributeName));
    }

    [Fact]
    public void InvalidAndCancelledUpdatesPreserveExistingOptionsAndQueue()
    {
        var element = new DomDocument().CreateElement("div");
        var observer = new DomMutationObserver();
        observer.ObserveWithOptions(element, new DomMutationObserverOptions { Attributes = true, AttributeFilter = ["id"] });
        element.SetAttribute("id", "first");
        Assert.Throws<ArgumentException>(() => observer.ObserveWithOptions(element, new DomMutationObserverOptions()));
        Assert.Throws<ArgumentException>(() => observer.ObserveWithOptions(element, new DomMutationObserverOptions { ChildList = true, AttributeFilter = [] }));
        Assert.Throws<ArgumentException>(() => observer.ObserveWithOptions(element, new DomMutationObserverOptions { ChildList = true, CharacterDataOldValue = true }));
        Assert.Throws<ArgumentException>(() => observer.ObserveWithOptions(element, new DomMutationObserverOptions { ChildList = true, AttributeOldValue = true }));
        Assert.Throws<ArgumentException>(() => observer.ObserveWithOptions(element, new DomMutationObserverOptions { Attributes = true, AttributeFilter = [null!] }));
        Assert.Throws<DomMutationObserverLimitException>(() => observer.ObserveWithOptions(element,
            new DomMutationObserverOptions { Attributes = true, AttributeFilter = [new string('a', DomMutationObserver.AttributeFilterCharacterLimit + 1)] }));
        Assert.Throws<DomMutationObserverLimitException>(() => observer.ObserveWithOptions(element,
            new DomMutationObserverOptions { Attributes = true, AttributeFilter = new string[DomMutationObserver.AttributeFilterCountLimit + 1] }));
        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();
        Assert.Throws<OperationCanceledException>(() => observer.ObserveWithOptionsCancellable(element,
            new DomMutationObserverOptions { ChildList = true }, cancelled.Token));
        element.SetAttribute("id", "second");
        Assert.Equal(2, observer.TakeRecords().Count);
    }

    [Fact]
    public void SelectedQuotaFailureIsAtomicAcrossObservers()
    {
        var element = new DomDocument().CreateElement("div");
        var selected = new DomMutationObserver();
        var limited = new DomMutationObserver(maxRecords: 0);
        selected.ObserveWithOptions(element, new DomMutationObserverOptions { Attributes = true });
        limited.ObserveWithOptions(element, new DomMutationObserverOptions { Attributes = true, AttributeFilter = ["id"] });
        element.SetAttribute("title", "allowed");
        Assert.Single(selected.TakeRecords());
        Assert.Throws<DomMutationObserverLimitException>(() => element.SetAttribute("id", "blocked"));
        Assert.Null(element.GetAttribute("id"));
        Assert.Empty(selected.TakeRecords());
        Assert.Empty(limited.TakeRecords());
    }

    [Fact]
    public void JournalSelectionPreservesOrderAndQuotaFailureLeavesAllUnchanged()
    {
        var document = new DomDocument();
        var element = document.CreateElement("div");
        var text = document.CreateTextNode("a");
        var empty = document.CreateTextNode("");
        var last = document.CreateTextNode("b");
        element.AppendChild(text);
        element.AppendChild(empty);
        element.AppendChild(last);
        var selected = new DomMutationObserver();
        selected.ObserveWithOptions(element, new DomMutationObserverOptions { ChildList = true });
        selected.ObserveWithOptions(text, new DomMutationObserverOptions { CharacterData = true, CharacterDataOldValue = true });
        var limited = new DomMutationObserver(maxRecords: 1);
        limited.ObserveWithOptions(element, new DomMutationObserverOptions { ChildList = true });
        Assert.Throws<DomMutationObserverLimitException>(() => element.Normalize(cancellationToken: TestContext.Current.CancellationToken));
        Assert.Equal([text, empty, last], element.ChildNodes);
        Assert.Equal("a", text.Data);
        Assert.Empty(selected.TakeRecords());
        Assert.Empty(limited.TakeRecords());
        limited.Disconnect();
        element.Normalize(cancellationToken: TestContext.Current.CancellationToken);
        var records = selected.TakeRecords();
        Assert.Equal([DomMutationRecordType.CharacterData, DomMutationRecordType.ChildList, DomMutationRecordType.ChildList],
            records.Select(record => record.Type));
        Assert.Equal("a", records[0].CharacterDataRecord!.OldValue);
    }

    [Fact]
    public void ExactFilterBoundsAndLegacyDefaultLiteralRemainSupported()
    {
        var element = new DomDocument().CreateElement("div");
        var observer = new DomMutationObserver();
        observer.Observe(element, default);
        var names = Enumerable.Repeat("", DomMutationObserver.AttributeFilterCountLimit).ToArray();
        names[0] = new string('x', DomMutationObserver.AttributeFilterCharacterLimit);
        observer.ObserveWithOptions(element, new DomMutationObserverOptions { Attributes = true, AttributeFilter = names });
        element.SetAttribute("id", "ignored");
        Assert.Empty(observer.TakeRecords());
    }
}
