namespace VisualWeb.Engine.Dom;

public abstract partial class DomNode
{
    // A synchronous, renderer-local projection. All scans, repairs and transfers
    // happen before writes; publication writes contain no callbacks or cancellation points.
    internal sealed class MutationPlan
    {
        internal DomNodeIterator.MutationBudget Budget { get; }
        private readonly Dictionary<DomNode, DomProjectedChildList> children = [];
        private readonly Dictionary<DomNode, List<DomNode>> appended = [];
        private readonly Dictionary<DomNode, DomNode?> parents = [];
        private readonly Dictionary<DomNode, DomDocument> documents = [];
        private readonly Dictionary<DomDocument, DomNodeIterator.RegistryPlan> registries = [];
        private readonly Dictionary<DomDocument, DomRangeRegistryPlan> rangeRegistries = [];
        private readonly List<(DomCharacterData Node, string Data)> textUpdates = [];
        private readonly Dictionary<DomCharacterData, string> projectedData = [];
        private readonly List<(DomCharacterDataObserver Observer, DomCharacterDataRecord Record)> observerRecords = [];
        private readonly Dictionary<DomCharacterDataObserver, (int Count, long Characters)> observerTotals = [];
        private readonly List<(DomChildListObserver Observer, DomChildListRecord Record)> childListObserverRecords = [];
        private readonly Dictionary<DomChildListObserver, (int Count, long Nodes)> childListObserverTotals = [];
        private readonly List<(DomMutationObserver Observer, DomMutationRecord Record)> mutationObserverRecords = [];
        private readonly Dictionary<DomMutationObserver, (int Count, long Units)> mutationObserverTotals = [];
        private readonly Dictionary<DomNode, List<DomMutationObserver.Registration>> projectedTransients = [];
        private readonly Dictionary<DomMutationObserver, int> transientTotals = [];
        private readonly List<(DomNode Node, DomMutationObserver Observer, DomMutationObserver.Registration Registration, WeakReference<DomNode> Target)> transientRegistrations = [];

        internal DomMutationJournal Journal { get; }

        internal MutationPlan(CancellationToken cancellation = default)
        {
            Budget = new(cancellation);
            Journal = new(Budget);
        }

        internal void Charge(int count)
        {
            for (var index = 0; index < count; index++) { Budget.Consume(); }
        }

        internal DomProjectedChildList Children(DomNode node)
        {
            Budget.Consume();
            if (!children.TryGetValue(node, out var list))
            {
                list = new();
                foreach (var child in node.children)
                {
                    Budget.Consume();
                    list.Add(child);
                }
                if (appended.Remove(node, out var additions))
                {
                    foreach (var child in additions) { Budget.Consume(); list.Add(child); }
                }
                children.Add(node, list);
            }
            return list;
        }

        internal DomNode? Parent(DomNode node)
        {
            Budget.Consume();
            return parents.TryGetValue(node, out var parent) ? parent : node.ParentNode;
        }

        internal DomDocument Document(DomNode node)
        {
            Budget.Consume();
            return documents.TryGetValue(node, out var document) ? document : node.NodeDocument;
        }

        internal bool IsAncestor(DomNode ancestor, DomNode node)
        {
            for (DomNode? current = node; current is not null; current = Parent(current))
            {
                Budget.Consume();
                if (current == ancestor) { return true; }
            }
            return false;
        }

        internal int Index(IReadOnlyList<DomNode> list, DomNode node)
        {
            for (var index = 0; index < list.Count; index++)
            {
                Budget.Consume();
                if (list[index] == node) { return index; }
            }
            return -1;
        }

        internal DomNode? Sibling(DomNode node, bool next)
        {
            if (Parent(node) is not { } parent) { return null; }
            var list = Children(parent);
            var index = Index(list, node) + (next ? 1 : -1);
            return index >= 0 && index < list.Count ? list[index] : null;
        }

