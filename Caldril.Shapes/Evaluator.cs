namespace Caldril.Shapes;

public sealed class Evaluator(long allowance = long.MaxValue)
{
    private readonly long limit = allowance >= 0 ? allowance : throw new ArgumentOutOfRangeException(nameof(allowance));

    public Evaluation<Ty> Describe(Ty expression) => Evaluate(new DescriptionQuery(expression));
    public Evaluation<Outcome<Listing>> Enumerate(Ty expression, Obj value) => Evaluate(new EnumerationQuery(expression, value));
    public Evaluation<Outcome<object?>> Project(Ty expression, Obj value) => Evaluate(new ProjectionQuery(expression, value));
    public Evaluation<MaterialisationPlan> Prepare(Ty expression) => Evaluate(new PreparationQuery(expression));
    public Evaluation<bool> Contains(Ty expression, Obj candidate) => Evaluate(new ContainsQuery(expression, candidate));
    public Evaluation<bool> Covers(Ty source, Obj value) => Evaluate(new CoverageQuery(source, value));
    public Evaluation<ReadSummary> Member(Ty expression, Key key) => Evaluate(new MemberQuery(expression, key));
    public Evaluation<Answer> Readable(Ty expression, Key key, Ty expected) =>
        Evaluate(new ReadQuery(expression, key, expected));
    public Evaluation<Answer> Writable(Ty expression, Key key, Ty value, Ownership ownership = Ownership.Shared) =>
        Evaluate(new WriteQuery(expression, key, value, ownership));
    public Evaluation<Answer> Initializes(Ty expression, Ty destination) =>
        Evaluate(new InitializationQuery(expression, destination));
    public Evaluation<Answer> Assignable(Ty expression, Ty target, bool fresh = false) =>
        Assignable(expression, target, fresh ? Ownership.Outer : Ownership.Shared);
    public Evaluation<Answer> Assignable(Ty expression, Ty target, Ownership ownership) =>
        Evaluate(new AssignmentQuery(expression, target, ownership));

    public Evaluation<T> Evaluate<T>(Query<T> question)
    {
        var meter = new Meter(limit);
        var source = question.Expression;
        try
        {
            meter.Node();
            if (question is MemberQuery { Key.Kind: KeyKind.Variable } or ReadQuery { Key.Kind: KeyKind.Variable }
                or WriteQuery { Key.Kind: KeyKind.Variable })
                throw new Pause(Pending.Arguments, "Bind the query arguments.");
            var issue = Validate(source, question is CoverageQuery or EnumerationQuery or PreparationQuery ||
                question is MemberQuery or InitializationQuery && !Composed(source), meter);
            var other = question switch
            {
                AssignmentQuery a => a.Target,
                ReadQuery r => r.Expected,
                WriteQuery w => w.Value,
                InitializationQuery i => i.Destination,
                _ => null,
            };
            if (issue == null && other != null) issue = Validate(other, false, meter);
            if (issue is Issue denial)
            {
                var refusal = Answer.Refuse(denial);
                return new Resolved<T>(question, meter.Used, question is Query<Answer> ? (T)(object)refusal : default!, refusal);
            }
            (object result, string proof) = question switch
            {
                DescriptionQuery => (Algebra.Describe(source, meter), "Collect the complete description."),
                EnumerationQuery e => (Runtime.EnumerateRows(source, Algebra.Alternatives(source, meter), e.Value, meter), "Observe the ordered result."),
                ProjectionQuery p => (JsonProjection.Project(Algebra.Describe(source, meter), p.Value), "Project through the result view."),
                PreparationQuery => (MaterialisationPlan.Build(source, meter), "Prepare grouped operations before reading values."),
                ContainsQuery c => Membership(source, c.Candidate, meter),
                CoverageQuery c when source is Formula { Operation: Op.Join or Op.Rest } => Membership(source, c.Value, meter),
                CoverageQuery c => (Composed(source)
                    ? Runtime.CoversRows(Algebra.Alternatives(source, meter), c.Value, meter)
                    : Runtime.CoversValidated(source, c.Value, meter),
                    "Fitting arms together cover the occupied keys."),
                MemberQuery m => (Read(source, m.Key, meter), "Read the named alternatives with presence and overwrite rules."),
                ReadQuery r => (SavedRead(r, meter), "Use the value of a single field read."),
                WriteQuery w => (Field(source, w.Key, new(w.Value, false), w.Ownership, false, meter),
                    "Write the supplied value through every possible receiver."),
                InitializationQuery i => (Initialize(i, meter), "Check a fresh shallow copy against its destination."),
                AssignmentQuery a => (Decide(source, Algebra.Describe(a.Target, meter), a.Ownership, meter), "Assignment"),
                _ => throw new Pause(Pending.Unsupported, "Unknown query.")
            };
            return new Resolved<T>(question, meter.Used, (T)result, result as Answer ?? Answer.Proof(source, proof));
        }
        catch (Pause pause)
        {
            return new Deferred<T>(question, meter.Used, pause.Reason, $"{question.GetType().Name} after {meter.Used.Total} units. {pause.Message}");
        }
    }

