// PZA's Meitou UI. Author: PZA. Licence: GPLv3 or later.
// Text that fits its widget (the user, 2026-11-17: "our menus are not fitting into their windows (the text)"). Meitou draws in-game text at
// least 16 px high at 1080 lines (Kenshi's own font is 13.9), so layouts made for Kenshi's size spill. Three parts:
//   - Paragraphs: long text (help pages) goes into a scrolling list, wrapped by the real font at the list's real width (PzaFont).
//   - The fit pass (after every bind): a one-line label or button caption still too wide wraps when its box has room for two lines, else is
//     cut with "..." and the whole text goes into its tooltip. It logs the first time it fires for a widget (a rule that never logs is untested).
//   - PzaFitCheck (check\PzaFitCheck.cs, in every mod's offline check): every string of every window in en / ru / zh / ja at three screen
//     sizes against its widget, with the fit pass off, so a layout that only fits by being cut fails there.
using System.Globalization;
using System.Linq.Expressions;
using System.Reflection;
using System.Runtime.CompilerServices;
using Meitou.Data.Ui;
using Meitou.Game.Ui;

namespace PZA.MeitouUi;

public static class PzaFit
{
    /// <summary>The fit pass on (the offline check turns it off to see the raw layout).</summary>
    public static bool Enabled { get; set; } = true;

    /// <summary>The standard font resource every PZA text uses unless its skin names another.</summary>
    public const string StandardFont = "Kenshi_StandardFont_Medium";

    /// <summary>Where fonts come from when the host's resources are not readable: a Kenshi install and a language (the offline check sets them).</summary>
    public static string? KenshiDir { get; set; }
    public static string Lang { get; set; } = "en";

    static Func<MyGuiScreenHost, MyGuiResources?>? s_resGetter;
    static bool s_resResolved;
    static readonly ConditionalWeakTable<MyGuiResources, Dictionary<string, string?>> s_skinFonts = new();
    static readonly Dictionary<(string WindowId, string List), (PzaFont? Font, float Width, string Text, int Fallback, List<string> Rows)> s_paraCache = [];
    static readonly HashSet<string> s_logged = new(StringComparer.Ordinal);

    /// <summary>The MyGUI resources a host was made with (its constructor's argument).</summary>
    public static MyGuiResources? Resources(MyGuiScreenHost host)
    {
        if (!s_resResolved)
        {
            s_resResolved = true;
            var field = typeof(MyGuiScreenHost).GetFields(BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public)
                .FirstOrDefault(f => f.FieldType == typeof(MyGuiResources));
            if (field is not null)
            {
                var p = Expression.Parameter(typeof(MyGuiScreenHost), "host");
                s_resGetter = Expression.Lambda<Func<MyGuiScreenHost, MyGuiResources?>>(Expression.Field(p, field), p).Compile();
            }
        }
        return s_resGetter?.Invoke(host);
    }

    /// <summary>A font resource at a viewport height: from the Kenshi install when <see cref="KenshiDir"/> is set, else as the game loaded it.</summary>
    public static PzaFont? Font(MyGuiResources? res, string fontName, int viewportHeight) =>
        KenshiDir is { } dir ? PzaFont.FromInstall(dir, Lang, fontName, viewportHeight)
        : res is not null ? PzaFont.FromLoaded(res.LoadedFiles, fontName, viewportHeight) : null;

    /// <summary>The font a control's text is drawn in: its FontName, else its skin template's, else the standard font.</summary>
    public static string FontName(MyGuiResources? res, UiControl c)
    {
        if (c.Properties.GetValueOrDefault("FontName") is { } direct) return direct;
        if (res is null) return StandardFont;
        var map = s_skinFonts.GetOrCreateValue(res);
        if (!map.TryGetValue(c.Skin, out var skinFont))
        {
            skinFont = res.Templates.TryGetValue(c.Skin, out var t)
                ? t.Descendants("Property").FirstOrDefault(p => (string?)p.Attribute("key") == "FontName")?.Attribute("value")?.Value
                : null;
            map[c.Skin] = skinFont;
        }
        return skinFont ?? StandardFont;
    }