        private DomNodeIterator.RegistryPlan Registry(DomDocument document)
        {
            Budget.Consume();
            if (!registries.TryGetValue(document, out var registry))
            {
                registry = document.NodeIterators.Preflight(Budget);
                registries.Add(document, registry);
            }
            return registry;
        }

        private DomRangeRegistryPlan RangeRegistry(DomDocument document)
        {
            Budget.Consume();
            if (!rangeRegistries.TryGetValue(document, out var registry))
            {
                registry = document.Ranges.Preflight(document, Budget);
                rangeRegistries.Add(document, registry);
            }
            return registry;
        }

        internal void Register(DomRange range, DomDocument document)
            => RangeRegistry(document).Add(range, Budget);

        internal void SetBoundary(DomRange range, DomNode node, int offset, bool start)
        {
            var oldRegistry = RangeRegistry(range.RegisteredDocument);
            var state = oldRegistry.Get(range, Budget);
            state.SetBoundary(node, offset, start, Budget);
            var newDocument = Document(node);
            if (newDocument != range.RegisteredDocument)
            {
                oldRegistry.Move(state, RangeRegistry(newDocument), Budget);
            }
        }

        internal void SetBoundaryBeforeAfter(DomRange range, DomNode node, bool start, bool after)
        {
            if (Parent(node) is not { } parent)
            {
                throw new DomException(DomError.InvalidNodeType, "A parentless node has no before/after boundary.");
            }
            var index = Index(Children(parent), node);
            if (index < 0) { throw new DomException(DomError.InvalidState, "Node is absent from its parent."); }
            var oldRegistry = RangeRegistry(range.RegisteredDocument);
            var state = oldRegistry.Get(range, Budget);
            state.SetBoundary(parent, index + (after ? 1 : 0), start, Budget);
            var newDocument = Document(parent);
            if (newDocument != range.RegisteredDocument)
            {
                oldRegistry.Move(state, RangeRegistry(newDocument), Budget);
            }
        }

        internal void SelectNode(DomRange range, DomNode node)
        {
            if (Parent(node) is not { } parent)
            {
                throw new DomException(DomError.InvalidNodeType, "A parentless node cannot be selected.");
            }
            var index = Index(Children(parent), node);
            if (index < 0) { throw new DomException(DomError.InvalidState, "Node is absent from its parent."); }
            var oldRegistry = RangeRegistry(range.RegisteredDocument);
            var state = oldRegistry.Get(range, Budget);
            state.SetBoundary(parent, index, start: true, Budget);
            state.SetBoundary(parent, index + 1, start: false, Budget);
            var newDocument = Document(parent);
            if (newDocument != range.RegisteredDocument)
            {
                oldRegistry.Move(state, RangeRegistry(newDocument), Budget);
            }
        }

        internal void SelectNodeContents(DomRange range, DomNode node, int length)
        {
            var oldRegistry = RangeRegistry(range.RegisteredDocument);
            var state = oldRegistry.Get(range, Budget);
            state.SetBoundary(node, 0, start: true, Budget);
            state.SetBoundary(node, length, start: false, Budget);
            var newDocument = Document(node);
            if (newDocument != range.RegisteredDocument)
            {
                oldRegistry.Move(state, RangeRegistry(newDocument), Budget);
            }
        }

        internal void Collapse(DomRange range, bool toStart)
        {
            RangeRegistry(range.RegisteredDocument).Get(range, Budget).Collapse(toStart, Budget);
        }

        internal void SetRangePoint(DomRange range, DomNode node, int offset)
        {
            RangeRegistry(range.RegisteredDocument).Get(range, Budget).SetPoint(node, offset, Budget);
        }

        internal void SetRangeEndIfCollapsed(DomRange range, DomNode node, int offset)
        {
            RangeRegistry(range.RegisteredDocument).Get(range, Budget).SetEndIfCollapsed(node, offset, Budget);
        }

        internal (DomNode Start, DomNode End) RangeEndpoints(DomRange range)
        {
            var state = RangeRegistry(range.RegisteredDocument).Get(range, Budget);
            return (state.StartContainer, state.EndContainer);
        }

