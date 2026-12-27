using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace SwitcherBrowser;

/// <summary>
/// Ad blocking that works like Brave Shields: it reads the same filter lists Brave uses (Brave's default list with
/// uBlock and EasyList rules, EasyPrivacy, the cookie-notice list and Brave's own lists) and the same scriptlet
/// resources, and applies them three ways: network rules block requests, cosmetic rules hide page elements, and
/// scriptlets (+js) patch pages such as YouTube before their own code runs.
/// The lists are copied from Brave's profile into %LocalAppData%\SwitcherBrowser\filters whenever Brave has newer ones.
/// </summary>
internal sealed class AdEngine
{
    /// <summary>The engine with Brave's lists; null while they load, and when there are none (the short built-in list in <see cref="AdBlock"/> is used then).</summary>
    public static volatile AdEngine? Current;
    /// <summary>Loading is over, with or without lists.</summary>
    public static volatile bool Loaded;
    public int NetworkRules, CosmeticRules, Scriptlets;

    // ------------------------------------------------------------------ loading

    public static readonly string FilterDir = Path.Combine(Store.Dir, "filters");
    static string BraveData => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "BraveSoftware", "Brave-Browser", "User Data");
    const string ResourcesComponent = "mfddibmblmbccpadfndgakiopmmhebop";

    /// <summary>Copies Brave's current lists (if Brave is installed), then builds the engine in the background.</summary>
    public static void StartLoading()
    {
        var t = new Thread(() =>
        {
            try
            {
                SyncFromBrave();
                var e = new AdEngine();
                foreach (var f in Directory.Exists(FilterDir) ? Directory.GetFiles(FilterDir, "*.txt") : Array.Empty<string>())
                    e.AddList(File.ReadAllLines(f));
                var res = Path.Combine(FilterDir, "resources.json");
                if (File.Exists(res)) e.LoadResources(File.ReadAllText(res));
                e.Finish();
                if (e.NetworkRules > 0) Current = e; // no lists (Brave was never here): an empty engine would block nothing at all
            }
            catch (Exception ex) { Store.Log(ex); }
            finally { Loaded = true; }
        }) { IsBackground = true, Name = "ad lists", Priority = ThreadPriority.BelowNormal };
        t.Start();
    }

    /// <summary>For checking: loads the lists and tries some known ad and normal addresses.</summary>
    public static void SelfTest(string outFile)
    {
        var sw = System.Diagnostics.Stopwatch.StartNew();
        StartLoading();
        while (!Loaded && sw.ElapsedMilliseconds < 60000) Thread.Sleep(50);
        var e = Current; var sb = new StringBuilder();
        if (e == null) { File.WriteAllText(outFile, "no lists"); return; }
        sb.AppendLine($"loaded in {sw.ElapsedMilliseconds} ms: {e.NetworkRules} network, {e.CosmeticRules} cosmetic, {e.Scriptlets} scriptlets, {e._res.Count} resources, generic {e._generic.Count}");
        var cases = new (string Url, string Page, ReqType T)[]
        {
            ("https://pagead2.googlesyndication.com/pagead/js/adsbygoogle.js", "www.example.com", ReqType.Script),
            ("https://securepubads.g.doubleclick.net/tag/js/gpt.js", "www.cnn.com", ReqType.Script),
            ("https://www.google-analytics.com/analytics.js", "www.example.com", ReqType.Script),
            ("https://www.youtube.com/api/stats/ads?ver=2", "www.youtube.com", ReqType.Xhr),
            ("https://www.youtube.com/pagead/viewthroughconversion/123", "www.youtube.com", ReqType.Image),
            ("https://static.doubleclick.net/instream/ad_status.js", "www.youtube.com", ReqType.Script),
            ("https://connect.facebook.net/en_US/fbevents.js", "www.example.com", ReqType.Script),
            ("https://cdn.taboola.com/libtrc/loader.js", "www.example.com", ReqType.Script),
            ("https://www.youtube.com/s/player/abc/base.js", "www.youtube.com", ReqType.Script),
            ("https://i.ytimg.com/vi/abc/hqdefault.jpg", "www.youtube.com", ReqType.Image),
            ("https://www.google.com/search?q=test", "www.google.com", ReqType.Xhr),
            ("https://store.steampowered.com/app/570", "store.steampowered.com", ReqType.Xhr),
            ("https://cdn.jsdelivr.net/npm/jquery/dist/jquery.min.js", "www.example.com", ReqType.Script),
        };
        foreach (var c in cases)
        {
            var host = new Uri(c.Url).Host;
            var t0 = sw.Elapsed;
            bool b = e.ShouldBlock(c.Url, host, c.Page, c.T);
            sb.AppendLine($"{(b ? "BLOCK" : "allow")}  {(sw.Elapsed - t0).TotalMilliseconds:0.000} ms  {c.Url}");
        }
        var t1 = sw.Elapsed; var yt = e.PageScript("www.youtube.com");
        sb.AppendLine($"youtube page script: {yt.Length / 1024} KB, built in {(sw.Elapsed - t1).TotalMilliseconds:0} ms, scriptlet calls: {System.Text.RegularExpressions.Regex.Matches(yt, @"\}\)\(\);try|try\{\(function").Count}");
        File.WriteAllText(outFile, sb.ToString());
    }

    static void SyncFromBrave()
    {
        Directory.CreateDirectory(FilterDir);
        if (!Directory.Exists(BraveData)) return;
        foreach (var comp in Directory.GetDirectories(BraveData))
        {
            var name = Path.GetFileName(comp);
            if (name.Length != 32 || !name.All(c => c >= 'a' && c <= 'p')) continue; // Brave's component folders
            var newest = Directory.GetDirectories(comp).OrderByDescending(d => Version.TryParse(Path.GetFileName(d), out var v) ? v : new Version()).FirstOrDefault();
            if (newest == null) continue;
            foreach (var (src, dst) in new[] { (Path.Combine(newest, "list.txt"), Path.Combine(FilterDir, name + ".txt")), (Path.Combine(newest, "resources.json"), Path.Combine(FilterDir, "resources.json")) })
            {
                try
                {
                    if (!File.Exists(src)) continue;
                    if (File.Exists(dst) && File.GetLastWriteTimeUtc(dst) >= File.GetLastWriteTimeUtc(src)) continue;
                    File.Copy(src, dst, true);
                    File.SetLastWriteTimeUtc(dst, File.GetLastWriteTimeUtc(src));
                }
                catch { }
            }
        }
    }

    // ------------------------------------------------------------------ network rules

    [Flags] enum T { None = 0, Script = 1, Image = 2, Style = 4, Xhr = 8, Frame = 16, Media = 32, Font = 64, Socket = 128, Ping = 256, Other = 512, Doc = 1024, All = 2047 }

    sealed class Net
    {
        public string Raw = "";
        public string Pat = "";          // lower-case unless MatchCase
        public bool Host, Start, End, Exception, Important, MatchCase;
        public Regex? Rx; public string? RxSrc;
        public T Types = T.All & ~T.Doc;
        public int Party;                // 0 any, 1 first party only, 2 third party only
        public string[]? Incl, Excl;     // domain=
    }

    readonly Dictionary<string, List<Net>> _block = new(), _allow = new();
    readonly List<Net> _blockAny = new(), _allowAny = new();
    readonly HashSet<string> _bad = new();
    readonly List<Net> _pending = new();

    // cosmetic
    readonly List<string> _generic = new();
    readonly HashSet<string> _genericExcepted = new();          // ##sel removed everywhere by #@#sel
    sealed class Cos { public string Sel = ""; public string[] Incl = Array.Empty<string>(), Excl = Array.Empty<string>(); public bool Exception, Script; }
    readonly Dictionary<string, List<Cos>> _cos = new();        // by domain (or "google." for google.*)
    readonly List<(Net Rule, string Kind)> _hideExceptions = new(); // @@||site^$generichide / elemhide / specifichide

    // scriptlet resources
    readonly Dictionary<string, (string Code, string[] Deps)> _res = new(StringComparer.OrdinalIgnoreCase);

    void AddList(IEnumerable<string> lines)
    {
        foreach (var raw in lines)
        {
            var l = raw.Trim();
            if (l.Length < 2 || l[0] == '!' || l[0] == '[') continue;
            try
            {
                if (TryCosmetic(l)) continue;
                ParseNet(l);
            }
            catch { }
        }
    }

    bool TryCosmetic(string l)
    {
        int i = l.IndexOf('#');
        if (i < 0) return false;
        string sep; int at;
        if ((at = l.IndexOf("#@#", StringComparison.Ordinal)) >= 0) sep = "#@#";
        else if ((at = l.IndexOf("##", StringComparison.Ordinal)) >= 0) sep = "##";
        else if (l.Contains("#?#") || l.Contains("#$#") || l.Contains("#@?#") || l.Contains("#@$#") || l.Contains("#%#")) return true; // procedural / snippets: not supported
        else return false;
        var doms = l[..at];
        var body = l[(at + sep.Length)..];
        bool ex = sep == "#@#";
        if (body.StartsWith("^") || body.Length == 0) return true; // HTML filtering: not supported
        if (doms.Contains('/') || doms.Contains('$') || doms.Contains('|')) return false; // a network rule with # in it
        var (incl, excl) = Domains(doms, ',');
        if (body.StartsWith("+js(") && body.EndsWith(")"))
        {
            Scriptlets++;
            AddCos(new Cos { Sel = body[4..^1], Incl = incl, Excl = excl, Exception = ex, Script = true });
            return true;
        }
        var sel = CssFor(body);
        if (sel == null) return true;
        CosmeticRules++;
        if (incl.Length == 0 && excl.Length == 0)
        {
            if (ex) _genericExcepted.Add(sel); else _generic.Add(sel);
            return true;
        }
        if (incl.Length == 0) { if (!ex) { _generic.Add(sel); AddCos(new Cos { Sel = sel, Incl = excl, Exception = true }); } return true; } // ~a.com##x: everywhere except a.com
        AddCos(new Cos { Sel = sel, Incl = incl, Excl = excl, Exception = ex });
        return true;
    }

    static readonly string[] Procedural = { ":has-text(", ":-abp-", ":xpath(", ":upward(", ":matches-css", ":min-text-length(", ":watch-attr(", ":others(", ":matches-attr(", ":matches-path(", ":matches-prop(", ":nth-ancestor(", ":shadow(", ":contains(", ":spath(", ":if(", ":if-not(", ":matches-media(" };

    /// <summary>The CSS rule for a cosmetic filter, or null when it can't be done with plain CSS.</summary>
    static string? CssFor(string body)
    {
        foreach (var p in Procedural) if (body.Contains(p, StringComparison.Ordinal)) return null;
        if (body.EndsWith(":remove()")) return body[..^9] + "{display:none!important}";
        int st = body.IndexOf(":style(", StringComparison.Ordinal);
        if (st > 0 && body.EndsWith(")")) return body[..st] + "{" + body[(st + 7)..^1] + "}";
        if (body.Contains(":remove-attr(") || body.Contains(":remove-class(")) return null;
        return body + "{display:none!important}";
    }

    void AddCos(Cos c)
    {
        foreach (var d in c.Incl)
        {
            var key = d.EndsWith(".*") ? d[..^1] : d;
            if (!_cos.TryGetValue(key, out var list)) _cos[key] = list = new();
            list.Add(c);
        }
    }

    static (string[] Incl, string[] Excl) Domains(string s, char sep)
    {
        if (s.Length == 0) return (Array.Empty<string>(), Array.Empty<string>());
        var parts = s.Split(sep, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(p => p.ToLowerInvariant()).ToList();
        return (parts.Where(p => p[0] != '~').ToArray(), parts.Where(p => p[0] == '~').Select(p => p[1..]).ToArray());
    }

    static readonly Regex OptsOk = new(@"^[\w~=|.,*\-:/]+$", RegexOptions.Compiled);

    void ParseNet(string l)
    {
        var n = new Net { Raw = l };
        if (l.StartsWith("@@")) { n.Exception = true; l = l[2..]; }
        string opts = "";
        int d = l.LastIndexOf('$');
        if (d > 0 && !(l.StartsWith('/') && d == l.Length - 1))
        {
            var o = l[(d + 1)..];
            if (OptsOk.IsMatch(o) || o.Contains("domain=") || o.Contains("from=")) { opts = o; l = l[..d]; }
        }
        bool badfilter = false;
        string? hideKind = null;
        if (opts.Length > 0)
        {
            foreach (var raw in SplitOpts(opts))
            {
                var o = raw.Trim(); if (o.Length == 0) continue;
                bool neg = o[0] == '~'; var k = neg ? o[1..] : o;
                int eq = k.IndexOf('='); string key = eq < 0 ? k : k[..eq], val = eq < 0 ? "" : k[(eq + 1)..];
                switch (key)
                {
                    case "third-party": case "3p": n.Party = neg ? 1 : 2; break;
                    case "first-party": case "1p": n.Party = neg ? 2 : 1; break;
                    case "strict1p": n.Party = 1; break;
                    case "strict3p": n.Party = 2; break;
                    case "domain": case "from": (n.Incl, n.Excl) = Domains(val, '|'); if (n.Incl.Length == 0) n.Incl = null; if (n.Excl.Length == 0) n.Excl = null; break;
                    case "important": n.Important = true; break;
                    case "match-case": n.MatchCase = true; break;
                    case "badfilter": badfilter = true; break;
                    case "redirect": case "empty": case "mp4": case "all": case "genericblock": case "rewrite": break;
                    case "generichide": case "ghide": hideKind = "generic"; break;
                    case "elemhide": case "ehide": hideKind = "all"; break;
                    case "specifichide": case "shide": hideKind = "specific"; break;
                    case "popup": case "popunder": return; // pop-ups are handled by the browser itself
                    case "document": case "doc":
                        if (n.Exception) hideKind ??= "doc";
                        TypeOpt(n, T.Doc, neg); break;
                    default:
                        var t = key switch
                        {
                            "script" => T.Script, "image" => T.Image, "stylesheet" or "css" => T.Style, "xmlhttprequest" or "xhr" => T.Xhr,
                            "subdocument" or "frame" => T.Frame, "media" => T.Media, "font" => T.Font, "websocket" => T.Socket, "ping" or "beacon" => T.Ping,
                            "other" or "object" or "object-subrequest" => T.Other, _ => T.None,
                        };
                        if (t == T.None) return; // csp, removeparam, header, replace... not supported: skip the rule
                        TypeOpt(n, t, neg); break;
                }
            }
        }
        if (badfilter) { _bad.Add((n.Exception ? "@@" : "") + l + (opts.Length > 0 ? "$" + string.Join(",", SplitOpts(opts).Where(x => x != "badfilter")) : "")); return; }

        // pattern
        if (l.Length > 2 && l[0] == '/' && l[^1] == '/') { n.RxSrc = l[1..^1]; }
        else
        {
            if (l.StartsWith("||")) { n.Host = true; l = l[2..]; }
            else if (l.StartsWith('|')) { n.Start = true; l = l[1..]; }
            if (l.EndsWith('|') && !l.EndsWith("\\|")) { n.End = true; l = l[..^1]; }
            while (l.StartsWith('*') && !n.Host && !n.Start) l = l[1..];
            while (l.EndsWith('*') && !n.End && l.Length > 1) l = l[..^1];
            n.Pat = n.MatchCase ? l : l.ToLowerInvariant();
            if (n.Pat.Length == 0 && n.Incl == null && hideKind == null) return; // matches everything: skip
        }
        if (hideKind != null && n.Exception) { _hideExceptions.Add((n, hideKind)); if (hideKind != "doc") return; }
        NetworkRules++;
        _pending.Add(n);
    }

    static void TypeOpt(Net n, T t, bool neg)
    {
        if (neg) { n.Types &= ~t; return; }
        if (n.Types == (T.All & ~T.Doc)) n.Types = T.None; // first positive type: only those types
        n.Types |= t;
    }

    static IEnumerable<string> SplitOpts(string o) => o.Split(',');

    void Finish()
    {
        foreach (var n in _pending)
        {
            if (_bad.Count > 0 && _bad.Contains(n.Raw)) continue;
            var tok = n.RxSrc == null ? Token(n) : null;
            var dict = n.Exception ? _allow : _block;
            if (tok == null) (n.Exception ? _allowAny : _blockAny).Add(n);
            else { if (!dict.TryGetValue(tok, out var list)) dict[tok] = list = new(); list.Add(n); }
        }
        _pending.Clear();
        _generic.RemoveAll(s => _genericExcepted.Contains(s));
        _genericCss = BuildGenericCss();
    }

    static bool TokChar(char c) => (c >= 'a' && c <= 'z') || (c >= '0' && c <= '9') || c == '%' || (c >= 'A' && c <= 'Z');

    /// <summary>The best word of the pattern to index the rule by: one the URL must contain as a whole word.</summary>
    static string? Token(Net n)
    {
        var p = n.Pat; string? best = null;
        int i = 0;
        while (i < p.Length)
        {
            if (!TokChar(p[i])) { i++; continue; }
            int s = i; while (i < p.Length && TokChar(p[i])) i++;
            bool okStart = s > 0 ? p[s - 1] != '*' : (n.Host || n.Start);
            bool okEnd = i < p.Length ? p[i] != '*' : n.End;
            if (!okStart || !okEnd) continue;
            var t = p[s..i].ToLowerInvariant();
            if (t.Length < 2 || t is "http" or "https" or "www" or "com") { if (best == null && t.Length >= 2) best = t; continue; }
            if (best == null || best is "http" or "https" or "www" or "com" || t.Length > best.Length) best = t;
        }
        return best;
    }

    // ------------------------------------------------------------------ matching requests

    public enum ReqType { Script, Image, Style, Xhr, Frame, Media, Font, Socket, Ping, Other, Doc }

    /// <summary>True when the request should be blocked. pageHost is the site of the tab the request comes from.</summary>
    public bool ShouldBlock(string url, string host, string pageHost, ReqType rt)
    {
        var t = rt switch
        {
            ReqType.Script => T.Script, ReqType.Image => T.Image, ReqType.Style => T.Style, ReqType.Xhr => T.Xhr, ReqType.Frame => T.Frame,
            ReqType.Media => T.Media, ReqType.Font => T.Font, ReqType.Socket => T.Socket, ReqType.Ping => T.Ping, ReqType.Doc => T.Doc, _ => T.Other,
        };
        if (rt != ReqType.Doc && Allowed(pageHost)) return false; // @@||site^$document: Shields down for this site
        bool third = Base(host) != Base(pageHost);
        var lower = url.ToLowerInvariant();
        int hs = lower.IndexOf("://", StringComparison.Ordinal); hs = hs < 0 ? 0 : hs + 3;
        int he = hs + host.Length;
        Net? hit = null;
        foreach (var tok in Tokens(lower))
        {
            if (_block.TryGetValue(tok, out var list)) foreach (var n in list) if (Match(n, url, lower, hs, he, pageHost, third, t)) { hit = n; if (n.Important) return true; break; }
            if (hit != null) break;
        }
        if (hit == null) foreach (var n in _blockAny) if (Match(n, url, lower, hs, he, pageHost, third, t)) { hit = n; break; }
        if (hit == null) return false;
        if (hit.Important) return true;
        foreach (var tok in Tokens(lower))
            if (_allow.TryGetValue(tok, out var list)) foreach (var n in list) if (Match(n, url, lower, hs, he, pageHost, third, t)) return false;
        foreach (var n in _allowAny) if (Match(n, url, lower, hs, he, pageHost, third, t)) return false;
        return true;
    }

    readonly Dictionary<string, bool> _docAllowed = new();
    bool Allowed(string pageHost)
    {
        if (_docAllowed.TryGetValue(pageHost, out var a)) return a;
        var u = "https://" + pageHost + "/";
        a = _hideExceptions.Any(h => h.Kind == "doc" && Match(h.Rule, u, u, 8, 8 + pageHost.Length, pageHost, false, T.Doc));
        return _docAllowed[pageHost] = a;
    }

    static IEnumerable<string> Tokens(string s)
    {
        int i = 0;
        while (i < s.Length)
        {
            if (!TokChar(s[i])) { i++; continue; }
            int st = i; while (i < s.Length && TokChar(s[i])) i++;
            if (i - st >= 2) yield return s[st..i];
        }
    }

    bool Match(Net n, string url, string lower, int hs, int he, string pageHost, bool third, T t)
    {
        if ((n.Types & t) == 0) return false;
        if (n.Party == 1 && third) return false;
        if (n.Party == 2 && !third) return false;
        if (n.Incl != null && !n.Incl.Any(d => HostIs(pageHost, d))) return false;
        if (n.Excl != null && n.Excl.Any(d => HostIs(pageHost, d))) return false;
        if (n.RxSrc != null)
        {
            try { n.Rx ??= new Regex(n.RxSrc, (n.MatchCase ? RegexOptions.None : RegexOptions.IgnoreCase) | RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(30)); return n.Rx.IsMatch(url); }
            catch { n.RxSrc = null; n.Types = T.None; return false; }
        }
        var s = n.MatchCase ? url : lower;
        if (n.Host)
        {
            // at the start of the host or of any of its labels
            for (int p = hs; p < he; p++)
                if ((p == hs || s[p - 1] == '.') && At(s, p, n.Pat, 0, n.End)) return true;
            return false;
        }
        if (n.Start) return At(s, 0, n.Pat, 0, n.End);
        int first = 0; while (first < n.Pat.Length && n.Pat[first] != '*' && n.Pat[first] != '^') first++;
        if (first == 0) { for (int p = 0; p <= s.Length; p++) if (At(s, p, n.Pat, 0, n.End)) return true; return false; }
        var lit = n.Pat[..first];
        int from = 0;
        while ((from = s.IndexOf(lit, from, StringComparison.Ordinal)) >= 0)
        {
            if (At(s, from, n.Pat, 0, n.End)) return true;
            from++;
        }
        return false;
    }

    static bool Sep(char c) => !(char.IsLetterOrDigit(c) || c is '_' or '-' or '.' or '%');

    /// <summary>Does pattern[pi..] match s starting exactly at si? * is any run, ^ is a separator or the end.</summary>
    static bool At(string s, int si, string p, int pi, bool end)
    {
        while (pi < p.Length)
        {
            char c = p[pi];
            if (c == '*')
            {
                while (pi < p.Length && p[pi] == '*') pi++;
                if (pi == p.Length) return true;
                for (int k = si; k <= s.Length; k++) if (At(s, k, p, pi, end)) return true;
                return false;
            }
            if (c == '^')
            {
                if (si == s.Length) { pi++; continue; }
                if (!Sep(s[si])) return false;
                si++; pi++; continue;
            }
            if (si >= s.Length || s[si] != c) return false;
            si++; pi++;
        }
        return !end || si == s.Length;
    }

    static bool HostIs(string host, string d)
    {
        if (d.EndsWith(".*"))
        {
            var label = d[..^2]; // google.* : google.com, google.co.uk, www.google.de
            int i = host.IndexOf(label + ".", StringComparison.Ordinal);
            return i == 0 || (i > 0 && host[i - 1] == '.');
        }
        return host == d || host.EndsWith("." + d, StringComparison.Ordinal);
    }

    static readonly HashSet<string> TwoLevel = new() { "co.uk", "org.uk", "ac.uk", "gov.uk", "com.au", "net.au", "org.au", "co.nz", "co.jp", "ne.jp", "or.jp", "com.br", "com.mx", "com.ar", "co.in", "co.za", "com.tr", "com.cn", "com.hk", "com.sg", "co.kr", "com.tw" };

    /// <summary>The site a host belongs to (example.co.uk for www.example.co.uk), for first- and third-party checks.</summary>
    public static string Base(string host)
    {
        var parts = host.Split('.');
        if (parts.Length <= 2) return host;
        var last2 = parts[^2] + "." + parts[^1];
        return TwoLevel.Contains(last2) && parts.Length >= 3 ? parts[^3] + "." + last2 : last2;
    }

    // ------------------------------------------------------------------ hiding elements and scriptlets

    string _genericCss = "";

    string BuildGenericCss()
    {
        var sb = new StringBuilder();
        foreach (var s in _generic) sb.Append(s).Append('\n');
        return sb.ToString();
    }

    /// <summary>
    /// The script for a page on this site, run before the page's own code: hides ads with CSS (each rule on its own,
    /// so one bad selector can't break the rest) and runs the site's scriptlets.
    /// </summary>
    public string PageScript(string host)
    {
        bool noGeneric = HideException(host, "generic") || HideException(host, "all");
        bool noSpecific = HideException(host, "specific") || HideException(host, "all");
        var hide = new List<string>(); var unhide = new HashSet<string>();
        var scripts = new List<string>(); var noScripts = new HashSet<string>(); bool allScriptsOff = false;
        foreach (var key in Keys(host))
        {
            if (!_cos.TryGetValue(key, out var list)) continue;
            foreach (var c in list)
            {
                if (!c.Incl.Any(d => HostIs(host, d)) || c.Excl.Any(d => HostIs(host, d))) continue;
                if (c.Script) { if (c.Exception) { if (c.Sel.Length == 0) allScriptsOff = true; else noScripts.Add(c.Sel); } else scripts.Add(c.Sel); }
                else if (c.Exception) unhide.Add(c.Sel);
                else if (!noSpecific) hide.Add(c.Sel);
            }
        }
        var sb = new StringBuilder();
        sb.Append("(()=>{const H=").Append(JsonSerializer.Serialize(host)).Append(";if(location.hostname!==H&&!location.hostname.endsWith('.'+H))return;");
        // one stylesheet: the CSS parser drops a bad rule on its own and keeps the rest
        sb.Append("const add=(css)=>{const put=()=>{const st=document.createElement('style');st.setAttribute('data-sb','1');st.textContent=css;(document.head||document.documentElement).appendChild(st)};");
        sb.Append("if(document.documentElement)put();else new MutationObserver((m,o)=>{if(document.documentElement){o.disconnect();put()}}).observe(document,{childList:true})};");
        var rules = (noGeneric ? Enumerable.Empty<string>() : _generic).Concat(hide).Where(r => !unhide.Contains(r)).Distinct().ToList();
        if (rules.Count > 0) sb.Append("add(").Append(JsonSerializer.Serialize(string.Join("\n", rules))).Append(");");
        if (!allScriptsOff)
            foreach (var call in scripts.Distinct())
            {
                if (noScripts.Contains(call)) continue;
                var js = Scriptlet(call);
                if (js != null) sb.Append("try{").Append(js).Append("}catch(e){}\n");
            }
        sb.Append("})();");
        return sb.ToString();
    }

    static IEnumerable<string> Keys(string host)
    {
        // every parent domain, plus "label." keys for entity rules like google.*
        var parts = host.Split('.');
        for (int i = 0; i < parts.Length; i++)
        {
            yield return string.Join('.', parts[i..]);
            yield return parts[i] + ".";
        }
    }

    bool HideException(string host, string kind)
    {
        var u = "https://" + host + "/";
        return _hideExceptions.Any(h => h.Kind == kind && Match(h.Rule, u, u, 8, 8 + host.Length, host, false, T.All | T.Doc));
    }

    void LoadResources(string json)
    {
        using var doc = JsonDocument.Parse(json);
        foreach (var r in doc.RootElement.EnumerateArray())
        {
            var mime = r.GetProperty("kind").TryGetProperty("mime", out var m) ? m.GetString() : null;
            if (mime != "application/javascript") continue;
            string code;
            try { code = Encoding.UTF8.GetString(Convert.FromBase64String(r.GetProperty("content").GetString() ?? "")); } catch { continue; }
            var deps = r.TryGetProperty("dependencies", out var dp) ? dp.EnumerateArray().Select(x => x.GetString() ?? "").ToArray() : Array.Empty<string>();
            var name = r.GetProperty("name").GetString() ?? "";
            _res[name] = (code, deps);
            if (r.TryGetProperty("aliases", out var al)) foreach (var a in al.EnumerateArray()) if (a.GetString() is { } an) _res[an] = (code, deps);
        }
    }

    static readonly Regex FnName = new(@"function\s+([A-Za-z0-9_$]+)\s*\(", RegexOptions.Compiled);

    /// <summary>uBlock-style scriptlet: the resource's function, the functions it needs, then a call with the filter's arguments.</summary>
    string? Scriptlet(string call)
    {
        var args = ScriptArgs(call);
        if (args.Count == 0) return null;
        var name = args[0]; args.RemoveAt(0);
        if (!_res.TryGetValue(name, out var r) && !_res.TryGetValue(name + ".js", out r)) return null;
        var sb = new StringBuilder();
        var seen = new HashSet<string>();
        void Dep(string d)
        {
            if (!seen.Add(d) || !_res.TryGetValue(d, out var x)) return;
            foreach (var dd in x.Deps) Dep(dd);
            sb.Append(x.Code).Append('\n');
        }
        foreach (var d in r.Deps) Dep(d);
        var fn = FnName.Match(r.Code);
        if (fn.Success && r.Code.TrimStart().StartsWith("function"))
        {
            sb.Append(r.Code).Append('\n');
            sb.Append(fn.Groups[1].Value).Append('(').Append(string.Join(",", args.Select(a => JsonSerializer.Serialize(a)))).Append(");");
        }
        else
        {
            var code = r.Code;
            for (int i = 0; i < 9; i++) code = code.Replace("{{" + (i + 1) + "}}", i < args.Count ? JsonSerializer.Serialize(args[i])[1..^1] : "");
            sb.Append(code);
        }
        return "(function(){" + sb + "})();";
    }

    static List<string> ScriptArgs(string s)
    {
        var list = new List<string>();
        var sb = new StringBuilder();
        int i = 0;
        while (i <= s.Length)
        {
            while (i < s.Length && s[i] == ' ') i++;
            if (i < s.Length && (s[i] == '\'' || s[i] == '"' || s[i] == '`'))
            {
                char q = s[i++];
                while (i < s.Length && s[i] != q) { if (s[i] == '\\' && i + 1 < s.Length && s[i + 1] == q) i++; sb.Append(s[i++]); }
                i++;
                while (i < s.Length && s[i] != ',') i++;
            }
            else
            {
                while (i < s.Length && s[i] != ',') { if (s[i] == '\\' && i + 1 < s.Length && s[i + 1] == ',') i++; sb.Append(s[i++]); }
                var v = sb.ToString().TrimEnd(); sb.Clear(); sb.Append(v);
            }
            list.Add(sb.ToString()); sb.Clear();
            i++;
        }
        return list;
    }
}