    private static Issue? Validate(Ty t, bool enumerate, Meter meter)
    {
        meter.Node();
        if (t is Formula f)
        {
            if (f.Keys.Any(k => k.Kind == KeyKind.Variable)) throw new Pause(Pending.Arguments, "Bind key variables.");
            bool copies = f.Operation is Op.Rest or Op.Join;
            bool preservesNames = f.Operation is Op.Map or Op.Optional or Op.Required or Op.Readonly or Op.Writable;
            var left = Validate(f.Left, copies || enumerate && preservesNames, meter);
            if (left != null) return left;
            if (f.Operation is Op.Join or Op.Meet or Op.Map && f.Right == null)
                throw new ArgumentException($"{f.Operation} needs two operands.");
            if (f.Operation is Op.Join or Op.Meet && Validate(f.Right!, f.Operation == Op.Join, meter) is Issue right)
                return right;
            if (f.Operation == Op.Map && !TemplateBound(f.Right!, meter))
                throw new Pause(Pending.Arguments, "Bind the map template.");
            if (enumerate && !copies && !preservesNames)
            {
                bool any = false;
                foreach (var arm in Algebra.Alternatives(f, meter))
                {
                    any = true;
                    if (Runtime.CanEnumerate(arm, meter).Error is Issue denied) return denied;
                }
                if (!any) return Runtime.CanEnumerate(Ty.Never, meter).Error;
            }
            return null;
        }
        if (t is Union && Composed(t))
        {
            foreach (var arm in t.Arms)
                if (Validate(arm, enumerate, meter) is Issue issue) return issue;
            return null;
        }
        var error = enumerate ? Runtime.CanEnumerate(t, meter).Error : null;
        if (error?.Reason == Reason.Unresolved || !enumerate && Algebra.Unresolved(t, meter))
            throw new Pause(Pending.Arguments, "Supply the remaining type or key arguments.");
        return error;
    }

    private static bool TemplateBound(Ty t, Meter meter)
    {
        meter.Node();
        return t switch
        {
            Variable v => v.Name == "$",
            Reference r => r.Target.Defined && r.Arguments.All(a => TemplateBound(a, meter)),
            Sequence s => TemplateBound(s.Item, meter),
            Union u => u.Options.All(a => TemplateBound(a, meter)),
            Formula f => !f.Keys.Any(k => k.Kind == KeyKind.Variable) && TemplateBound(f.Left, meter)
                && (f.Right == null || TemplateBound(f.Right, meter)),
            View v => !v.Facts.Exclusions.Keys.Any(k => k.Kind == KeyKind.Variable)
                && v.Ordered.All(m => m.Key.Kind != KeyKind.Variable && TemplateBound(m.Type, meter))
                && (v.Tail.Value == null || TemplateBound(v.Tail.Value, meter)),
            _ => true
        };
    }

    private static bool Composed(Ty t) => t is Formula or Union { HasFormula: true };