        internal (DomNode Node, int Offset) RangeStart(DomRange range)
        {
            var state = RangeRegistry(range.RegisteredDocument).Get(range, Budget);
            return (state.StartContainer, state.StartOffset);
        }

        internal void Remove(DomNode node, int? knownIndex = null)
        {
            if (Parent(node) is not { } parent) { return; }
            var list = Children(parent);
            var index = knownIndex ?? Index(list, node);
            if (index < 0 || index >= list.Count || list[index] != node)
            { throw new DomException(DomError.InvalidState, "Removal projection does not match its child index."); }
            RangeRegistry(Document(node)).Remove(node, parent, index, this);
            Registry(Document(node)).Remove(node, this);
            Charge(list.RemovalWork(index));
            list.RemoveAt(index);
            parents[node] = null;
        }

        internal void RemoveAndJournal(DomNode node, int? knownIndex = null)
        {
            Journal.Remove(node);
            Remove(node, knownIndex);
        }

        internal void Adopt(DomNode node, DomDocument document)
        {
            Journal.Remove(node);
            Remove(node);
            AdoptSubtree(node, document);
        }

        private void MoveRegistry(DomNode node, DomDocument document)
        {
            var oldDocument = Document(node);
            if (oldDocument != document)
            {
                Registry(oldDocument).Move(node, oldDocument, Registry(document), this);
            }
        }

        private void AdoptSubtree(DomNode node, DomDocument document)
        {
            // Checked native mutations already maintain subtree ownership,
            // including inert template documents. Same-document adoption does
            // not require rewriting unchanged ownership or registry links.
            if (Document(node) == document) { return; }
            MoveRegistry(node, document);
            var pending = new Stack<(DomNode Node, DomDocument Document)>();
            pending.Push((node, document));
            while (pending.TryPop(out var entry))
            {
                Budget.Consume();
                var previousDocument = Document(entry.Node);
                if (previousDocument != entry.Document)
                {
                    RangeRegistry(previousDocument).Move(entry.Node, previousDocument,
                        RangeRegistry(entry.Document), this);
                }
                documents[entry.Node] = entry.Document;
                foreach (var child in Children(entry.Node))
                {
                    Budget.Consume();
                    pending.Push((child, entry.Document));
                }
                if (entry.Node is DomTemplateElement template)
                {
                    // Resolve the inert document before commit. Allocation of an
                    // otherwise inaccessible owner document is not a tree write.
                    var contentDocument = entry.Document.TemplateContentsOwnerDocument;
                    MoveRegistry(template.Content, contentDocument);
                    pending.Push((template.Content, contentDocument));
                }
            }
        }

        private DomNode[] Inserted(DomNode node)
        {
            Budget.Consume();
            if (node is not DomDocumentFragment) { return [node]; }
            var list = Children(node);
            Charge(list.Count);
            return list.ToArray();
        }

        internal void ValidateInsertion(DomNode parent, DomNode node, DomNode? reference, DomNode? replaced)
        {
            Budget.Consume();
            if (parent is not (DomDocument or DomDocumentFragment or DomElement)
                || node is not (DomDocumentFragment or DomDocumentType or DomElement or DomCharacterData))
            { throw Hierarchy("This node type cannot participate in this insertion."); }
            var inserted = Inserted(node);
            var set = new HashSet<DomNode>();
            foreach (var child in inserted) { Budget.Consume(); set.Add(child); }
            for (DomNode? ancestor = parent; ancestor is not null; ancestor = Parent(ancestor))
            {
                Budget.Consume();
                if (ancestor == node || set.Contains(ancestor)) { throw Hierarchy("Insertion would create a cycle."); }
            }
            if (parent is not DomDocument)
            {
                foreach (var child in inserted)
                {
                    Budget.Consume();
                    if (child is DomDocumentType) { throw Hierarchy("A doctype may only be inserted in a document."); }
                }
                return;
            }
            var final = new List<DomNode>();
            foreach (var child in Children(parent))
            {
                Budget.Consume();
                if (child != replaced && !set.Contains(child)) { final.Add(child); }
            }
            var index = reference is null ? final.Count : Index(final, reference);
            Charge(final.Count - index);
            Charge(inserted.Length);
            final.InsertRange(index, inserted);
            var element = -1;
            var doctype = -1;
            for (var i = 0; i < final.Count; i++)
            {
                Budget.Consume();
                if (final[i] is DomText || (final[i] is DomElement && element >= 0)
                    || (final[i] is DomDocumentType && doctype >= 0))
                { throw Hierarchy("A document allows one element after one optional doctype, and no text children."); }
                if (final[i] is DomElement) { element = i; }
                if (final[i] is DomDocumentType) { doctype = i; }
            }
            if (doctype >= 0 && element >= 0 && doctype > element)
            { throw Hierarchy("A document allows one element after one optional doctype, and no text children."); }
        }

