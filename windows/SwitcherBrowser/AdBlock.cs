namespace SwitcherBrowser;

/// <summary>
/// Blocks requests to well-known ad and tracking servers (a built-in list, nothing downloaded),
/// and on YouTube skips video ads and removes ad slots from the page.
/// </summary>
internal static class AdBlock
{
    static readonly HashSet<string> Hosts = new(StringComparer.OrdinalIgnoreCase)
    {
        // Google ads and tracking
        "doubleclick.net", "googlesyndication.com", "googleadservices.com", "google-analytics.com", "googletagmanager.com", "googletagservices.com",
        "adservice.google.com", "pagead2.googlesyndication.com", "imasdk.googleapis.com", "partner.googleadservices.com", "adtrafficquality.google",
        "ads.youtube.com", "youtube.com/api/stats/ads", "fundingchoicesmessages.google.com",
        // big ad exchanges and networks
        "adnxs.com", "adsrvr.org", "rubiconproject.com", "pubmatic.com", "openx.net", "casalemedia.com", "criteo.com", "criteo.net", "taboola.com", "outbrain.com",
        "amazon-adsystem.com", "advertising.com", "adform.net", "smartadserver.com", "teads.tv", "yieldmo.com", "sharethrough.com", "triplelift.com", "3lift.com",
        "indexww.com", "contextweb.com", "bidswitch.net", "media.net", "sovrn.com", "lijit.com", "33across.com", "gumgum.com", "spotxchange.com", "spotx.tv",
        "moatads.com", "adsafeprotected.com", "doubleverify.com", "serving-sys.com", "flashtalking.com", "adroll.com", "revcontent.com", "mgid.com", "zemanta.com",
        "propellerads.com", "popads.net", "popcash.net", "adcash.com", "exoclick.com", "exosrv.com", "juicyads.com", "trafficjunky.net", "hilltopads.net",
        "adsterra.com", "a-ads.com", "bidvertiser.com", "infolinks.com", "yieldlove.com", "adition.com", "stickyadstv.com", "springserve.com", "lkqd.net",
        "adcolony.com", "applovin.com", "unityads.unity3d.com", "inmobi.com", "chartboost.com", "vungle.com", "mopub.com", "adsymptotic.com", "zedo.com",
        "quantserve.com", "quantcount.com", "scorecardresearch.com", "imrworldwide.com", "chartbeat.com", "chartbeat.net", "hotjar.com", "mouseflow.com",
        "crazyegg.com", "fullstory.com", "newrelic.com", "nr-data.net", "segment.io", "mixpanel.com", "amplitude.com", "branch.io", "appsflyer.com", "adjust.com",
        "kochava.com", "omtrdc.net", "demdex.net", "everesttech.net", "2o7.net", "bluekai.com", "krxd.net", "exelator.com", "agkn.com", "rlcdn.com", "liadm.com",
        "tapad.com", "adsymptotic.com", "eyeota.net", "crwdcntrl.net", "mathtag.com", "turn.com", "simpli.fi", "sitescout.com", "w55c.net", "dotomi.com",
        "connect.facebook.net", "an.facebook.com", "pixel.facebook.com", "ads.twitter.com", "static.ads-twitter.com", "analytics.twitter.com", "ads.linkedin.com",
        "px.ads.linkedin.com", "snap.licdn.com", "analytics.tiktok.com", "ads.tiktok.com", "ads.reddit.com", "events.redditmedia.com", "alb.reddit.com",
        "bat.bing.com", "ads.microsoft.com", "clarity.ms", "c.clarity.ms", "ads.yahoo.com", "analytics.yahoo.com", "gemini.yahoo.com", "adtech.de",
        "ad.doubleclick.net", "securepubads.g.doubleclick.net", "tpc.googlesyndication.com", "s0.2mdn.net", "2mdn.net", "pubads.g.doubleclick.net",
        "adsafe.com", "adhigh.net", "admixer.net", "adskeeper.com", "adspirit.de", "adtelligent.com", "betweendigital.com", "onetag-sys.com", "seedtag.com",
        "smaato.net", "sonobi.com", "synacor.com", "undertone.com", "unrulymedia.com", "vidazoo.com", "connatix.com", "primis.tech", "aniview.com",
        "ezoic.net", "ezodn.com", "adthrive.com", "raptive.com", "mediavine.com", "freestar.com", "pubnation.com", "venatusmedia.com", "playwire.com",
    };

    /// <summary>True when the address is an ad or tracker (checks the host and every parent domain).</summary>
    public static bool Blocked(Uri u)
    {
        if (u.Host.EndsWith("youtube.com", StringComparison.OrdinalIgnoreCase))
            return u.AbsolutePath.StartsWith("/api/stats/ads") || u.AbsolutePath.StartsWith("/pagead/") || u.AbsolutePath.StartsWith("/ptracking");
        var h = u.Host;
        while (true)
        {
            if (Hosts.Contains(h)) return true;
            int dot = h.IndexOf('.');
            if (dot < 0 || h.IndexOf('.', dot + 1) < 0) return false;
            h = h[(dot + 1)..];
        }
    }

    /// <summary>Runs in every page: on YouTube, skips video ads (mutes, jumps to the end, presses Skip) and hides ad slots.</summary>
    public const string YouTubeJs = """
(() => {
  if (!/(^|\.)youtube\.com$/.test(location.hostname) || window.__sbAds) return;
  window.__sbAds = true;
  let was = null; // sound and speed from before the ad
  setInterval(() => {
    const p = document.querySelector('.html5-video-player');
    const v = p && p.querySelector('video');
    if (!window.__sbAdsOff && v && p.classList.contains('ad-showing')) {
      if (!was) was = { muted: v.muted, rate: v.playbackRate };
      v.muted = true;
      if (isFinite(v.duration) && v.duration > 0) v.currentTime = Math.max(0, v.duration - 0.1);
      v.playbackRate = 16;
    } else if (v && was) { v.muted = was.muted; v.playbackRate = was.rate; was = null; }
    if (window.__sbAdsOff) return;
    document.querySelectorAll('.ytp-skip-ad-button,.ytp-ad-skip-button,.ytp-ad-skip-button-modern,.ytp-ad-overlay-close-button').forEach(b => b.click());
    document.querySelectorAll('ytd-ad-slot-renderer,ytd-in-feed-ad-layout-renderer,#masthead-ad,ytd-banner-promo-renderer,ytd-promoted-sparkles-web-renderer,ytd-display-ad-renderer,ytd-companion-slot-renderer,#player-ads,.ytd-merch-shelf-renderer,ytd-statement-banner-renderer')
      .forEach(e => { const item = e.closest('ytd-rich-item-renderer') || e; item.style.display = 'none'; });
  }, 250);
})();
""";
}
