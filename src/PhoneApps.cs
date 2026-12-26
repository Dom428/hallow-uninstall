// Hallow Uninstall 1.6 - what the Phone page knows about well-known Android packages: friendly names, the small bloatware list, which
// built-in apps may be turned off, and which apps deserve a "check for a balance / saved logins first". Exact package names only -
// a package that isn't here is shown by its package name, never guessed at.
using System;
using System.Collections.Generic;
using System.Linq;

namespace HallowUninstall
{
    public class PhoneKnown
    {
        public string Package, Name;
        public bool Bloat;      // carrier / maker extras and app installers most people never asked for
        public bool MayTurnOff; // built in, but the phone runs fine without it
        public string Why;      // bloatware: what it is; careful: what to check first
        public string Care;     // "money" | "logins" | "codes" | "work"
    }

    public static class PhoneTable
    {
        // package | name | flags (b = bloatware, o = may be turned off when built in, m / p / c / w = money / passwords / sign-in codes / work) | why
        static readonly string[] Rows =
        {
            // ---- carrier, maker and ad installers: apps that put other apps on the phone
            "com.LogiaGroup.LogiaDeck|Verizon App Manager|bo|installs apps for the carrier by itself",
            "com.dti.att|AT&T Mobile Services Manager|bo|installs apps for the carrier by itself",
            "com.dti.tracfone|TracFone App Manager|bo|installs apps for the carrier by itself",
            "com.ironsource.appcloud.oobe|AppCloud|bo|installs suggested apps by itself",
            "com.ironsource.appcloud.oobe.hutchison|AppCloud (Three)|bo|installs suggested apps by itself",
            "com.aura.oobe.samsung|AppCloud (Samsung)|bo|installs suggested apps by itself",
            "com.aura.oobe.samsung.gl|AppCloud (Samsung)|bo|installs suggested apps by itself",
            "com.aura.oobe.att|AppCloud (AT&T)|bo|installs suggested apps by itself",
            "com.facebook.system|Facebook App Installer|bo|installs and updates Facebook's apps by itself",
            "com.facebook.appmanager|Facebook App Manager|bo|installs and updates Facebook's apps by itself",
            "com.facebook.services|Facebook Services|bo|a helper for Facebook's apps",
            "com.amazon.appmanager|Amazon App Manager|bo|a helper that came with the phone for Amazon's apps",
            "com.netflix.partner.activation|Netflix Partner Activation|bo|a helper that came with the phone for Netflix",
            "com.mobileposse.client|Mobile Posse|bo|shows ads and offers for the carrier",
            "com.miui.msa.global|MIUI System Ads|bo|shows ads in Xiaomi's apps",
            "com.miui.analytics|MIUI Analytics|bo|collects usage data for Xiaomi",
            // ---- carrier apps
            "com.vcast.mediamanager|Verizon Cloud|bo|carrier extra - check that nothing is only stored there",
            "com.verizon.messaging.vzmsgs|Verizon Messages|bo|carrier extra",
            "com.asurion.android.verizon.vms|Verizon Digital Secure|bo|carrier extra (a paid service may go with it)",
            "com.securityandprivacy.android.verizon.vms|Verizon Protect|bo|carrier extra (a paid service may go with it)",
            "com.vzw.ecid|Verizon Call Filter|o|",
            "com.vzw.hss.myverizon|My Verizon|o|",
            "com.verizon.mips.services|My Verizon Services|o|",
            "com.att.myWireless|myAT&T|o|",
            "com.tmobile.pr.mytmobile|T-Life (T-Mobile)|o|",
            // ---- things Samsung and Google add that the phone runs fine without
            "com.samsung.android.app.spage|Samsung News / Samsung Free|bo|news and promotions on the home screen",
            "com.samsung.android.tvplus|Samsung TV Plus|bo|ad-supported TV that came with the phone",
            "com.samsung.sree|Samsung Global Goals|bo|shows ads for charity",
            "com.samsung.android.arzone|AR Zone|o|",
            "com.samsung.android.aremoji|AR Emoji|o|",
            "com.samsung.android.app.tips|Samsung Tips|o|",
            "com.samsung.android.bixby.agent|Bixby Voice|o|",
            "com.samsung.android.bixby.wakeup|Bixby voice wake-up|o|",
            "com.samsung.android.game.gamehome|Samsung Gaming Hub|o|",
            "com.samsung.android.kidsinstaller|Samsung Kids|o|",
            "com.samsung.android.voc|Samsung Members|o|",
            "com.samsung.android.oneconnect|SmartThings|o|",
            "com.sec.android.app.sbrowser|Samsung Internet|o|",
            "com.sec.android.app.shealth|Samsung Health|o|",
            "com.google.android.apps.tachyon|Google Meet|o|",
            "com.google.android.videos|Google TV|o|",
            "com.google.android.youtube|YouTube|o|",
            "com.google.android.apps.youtube.music|YouTube Music|o|",
            "com.google.android.apps.docs|Google Drive|o|",
            "com.google.android.apps.maps|Google Maps|o|",
            "com.google.android.apps.photos|Google Photos|o|",
            "com.google.android.gm|Gmail|o|",
            "com.android.chrome|Chrome|o|",
            "com.facebook.katana|Facebook|o|",
            "com.instagram.android|Instagram|o|",
            "com.netflix.mediaclient|Netflix|o|",
            "com.microsoft.appmanager|Link to Windows|o|",
            "com.microsoft.skydrive|OneDrive|o|",
            "com.linkedin.android|LinkedIn|o|",
            "com.spotify.music|Spotify|o|",
            "com.amazon.mShop.android.shopping|Amazon Shopping|o|",
            "com.xiaomi.mipicks|GetApps (Xiaomi)|o|",
            // ---- built in and kept: a readable name only
            "com.android.vending|Google Play Store||", "com.google.android.gms|Google Play services||", "com.google.android.gsf|Google Services Framework||",
            "com.google.android.webview|Android System WebView||", "com.android.systemui|System UI||", "com.android.settings|Settings||", "com.android.phone|Phone services||",
            "com.sec.android.app.samsungapps|Galaxy Store||", "com.sec.android.app.launcher|One UI Home||", "com.samsung.android.honeyboard|Samsung Keyboard||",
            "com.samsung.android.dialer|Phone (Samsung)||", "com.samsung.android.messaging|Messages (Samsung)||", "com.sec.android.app.camera|Camera||", "com.sec.android.gallery3d|Gallery||",
            "com.google.android.apps.messaging|Google Messages||", "com.google.android.dialer|Phone by Google||", "com.google.android.inputmethod.latin|Gboard||",
            "com.google.android.apps.nexuslauncher|Pixel Launcher||", "com.google.android.googlequicksearchbox|Google||", "com.sec.android.app.clockpackage|Clock||",
            // ---- well-known apps people install
            "com.whatsapp|WhatsApp||", "com.facebook.orca|Messenger||", "com.zhiliaoapp.musically|TikTok||", "com.snapchat.android|Snapchat||", "com.twitter.android|X (Twitter)||",
            "com.discord|Discord||", "com.reddit.frontpage|Reddit||", "com.pinterest|Pinterest||", "org.telegram.messenger|Telegram||", "org.thoughtcrime.securesms|Signal||",
            "com.disney.disneyplus|Disney+||", "com.hulu.plus|Hulu||", "tv.twitch.android.app|Twitch||", "com.ubercab|Uber||", "com.valvesoftware.android.steam.community|Steam||",
            "com.tinder|Tinder||", "com.bumble.app|Bumble||", "co.hinge.app|Hinge||",
            "com.teamviewer.teamviewer.market.mobile|TeamViewer||", "com.teamviewer.quicksupport.market|TeamViewer QuickSupport||", "com.anydesk.anydeskandroid|AnyDesk||",
            "com.king.candycrushsaga|Candy Crush Saga||", "com.google.android.apps.walletnfcrel|Google Wallet|m|",
            // ---- check first: money
            "com.paypal.android.p2pmobile|PayPal|m|", "com.venmo|Venmo|m|", "com.squareup.cash|Cash App|m|", "com.coinbase.android|Coinbase|m|", "com.samsung.android.spay|Samsung Wallet|m|",
            "com.revolut.revolut|Revolut|m|", "com.robinhood.android|Robinhood|m|", "com.chase.sig.android|Chase|m|", "com.wf.wellsfargomobile|Wells Fargo|m|",
            "com.infonow.bofa|Bank of America|m|", "io.metamask|MetaMask|m|", "com.wallet.crypto.trustapp|Trust Wallet|m|", "com.binance.dev|Binance|m|",
            // ---- check first: saved logins, sign-in codes, work
            "com.x8bit.bitwarden|Bitwarden|p|", "com.lastpass.lpandroid|LastPass|p|", "com.onepassword.android|1Password|p|", "com.agilebits.onepassword|1Password 7|p|",
            "com.dashlane|Dashlane|p|", "com.callpod.android_apps.keeper|Keeper|p|", "keepass2android.keepass2android|Keepass2Android|p|",
            "com.google.android.apps.authenticator2|Google Authenticator|c|", "com.azure.authenticator|Microsoft Authenticator|c|", "com.authy.authy|Authy|c|",
            "com.duosecurity.duomobile|Duo Mobile|c|", "com.okta.android.auth|Okta Verify|c|", "com.beemdevelopment.aegis|Aegis Authenticator|c|",
            "com.microsoft.windowsintune.companyportal|Intune Company Portal|w|", "com.airwatch.androidagent|Workspace ONE Hub|w|", "com.google.android.apps.work.clouddpc|Android Device Policy|w|",
            "com.google.android.apps.work.oobconfig|Device setup (work)|w|", "com.mobileiron|Ivanti Mobile@Work|w|", "com.samsung.knox.securefolder|Secure Folder|w|",
        };
        static readonly Dictionary<string, PhoneKnown> map = Build();
        static Dictionary<string, PhoneKnown> Build()
        {
            var d = new Dictionary<string, PhoneKnown>(StringComparer.Ordinal);
            foreach (var r in Rows)
            {
                var p = r.Split('|'); var f = p[2];
                d.Add(p[0], new PhoneKnown { Package = p[0], Name = p[1], Bloat = f.Contains("b"), MayTurnOff = f.Contains("o"), Why = p[3].Length == 0 ? null : p[3],
                    Care = f.Contains("m") ? "money" : f.Contains("p") ? "logins" : f.Contains("c") ? "codes" : f.Contains("w") ? "work" : null });
            }
            return d;
        }
        public static IEnumerable<PhoneKnown> All { get { return map.Values; } }
        public static PhoneKnown Get(string package) { PhoneKnown k; return package != null && map.TryGetValue(package, out k) ? k : null; }
        public static string Name(string package) { var k = Get(package); return k == null ? null : k.Name; }