    private static (object, string) Membership(Ty t, Obj candidate, Meter meter)
    {
        if (t is Union && Composed(t))
            return (t.Arms.Any(a => (bool)Membership(a, candidate, meter).Item1), "Membership in any contributing expression.");
        if (t is not Formula) return (Runtime.Matches(t, candidate, meter), "Test the concrete type constraints.");
        // Membership checks the result description. Materialisation drops class
        // constraints, and inherited names are not occupied dictionary entries.
        if (t is Formula { Operation: Op.Rest, Keys.Length: 0, Left: not Formula } copy &&
            !candidate.HasInherited && !Composed(copy.Left) && copy.Left.Arms.OfType<View>().All(a =>
                a.Lineage.IsEmpty && a.Ordered.All(m => m.Kind == MemberKind.Data)))
            return (Runtime.CoversValidated(copy.Left, candidate, meter), "Plain copy membership follows from fitting and visible coverage.");
        foreach (var row in Algebra.Alternatives(t, meter))
            if (Runtime.Matches(row, candidate, meter)) return (true, "A compatible result alternative fits.");
        return (false, "Exhausted all compatible result alternatives.");
    }

    private static ReadSummary Read(Ty t, Key k, Meter meter)
    {
        meter.Node();
        if (t is Formula f)
        {
            if (f.Operation is Op.Rest or Op.Omit)
                return f.Keys.Contains(k) ? new(Ty.Never, true) : Read(f.Left, k, meter);
            if (f.Operation == Op.Keep)
                return f.Keys.Contains(k) ? Read(f.Left, k, meter) : new(Ty.Never, true);
            if (f.Operation is Op.Readonly or Op.Writable) return Read(f.Left, k, meter);
            if (f.Operation == Op.Optional) return Read(f.Left, k, meter) with { MayBeMissing = true };
            if (f.Operation == Op.Common)
            {
                var types = new List<Ty>();
                bool missing = false;
                foreach (var arm in Algebra.Alternatives(f.Left, meter))
                {
                    meter.Field();
                    if (arm is not View v || v.Facts.Named(k) is not Member member)
                        return new(Ty.Never, true);
                    if (types.Count == 0 && !member.Own) return new(Ty.Never, true);
                    types.Add(member.Type);
                    missing |= member.Optional;
                }
                return new(Ty.Collect(types, meter), missing || types.Count == 0);
            }
            // A union of the original value and constants distributes over
            // the read summary. A wrapper such as Array<$> must stay per arm.
            if (f.Operation == Op.Map && f.Right is Ty template &&
                (template is Atom or Variable || template is Union u &&
                    u.Options.All(a => a is Atom or Variable { Name: "$" })))
            {
                var input = Read(f.Left, k, meter);
                if (input.Present != Ty.Never)
                    return input with { Present = Algebra.Substitute(template, new Dictionary<string, Ty> { ["$"] = input.Present }) };
            }
            if (f.Operation != Op.Join) return Column(Algebra.Alternatives(f, meter), k, meter);
            var later = Read(f.Right!, k, meter);
            if (!later.MayBeMissing) return later;
            var earlier = Read(f.Left, k, meter);
            return new(Ty.Or(earlier.Present, later.Present), earlier.MayBeMissing);
        }
        if (t is Union && Composed(t))
        {
            var summaries = t.Arms.Where(a => a is View or Formula).Select(a => Read(a, k, meter)).ToArray();
            return new(Ty.Or(summaries.Select(r => r.Present)), summaries.Any(r => r.MayBeMissing));
        }
        return Column(t.Arms, k, meter);
    }

    private static ReadSummary Column(IEnumerable<Ty> arms, Key k, Meter meter) =>
        Column(arms, k, meter, false, out _);

