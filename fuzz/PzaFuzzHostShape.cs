// The HostShape fuzz target (author PZA, GPLv3 or later): GameHost members found by shape on the old layout and on the split one
// (Meitou 0.26.3-nightly.20261205.2). Synthetic hosts stand in for GameHost: the member on the host itself, in one sub-object, in two
// different sub-objects (ambiguous, so not found), in none, the wrong parameter list, the wrong return type, a property sub-object; the
// owner it gives must be the object that really holds the method, and HostOf must give the host back from the host or from a sub-object
// that captured it.
using System.Reflection;

namespace PZA.MeitouUi.Fuzz;

public static class PzaFuzzHostShape
{
    class HostBase { }
    sealed class Feed(HostBase h) { internal object Decoy = new(); internal HostBase Held = h; internal int Tick(int x) => x; internal bool Flag() => true; }
    sealed class Sync(HostBase h) { internal HostBase Held = h; internal int Tick(int x) => x + 1; internal float Range => 7f; }
    sealed class Plain { internal object Decoy = new(); internal int Other(int x) => x; }
    sealed class OldHost : HostBase { internal int Tick(int x) => x; internal Feed? Characters; }
    sealed class NewHost : HostBase { internal Feed? Characters; internal Sync? Camera { get; set; } internal Plain? Odd; }
    sealed class OneHost : HostBase { internal Feed? Characters; internal Plain? Odd; }
    sealed class PropHost : HostBase { internal Sync? Camera { get; set; } }
    sealed class NoHost : HostBase { internal Plain? Odd; internal int Count; }

    public static void Run(PzaFuzz fz)
    {
        int kind = fz.Below(7);
        string name = fz.Chance(0.2) ? "Nope" : "Tick";
        var args = fz.Chance(0.15) ? new[] { typeof(string) } : new[] { typeof(int) };
        Type? ret = fz.Chance(0.2) ? typeof(string) : fz.Chance(0.4) ? typeof(int) : null;
        Type host; HostBase inst;
        switch (kind)
        {
            case 0: host = typeof(OldHost); inst = new OldHost { Characters = new Feed(null!) }; break;
            case 1: host = typeof(OneHost); inst = new OneHost { Characters = new Feed(null!), Odd = new Plain() }; break;
            case 2: host = typeof(NewHost); inst = new NewHost { Characters = new Feed(null!), Camera = new Sync(null!) }; break;   // two homes: not found
            case 3: host = typeof(NoHost); inst = new NoHost(); break;
            case 4: host = typeof(OneHost); inst = new OneHost { Characters = new Feed(null!) }; name = "Flag"; args = []; break;
            case 5: host = typeof(NewHost); inst = new NewHost { Characters = new Feed(null!), Camera = new Sync(null!), Odd = new Plain() }; name = "Other"; args = [typeof(int)]; break;
            default: host = typeof(PropHost); inst = new PropHost { Camera = new Sync(null!) }; break;   // reached through a property
        }
        bool expectFound = kind switch
        {
            0 or 1 or 6 => name == "Tick" && args[0] == typeof(int) && (ret is null || ret == typeof(int)),
            4 => ret is null || ret == typeof(bool),
            5 => ret is null || ret == typeof(int),
            _ => false,
        };
        var m = PzaHostShape.Find(host, name, args, out var via, ret);
        fz.Count(m is null ? "none" : kind == 0 ? "own" : "sub");
        fz.Expect((m is not null) == expectFound, $"kind {kind} {name}({args.Length}) ret {ret?.Name}: found={m is not null}, expected {expectFound}");
        if (m is not null)
        {
            var o = PzaHostShape.Owner(inst, via);
            fz.Expect(o is not null && m.DeclaringType!.IsInstanceOfType(o), $"kind {kind}: the owner is not the object that holds {m.DeclaringType?.Name}");
            fz.Expect(kind is 0 || via is not null, "a sub-object method came back with no way to reach it");
            fz.Expect(kind is not 6 || via is PropertyInfo, "the property sub-object was not reached through its property");
        }
        // a property by shape: only Sync has Range, so GameHost kinds 2 and 6 find it through their Camera, the rest have none
        var pr = PzaHostShape.FindProperty(host, "Range", typeof(float), out var pvia);
        fz.Expect((pr is not null) == (kind is 2 or 5 or 6), $"kind {kind}: Range property found={pr is not null}");
        if (pr is not null) fz.Expect(pvia is not null && pr.GetValue(PzaHostShape.Owner(inst, pvia)) is 7f, "the Range property was read from the wrong object");
        fz.Expect(PzaHostShape.FindProperty(host, "Range", typeof(int), out _) is null, "a property of another type was found");
        // HostOf: the host itself, or a sub-object that captured it, never an unrelated object
        var feed = new Feed(inst);
        fz.Expect(ReferenceEquals(PzaHostShape.HostOf(inst, typeof(HostBase)), inst), "HostOf did not give the host back");
        fz.Expect(ReferenceEquals(PzaHostShape.HostOf(feed, typeof(HostBase)), inst), "HostOf did not find the host held by the sub-object");
        fz.Expect(PzaHostShape.HostOf(new Plain(), typeof(HostBase)) is null, "HostOf invented a host");
        fz.Expect(PzaHostShape.HostOf(null, typeof(HostBase)) is null, "HostOf of null");
    }
}

