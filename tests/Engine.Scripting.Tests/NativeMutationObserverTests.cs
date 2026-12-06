using VisualWeb.Engine.Dom;
using Xunit;

namespace VisualWeb.Engine.Scripting.Tests;

public sealed class NativeMutationObserverTests
{
    [Fact]
    public void CaughtSubtreeTransientQuotaFailureLatchesAndKeepsTree()
    {
        var document = new DomDocument();
        var html = document.CreateElement("html");
        var body = document.CreateElement("body");
        var child = document.CreateElement("div");
        document.AppendChild(html);
        html.AppendChild(body);
        body.AppendChild(child);
        var observer = new DomMutationObserver(maxRegistrations: 1);
        observer.ObserveWithOptions(body, new() { Attributes = true, Subtree = true });
        using var host = new V8ScriptHost(document: document);
        Assert.Throws<ScriptLimitException>(() => host.ExecuteClassic(
            "try { document.body.removeChild(document.body.firstChild); } catch (e) {}",
            TestContext.Current.CancellationToken));
        Assert.Same(body, child.ParentNode);
        Assert.Empty(observer.TakeRecords());
        Assert.Throws<InvalidOperationException>(() => host.Evaluate("1", TestContext.Current.CancellationToken));
    }

    [Fact]
    public void CaughtSubtreeAttributeQuotaFailureLatchesAndKeepsData()
    {
        var document = new DomDocument();
        var html = document.CreateElement("html");
        var body = document.CreateElement("body");
        var child = document.CreateElement("div");
        document.AppendChild(html);
        html.AppendChild(body);
        body.AppendChild(child);
        var observer = new DomMutationObserver(maxRecords: 0);
        observer.ObserveWithOptions(body, new() { Attributes = true, Subtree = true });
        using var host = new V8ScriptHost(document: document);
        Assert.Throws<ScriptLimitException>(() => host.ExecuteClassic(
            "try { document.body.firstChild.setAttribute('id', 'no'); } catch (e) {}",
            TestContext.Current.CancellationToken));
        Assert.Null(child.GetAttribute("id"));
        Assert.Empty(observer.TakeRecords());
        Assert.Throws<InvalidOperationException>(() => host.Evaluate("1", TestContext.Current.CancellationToken));
    }

    [Fact]
    public void FilteredScriptMutationSkipsQuotaButSelectedFailureStillLatches()
    {
        var document = new DomDocument();
        var root = document.CreateElement("html");
        var body = document.CreateElement("body");
        document.AppendChild(root);
        root.AppendChild(body);
        var observer = new DomMutationObserver(maxRecords: 0);
        observer.ObserveWithOptions(body, new DomMutationObserverOptions { Attributes = true, AttributeFilter = ["id"] });
        using var host = new V8ScriptHost(document: document);
        host.ExecuteClassic("document.body.setAttribute('title', 'ok');", TestContext.Current.CancellationToken);
        Assert.Equal("ok", body.GetAttribute("title"));
        Assert.Throws<ScriptLimitException>(() => host.ExecuteClassic(
            "try { document.body.setAttribute('id', 'no'); } catch (e) {}", TestContext.Current.CancellationToken));
        Assert.Null(body.GetAttribute("id"));
        Assert.Empty(observer.TakeRecords());
        Assert.Throws<InvalidOperationException>(() => host.Evaluate("1", TestContext.Current.CancellationToken));
    }

    [Fact]
    public void OneQueuePreservesAttributeCharacterDataAndChildListOrder()
    {
        var document = new DomDocument();
        var root = document.CreateElement("html");
        var body = document.CreateElement("body");
        var text = document.CreateTextNode("old");
        document.AppendChild(root);
        root.AppendChild(body);
        body.AppendChild(text);

        var observer = new DomMutationObserver();
        body.SetAttribute("id", "old");
        observer.Observe(body, includeOldValue: true);
        observer.Observe(text, includeOldValue: true);

        body.SetAttribute("id", "new");
        text.Data = "updated";
        body.AppendChild(document.CreateComment("added"));

        var records = observer.TakeRecords();
        Assert.Equal(
            [DomMutationRecordType.Attributes, DomMutationRecordType.CharacterData, DomMutationRecordType.ChildList],
            records.Select(record => record.Type));
        Assert.Equal("id", records[0].AttributeRecord?.AttributeName);
        Assert.Equal("old", records[0].AttributeRecord?.OldValue);
        Assert.Equal("old", records[1].CharacterDataRecord?.OldValue);
        Assert.Single(records[2].ChildListRecord!.AddedNodes);
    }