        internal void InsertValidated(DomNode parent, DomNode node, DomNode? reference)
        {
            var inserted = Inserted(node);
            PreflightInsertedPayloads(inserted);
            if (node is DomDocumentFragment)
            {
                Remove(node);
                AdoptSubtree(node, Document(parent));
                RemoveChildren(node);
            }
            if (inserted.Length != 0)
            {
                var position = reference is not null || children.ContainsKey(parent)
                    ? reference is null ? Children(parent).Count : Index(Children(parent), reference)
                    : parent.children.Count + (appended.TryGetValue(parent, out var additions) ? additions.Count : 0);
                RangeRegistry(Document(parent)).Insert(parent, position, inserted.Length, Budget);
            }
            foreach (var child in inserted)
            {
                Budget.Consume();
                Remove(child);
                AdoptSubtree(child, Document(parent));
            }
            if (inserted.Length == 0) { return; }
            if (reference is null && !children.ContainsKey(parent))
            {
                // Stage the entire tail block without copying existing siblings.
                if (!appended.TryGetValue(parent, out var additions))
                {
                    additions = [];
                    appended.Add(parent, additions);
                }
                Charge(inserted.Length);
                if (inserted.Length > additions.Capacity - additions.Count) { Charge(additions.Count); }
                additions.AddRange(inserted);
            }
            else
            {
                var list = Children(parent);
                var index = reference is null ? list.Count : Index(list, reference);
                if (index < 0) { throw new DomException(DomError.InvalidState, "Insertion reference is absent."); }
                Charge(list.InsertionWork(index, inserted.Length));
                list.InsertRange(index, inserted);
            }
            foreach (var child in inserted)
            {
                Budget.Consume();
                parents[child] = parent;
            }
        }

        internal void Insert(DomNode parent, DomNode node, DomNode? reference)
            => InsertProjected(parent, parent, node, reference);

        // A compound algorithm may insert into a transient logical fragment
        // while staging the same node directly into its final physical parent.
        // Both projections are preflighted and neither is published until commit.
        internal void InsertProjected(DomNode parent, DomNode logicalParent, DomNode node, DomNode? reference)
        {
            if (reference is not null && Parent(reference) != parent)
            { throw new DomException(DomError.NotFound, "Reference child is not a child of this node."); }
            if (reference == node) { reference = Sibling(node, true); }
            ValidateInsertion(parent, node, reference, null);
            Journal.Insert(logicalParent, node, reference);
            InsertValidated(parent, node, reference);
        }

        internal void Replace(DomNode parent, DomNode node, DomNode child)
        {
            if (Parent(child) != parent)
            { throw new DomException(DomError.NotFound, "Replaced node is not a child of this node."); }
            var reference = Sibling(child, true);
            if (reference == node) { reference = Sibling(node, true); }
            ValidateInsertion(parent, node, reference, child);
            Journal.Replace(parent, node, child);
            // Preserve the existing physical self-replacement no-op, while the
            // journal models the standard's adoption removal and reinsertion.
            if (node == child) { return; }
            Remove(child);
            InsertValidated(parent, node, reference);
        }