    /// <summary>Where a control's text is laid out (its skin's text part less padding); null when the skin has no text.</summary>
    public static UiRect? TextRect(MyGuiResources? res, UiControl c, int viewportHeight)
    {
        if (res is null) return c.Bounds;
        if (!res.Skins.TryGetValue(c.Skin, out var skin)) return null;
        bool hasText = false;
        foreach (var p in skin.Parts)
            if (p.Type is "SimpleText" or "EditText") { hasText = true; break; }
        return hasText ? ContentRect(res, c) : null;   // the skin's text part aligned in the bounds, less TextPadding
    }

    /// <summary>UiTextLayout.ContentRect through whichever overload the RUNNING Meitou has. 0.3.2: Meitou 0.21+ added an optional `scale`
    /// parameter, so the 0.20.1 two-argument call threw MissingMethodException there (every bind of a window with text fitting faulted; after 50
    /// the window stayed off). Looked up and compiled once, with optional parameters filled from their defaults.</summary>
    static UiRect ContentRect(MyGuiResources res, UiControl c) => (s_contentRectFactory ??= BuildContentRectFactory())(res, c);

    static Func<MyGuiResources, UiControl, UiRect> BuildContentRectFactory()
    {
        var method = typeof(UiTextLayout).GetMethods(BindingFlags.Public | BindingFlags.Static)
            .Where(m => m.Name == "ContentRect" && m.ReturnType == typeof(UiRect))
            .Where(m => { var p = m.GetParameters(); return p.Length >= 2 && p[0].ParameterType == typeof(MyGuiResources)
                && p[1].ParameterType == typeof(UiControl) && p.Skip(2).All(x => x.IsOptional); })
            .OrderBy(m => m.GetParameters().Length).First();
        var ps = method.GetParameters();
        var resParam = Expression.Parameter(typeof(MyGuiResources), "res");
        var ctrlParam = Expression.Parameter(typeof(UiControl), "c");
        var args = new Expression[ps.Length];
        args[0] = resParam;
        args[1] = ctrlParam;
        for (int i = 2; i < ps.Length; i++)
        {
            var pt = ps[i].ParameterType;
            object? def = ps[i].HasDefaultValue ? ps[i].DefaultValue : null;
            args[i] = def is null ? Expression.Default(pt) : Expression.Convert(Expression.Constant(def), pt);
        }
        return Expression.Lambda<Func<MyGuiResources, UiControl, UiRect>>(Expression.Call(method, args), resParam, ctrlParam).Compile();
    }

    static Func<MyGuiResources, UiControl, UiRect>? s_contentRectFactory;

    /// <summary>Wraps paragraphs into list rows that fit <paramref name="list"/>'s rows (as last laid out) in the real font; before the first layout,
    /// at about <paramref name="fallbackChars"/> characters. Blank lines between paragraphs stay.</summary>
    public static List<string> Paragraphs(PzaWindow w, string list, string text, int fallbackChars = 50) =>
        new(ParagraphsCached(w, list, text, fallbackChars));

    internal static IReadOnlyList<string> ParagraphsCached(PzaWindow w, string list, string text, int fallbackChars = 50)
    {
        var key = (w.Id, list);
        var host = w.Host;
        float? rowWidth = host is null ? null : w.RowWidth(list);
        if (rowWidth is { } width && host is not null && Font(Resources(host), StandardFont, w.LastHeight) is { } font)
        {
            if (s_paraCache.TryGetValue(key, out var cached)
                && ReferenceEquals(cached.Font, font)
                && cached.Width == width
                && cached.Text == text)
                return cached.Rows;
            var wrapped = font.Wrap(text, width - 2);
            s_paraCache[key] = (font, width, text, fallbackChars, wrapped);
            return wrapped;
        }
        // logged once per window, list and reason: a wrap by characters does not know the list's width (2026-12-21: help pages cut at the edge)
        string why = host is null ? "no host yet" : rowWidth is null ? "the list has no drawn row" : "no font (" + string.Join(", ",
            (Resources(host)?.LoadedFiles ?? ["no resources"]).Where(f => f.Contains("font", StringComparison.OrdinalIgnoreCase) || f == "no resources")) + ")";
        if (s_logged.Add(w.Id + "/" + list + "/wrap/" + why)) PzaUi.Log($"PZA's Meitou UI: '{w.Id}' {list}: wrapped by characters: {why}");
        if (s_paraCache.TryGetValue(key, out var fbCached)
            && fbCached.Font is null
            && float.IsNaN(fbCached.Width)
            && fbCached.Fallback == fallbackChars
            && fbCached.Text == text)
            return fbCached.Rows;
        var rows = CharWrap(text, fallbackChars);
        s_paraCache[key] = (null, float.NaN, text, fallbackChars, rows);
        return rows;
    }

