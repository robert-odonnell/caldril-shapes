# Run against an isolated source snapshot. A build failure is never a detected fault.
param([string[]]$Only)
$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $false
$root = Split-Path -Parent $PSScriptRoot
$work = Join-Path $root ("obj/Mutation-" + [guid]::NewGuid())
New-Item -ItemType Directory -Path $work | Out-Null
foreach ($file in 'global.json','Directory.Build.props','Caldril.Shapes.slnx') {
    Copy-Item -LiteralPath (Join-Path $root $file) -Destination $work
}
foreach ($project in 'Caldril.Shapes','Caldril.Shapes.Model','Caldril.Shapes.Tests','Caldril.Storage','Caldril.Storage.Model','Caldril.Storage.Tests') {
    $dest = New-Item -ItemType Directory -Path (Join-Path $work $project)
    Get-ChildItem -LiteralPath (Join-Path $root $project) -File |
        Where-Object Extension -In '.cs','.csproj' | Copy-Item -Destination $dest
}

$changes = @(
    @('Coverage','!value.HasInherited && view != null','view != null','inherited dictionary rejection'),
    @('Evaluator','a.Lineage.IsEmpty && a.Ordered.All','a.Ordered.All','copy retains class constraint'),
    @('QuerySession','MemberQuery or PreparationQuery','MemberQuery or PreparationQuery or ContainsQuery','cache a mutable value'),
    @('QuerySession','entries.Remove(order.Dequeue());','order.Dequeue();','retain evicted entries'),
    @('Queries','new Evaluator(allowance).Evaluate(Question)','new Evaluator(0).Evaluate(Question)','discard retry allowance'),
    @('Alternatives','distinct.Add(row);','distinct.Clear();','duplicate transformed copy arm'),
    @('Runtime','value.HasInherited || source is not Union','source is not Union','dictionary inheritance bypass'),
    @('Evaluator','with { MayBeMissing = true }','with { MayBeMissing = false }','optional read promised'),
    @('Coverage','covered?.Count == value.Keys.Count()','covered?.Count > 0','premature coverage'),
    @('Queries','if (left == 0)','if (left < 0)','work limit off by one'),
    @('Runtime','!arms[0].ConstructionOrder','true','copy order'),
    @('Algebra','                        ConstructionOrder = v.ConstructionOrder,','                        ConstructionOrder = false,','Keep order'),
    @('Algebra','ReservationOrders = combining && ms.Any(m => m.Optional)','ReservationOrders = combining && ms.All(m => m.Optional)','joint reservation evidence'),
    @('Runtime','positions.Insert(gap, key)','positions.Add(key)','optional slot'),
    @('Algebra','rest ? Exclusion.Absent : Exclusion.Unstated','rest ? Exclusion.Unstated : Exclusion.Absent','rest versus omit'),
    @('Types','&& !Exclusions.ContainsKey(k)','&& true','concealed dictionary name'),
    @('Flow','written == null || Tested.Contains(written.Value)','written == null','tested member write'),
    @('Flow','new(Declared, source.Current, Declared)','new(Declared, source.Current, View)','reassignment'),
    @('Flow','reassigned ? Invalidate() : this','this','closure capture'),
    @('Algebra','if (Intersect(partial[i], v, new(), combining: true) is View both) Add(both);','if (Intersect(partial[i], v, new(), combining: true) is View both) Add(v);','lost joint arm'),
    @('Recursion','holds ? settled.Add(key) : before','holds ? settled.Add(key) : settled','assumption kept after a failure'),
    @('Recursion','return !acyclic;','return true;','cycle proven to be JSON'),
    @('GraphCheck','foreach (var parent in item.Parents) Schedule(parent);','foreach (var parent in item.Parents) Schedule(item);','lost recursive failure'),
    @('JsonProjection','&& Algebra.Observational(p.View, t)','&& true','view-blind JSON cycle'),
    @('Safety','&& !trail.First(Relation.GuardShared','&& trail.First(Relation.GuardShared','recursive write not compared'),
    @('Safety','(from.Readonly || !Algebra.Structural(from.Item, s.Item, trail))','false','shared array widened'),
    @('Safety','if (Transient(source, target, "$", own, trail) is Issue passing) return Answer.Refuse(passing);','','check that does not last'),
    @('Safety','if (own == Ownership.Shared) return null;','','arm chosen by a member that can change'),
    @('Safety',': Keeps(from, to, own, trail) ? null : May(at, from, to);',': null;','member that can change'),
    @('Safety','GuardMember(m, target) is Issue e','GuardMember(m.Readonly ? m : m with { Kind = MemberKind.Data }, target) is Issue e','dictionary owns setter result'),
    @('Safety','GuardMember(m, target) is Issue e','Guard(m.Type, target.Type, path + "." + m.Key, Inner(own, m), trail) is Issue e','dictionary writes getter'),
    @('Safety','if (!m.Readonly && n is { Readonly: true, Computed: true })','if (!m.Readonly && n is { Readonly: true, Computed: true } && m.Readonly)','write to a getter'),
    @('Safety','if (m.Computed || useful','if (useful','answer of a getter taken to last'),
    @('Safety','m is { Computed: true } ? Ownership.Shared : Inner(own)','Inner(own)','what a getter gives taken for new'),
    @('Safety','shared && !to.Optional && from?.Optional != false','shared && !shared','member that can go'),
    @('Safety','(x != null || silent) && (','x != null && (','write regained through unknown'),
    @('Safety','(Frozen(a) || n == null','(n == null','JSON written through a schema'),
    @('Safety','Frozen(b) && !Frozen(a) && own','Frozen(b) && !Frozen(b) && own','shared object taken for JSON'),
    @('Safety','Readonly = m.Readonly || !writes','Readonly = m.Readonly || writes','write regained through instanceof'),
    @('Safety','Type = Silence(m.Type, named)','Type = m.Type','write regained below a silent view'),
    @('Algebra','!a.Lineage.Contains(b.Lineage[0]) && !b.Lineage.Contains(a.Lineage[0])','false','unrelated classes sharing an object'),
    @('Safety','if (!y.Lineage.IsEmpty && !x.Lineage.Contains(y.Lineage[0])) return false;','','instance proven by shape'),
    @('Safety','o.IsInstance(name) ? null','true ? null','instance by shape alone'),
    @('Runtime','else if (!m.Optional && !o.Has(m.Key))','else if (m.Own && !m.Optional && !o.Has(m.Key))','missing method accepted'),
    @('Runtime','m.Own && !m.Optional && o.Inherited(m.Key) != null','m.Own && !m.Own','copy without a class member'),
    @('Evaluator','if (marginal.Error?.Reason != Reason.Transient) return marginal;','return marginal;','arm forgotten by a member query')
)
if ($Only) {
    foreach ($name in $Only) {
        if (!($changes | Where-Object { $_[3] -eq $name })) { throw "Unknown mutation $name" }
    }
}
$missed = @()
Push-Location $work
try {
    foreach ($change in $changes) {
        if ($Only -and $change[3] -notin $Only) { continue }
        $file = Join-Path $work ("Caldril.Shapes/" + $change[0] + ".cs")
        $original = [IO.File]::ReadAllBytes($file)
        $text = [IO.File]::ReadAllText($file)
        if ($text.Split([string[]]@($change[1]),[StringSplitOptions]::None).Length -ne 2) {
            throw "Mutation must match once: $($change[3])"
        }
        try {
            [IO.File]::WriteAllText($file,$text.Replace($change[1],$change[2]))
            $build = dotnet build Caldril.Shapes.slnx -c Release --nologo
            if ($LASTEXITCODE) { throw ($build -join [Environment]::NewLine) }
            $log = dotnet Caldril.Shapes.Tests/bin/Release/net10.0/Caldril.Shapes.Tests.dll 2>&1
            $status = $LASTEXITCODE
            $failure = $log | Select-String 'InvalidOperationException: Law/group' | Select-Object -First 1
            if (!$status -or !$failure) { $missed += $change[3]; Write-Output "MISSED $($change[3])" }
            else { Write-Output "Caught $($change[3]) - $failure" }
        } finally {
            [IO.File]::WriteAllBytes($file,$original)
            if ((Get-FileHash $file).Hash -ne (Get-FileHash (Join-Path $root ("Caldril.Shapes/" + $change[0] + ".cs"))).Hash) {
                throw "Restore mismatch for $file"
            }
        }
    }
} finally {
    dotnet clean Caldril.Shapes.slnx -c Release --nologo | Out-Null
    Pop-Location
}
if ($missed) { throw "No assertion caught: $($missed -join ', ')" }
