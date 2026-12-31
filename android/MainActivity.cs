// The sign-in view follows Apps2Samsung.Mobile/Platforms/Android/SamsungLoginActivity.cs, Copyright (C) 2025-2026 Patrick Stel and contributors, GPL-3.0-only.
using Android.App;
using Android.Content.PM;
using Android.OS;
using Android.Views;
using Android.Webkit;
using Android.Widget;
using Apps2Samsung.Samsung;
using Page = MojaTv.Installer.Window;

namespace MojaTv.Installer;

/// <summary>The same window as on a computer, shown inside the app.</summary>
[Activity(Label = "Moja TV", MainLauncher = true, Exported = true, LaunchMode = LaunchMode.SingleTask, WindowSoftInputMode = SoftInput.AdjustResize,
    ConfigurationChanges = ConfigChanges.Orientation | ConfigChanges.ScreenSize | ConfigChanges.SmallestScreenSize | ConfigChanges.ScreenLayout | ConfigChanges.Density | ConfigChanges.Keyboard | ConfigChanges.KeyboardHidden | ConfigChanges.Navigation)]
sealed class MainActivity : Activity
{
    // They outlive the activity: Android may throw it away and make a new one in the middle of an installation.
    static Engine? engine;
    static Page? page;

    FrameLayout root = null!;
    WebView view = null!;
    WebView? login;

    protected override void OnCreate(Bundle? saved)
    {
        base.OnCreate(saved);
        // The phone must not fall asleep while it talks to the TV.
        base.Window!.AddFlags(WindowManagerFlags.KeepScreenOn);
        if (page == null) Begin();
#if TRY
        WebView.SetWebContentsDebuggingEnabled(true);
#endif
        root = new(this);
        root.SetBackgroundResource(Resource.Color.amber);
        root.SetOnApplyWindowInsetsListener(new Edges());
        view = new(this);
        view.SetBackgroundResource(Resource.Color.ground);
        view.Settings.JavaScriptEnabled = true;
        view.Settings.AllowFileAccess = false;
        view.Settings.AllowContentAccess = false;
        view.SetWebViewClient(new Inside(this));
        root.AddView(view);
        SetContentView(root);
        var address = page!.Address;
        view.LoadUrl(address.Replace("/#", "/?phone#"));
        page.Closed.Token.Register(() => RunOnUiThread(End));
    }

    static void Begin()
    {
#if FAKE
        var tv = new Fake { Slow = TimeSpan.FromSeconds(1.5), OtherCopy = true, SignIn = (show, stop) => new SamsungLogin(show).LoginAsync(stop) };
        engine = new(tv, TimeSpan.FromMilliseconds(400));
#else
        Apps2Samsung.Sdb.SdbEndpoint.LocalAddresses = () => Networks.Local().Select(n => n.Address.ToString()).ToList();
        engine = new(new World(Networks.Local));
#endif
        page = new(engine);
        page.Open();
#if FAKE
        _ = tv.Live(engine, page.Closed.Token);
#endif
    }

    void End()
    {
        engine?.Dispose(); page?.Dispose();
        engine = null; page = null;
        FinishAndRemoveTask();
    }

    protected override void OnDestroy()
    {
        HideLogin();
        root.RemoveAllViews();
        view.Destroy();
        base.OnDestroy();
    }

    // Leaving the app does not stop the installation.
    [System.Obsolete]
#pragma warning disable CS0809, CS0672, CA1422
    public override void OnBackPressed()
    {
        if (login == null) MoveTaskToBack(true);
        else if (login.CanGoBack()) login.GoBack();
        else HideLogin();
    }
#pragma warning restore CS0809, CS0672, CA1422

    // ---- Samsung account ----
    // Samsung sends the answer to an address on this phone. A browser would block that, a view inside the app does not.
    void ShowLogin(string address)
    {
        if (login != null) return;
        login = new(this);
        login.SetBackgroundColor(Android.Graphics.Color.White);
        var s = login.Settings;
        s.JavaScriptEnabled = true;
        s.DomStorageEnabled = true;
        s.AllowFileAccess = false;
        s.AllowContentAccess = false;
        s.JavaScriptCanOpenWindowsAutomatically = true;
        s.SetSupportMultipleWindows(true);
        s.MixedContentMode = MixedContentHandling.AlwaysAllow;
        s.UserAgentString = s.UserAgentString?.Replace("; wv", "");
        CookieManager.Instance!.SetAcceptThirdPartyCookies(login, true);
        login.SetWebViewClient(new Samsung(this));
        login.SetWebChromeClient(new Popups(this));
        root.AddView(login);
        login.LoadUrl(address);
        login.RequestFocus();
    }

