using System.Drawing.Imaging;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using SC2Switcher.UI;

namespace SwitcherBrowser;

/// <summary>The browser's own pages (start, tabs, bookmarks, history, downloads, settings), served from https://browser.switcher/ in the switcher's look.</summary>
internal static class Pages
{
    public const string Host = "browser.switcher";
    public const string Start = "https://browser.switcher/start";

    static string H(string s) => WebUtility.HtmlEncode(s);
    static string Domain(string url) { try { return new Uri(url).Host.Replace("www.", ""); } catch { return url; } }
    static string Hex(Color c) => $"#{c.R:x2}{c.G:x2}{c.B:x2}";

    static readonly Dictionary<string, Hue> Brand = new()
    {
        ["youtube.com"] = Hue.Red, ["twitch.tv"] = Hue.Violet, ["netflix.com"] = Hue.Red, ["store.steampowered.com"] = Hue.Blue, ["steampowered.com"] = Hue.Blue,
        ["reddit.com"] = Hue.Amber, ["open.spotify.com"] = Hue.Green, ["spotify.com"] = Hue.Green, ["mail.google.com"] = Hue.Red, ["google.com"] = Hue.Blue,
        ["discord.com"] = Hue.Violet, ["wikipedia.org"] = Hue.Grey,
    };
    /// <summary>The colour a site lights up in: always the same one for the same site.</summary>
    static Hue HueOf(string url)
    {
        var d = Domain(url);
        if (Brand.TryGetValue(d, out var c)) return c;
        int h = 0; foreach (var ch in d) h = (h * 31 + ch) & 0xffff;
        return (Hue)(h % 7);
    }
    static string Lit(Hue h) => $"--p:{Hex(Theme.Plate(h))};--k:{Hex(Kit.OnTile(h))}";
    static string Icon(string url) => $"https://{Host}/icon/" + Uri.EscapeDataString(Domain(url));

    /// <summary>A site's own icon, kept from your last visit, or its first letter. Nobody is asked for it, so nobody learns which sites you use.</summary>
    public static (byte[] Data, string Type) SiteIcon(string path)
    {
        var d = Uri.UnescapeDataString(path["/icon/".Length..]);
        if (Store.IconFile(d) is { } f) try { if (File.Exists(f)) return (File.ReadAllBytes(f), "image/png"); } catch { }
        var letter = d.FirstOrDefault(char.IsLetterOrDigit) is var c && c != 0 ? char.ToUpperInvariant(c).ToString() : "?";
        return (Encoding.UTF8.GetBytes($"<svg xmlns='http://www.w3.org/2000/svg' viewBox='0 0 64 64'><rect width='64' height='64' rx='14' fill='{Hex(Kit.OnTile(HueOf("https://" + d)))}'/>" +
            $"<text x='32' y='46' text-anchor='middle' font-family='Segoe UI,sans-serif' font-weight='700' font-size='40' fill='{Hex(Theme.L.Ink)}'>{H(letter)}</text></svg>"), "image/svg+xml");
    }
    static string Site(string url) => $"<img class='pic' src='{Icon(url)}'>";
    static string Pic(string glyph) => $"<i class='pic'>{glyph}</i>";