    [Fact]
    public void NormalizationPublishesInterleavedCharacterAndChildListJournalEntries()
    {
        var document = new DomDocument();
        var root = document.CreateElement("html");
        var body = document.CreateElement("body");
        var first = document.CreateTextNode("a");
        var empty = document.CreateTextNode("");
        var last = document.CreateTextNode("b");
        document.AppendChild(root);
        root.AppendChild(body);
        body.AppendChild(first);
        body.AppendChild(empty);
        body.AppendChild(last);

        var observer = new DomMutationObserver();
        observer.Observe(body);
        observer.Observe(first, includeOldValue: true);
        body.Normalize(cancellationToken: TestContext.Current.CancellationToken);

        var records = observer.TakeRecords();
        Assert.Equal(
            [DomMutationRecordType.CharacterData, DomMutationRecordType.ChildList, DomMutationRecordType.ChildList],
            records.Select(record => record.Type));
        Assert.Same(first, records[0].CharacterDataRecord?.Target);
        Assert.Equal("a", records[0].CharacterDataRecord?.OldValue);
        Assert.Same(empty, Assert.Single(records[1].ChildListRecord!.RemovedNodes));
        Assert.Same(last, Assert.Single(records[2].ChildListRecord!.RemovedNodes));
    }

    [Fact]
    public void NormalizationQuotaFailureDoesNotPublishTreeOrQueueChanges()
    {
        var document = new DomDocument();
        var root = document.CreateElement("html");
        var body = document.CreateElement("body");
        var first = document.CreateTextNode("a");
        var empty = document.CreateTextNode("");
        var last = document.CreateTextNode("b");
        document.AppendChild(root);
        root.AppendChild(body);
        body.AppendChild(first);
        body.AppendChild(empty);
        body.AppendChild(last);

        var observer = new DomMutationObserver(maxRecords: 2);
        observer.Observe(body);
        observer.Observe(first, includeOldValue: true);

        Assert.Throws<DomMutationObserverLimitException>(
            () => body.Normalize(cancellationToken: TestContext.Current.CancellationToken));

        Assert.Equal([first, empty, last], body.ChildNodes);
        Assert.Equal("a", first.Data);
        Assert.Empty(observer.TakeRecords());
    }

    [Fact]
    public void RangeDeletionPublishesCharacterDataRemovalCharacterDataInAlgorithmOrder()
    {
        var document = new DomDocument();
        var root = document.CreateElement("html");
        var body = document.CreateElement("body");
        var start = document.CreateTextNode("abc");
        var middle = document.CreateElement("span");
        var end = document.CreateTextNode("def");
        document.AppendChild(root);
        root.AppendChild(body);
        body.AppendChild(start);
        body.AppendChild(middle);
        body.AppendChild(end);

        var observer = new DomMutationObserver();
        observer.Observe(body);
        observer.Observe(start, includeOldValue: true);
        observer.Observe(end, includeOldValue: true);
        var range = document.CreateRange();
        range.SetStart(start, 1);
        range.SetEnd(end, 2);

        range.DeleteContents();

        var records = observer.TakeRecords();
        Assert.Equal(
            [DomMutationRecordType.CharacterData, DomMutationRecordType.ChildList, DomMutationRecordType.CharacterData],
            records.Select(record => record.Type));
        Assert.Same(start, records[0].CharacterDataRecord?.Target);
        Assert.Same(middle, Assert.Single(records[1].ChildListRecord!.RemovedNodes));
        Assert.Same(end, records[2].CharacterDataRecord?.Target);
        Assert.Equal("def", records[2].CharacterDataRecord?.OldValue);
    }