        internal void ReplaceAll(DomNode parent, DomDocumentFragment fragment)
        {
            if (parent == fragment) { throw Hierarchy("A node cannot replace its children with itself."); }
            ValidateInsertion(parent, fragment, null, null);
            Journal.ReplaceAll(parent, fragment);
            RemoveChildren(parent);
            InsertValidated(parent, fragment, null);
        }

        internal void RemoveChildren(DomNode parent)
        {
            var list = Children(parent);
            if (list.Count == 0) { return; }
            var document = Document(parent);
            // No callbacks run during a drain: an unrelated cursor cannot
            // become affected. Select once, but repair each selected state in
            // original child-removal order against the shrinking projection.
            var ranges = RangeRegistry(document).PrepareChildRemovals(parent, this);
            var iterators = Registry(document).PrepareChildRemovals(parent, this);
            Charge(list.Count);
            foreach (var child in list.ToArray())
            {
                Budget.Consume();
                ranges.Remove(child);
                iterators.Remove(child);
                Charge(list.RemovalWork(0));
                list.RemoveAt(0);
                parents[child] = null;
            }
        }

        internal void SetText(DomNode parent, string? value)
        {
            if (!string.IsNullOrEmpty(value))
            {
                var text = Document(parent).CreateTextNode(value);
                ValidateInsertion(parent, text, null, null);
                Journal.ReplaceAll(parent, text);
                RemoveChildren(parent);
                InsertValidated(parent, text, null);
            }
            else
            {
                Journal.ReplaceAll(parent, null);
                RemoveChildren(parent);
            }
        }

        private void PreflightInsertedPayloads(IEnumerable<DomNode> inserted)
        {
            if (!Budget.HasTextPreflight) { return; }
            var pending = new Stack<DomNode>(inserted);
            while (pending.TryPop(out var node))
            {
                Budget.Consume();
                switch (node)
                {
                    case DomProcessingInstruction instruction:
                        Budget.ChargeText(instruction.Target.Length);
                        Budget.ChargeText(Data(instruction).Length);
                        break;
                    case DomCharacterData data:
                        Budget.ChargeText(Data(data).Length);
                        break;
                    case DomDocumentType type:
                        Budget.ChargeText(type.Name.Length);
                        Budget.ChargeText(type.PublicId.Length);
                        Budget.ChargeText(type.SystemId.Length);
                        break;
                    case DomElement element:
                        Budget.ChargeText(element.LocalName.Length);
                        foreach (var (name, value) in element.Attributes)
                        {
                            Budget.Consume();
                            Budget.ChargeText(name.Length);
                            Budget.ChargeText(value.Length);
                            Budget.ChargeText(element.AdditionalAttributeIdentityCharacters(name));
                        }
                        break;
                }
                if (node is DomTemplateElement template) { Budget.Consume(); pending.Push(template.Content); }
                foreach (var child in Children(node)) { Budget.Consume(); pending.Push(child); }
            }
        }

        internal void UpdateText(DomText text, string data, bool journalRecord = true)
            => UpdateData(text, data, journalRecord);

        internal void UpdateData(DomCharacterData node, string data, bool journalRecord = true)
        {
            Budget.ChargeText(data.Length);
            Budget.Consume();
            var oldData = Data(node);
            if (journalRecord) { JournalCharacterDataChanged(node, oldData); }
            foreach (var registration in node.CharacterDataObservers)
            {
                Budget.Consume();
                if (!registration.Observer.TryGetTarget(out var observer)) { continue; }
                var oldValue = registration.IncludeOldValue ? oldData : null;
                observerTotals.TryGetValue(observer, out var total);
                total = (total.Count + 1, total.Characters + (oldValue?.Length ?? 0));
                observer.Check(total.Count, total.Characters);
                observerTotals[observer] = total;
                observerRecords.Add((observer, new DomCharacterDataRecord(node, oldValue)));
            }
            textUpdates.Add((node, data));
            projectedData[node] = data;
        }

        internal void JournalCharacterDataChanged(DomCharacterData node, string oldData)
        {
            Journal.CharacterDataChanged(node, oldData);
        }