        // the phone can't do without these (or everything else on it needs them) - never offered, whatever a phone says about them
        static readonly HashSet<string> Critical = new HashSet<string>(StringComparer.Ordinal)
        {
            "android", "com.android.systemui", "com.android.settings", "com.android.phone", "com.android.server.telecom", "com.android.shell", "com.android.vending", "com.android.webview",
            "com.google.android.webview", "com.google.android.trichromelibrary", "com.google.android.gms", "com.google.android.gsf", "com.android.packageinstaller", "com.google.android.packageinstaller",
            "com.android.permissioncontroller", "com.google.android.permissioncontroller", "com.android.externalstorage", "com.android.documentsui", "com.google.android.documentsui",
            "com.android.nfc", "com.android.bluetooth", "com.android.keychain", "com.android.certinstaller", "com.android.incallui", "com.samsung.android.incallui", "com.sec.imsservice",
            "com.samsung.android.mobileservice", "com.sec.android.app.launcher", "com.samsung.android.honeyboard", "com.samsung.android.dialer", "com.google.android.dialer", "com.sec.android.app.samsungapps",
        };
        static readonly string[] CriticalStart = { "com.android.providers.", "com.google.android.providers.", "com.samsung.android.providers.", "com.sec.android.provider.", "com.android.internal.", "com.android.networkstack", "com.google.android.networkstack", "com.google.android.modulemetadata" };
        public static bool IsCritical(string package) { return Critical.Contains(package) || CriticalStart.Any(s => package.StartsWith(s, StringComparison.Ordinal)); }
        public static bool IsHallow(string package) { return package == "com.hallow" || package.StartsWith("com.hallow", StringComparison.OrdinalIgnoreCase); }