    void HideLogin()
    {
        if (login == null) return;
        root.RemoveView(login);
        login.Destroy();
        login = null;
        // Nobody else who takes this phone should find the account signed in.
        CookieManager.Instance!.RemoveAllCookies(null);
        WebStorage.Instance.DeleteAllData();
    }

    bool Google(string? url)
    {
        if (!SamsungOAuth.IsGoogleSignIn(url)) return false;
        new AlertDialog.Builder(this).SetTitle("Cez Google to tu nejde")!
            .SetMessage("Prihlás sa e-mailom a heslom účtu Samsung.\n\nHeslo nemáš? Na account.samsung.com vyber Zabudnuté heslo a vytvor si ho.")!
            .SetPositiveButton("Rozumiem", (_, _) => { })!.Show();
        return true;
    }

    /// <summary>The page of the installer. Nothing from the internet is ever shown in it.</summary>
    sealed class Inside(MainActivity app) : WebViewClient
    {
        public override bool ShouldOverrideUrlLoading(WebView? v, IWebResourceRequest? r)
        {
            if (r?.Url is { Scheme: "https", Host: "account.samsung.com" } u) app.ShowLogin(u.ToString()!);
            return true;
        }
    }

    sealed class Samsung(MainActivity app) : WebViewClient
    {
        public override bool ShouldOverrideUrlLoading(WebView? v, IWebResourceRequest? r) => app.Google(r?.Url?.ToString()) || r?.Url?.Scheme is not ("https" or "http");

        public override void OnPageFinished(WebView? v, string? url)
        {
            if (url == SamsungOAuth.LoopbackRedirectUri) v?.PostDelayed(app.HideLogin, 1200);
        }

        public override void OnReceivedError(WebView? v, IWebResourceRequest? r, WebResourceError? e)
        {
            if (r?.IsForMainFrame != true) return;
            Toast.MakeText(app, "Stránka Samsungu sa neotvorila. Skontroluj internet.", ToastLength.Long)!.Show();
            v?.Post(app.HideLogin);
        }
    }

    /// <summary>Samsung's page opens some of its buttons in a new window; here they open in the same one.</summary>
    sealed class Popups(MainActivity app) : WebChromeClient
    {
        public override bool OnCreateWindow(WebView? v, bool dialog, bool gesture, Message? result)
        {
            if (result?.Obj is not WebView.WebViewTransport to) return false;
            var asked = new WebView(app);
            asked.SetWebViewClient(new First(url => { if (!app.Google(url)) app.login?.LoadUrl(url); asked.Post(asked.Destroy); }));
            to.WebView = asked;
            result.SendToTarget();
            return true;
        }

        sealed class First(Action<string> tell) : WebViewClient
        {
            public override bool ShouldOverrideUrlLoading(WebView? v, IWebResourceRequest? r)
            {
                if (r?.Url?.ToString() is { Length: > 0 } url && url != "about:blank") tell(url);
                return true;
            }
        }
    }

    /// <summary>Newer phones draw apps under the clock and the keyboard.</summary>
    sealed class Edges : Java.Lang.Object, View.IOnApplyWindowInsetsListener
    {
        public WindowInsets OnApplyWindowInsets(View v, WindowInsets i)
        {
            if (OperatingSystem.IsAndroidVersionAtLeast(30))
            {
                var e = i.GetInsets(WindowInsets.Type.SystemBars() | WindowInsets.Type.DisplayCutout() | WindowInsets.Type.Ime());
                v.SetPadding(e.Left, e.Top, e.Right, e.Bottom);
                return WindowInsets.Consumed!;
            }
#pragma warning disable CA1422
            v.SetPadding(i.SystemWindowInsetLeft, i.SystemWindowInsetTop, i.SystemWindowInsetRight, i.SystemWindowInsetBottom);
            return i.ConsumeSystemWindowInsets()!;
#pragma warning restore CA1422
        }
    }
}