    private static ReadSummary Column(IEnumerable<Ty> arms, Key k, Meter meter, bool plain, out Issue? error)
    {
        error = null;
        var choices = new List<Ty>();
        bool optional = false;
        foreach (var arm in arms)
        {
            if (!plain && arm is not View) continue;
            meter.Field();
            var row = arm as View;
            var m = row?.Facts.Named(k);
            if (plain && (m == null ? row?.Facts.Absent(k) != true : m.Kind != MemberKind.Data))
            {
                error = new(Reason.Visibility, "$." + k, arm, Ty.Unknown, "The receiver does not establish a plain field or its absence.");
                return new(Ty.Never, true);
            }
            if (m == null || !m.Own) optional = true;
            else
            {
                optional |= m.Optional;
                choices.Add(m.Type);
            }
        }
        return new(Ty.Collect(choices, meter), optional || choices.Count == 0);
    }

    private static Answer SavedRead(ReadQuery query, Meter meter)
    {
        ReadSummary field;
        // A copy materialises data. Query a single key without expanding
        // a product of input arms. An open receiver must name the field.
        if (query.Expression is Formula { Operation: Op.Join or Op.Rest })
            field = Read(query.Expression, query.Key, meter);
        else
        {
            field = Column(Algebra.Alternatives(query.Expression, meter), query.Key, meter, true, out var error);
            if (error != null) return Answer.Refuse(error);
        }
        var value = field.MayBeMissing ? Ty.Collect([field.Present, Ty.Undefined], meter) : field.Present;
        var answer = Decide(value, Algebra.Describe(query.Expected, meter), Ownership.Shared, meter);
        return answer.Error is { } issue ? Answer.Refuse(issue with { Path = "$." + query.Key + issue.Path[1..] }) : answer;
    }

    // An ordinary assignment proves that the complete object fits.
    // A hidden key can also select a different union arm in a membership
    // test. Do not let that arm promise an incompatible or missing field.
    private static Answer Initialize(InitializationQuery query, Meter meter)
    {
        var copy = query.Expression is Formula { Operation: Op.Join or Op.Rest }
            ? query.Expression : Symbolic.Copy(query.Expression);
        var destination = Algebra.Describe(query.Destination, meter);
        var whole = Decide(copy, destination, Ownership.Outer, meter);
        if (whole.Status != Status.Proven || destination.Arms.OfType<View>().Take(2).Count() < 2) return whole;
        if (query.Expression is View { Tail.Kind: TailKind.Exact, ClassName: null } row &&
            FullyTagged(row, destination, meter)) return whole;
        foreach (var key in destination.Arms.OfType<View>().SelectMany(v => v.Keys).Distinct())
        {
            var field = Field(destination, key, Read(copy, key, meter), Ownership.Shared, true, meter);
            if (field.Error != null) return field;
            if (field.Status != Status.Proven)
                return Answer.Refuse(new(Reason.Transient, "$." + key, copy, destination,
                    "A field can expose an incompatible alternative."));
        }
        return whole;
    }

    // A required literal can select one complete arm. No key may be
    // hidden from that arm, since testing for it could select another.
    private static bool FullyTagged(View source, Ty destination, Meter meter)
    {
        foreach (var field in source.Ordered)
        {
            meter.Field();
            if (field is not { Kind: MemberKind.Data, Optional: false, Type: Atom { Literal: not null } tag }) continue;
            View? selected = null;
            foreach (var arm in destination.Arms)
            {
                meter.Field();
                if (arm is not View { Tail.Kind: TailKind.Open or TailKind.Exact, ClassName: null } row ||
                    row.Facts.Named(field.Key) is not { Kind: MemberKind.Data, Optional: false, Type: Atom { Literal: not null } value })
                {
                    selected = null;
                    break;
                }
                meter.Compare();
                if (!Algebra.Written(tag, value)) continue;
                if (selected != null)
                {
                    selected = null;
                    break;
                }
                selected = row;
            }
            if (selected == null) continue;
            foreach (var item in source.Ordered)
            {
                meter.Field();
                if (item.Kind != MemberKind.Data || selected.Facts.Named(item.Key) is not { Kind: MemberKind.Data }) return false;
            }
            return Decide(source, selected, Ownership.Outer, meter).Status == Status.Proven;
        }
        return false;
    }