        // which apps to be careful with: the list above, plus a few words in the package name (there are thousands of banks). Only ever adds a warning.
        static readonly string[] MoneyWords = { "bank", "banking", "wallet", "crypto", "bitcoin", "creditunion", "payments" };
        static readonly string[] LoginWords = { "password", "passwords", "passwordmanager", "keepass", "vault" };
        static readonly string[] CodeWords = { "authenticator", "authenticator2", "totp", "2fa", "mfa", "otp" };
        public static string CareOf(string package)
        {
            var k = Get(package); if (k != null) return k.Care;
            var parts = (package ?? "").ToLowerInvariant().Split('.', '_');
            if (parts.Any(p => MoneyWords.Contains(p) || p.EndsWith("bank", StringComparison.Ordinal) || p.EndsWith("wallet", StringComparison.Ordinal))) return "money";
            if (parts.Any(p => LoginWords.Contains(p))) return "logins";
            if (parts.Any(p => CodeWords.Contains(p))) return "codes";
            return null;
        }
        public static string CareText(string care)
        {
            switch (care)
            {
                case "money": return "check for a balance first, and that you can still sign in";
                case "logins": return "it may hold saved logins - make sure they're backed up or synced first";
                case "codes": return "it may make your sign-in codes - move them to another app first, or you can be locked out";
                case "work": return "it may belong to your work or school - removing it can take work apps and mail with it";
            }
            return null;
        }

        // who put an app on the phone (pm's installer=), in plain words
        public static string InstallerName(string installer)
        {
            switch (installer)
            {
                case null: case "": case "null": return "Unknown source";
                case "com.android.vending": return "Play Store";
                case "com.sec.android.app.samsungapps": return "Galaxy Store";
                case "com.amazon.venezia": return "Amazon Appstore";
                case "org.fdroid.fdroid": return "F-Droid";
                case "com.google.android.packageinstaller": case "com.android.packageinstaller": return "A file (APK)";
                case "com.android.shell": return "A PC (adb)";
            }
            return Name(installer) ?? installer;
        }
        // an app one of the listed installers put there counts as bloatware too - you didn't pick it
        static readonly string[] AdInstallers = { "com.LogiaGroup.LogiaDeck", "com.dti.att", "com.dti.tracfone", "com.ironsource.appcloud.oobe", "com.ironsource.appcloud.oobe.hutchison", "com.aura.oobe.samsung", "com.aura.oobe.samsung.gl", "com.aura.oobe.att", "com.mobileposse.client" };
        public static string BloatOf(string package, string installer)
        {
            var k = Get(package); if (k != null && k.Bloat) return k.Why;
            return AdInstallers.Contains(installer, StringComparer.Ordinal) ? "put there by " + Name(installer) + ", not by you" : null;
        }
    }
}
