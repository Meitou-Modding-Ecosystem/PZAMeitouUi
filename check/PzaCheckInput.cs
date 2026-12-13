// PZA's Meitou UI: pointer helpers for the OFFLINE check tools. Author: PZA. Licence: GPLv3 or later. Compiled into every PZA Meitou mod's check
// tool beside PzaFitCheck (never into a mod).
//
// Meitou 0.27.1-nightly.20261210.2 (MyGuiScreenHost "act on the release"): a button, a tab, close and pin act on the release OVER them,
// through MyGuiScreenHost.PointerUp(Vector2); the old PointerUp() without a position now cancels the press. The game's PlayerInterface.MouseUp
// passes the position, so the windows work in game; a check that clicks with PointerDown + PointerUp() saw every click do nothing.
using System.Numerics;
using System.Reflection;
using Meitou.Game.Ui;

namespace PZA.MeitouUi;

public static class PzaCheckInput
{
    static readonly MethodInfo? s_upAt = typeof(MyGuiScreenHost).GetMethod("PointerUp", [typeof(Vector2)]);

    /// <summary>Releases the left button at <paramref name="p"/>: with the position where Meitou takes one (the click acts), else as before.</summary>
    public static void Release(MyGuiScreenHost host, Vector2 p)
    {
        if (s_upAt is not null) s_upAt.Invoke(host, [p]);
        else host.PointerUp();
    }

    /// <summary>A left click at <paramref name="p"/>: press, then release there.</summary>
    public static void Click(MyGuiScreenHost host, Vector2 p)
    {
        host.PointerDown(p);
        Release(host, p);
    }
}