    // A read takes the union of alternatives. A write must satisfy the
    // slot in each of them. Testing the value can establish membership,
    // but cannot grant write permission or manufacture a missing slot.
    private static Answer Field(Ty receivers, Key key, ReadSummary value, Ownership ownership, bool initializing, Meter meter)
    {
        var path = "$." + key;
        Answer? check = null;
        bool found = false;
        foreach (var arm in Algebra.Alternatives(receivers, meter))
        {
            meter.Field();
            if (initializing && arm is Atom) continue;
            if (arm is not View row)
                return Answer.Refuse(new(Reason.Missing, path, arm, value.Present, "A data receiver is required."));
            found = true;
            if (row.Facts.Named(key) is not { } slot)
            {
                if (initializing && (!row.Facts.Exclusions.TryGetValue(key, out var exclusion) ||
                        exclusion != Exclusion.Absent || value.Present == Ty.Never)) continue;
                return Answer.Refuse(new(Reason.Missing, path, arm, value.Present, "The receiver does not permit this field."));
            }
            if (slot.Kind != MemberKind.Data || !initializing && (row.Frozen || slot.Readonly))
                return Answer.Refuse(new(Reason.SharedWrite, path, arm, slot.Type, "The field is not writable data."));
            if (value.MayBeMissing && !slot.Optional)
                return Answer.Refuse(new(Reason.Missing, path, value.Present, slot.Type, "The copy may omit a required field."));
            if (value.Present == Ty.Never) continue;
            var answer = Decide(value.Present, Algebra.Describe(slot.Type, meter), ownership, meter);
            if (answer.Error is { } error)
                return Answer.Refuse(error with { Path = path + error.Path[1..] });
            if (answer.Status == Status.Proven) continue;
            if (check != null && check.Test != answer.Test)
                throw new Pause(Pending.Unsupported, "The receivers require different checks of the stored value.");
            check = answer;
        }
        if (!found) return Answer.Refuse(new(Reason.NoArm, path, receivers, value.Present, "No receiver can take the field."));
        return check ?? Answer.Proof(value.Present, initializing ? "The field fits every destination that names it." :
            "Every receiver permits this write and can store the value.");
    }

    private static Answer Decide(Ty source, Ty target, Ownership own, Meter meter)
    {
        if (source is not Formula { Operation: Op.Join or Op.Rest })
        {
            meter.Compare();
            return Safety.Assign(Algebra.Describe(source, meter), target, own, new(meter));
        }

        // A single readonly scalar constraint depends only on one marginal.
        // Never infer nested visibility or shared writes from this summary.
        if (target is View { Ordered: [var field], Tail.Kind: TailKind.Open, Lineage.IsEmpty: true, Frozen: false } v &&
            field.Readonly && v.Facts.Exclusions.IsEmpty && field.Type.Arms.All(a => a is Atom && a != Ty.Json))
        {
            var read = Read(source, field.Key, meter);
            var column = new View(read.Present == Ty.Never ? [] : [new(field.Key, read.Present, read.MayBeMissing)], Tail.Exact);
            meter.Compare();
            var marginal = Safety.Assign(column, target, own, new(meter));
            // One column does not say which arm a value came from, and an arm is what lasts.
            if (marginal.Error?.Reason != Reason.Transient) return marginal;
        }

        Answer? rejected = null;
        bool pass = false, fail = false;
        foreach (var row in Algebra.Alternatives(source, meter))
        {
            meter.Compare();
            var answer = Safety.Assign(row, target, own, new(meter));
            if (answer.Error?.Reason is Reason.Visibility or Reason.SharedWrite or Reason.Silent or Reason.Transient) return answer;
            if (answer.Status == Status.Refused) rejected ??= answer;
            pass |= answer.Status != Status.Refused;
            fail |= answer.Status != Status.Proven;
        }
        if (!pass && rejected != null) return rejected;
        return fail ? Answer.Check(target, TestKind.Fits, "Validate the candidate against the target constraints.")
            : Answer.Proof(target, "All viable output alternatives satisfy the target.");
    }
}