    static string Tile(string pic, string title, string sub, Hue hue, string to, string cls = "", string extra = "") =>
        $"<a class='tile {cls}' style='{Lit(hue)}' {(to.StartsWith("http") ? $"href='{H(to)}'" : $"href='#' onclick=\"send('{to}');return false\"")} {extra}>{pic}<b>{H(title)}</b><small>{H(sub)}</small></a>";

    /// <summary>The button guide, drawn by the same code as everywhere else so the buttons match the controller in use.</summary>
    static string Guide(params (string, string?)[] p)
    {
        const float k = 2; // sharp on a 4K screen
        using var probe = new Bitmap(1, 1); using var pg = Graphics.FromImage(probe);
        int w = (int)Math.Ceiling(Kit.PromptsWidth(pg, k, 44, 28, 40, p)) + 12, h = (int)(56 * k);
        using var bmp = new Bitmap(w, h, PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(bmp)) { Theme.Setup(g); Kit.Prompts(g, k, 2, h / 2f, p); }
        using var ms = new MemoryStream(); bmp.Save(ms, ImageFormat.Png);
        return $"<div class='guide'><img src='data:image/png;base64,{Convert.ToBase64String(ms.ToArray())}'></div>";
    }

    /// <summary>"96u" is 96 units of a 1920 wide screen, whatever the page zoom.</summary>
    static string Units(string s) => Regex.Replace(s, @"(-?\d+(?:\.\d+)?)u\b", "calc(var(--u)*$1)");

    /// <summary>The smallest size of the bar and the pages, next to their full-screen size.</summary>
    public const float Small = 0.55f;

    static int _dpi = 96;
    static string Css()
    {
        var L = Theme.L; float t = L.TextScale, c = L.Corner;
        float least = Small * Kit.Unit(Screen.PrimaryScreen!.Bounds.Size) * 96 / _dpi; // in the corner things shrink less than the window
        string px(float v) => v.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture) + "px";
        string font(string f) => f == "SW Icons Fill" ? "icons-fill" : f == "SW Icons Regular" ? "icons-regular" : f == "SW Icons Light" ? "icons-light" : f == "SW Icons Bold" ? "icons-bold"
            : f switch { "SW Head" => "head", "SW Green" => "green", "SW Midnight" => "midnight", "SW Slate" => "slate", "SW Red" => "red", _ => "main" };
        string text = font(L.TextFont), head = font(L.HeadFont);
        string edge = L.Plate switch
        {
            PlateStyle.FillEdge => $"0 0 0 3u {Hex(L.Edge)}", PlateStyle.DoubleEdge => $"0 0 0 3u {Hex(L.Ink)},0 0 0 7u {Hex(L.Edge)}",
            PlateStyle.GlowEdge => $"0 0 0 2u {Hex(L.Edge)},0 0 28u 6u rgba(120,190,255,.4)", _ => "0 18u 40u rgba(0,0,0,.45)",
        };
        return Units($$"""
<style>
 @font-face{font-family:T;src:url(/font/{{text}}-r.ttf)} @font-face{font-family:T;font-weight:700;src:url(/font/{{text}}-b.ttf)}
 @font-face{font-family:D;font-weight:700;src:url(/font/{{head}}-b.ttf)} @font-face{font-family:I;src:url(/font/{{font(L.IconFont)}}.ttf)}
 :root{color-scheme:dark;--u:max(calc(100vw/1920),min({{px(least)}},calc(100vw/1150)))} *{box-sizing:border-box;outline:none}
 ::-webkit-scrollbar{display:none}
 body{margin:0;padding:52u 96u 150u;min-height:100vh;color:{{Hex(L.Text)}};font:{{28 * t}}u T,sans-serif;background:radial-gradient(120vw 80vh at 20% -10%,{{Hex(L.Well)}},{{Hex(L.Ink)}} 60%) fixed {{Hex(L.Ink)}}}
 h1{font:700 {{72 * L.HeadScale}}u/92u D,sans-serif;margin:0 0 24u} h2{font:700 {{38 * L.HeadScale}}u/48u D,sans-serif;margin:44u 0 20u}
 a{color:inherit;text-decoration:none} i{font-family:I;font-style:normal;font-weight:400} .m,small{color:{{Hex(L.Mist)}}}
 .search{display:flex;align-items:center;gap:26u;height:92u;width:1500u;padding:0 30u;border-radius:{{18 * Math.Min(1, c * 1.2f)}}u;background:{{Hex(L.Well)}};color:{{Hex(L.Mist)}};font-size:{{36 * t}}u;cursor:pointer}
 .search i{font-size:40u} .search:hover,.search:focus{background:#fff;color:#525c82}
 .row2{display:flex;gap:27u;overflow-x:auto;margin:0 -96u;padding:14u 96u 34u;scroll-padding:96u}
 .grid{display:grid;grid-template-columns:repeat(4,410u);gap:30u}
 .tile{flex:none;position:relative;display:flex;flex-direction:column;justify-content:flex-end;width:324u;height:236u;padding:24u 26u;border-radius:{{16 * c}}u;background:{{Hex(L.Tile)}};transition:transform .14s cubic-bezier(.2,.8,.2,1)}
 .grid .tile{width:410u;height:300u}
 .tile .pic{position:absolute;left:26u;top:26u;width:58u;height:58u;font-size:58u;line-height:1;color:var(--k);border-radius:{{12 * c}}u}
 .tile b{font-size:{{31 * t}}u;line-height:1.2} .tile small{font-size:{{24 * t}}u;line-height:1.3}
 .tile b,.tile small,.row b,.row small{display:block;white-space:nowrap;overflow:hidden;text-overflow:ellipsis}
 .tile:hover,.tile:focus{background:var(--p);transform:scale(1.06);z-index:2;box-shadow:{{edge}}} .tile:hover small,.tile:focus small,.tile:hover .pic,.tile:focus .pic{color:{{Hex(L.Lit)}}}
 .here{position:absolute;right:22u;top:26u;height:42u;padding:0 18u;border-radius:21u;background:{{Hex(L.Text)}};color:{{Hex(L.Ink)}};font:700 {{23 * t}}u/42u T}
 .list{display:flex;flex-direction:column;gap:6u;max-width:1500u}
 .row{display:flex;align-items:center;gap:24u;min-height:92u;padding:10u 26u;border-radius:{{16 * c}}u;--p:{{Hex(Theme.Plate(Hue.Blue))}}}
 .row img{width:44u;height:44u;border-radius:{{10 * c}}u} .row>i{font-size:44u;color:{{Hex(Kit.OnTile(Hue.Blue))}}} .row .t{flex:1;min-width:0}
 .row b{font-size:{{30 * t}}u;line-height:1.25} .row small{font-size:{{24 * t}}u} .row .when{color:{{Hex(L.Mist)}};font-size:{{25 * t}}u;white-space:nowrap}
 a.row:hover,a.row:focus,.row:has(a:hover),.row:has(a:focus){background:var(--p)} a.row:hover *,a.row:focus *,.row:has(a:hover) .t small,.row:has(a:focus) .t small{color:{{Hex(L.Lit)}}}
 button{font:700 {{27 * t}}u T;height:64u;padding:0 28u;color:{{Hex(L.Text)}};background:{{Hex(L.Tile)}};border:0;border-radius:{{32 * Math.Min(1, c)}}u;cursor:pointer;margin:4u}
 button.on{background:{{Hex(L.Text)}};color:{{Hex(L.Ink)}}} button:hover,button:focus{background:{{Hex(Theme.Plate(Hue.Blue))}};color:{{Hex(L.Lit)}};box-shadow:{{edge}}}
 .nav{display:flex;gap:4u;margin:0 0 34u -4u}
 .bar{height:14u;border-radius:7u;background:{{Hex(L.Well)}};margin-top:10u;overflow:hidden}.bar i{display:block;height:100%;background:{{Hex(L.Go)}}}
 .empty{color:{{Hex(L.Mist)}};font-size:{{32 * t}}u;padding:30u 0;max-width:1300u}
 .set{display:flex;align-items:center;justify-content:space-between;gap:40u;max-width:1728u;min-height:104u;font-size:{{31 * t}}u;font-weight:700} .set small{display:block;font-weight:400;font-size:{{24 * t}}u;margin-top:2u} .set>span:last-child{flex:none}
 .guide{position:fixed;left:0;right:0;bottom:0;padding:50u 94u 36u;background:linear-gradient(transparent,{{Hex(L.Ink)}} 34%);pointer-events:none;z-index:5} .guide img{display:block;height:56u}
 @media(max-width:{{px(1920 * least - 1)}}){.grid{grid-template-columns:repeat(auto-fill,410u)} .nav,.set{flex-wrap:wrap} .set{gap:10u 40u;padding:14u 0} .set>span:last-child{flex:0 1 auto} .search{width:100%} .guide img{max-width:100%;object-fit:contain;object-position:left} }
 .start{padding-top:36u} .start h2{margin:22u 0 6u} .start .tile{height:204u}
</style>
<script>
 function send(m){chrome.webview.postMessage(m)}
 addEventListener('load',()=>setTimeout(()=>{ if(window.__sb && !document.querySelector('.nofocus')) __sb.move('down') },60));
</script>
""");
    }

    static readonly (string Id, string Name)[] Sections = { ("start", "Start"), ("bookmarks", "Bookmarks"), ("history", "History"), ("downloads", "Downloads"), ("settings", "Settings") };
    static string Nav(string here) => "<div class='nav'>" + string.Join("", Sections.Select(p => $"<button class='{(p.Id == here ? "on" : "")}' onclick=\"location.href='https://browser.switcher/{p.Id}'\">{p.Name}</button>")) + "</div>";

    static string Page(string title, string body, string cls = "") => $"<!doctype html><html><head><meta charset='utf-8'><title>{H(title)}</title>{Css()}</head><body class='{cls}'>{body}</body></html>";
    static readonly (string, string?)[] ListGuide = { ("A", "Open"), ("B", "Back"), ("Y", "Search"), ("LB RB", "Switch tab"), ("Menu", "Menu") };

    public static string? Render(string path, BrowserForm b)
    {
        path = path.Trim('/').ToLowerInvariant();
        _dpi = b.DeviceDpi;
        return path switch
        {
            "" or "start" => StartPage(b),
            "bookmarks" => BookmarksPage(),
            "history" => HistoryPage(),
            "downloads" => DownloadsPage(b),
            "settings" => SettingsPage(),
            "tabs" => TabsPage(b),
            _ => null,
        };
    }

    /// <summary>The look's fonts, for the pages.</summary>
    public static Stream? Font(string path) => path.StartsWith("/font/") ? typeof(Pages).Assembly.GetManifestResourceStream(path["/font/".Length..]) : null;

    static string StartPage(BrowserForm b)
    {
        var sb = new StringBuilder();
        sb.Append($"<div class='search' tabindex='0' onclick=\"send('address')\" onkeydown=\"if(event.key==='Enter')send('address')\"><i>&#xE721;</i>Search with {H(Store.Prefs.Search)} or type an address</div>");
        var open = b.OpenTabs.Where(t => !t.Url.Contains(Host) && t.Url.StartsWith("http")).ToList();
        if (open.Count > 0)
        {
            sb.Append("<h2>Jump back in</h2><div class='row2'>");
            foreach (var t in open) sb.Append(Tile(Site(t.Url), t.Title, Domain(t.Url), HueOf(t.Url), "tab:" + t.Id));
            sb.Append("</div>");
        }
        var quick = new List<Entry>
        {
            new() { Title = "YouTube", Url = "https://www.youtube.com/" }, new() { Title = "Twitch", Url = "https://www.twitch.tv/" },
            new() { Title = "Netflix", Url = "https://www.netflix.com/" }, new() { Title = "Steam Store", Url = "https://store.steampowered.com/" },
            new() { Title = "Reddit", Url = "https://www.reddit.com/" }, new() { Title = "Spotify", Url = "https://open.spotify.com/" },
            new() { Title = "Gmail", Url = "https://mail.google.com/" }, new() { Title = "Google", Url = "https://www.google.com/" },
        };
        var fav = Store.Bookmarks.DistinctBy(e => e.Url).Concat(quick.Where(q => !Store.Bookmarks.Any(b => Domain(b.Url) == Domain(q.Url)))).Take(14).ToList(); // two bookmarks on one site are two tiles
        sb.Append("<h2>Favourites</h2><div class='row2'>");
        foreach (var e in fav) sb.Append(Tile(Site(e.Url), e.Title, Domain(e.Url), HueOf(e.Url), e.Url));
        sb.Append("</div>");
        var top = Store.History.GroupBy(h => Domain(h.Url)).Where(g => !fav.Any(f => Domain(f.Url) == g.Key)).OrderByDescending(g => g.Count()).Take(10).Select(g => g.First()).ToList();
        if (top.Count > 0)
        {
            sb.Append("<h2>Most visited</h2><div class='row2'>");
            foreach (var e in top) sb.Append(Tile(Site(e.Url), string.IsNullOrEmpty(e.Title) ? Domain(e.Url) : e.Title, Domain(e.Url), HueOf(e.Url), e.Url));
            sb.Append("</div>");
        }
        sb.Append("<h2>More</h2>" + Nav("start"));
        sb.Append(Guide(("A", "Open"), ("Y", "Search"), ("LB RB", "Switch tab"), ("View", "All tabs"), ("Menu", "Menu")));
        return Page("Start", sb.ToString(), "start");
    }

    static string TabsPage(BrowserForm b)
    {
        var sb = new StringBuilder("<h1>Your tabs</h1><div class='grid'>");
        var tabs = b.OpenTabs;
        for (int i = 0; i < tabs.Count; i++)
        {
            var t = tabs[i]; bool own = t.Url.Contains(Host) || t.Url.Length == 0;
            string sub = t.Music ? "Music from chat" : own ? "Switcher Browser" : Domain(t.Url);
            sb.Append(Tile((t.Music ? Pic("&#xEC4F;") : own ? Pic("&#xE774;") : Site(t.Url)) + (t.Current ? "<span class='here'>You're here</span>" : ""), t.Title, sub,
                t.Music ? Hue.Green : own ? Hue.Teal : HueOf(t.Url), "tab:" + t.Id, "", $"data-cur='{(t.Current ? 1 : 0)}'"));
        }
        sb.Append(Tile(Pic("&#xE710;"), "New tab", "", Hue.Green, "newtab"));
        sb.Append("</div>");
        sb.Append(Guide(("A", "Go to tab"), ("X", "Close tab"), ("B", "Back")));
        // start on the tab you came from; X closes the one picked
        sb.Append("<script class='nofocus'>addEventListener('load',()=>setTimeout(()=>{const c=document.querySelector('[data-cur=\"1\"]');if(c&&window.__sb){c.focus();__sb.focus&&__sb.focus(c)}},60));" +
            "addEventListener('contextmenu',e=>{const c=document.activeElement&&document.activeElement.closest('.tile');const m=c&&(c.getAttribute('onclick')||'').match(/tab:(\\d+)/);if(m){e.preventDefault();send('closetab:'+m[1])}},true)</script>");
        return Page("Tabs", sb.ToString());
    }

    static string BookmarksPage()
    {
        var sb = new StringBuilder("<h1>Bookmarks</h1>" + Nav("bookmarks") + "<div class='list'>");
        if (Store.Bookmarks.Count == 0) sb.Append("<div class='empty'>No bookmarks yet. Open the menu on a page and pick Bookmark page.</div>");
        for (int i = 0; i < Store.Bookmarks.Count; i++)
        {
            var e = Store.Bookmarks[i];
            sb.Append($"<div class='row'><img src='{Icon(e.Url)}'><a class='t' href='{H(e.Url)}'><b>{H(e.Title)}</b><small>{H(Domain(e.Url))}</small></a><button data-u='{H(e.Url)}' onclick=\"send('unbookmark:'+this.dataset.u)\">Remove</button></div>");
        }
        return Page("Bookmarks", sb.Append("</div>").Append(Guide(ListGuide)).ToString());
    }

    static string HistoryPage()
    {
        var sb = new StringBuilder("<h1>History</h1>" + Nav("history") + "<div class='list'>");
        if (Store.History.Count == 0) sb.Append("<div class='empty'>Pages you open are listed here.</div>");
        else sb.Append("<div><button onclick=\"send('clearhistory')\">Clear all history</button></div>");
        string? day = null;
        foreach (var e in Store.History.Take(400))
        {
            var d = e.At.Date == DateTime.Today ? "Today" : e.At.Date == DateTime.Today.AddDays(-1) ? "Yesterday" : e.At.ToString("dddd, MMMM d");
            if (d != day) { day = d; sb.Append($"<h2>{d}</h2>"); }
            sb.Append($"<a class='row' href='{H(e.Url)}'><img loading='lazy' src='{Icon(e.Url)}'><span class='t'><b>{H(string.IsNullOrEmpty(e.Title) ? e.Url : e.Title)}</b><small>{H(Domain(e.Url))}</small></span><span class='when'>{e.At:t}</span></a>");
        }
        return Page("History", sb.Append("</div>").Append(Guide(ListGuide)).ToString());
    }

    /// <summary>Keeps the Downloads page up to date in place, so the button you picked stays picked.</summary>
    const string Follow = """
<script>
 async function follow(){
  let more=true;
  try{
   const n=new DOMParser().parseFromString(await (await fetch(location.href,{cache:'no-store'})).text(),'text/html');
   const list=document.querySelector('.list'), fresh=[...n.querySelectorAll('.list>.row')], old=[...list.querySelectorAll('.row')], add=fresh.length-old.length;
   if(add<0||!old.length){location.reload();return}
   for(let i=add-1;i>=0;i--)list.insertAdjacentHTML('afterbegin',fresh[i].outerHTML);
   old.forEach((o,i)=>{
    const f=fresh[i+add];
    if(o.dataset.s===f.dataset.s){const a=o.querySelector('.t'),b=f.querySelector('.t');if(a.innerHTML!==b.innerHTML)a.innerHTML=b.innerHTML;return}
    const had=o.contains(document.activeElement), next=o.nextElementSibling, box=o.parentElement;
    o.outerHTML=f.outerHTML;
    if(had&&window.__sb){const now=next?next.previousElementSibling:box.lastElementChild, k=now.querySelector('button')||document.querySelector('.nav .on');if(k)__sb.focus(k)}
   });
   more=!!n.querySelector('[data-s=running]');
  }catch(e){}
  if(more)setTimeout(follow,1500);
 }
 setTimeout(follow,1500);
</script>
""";

    static string DownloadsPage(BrowserForm b)
    {
        var sb = new StringBuilder("<h1>Downloads</h1>" + Nav("downloads") + "<div class='list'>");
        if (b.Downloads.Count == 0) sb.Append("<div class='empty'>Nothing downloaded since the browser started. Files go to your Downloads folder.</div>");
        for (int i = b.Downloads.Count - 1; i >= 0; i--)
        {
            var d = b.Downloads[i];
            double frac = d.Total > 0 ? Math.Clamp(d.Received / (double)d.Total, 0, 1) : 0;
            string state = d.State switch { "done" => "Done, " + Size(d.Total > 0 ? d.Total : d.Received), "failed" => "Didn't finish", _ => $"{Size(d.Received)} of {(d.Total > 0 ? Size(d.Total) : "?")}" };
            sb.Append($"<div class='row' data-s='{d.State}'><i>&#xE896;</i><span class='t'><b>{H(Path.GetFileName(d.Path))}</b><small>{H(state)}</small>");
            if (d.State == "running") sb.Append($"<div class='bar'><i style='width:{frac * 100:0}%'></i></div>");
            sb.Append("</span>");
            if (d.State == "done") sb.Append($"<button onclick=\"send('openfile:{i}')\">Open</button><button onclick=\"send('showfile:{i}')\">Show in folder</button>");
            if (d.State == "running") sb.Append($"<button onclick=\"send('canceldl:{i}')\">Cancel</button>");
            sb.Append("</div>");
        }
        sb.Append("</div>");
        if (b.Downloads.Any(d => d.State == "running")) sb.Append(Follow);
        return Page("Downloads", sb.Append(Guide(ListGuide)).ToString());
    }

    static string SettingsPage()
    {
        string Btn(string label, string msg, bool on = false) => $"<button class='{(on ? "on" : "")}' onclick=\"send('{msg}')\">{label}</button>";
        var p = Store.Prefs;
        var sb = new StringBuilder("<h1>Settings</h1>" + Nav("settings"));
        string ads = AdEngine.Current is { } ae ? $"Uses Brave's filter lists: {ae.NetworkRules:N0} blocking rules, {ae.CosmeticRules:N0} hiding rules, {ae.Scriptlets:N0} page fixes" : AdEngine.Loaded ? "Uses a short built-in list. With Brave installed and opened once, its full lists are used instead" : "Loading Brave's filter lists";
        sb.Append($"<div class='set'><span>Block ads and trackers<small>{ads}</small></span><span>{Btn(p.AdBlock ? "On" : "Off", "toggleads", p.AdBlock)}</span></div>");
        sb.Append("<div class='set'><span>Search with</span><span>" + string.Join("", new[] { "Google", "Bing", "DuckDuckGo", "Brave Search" }.Select(s => Btn(s, "search:" + s, p.Search == s))) + "</span></div>");
        sb.Append($"<div class='set'><span>Page zoom<small>How big pages are drawn</small></span><span>{string.Join("", new[] { 1.0, 1.25, 1.5, 1.75 }.Select(z => Btn($"{z * 100:0}%", FormattableString.Invariant($"zoom:{z}"), Math.Abs(p.Zoom - z) < 0.01)))}</span></div>");
        if (BrowserForm.HasPlayer) sb.Append($"<div class='set'><span>Music from chat<small>{H(p.MusicFolder)}</small></span><span>{Btn("Open player", "music")}</span></div>");
        sb.Append($"<div class='set'><span>Sign-ins and site data<small>Clearing signs you out of every site</small></span><span>{Btn("Clear cookies and cache", "clearcookies")}</span></div>");
        sb.Append($"<div class='set'><span>History</span><span>{Btn("Clear all history", "clearhistory")}</span></div>");
        return Page("Settings", sb.Append(Guide(("A", "Change"), ("B", "Back"), ("LB RB", "Switch tab"), ("Menu", "Menu"))).ToString());
    }

    static string Size(long b) => b >= 1 << 30 ? $"{b / (double)(1 << 30):0.0} GB" : b >= 1 << 20 ? $"{b / (double)(1 << 20):0.0} MB" : $"{Math.Max(1, b / 1024)} KB";
}