        internal void ReplaceData(DomCharacterData node, int offset, int count, string data)
        {
            RangeRegistry(Document(node)).ReplaceData(node, offset, count, data.Length, Budget);
            var current = Data(node);
            UpdateData(node, string.Concat(current.AsSpan(0, offset), data.AsSpan(),
                current.AsSpan(offset + count)));
        }

        internal DomText SplitTextNode(DomText node, int offset)
        {
            var current = Data(node);
            var suffix = Document(node).CreateTextNode(current[offset..]);
            if (Parent(node) is { } parent)
            {
                Insert(parent, suffix, Sibling(node, true));
                var index = Index(Children(parent), node);
                if (index < 0) { throw new DomException(DomError.InvalidState, "Split node is absent from its parent."); }
                RangeRegistry(Document(node)).SplitText(node, suffix, offset, parent, index + 1, Budget);
                UpdateText(node, current[..offset]);
            }
            else
            {
                ReplaceData(node, offset, current.Length - offset, "");
            }
            return suffix;
        }

        private string Data(DomCharacterData node)
            => projectedData.TryGetValue(node, out var value) ? value : node.Data;

        internal void MergeText(DomText removed, DomText survivor, int survivorLength, DomNode parent, int index)
            => RangeRegistry(Document(removed)).MergeText(removed, survivor, survivorLength, parent, index, Budget);

        internal void SetTitle(DomDocument document, string value)
        {
            DomElement? title = null;
            var pending = new Stack<DomNode>();
            PushChildren(document);
            while (pending.TryPop(out var node))
            {
                Budget.Consume();
                if (node is DomElement { LocalName: "title" } found) { title = found; break; }
                PushChildren(node);
            }
            if (title is null)
            {
                DomElement? root = null, head = null;
                foreach (var child in Children(document))
                {
                    Budget.Consume();
                    if (child is DomElement element) { root = element; break; }
                }
                if (root is not null)
                {
                    foreach (var child in Children(root))
                    {
                        Budget.Consume();
                        if (child is DomElement { LocalName: "head" } element) { head = element; break; }
                    }
                }
                if (head is null) { return; }
                title = document.CreateElement("title");
                Insert(head, title, null);
            }
            SetText(title, value);

            void PushChildren(DomNode node)
            {
                var list = Children(node);
                for (var index = list.Count - 1; index >= 0; index--)
                {
                    Budget.Consume();
                    pending.Push(list[index]);
                }
            }
        }

