namespace Caldril.Shapes;

public static partial class Runtime
{
    // A recursive obligation starts provisionally true. A failed obligation
    // invalidates its dependents, which may still fit by a different union arm.
    // Queueing back edges keeps graph depth off the CLR call stack.
    private sealed class GraphCheck
    {
        private sealed class Obligation(object instance, Ty type)
        {
            public object Instance => instance;
            public Ty Type => type;
            public HashSet<Obligation> Parents { get; } = [];
            public Issue? Failure;
            public bool Queued;
        }

        private readonly Dictionary<(object, Ty), Obligation> obligations = [];
        private readonly Queue<Obligation> pending = [];
        // Share suffixes so a long invalid chain needs one path string at the root.
        private readonly Dictionary<Issue, Issue> causes = new(ReferenceEqualityComparer.Instance);
        private Issue Explain(Issue issue, string path)
        {
            var text = new System.Text.StringBuilder(path);
            while (true)
            {
                text.Append(issue.Path.AsSpan(1));
                if (!causes.TryGetValue(issue, out var cause)) break;
                issue = cause;
            }
            return issue with { Path = text.ToString() };
        }

        private Obligation current = null!;

        private void Schedule(Obligation item)
        {
            if (item.Queued || item.Failure != null) return;
            pending.Enqueue(item);
            item.Queued = true;
        }

        private Obligation Get(object value, Ty type)
        {
            if (obligations.TryGetValue((value, type), out var item)) return item;
            item = new(value, type);
            obligations.Add((value, type), item);
            Schedule(item);
            return item;
        }

        public Issue? Require(object value, Ty type, string path)
        {
            var child = Get(value, type);
            if (child.Failure is Issue failure)
            {
                var result = failure with { Path = path };
                causes[result] = failure;
                return result;
            }
            child.Parents.Add(current);
            return null;
        }

        public Issue? Run(object value, Ty type, string path, Trail trail)
        {
            var root = Get(value, type);
            while (pending.TryDequeue(out var item))
            {
                current = item;
                item.Queued = false;
                trail.Step();
                item.Failure = InspectHead(item.Type.Head, item.Instance, "$", trail, this);
                if (item.Failure == null) continue;
                if (item == root) return Explain(item.Failure, path);
                foreach (var parent in item.Parents) Schedule(parent);
            }
            return null;
        }
    }
}