    /// <summary>Whether a line fits a list's rows, in the real font at the list's real width (as last laid out); null before the list was drawn
    /// (wrap by characters until then). For a mod that wraps its own way (colours, indents): cut where this says no.</summary>
    public static Func<string, bool>? RowFits(PzaWindow w, string list)
    {
        if (w.RowWidth(list) is not { } width || w.Host is not { } host || Font(Resources(host), StandardFont, w.LastHeight) is not { } font) return null;
        return line => font.Width(line) <= width - 2;
    }

    /// <summary>A plain character-count wrap (before a font is known).</summary>
    public static List<string> CharWrap(string text, int width)
    {
        var rows = new List<string>();
        foreach (var para in text.Replace("\\n", "\n").Replace("\r", "").Split('\n'))
        {
            var line = new System.Text.StringBuilder();
            foreach (var word in para.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            {
                if (line.Length > 0 && line.Length + 1 + word.Length > width) { rows.Add(line.ToString()); line.Clear(); }
                if (line.Length > 0) line.Append(' ');
                line.Append(word);
            }
            rows.Add(line.ToString());
        }
        return rows;
    }

    /// <summary>Punctuation a language's font may lack (the ru and ja fonts' Codes have no dashes or guillemets: a box in Meitou's faithful look)
    /// and the plain character drawn instead.</summary>
    static readonly (char From, string To)[] Plain =
        [('—', "-"), ('–', "-"), ('«', "\""), ('»', "\""), ('“', "\""), ('”', "\""), ('‘', "'"), ('’', "'"), ('…', "...")];

    static (char From, string To)[] ComputeMissingPlain(PzaFont font)
    {
        List<(char From, string To)>? list = null;
        foreach (var p in Plain)
            if (!font.Draws(p.From)) (list ??= []).Add(p);
        return list is null ? [] : list.ToArray();
    }

    static bool ContainsAny(string text, (char From, string To)[] missing)
    {
        for (int i = 0; i < missing.Length; i++)
            if (text.IndexOf(missing[i].From) >= 0) return true;
        return false;
    }

    static string ReplaceMissing(string text, (char From, string To)[] missing)
    {
        for (int i = 0; i < missing.Length; i++)
        {
            var (from, to) = missing[i];
            if (text.IndexOf(from) >= 0)
                text = to.Length == 1 ? text.Replace(from, to[0]) : text.Replace(from.ToString(), to);
        }
        return text;
    }

    /// <summary>Replaces punctuation the window's font cannot draw with a plain one (always on, also in the offline check).</summary>
    internal static void Substitute(PzaWindow w, UiBindings b, MyGuiScreenHost host)
    {
        if (Font(Resources(host), StandardFont, w.LastHeight) is not { } font) return;
        var missing = font.MissingPlain ??= ComputeMissingPlain(font);
        if (missing.Length == 0) return;

        List<(string Key, string Text)>? textEdits = null;
        foreach (var (name, text) in b.Text)
        {
            string fixedText = ReplaceMissing(text, missing);
            if (!ReferenceEquals(fixedText, text) && fixedText != text)
                (textEdits ??= []).Add((name, fixedText));
        }
        if (textEdits is not null)
            foreach (var (name, fixedText) in textEdits) b.Text[name] = fixedText;

        List<(string List, List<UiListItem> Items)>? listEdits = null;
        foreach (var (list, items) in b.Lists)
        {
            bool any = false;
            for (int i = 0; i < items.Count; i++)
                if (ContainsAny(items[i].Caption, missing)) { any = true; break; }
            if (!any) continue;
            var updated = new List<UiListItem>(items.Count);
            for (int i = 0; i < items.Count; i++)
            {
                var item = items[i];
                updated.Add(item with { Caption = ReplaceMissing(item.Caption, missing) });
            }
            (listEdits ??= []).Add((list, updated));
        }
        if (listEdits is not null)
            foreach (var (list, updated) in listEdits) b.Lists[list] = updated;
    }

    static MyGuiScreenFrame? FindFrame(MyGuiScreenHost host, string id)
    {
        foreach (var f in host.LastFrame)
            if (f.Id == id) return f;
        return null;
    }

    static UiControl? FindControl(MyGuiScreenFrame frame, string name)
    {
        foreach (var c in frame.Controls)
            if (c.Name == name) return c;
        return null;
    }

    /// <summary>The fit pass over one window's bound texts (PzaWindow.ApplyBind calls it after the mod's Bind).</summary>
    internal static void Apply(PzaWindow w, UiBindings b, MyGuiScreenHost host)
    {
        if (!Enabled || b.Text.Count == 0) return;
        var frame = FindFrame(host, w.Id);
        if (frame is null) return;
        var res = Resources(host);
        int h = w.LastHeight;
        List<(string Name, string Text)>? edits = null;
        foreach (var (name, text) in b.Text)
        {
            if (string.IsNullOrEmpty(text) || name.Contains('@')) continue;
            var c = FindControl(frame, name);
            if (c is null || c.Type == "EditBox" || TextRect(res, c, h) is not { Width: > 4 } r) continue;
            if (Font(res, FontName(res, c), h) is not { } font) return;
            bool wrap = c.Properties.GetValueOrDefault("WordWrap") == "true"
                || b.Properties.TryGetValue(name, out var p) && p.GetValueOrDefault("WordWrap") == "true";
            if (wrap)
            {
                var lines = font.Wrap(text, r.Width);
                int fit = Math.Max(1, (int)(r.Height / font.LineHeight));
                if (lines.Count <= fit) continue;
                (edits ??= []).Add((name, string.Join("\n", lines.Take(fit - 1).Append(font.Ellipsize(lines[fit - 1], r.Width)))));
                PzaWindow.Tooltip(b, name, text);
                Once(w, name, $"wrapped text {lines.Count} lines in a box for {fit}: cut, whole text in the tooltip");
                continue;
            }
            if (font.WidestLine(text) <= r.Width) continue;
            if (r.Height >= 2 * font.LineHeight && c.Type == "TextBox")
            {
                PzaWindow.Props(b, name, ("WordWrap", "true"), ("TextAlign", "Left Top"));
                Once(w, name, "one-line text too wide: wrapped (its box has room for two lines)");
                continue;
            }
            (edits ??= []).Add((name, string.Join("\n", text.Split('\n').Select(l => font.Ellipsize(l, r.Width)))));
            if (!(b.Properties.TryGetValue(name, out var tp) && tp.ContainsKey("tooltip_text"))) PzaWindow.Tooltip(b, name, text);
            Once(w, name, $"text {font.WidestLine(text):0} px in {r.Width:0} px: cut with '...', whole text in the tooltip");
        }
        if (edits is not null)
            foreach (var (name, newText) in edits) b.Text[name] = newText;
    }

    /// <summary>Meitou's row padding in a list without a line skin: TextPadding "4 2 4 2" (UiDocument.Widgets ListRows), 2 px above and below.</summary>
    const float RowPadding = 4;

    /// <summary>List rows as tall as the text Meitou draws in them. A ListBox row is the skin's HeightLine (Kenshi's size) unless the binding sets
    /// "LineHeight" (pixels; Meitou's own jobs list does), but Meitou draws its text taller than Kenshi's, so every PZA list clipped the
    /// tails of g / y / p and wrapped help lines overlapped (seen at 4K, 2026-11-18: "squad, by" drawn as "souad. bv"). A list whose
    /// binding already sets LineHeight keeps it.</summary>
    internal static void ListRows(PzaWindow w, UiBindings b, MyGuiScreenHost host)
    {
        if (b.Lists.Count == 0) return;
        var font = Font(Resources(host), StandardFont, w.LastHeight);
        if (font is null) return;
        string px = font.RowLineHeightPx ??= Px(MathF.Ceiling(font.LineHeight + RowPadding));
        foreach (var list in b.Lists.Keys)
        {
            if (b.Properties.TryGetValue(list, out var p) && p.ContainsKey("LineHeight")) continue;
            PzaWindow.Props(b, list, ("LineHeight", px));
            Once(w, list, $"list rows {px} px (font line {Px(font.LineHeight)} px)");
        }
    }

    static void Once(PzaWindow w, string name, string what)
    {
        if (s_logged.Add(w.Id + "/" + name + "/" + Lang)) PzaUi.Log($"PZA's Meitou UI: fit '{w.Id}' {name}: {what}");
    }

    internal static string Px(float v) => v.ToString("0", CultureInfo.InvariantCulture);
}