    [Fact]
    public void RangeTextInsertionQueuesSplitInsertionBeforeCharacterDataReplacement()
    {
        var document = new DomDocument();
        var root = document.CreateElement("html");
        var body = document.CreateElement("body");
        var text = document.CreateTextNode("abcd");
        var inserted = document.CreateComment("inserted");
        document.AppendChild(root);
        root.AppendChild(body);
        body.AppendChild(text);

        var observer = new DomMutationObserver();
        observer.Observe(body);
        observer.Observe(text, includeOldValue: true);
        var range = document.CreateRange();
        range.SetStart(text, 2);

        range.InsertNode(inserted);

        var records = observer.TakeRecords();
        Assert.Equal(
            [DomMutationRecordType.ChildList, DomMutationRecordType.CharacterData, DomMutationRecordType.ChildList],
            records.Select(record => record.Type));
        var suffix = Assert.IsType<DomText>(Assert.Single(records[0].ChildListRecord!.AddedNodes));
        Assert.Same(text, records[1].CharacterDataRecord?.Target);
        Assert.Equal("abcd", records[1].CharacterDataRecord?.OldValue);
        Assert.Same(inserted, Assert.Single(records[2].ChildListRecord!.AddedNodes));
        Assert.Equal("ab", text.Data);
        Assert.Equal("cd", suffix.Data);
    }

    [Fact]
    public void FragmentAndMoveRecordsShareTheSameOrderedQueue()
    {
        var document = new DomDocument();
        var root = document.CreateElement("html");
        var source = document.CreateElement("source");
        var destination = document.CreateElement("destination");
        var moving = document.CreateElement("moving");
        var fragment = document.CreateDocumentFragment();
        var fragmentChild = document.CreateElement("fragment-child");
        document.AppendChild(root);
        root.AppendChild(source);
        root.AppendChild(destination);
        source.AppendChild(moving);
        fragment.AppendChild(fragmentChild);

        var observer = new DomMutationObserver();
        observer.Observe(source);
        observer.Observe(destination);
        observer.Observe(fragment);

        destination.AppendChild(moving);
        destination.AppendChild(fragment);

        var records = observer.TakeRecords();
        Assert.Equal(
            [DomMutationRecordType.ChildList, DomMutationRecordType.ChildList,
                DomMutationRecordType.ChildList, DomMutationRecordType.ChildList],
            records.Select(record => record.Type));
        Assert.Same(source, records[0].Target);
        Assert.Same(destination, records[1].Target);
        Assert.Same(fragment, records[2].Target);
        Assert.Same(destination, records[3].Target);
        Assert.Same(moving, Assert.Single(records[0].ChildListRecord!.RemovedNodes));
        Assert.Same(moving, Assert.Single(records[1].ChildListRecord!.AddedNodes));
        Assert.Same(fragmentChild, Assert.Single(records[2].ChildListRecord!.RemovedNodes));
        Assert.Same(fragmentChild, Assert.Single(records[3].ChildListRecord!.AddedNodes));
    }

    [Fact]
    public void CaughtUnifiedQueueQuotaFailureLatchesScriptMutationWithoutPublishing()
    {
        var document = new DomDocument();
        var root = document.CreateElement("html");
        var body = document.CreateElement("body");
        document.AppendChild(root);
        root.AppendChild(body);
        var observer = new DomMutationObserver(maxRecords: 0);
        observer.Observe(body);
        using var host = new V8ScriptHost(document: document);

        Assert.Throws<ScriptLimitException>(() => host.ExecuteClassic(
            "try { document.body.appendChild(document.createElement('span')); } catch (e) {}",
            TestContext.Current.CancellationToken));

        Assert.Empty(body.ChildNodes);
        Assert.Empty(observer.TakeRecords());
        Assert.Throws<InvalidOperationException>(() => host.Evaluate("1", TestContext.Current.CancellationToken));
    }

    [Fact]
    public void CanceledDrainLeavesUnifiedRecordsQueued()
    {
        var document = new DomDocument();
        var element = document.CreateElement("div");
        var observer = new DomMutationObserver();
        observer.Observe(element);
        element.SetAttribute("title", "value");
        using var canceled = new CancellationTokenSource();
        canceled.Cancel();

        Assert.Throws<OperationCanceledException>(() => observer.TakeRecordsCancellable(canceled.Token));
        Assert.Equal("title", Assert.Single(observer.TakeRecords()).AttributeRecord?.AttributeName);
    }

    [Fact]
    public void AttributeQuotaFailureDoesNotChangeStorageOrPublishAnyRecord()
    {
        var element = new DomDocument().CreateElement("div");
        var observer = new DomMutationObserver(maxRetainedUnits: 0);
        observer.Observe(element, includeOldValue: true);

        Assert.Throws<DomMutationObserverLimitException>(() => element.SetAttribute("title", "value"));

        Assert.Null(element.GetAttribute("title"));
        Assert.Empty(observer.TakeRecords());
    }
}