        internal void Commit()
        {
            PrepareChildListObserverRecords();

            // Account for publishing every projected field and list entry before
            // the last cancellation check. List capacity is reserved pre-write.
            foreach (var (node, list) in children)
            {
                Budget.Consume();
                Charge(list.Count);
                node.children.EnsureCapacity(list.Count);
            }
            foreach (var (node, additions) in appended)
            {
                Budget.Consume();
                Charge(additions.Count);
                var capacity = checked(node.children.Count + additions.Count);
                if (node.children.Capacity < capacity) { Charge(node.children.Count); }
                node.children.EnsureCapacity(capacity);
            }
            Charge(parents.Count);
            Charge(documents.Count);
            Charge(textUpdates.Count);
            foreach (var registry in registries.Values) { registry.PrepareCommit(Budget); }
            foreach (var registry in rangeRegistries.Values) { registry.PrepareCommit(Budget); }
            foreach (var (observer, total) in observerTotals)
            {
                Budget.Consume();
                observer.Prepare(total.Count, total.Characters);
            }
            foreach (var (observer, total) in childListObserverTotals)
            {
                Budget.Consume();
                observer.Prepare(total.Count, total.Nodes);
            }
            foreach (var (observer, total) in mutationObserverTotals)
            {
                Budget.Consume();
                observer.Prepare(total.Count, total.Units);
            }
            if (mutationObserverTotals.Count != 0)
            {
                DomMutationObserverGroup.CheckShared(mutationObserverTotals.Select(entry => (entry.Key, entry.Value.Units)));
            }
            foreach (var (observer, count) in transientTotals)
            {
                Budget.Consume();
                observer.PrepareTransients(count, Budget);
            }
            foreach (var (node, additions) in projectedTransients)
            {
                Budget.Consume();
                Charge(node.MutationObservers.Count);
                node.MutationObservers.EnsureCapacity(node.MutationObservers.Count + additions.Count);
            }
            Charge(observerRecords.Count);
            Charge(childListObserverRecords.Count);
            Charge(mutationObserverRecords.Count);
            Charge(transientRegistrations.Count);
            var publication = DomMutationObserverGroup.PreparePublication(mutationObserverRecords, Document,
                validateQueuedRecords: documents.Count != 0);
            Budget.CheckCancellation();
            foreach (var commit in publication) { commit(); }
            foreach (var (node, list) in children) { node.children.Clear(); node.children.AddRange(list); }
            foreach (var (node, additions) in appended) { node.children.AddRange(additions); }
            foreach (var (node, parent) in parents) { node.ParentNode = parent; }
            foreach (var (node, document) in documents) { node.OwnerDocument = document; }
            foreach (var (text, data) in textUpdates) { text.SetDataDirect(data); }
            foreach (var registry in registries.Values) { registry.Commit(); }
            foreach (var registry in rangeRegistries.Values) { registry.Commit(); }
            foreach (var observer in transientTotals.Keys) { observer.PruneTransientsForCommit(); }
            foreach (var node in projectedTransients.Keys) { node.PruneMutationObservers(); }
            foreach (var (node, observer, registration, target) in transientRegistrations)
            {
                node.MutationObservers.Add(registration);
                observer.PublishTransient(target, registration);
            }
            foreach (var (observer, record) in observerRecords) { observer.Publish(record); }
            foreach (var (observer, record) in childListObserverRecords) { observer.Publish(record); }
            foreach (var (observer, record) in mutationObserverRecords) { observer.Publish(record); }
        }

        private void PrepareChildListObserverRecords()
        {
            var regularPaths = new Dictionary<IReadOnlyList<DomNode>, bool>();
            IEnumerable<DomMutationJournalEvent> events = Journal.HasPotentialMutationObservers
                ? Journal.Events : Journal.RecordPoints;
            foreach (var journalEvent in events)
            {
                Budget.Consume();
                if (journalEvent is DomMutationJournalRemovalEvent removal)
                {
                    if (projectedTransients.Count == 0 && !HasRegularRegistrations(removal.Ancestors)) { continue; }
                    ProjectTransients(removal);
                    continue;
                }
                if (journalEvent is not DomMutationJournalRecordEvent recordPoint) { continue; }
                var entry = recordPoint.Entry;
                if (entry is DomChildListJournalEntry childEntry)
                {
                    Budget.Consume();
                    foreach (var registration in childEntry.Record.Target.ChildListObservers)
                    {
                        Budget.Consume();
                        if (!registration.Observer.TryGetTarget(out var observer)) { continue; }

                        var journalRecord = childEntry.Record;
                        var record = new DomChildListRecord(journalRecord.Target, journalRecord.AddedNodes,
                            journalRecord.RemovedNodes, journalRecord.PreviousSibling, journalRecord.NextSibling);
                        Charge(checked((int)record.RetainedNodeCount));
                        childListObserverTotals.TryGetValue(observer, out var total);
                        total = (checked(total.Count + 1), checked(total.Nodes + record.RetainedNodeCount));
                        observer.Check(total.Count, total.Nodes);
                        childListObserverTotals[observer] = total;
                        childListObserverRecords.Add((observer, record));
                    }
                }

                if (!Journal.HasPotentialMutationObservers
                    || (projectedTransients.Count == 0 && !HasRegularRegistrations(recordPoint.Ancestors))) { continue; }
                var matches = new Dictionary<DomMutationObserver, bool>();
                switch (entry)
                {
                    case DomCharacterDataJournalEntry characterData:
                        DomMutationObserver.MatchRegistrations(recordPoint.Ancestors, projectedTransients,
                            DomMutationRecordType.CharacterData, null, Budget, matches);
                        foreach (var (observer, includeOldValue) in matches)
                        {
                            Budget.Consume();
                            var oldValue = includeOldValue ? characterData.OldValue : null;
                            var record = DomMutationRecord.From(new DomCharacterDataRecord(characterData.Target, oldValue));
                            PrepareMutationRecord(observer, record);
                        }
                        break;
                    case DomChildListJournalEntry childList:
                        DomMutationObserver.MatchRegistrations(recordPoint.Ancestors, projectedTransients,
                            DomMutationRecordType.ChildList, null, Budget, matches);
                        foreach (var observer in matches.Keys)
                        {
                            Budget.Consume();
                            var journalRecord = childList.Record;
                            var record = DomMutationRecord.From(new DomChildListRecord(journalRecord.Target,
                                journalRecord.AddedNodes, journalRecord.RemovedNodes, journalRecord.PreviousSibling,
                                journalRecord.NextSibling));
                            PrepareMutationRecord(observer, record);
                        }
                        break;
                }
            }

            bool HasRegularRegistrations(IReadOnlyList<DomNode> ancestors)
            {
                if (regularPaths.TryGetValue(ancestors, out var found)) { return found; }
                foreach (var ancestor in ancestors)
                {
                    Budget.Consume();
                    if (ancestor.MutationObservers.Count != 0)
                    {
                        found = true;
                        break;
                    }
                }
                regularPaths.Add(ancestors, found);
                return found;
            }

            void ProjectTransients(DomMutationJournalRemovalEvent removal)
            {
                foreach (var ancestor in removal.Ancestors)
                {
                    Budget.Consume();
                    Project(ancestor.MutationObservers);
                    if (projectedTransients.TryGetValue(ancestor, out var additions)) { Project(additions); }
                }

                void Project(List<DomMutationObserver.Registration> registrations)
                {
                    foreach (var registration in registrations)
                    {
                        Budget.Consume();
                        if (!registration.Options.Subtree || !registration.Observer.TryGetTarget(out var observer)) { continue; }
                        var source = registration.Source ?? registration;
                        var exists = false;
                        var live = 0;
                        foreach (var current in removal.Node.MutationObservers)
                        {
                            Budget.Consume();
                            if (!current.Observer.TryGetTarget(out _)) { continue; }
                            live++;
                            if (ReferenceEquals(current.Source, source)) { exists = true; }
                        }
                        if (projectedTransients.TryGetValue(removal.Node, out var pending))
                        {
                            foreach (var current in pending)
                            {
                                Budget.Consume();
                                if (ReferenceEquals(current.Source, source)) { exists = true; }
                            }
                            live += pending.Count;
                        }
                        if (exists) { continue; }
                        if (live >= DomMutationObserver.RegistrationLimit)
                        {
                            throw DomNodeIterator.ReportMutationFailure(
                                new DomMutationObserverLimitException("DOM unified mutation observer limit exceeded."));
                        }
                        transientTotals.TryGetValue(observer, out var count);
                        transientTotals[observer] = checked(count + 1);
                        observer.PrepareTransients(count + 1, Budget);
                        var transient = new DomMutationObserver.Registration(observer, source.Options, source);
                        if (pending is null)
                        {
                            pending = [];
                            projectedTransients.Add(removal.Node, pending);
                        }
                        pending.Add(transient);
                        transientRegistrations.Add((removal.Node, observer, transient, new WeakReference<DomNode>(removal.Node)));
                    }
                }
            }

            void PrepareMutationRecord(DomMutationObserver observer, DomMutationRecord record)
            {
                var units = record.RetainedUnits;
                Charge(checked((int)units));
                mutationObserverTotals.TryGetValue(observer, out var total);
                total = (checked(total.Count + 1), checked(total.Units + units));
                observer.Check(total.Count, total.Units);
                mutationObserverTotals[observer] = total;
                mutationObserverRecords.Add((observer, record));
            }
        }
    }
}
