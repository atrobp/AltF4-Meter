using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;
using Windows.Foundation;
using Point = System.Drawing.Point;
using Size = System.Drawing.Size;
using Windows.Graphics.Imaging;
using Windows.Media.Ocr;
using Windows.Security.Cryptography;

namespace AltF4
{
    static class Native
    {
        [StructLayout(LayoutKind.Sequential)]
        public struct RECT { public int Left, Top, Right, Bottom; }

        [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out RECT r);
        [DllImport("user32.dll")] public static extern bool IsHungAppWindow(IntPtr h);
        [DllImport("user32.dll")] public static extern short GetAsyncKeyState(int vk);
        [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
        [DllImport("user32.dll")] public static extern bool SetWindowDisplayAffinity(IntPtr h, uint affinity);
        [DllImport("user32.dll")] public static extern bool ReleaseCapture();
        [DllImport("user32.dll")] public static extern IntPtr SendMessage(IntPtr h, int msg, IntPtr w, IntPtr l);
        [DllImport("user32.dll")] public static extern bool DestroyIcon(IntPtr h);
        [StructLayout(LayoutKind.Sequential)] public struct XY { public int X, Y; public XY(int x, int y) { X = x; Y = y; } }
        [StructLayout(LayoutKind.Sequential, Pack = 1)] public struct Blend { public byte Op, Flags, Alpha, Format; }
        [DllImport("user32.dll")] public static extern bool UpdateLayeredWindow(IntPtr h, IntPtr screenDc, ref XY position, ref XY size, IntPtr sourceDc, ref XY source, int key, ref Blend blend, int flags);
        [DllImport("user32.dll")] public static extern IntPtr GetDC(IntPtr h);
        [DllImport("user32.dll")] public static extern int ReleaseDC(IntPtr h, IntPtr dc);
        [DllImport("gdi32.dll")] public static extern IntPtr CreateCompatibleDC(IntPtr dc);
        [DllImport("gdi32.dll")] public static extern bool DeleteDC(IntPtr dc);
        [DllImport("gdi32.dll")] public static extern IntPtr SelectObject(IntPtr dc, IntPtr o);
        [DllImport("gdi32.dll")] public static extern bool DeleteObject(IntPtr o);
        [DllImport("user32.dll")] public static extern bool PostMessage(IntPtr h, int msg, IntPtr w, IntPtr l);
        [DllImport("user32.dll")] public static extern bool IsWindow(IntPtr h);
        [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int GetClassName(IntPtr h, StringBuilder name, int max);
    }

    // The score: 0..100, pushed up by events and cooling off over time.
    class Meter
    {
        const double HalfLifeSeconds = 45;
        // The last 1% is a grind: points count for 2% and it cools slowly.
        const double FinalStretch = 99;
        const double FinalGain = 0.02;
        const double FinalCoolPerSecond = 0.05;
        readonly object gate = new object();
        double score;
        public double Peak;
        public int AltF4Presses;
        public string LastReason = "all calm";
        DateTime lastReasonAt = DateTime.MinValue;

        public double Score { get { lock (gate) return score; } }

        bool maxed;
        // True once after something pushed the score to 100.
        public bool TakeMaxed() { lock (gate) { bool was = maxed; maxed = false; return was; } }

        public void Add(double points, string reason)
        {
            lock (gate)
            {
                double next = score + points;
                if (points > 0 && next > FinalStretch)
                {
                    double start = Math.Max(score, FinalStretch);
                    next = start + (next - start) * FinalGain;
                }
                score = Math.Max(0, Math.Min(100, next));
                if (score > Peak) Peak = score;
                if (points > 0 && score >= 100) maxed = true;
                if (points >= 1) { LastReason = reason; lastReasonAt = DateTime.UtcNow; }
            }
        }

        public void Cool(double seconds)
        {
            lock (gate)
            {
                if (score > FinalStretch)
                {
                    double slow = Math.Min(seconds, (score - FinalStretch) / FinalCoolPerSecond);
                    score -= slow * FinalCoolPerSecond;
                    seconds -= slow;
                }
                score *= Math.Pow(0.5, seconds / HalfLifeSeconds);
                if (score < 8 && (DateTime.UtcNow - lastReasonAt).TotalSeconds > 20) LastReason = "all calm";
            }
        }

        public void Reset() { lock (gate) { score = 0; maxed = false; Peak = 0; AltF4Presses = 0; LastReason = "all calm"; } }

        public static string Level(double s)
        {
            if (s < 20) return "CHILL";
            if (s < 40) return "MILDLY ANNOYED";
            if (s < 60) return "TILTING";
            if (s < 80) return "MALDING";
            return "ALT+F4 IMMINENT";
        }

        // Never rounds up, so "100%" only appears when it is really there.
        public static string Format(double s)
        {
            if (s >= 100) return "100%";
            if (s >= FinalStretch) return (Math.Floor(s * 100) / 100).ToString("0.00", CultureInfo.InvariantCulture) + "%";
            return (int)s + "%";
        }
    }

    class Theme
    {
        public readonly string Name, FontName;
        public readonly Color Back, Text, Muted, Track;
        readonly Color[] levels;
        public Shape Shape = Shape.Box;

        static Theme Character(Shape shape)
        {
            Theme t = new Theme(shape.ToString(), "Segoe UI", 0x18181C, 0xFFFFFF, 0xA5A5AF, 0x37373E,
                0x5FD98A, 0xC7DB4E, 0xFFC23C, 0xFF8432, 0xF54545);
            t.Shape = shape;
            return t;
        }

        Theme(string name, string font, int back, int text, int muted, int track, params int[] tints)
        {
            Name = name;
            FontName = font;
            Back = Rgb(back); Text = Rgb(text); Muted = Rgb(muted); Track = Rgb(track);
            levels = Array.ConvertAll(tints, new Converter<int, Color>(Rgb));
        }

        static Color Rgb(int hex) { return Color.FromArgb(unchecked((int)0xFF000000) | hex); }

        public Color Tint(double s) { return levels[Math.Max(0, Math.Min(4, (int)(s / 20)))]; }

        public static readonly Theme[] All = new Theme[]
        {
            new Theme("Dark", "Segoe UI", 0x18181C, 0xFFFFFF, 0xA5A5AF, 0x37373E,
                0x48C774, 0xBED246, 0xF5B932, 0xF57828, 0xEB3737),
            new Theme("Light", "Segoe UI", 0xF6F6F8, 0x1C1C22, 0x6B6B76, 0xDCDCE2,
                0x1E8E4E, 0x6E7F0A, 0xA86E00, 0xC2500A, 0xC62020),
            new Theme("Neon", "Bahnschrift", 0x0D0221, 0xF4F4FF, 0x9D8CD6, 0x261447,
                0x00F5D4, 0x3BCEFF, 0xB388FF, 0xFF5EDB, 0xFF2A6D),
            new Theme("Terminal", "Consolas", 0x000000, 0x33FF66, 0x1FA345, 0x0C2E14,
                0x33FF66, 0x99FF33, 0xFFE433, 0xFF9933, 0xFF4433),
            new Theme("Bubblegum", "Comic Sans MS", 0xFFE4F1, 0x5B2A4A, 0x9A5C82, 0xFFC4DF,
                0x2A9D8F, 0x6A8D2F, 0xB5761C, 0xD1495B, 0xC9184A),
            Character(Shape.Redline),
            Character(Shape.Vitals)
        };

        public static Theme Named(string name)
        {
            foreach (Theme t in All) if (t.Name == name) return t;
            return All[0];
        }
    }

    class Rule
    {
        public string Label;
        public Regex Pattern;
        public double Points;
        public Rule(string label, double points, string pattern)
        {
            Label = label;
            Points = points;
            Pattern = new Regex(pattern, RegexOptions.IgnoreCase);
        }
    }

    // Turns on-screen text into points. Only NEW occurrences count, so an error
    // that just sits on screen does not keep filling the meter.
    class TextJudge
    {
        public static readonly Rule[] Rules = new Rule[]
        {
            // gaming
            new Rule("you died", 12, @"\byou\s*(have\s+)?died\b|\bwasted\b"),
            new Rule("defeat", 16, @"\bdefeat\b|\byou\s+(have\s+)?lost\b"),
            new Rule("game over", 15, @"\bgame\s*over\b"),
            new Rule("eliminated", 12, @"\beliminated\s+by\b|\byou\s+were\s+(eliminated|killed|slain)\b|\bslain\s+by\b"),
            new Rule("mission failed", 16, @"\b(mission|quest|objective)\s+failed\b"),
            new Rule("connection lost", 23, @"\b(connection\s+(lost|timed\s*out)|disconnected\s+from|lost\s+connection|reconnecting)\b"),
            // coding
            new Rule("stack trace", 14, @"\btraceback\b|\bunhandled\s+exception\b|\b\w+(Error|Exception):"),
            new Rule("compile error", 10, @"\berror\s+(CS|TS|C|LNK)\d{2,}|\bsyntax\s*error\b|\berror\[E\d+\]"),
            new Rule("build failed", 19, @"\b(build|compilation)\s+failed\b|\bfailed\s+to\s+compile\b|\bnpm\s+ERR"),
            new Rule("tests failed", 15, @"\b\d+\s+(tests?\s+)?failed\b|\btests?\s+failed\b"),
            new Rule("segfault", 22, @"\bsegmentation\s+fault\b|\bsegfault\b|\bcore\s+dumped\b"),
            new Rule("merge conflict", 17, @"\bmerge\s+conflict\b|^CONFLICT\b|<<<<<<<"),
            new Rule("command not found", 8, @"\bcommand\s+not\s+found\b|\bis\s+not\s+recognized\s+as\b"),
            // everything else
            new Rule("not responding", 22, @"\bnot\s+responding\b|\bhas\s+stopped\s+working\b"),
            new Rule("something went wrong", 11, @"\bsomething\s+went\s+wrong\b|\ban\s+error\s+(has\s+)?occurred\b"),
            new Rule("access denied", 10, @"\b(access|permission)\s+(is\s+)?denied\b"),
            new Rule("wrong password", 10, @"\b(incorrect|wrong)\s+password\b"),
            new Rule("forced update", 14, @"\brestart\s+(required|to\s+update)\b|\bupdates?\s+are\s+required\b"),

            // more gaming
            new Rule("respawn", 7, @"\brespawn(ing)?\s+in\b"),
            new Rule("knocked out", 12, @"\byou\s+(were|are|have\s+been)\s+(knocked\s+(out|down)|downed)\b"),
            new Rule("headshot on you", 14, @"\bheadshot\s+by\b|\bkilled\s+by\b"),
            new Rule("match lost", 18, @"\b(match|round|race)\s+lost\b|\byou\s+lose\b"),
            new Rule("demoted", 22, @"\bdemoted\b|\brank\s+(down|lost)\b"),
            new Rule("kicked", 22, @"\b(you\s+(have\s+been|were)\s+)?kicked\s+(from|by)\b"),
            new Rule("banned", 30, @"\byou\s+(have\s+been|are|were)\s+(permanently\s+)?(banned|suspended)\b"),
            new Rule("surrender", 11, @"\bsurrender\b|\bforfeit(ed)?\b"),
            new Rule("toxic chat", 18, @"\bgg\s*ez\b|\bget\s+good\b|\bskill\s+issue\b|\buninstall\s+the\s+game\b"),
            new Rule("teammate left", 10, @"\b(player|teammate|ally)\s+(has\s+)?(left|disconnected)\b"),
            new Rule("high ping", 20, @"\b(high\s+ping|packet\s+loss|unstable\s+connection|network\s+lag)\b"),
            new Rule("server full", 16, @"\bserver\s+(is\s+)?(full|unavailable|offline)\b"),
            new Rule("queue", 11, @"\b(position\s+in\s+queue|queue\s+position|estimated\s+wait)\b"),
            new Rule("save lost", 30, @"\b(save\s+(file|data)\s+(is\s+)?(corrupt(ed)?|lost)|failed\s+to\s+save)\b"),
            new Rule("checkpoint", 9, @"\b(reload|restart|return\s+to)\s+(the\s+)?(last\s+)?checkpoint\b"),
            new Rule("try again", 8, @"\btry\s+again\b|\bretry\?"),
            new Rule("anti-cheat", 16, @"\b(anti-?cheat|easy\s*anti-?cheat|battleye)\b.{0,40}\b(error|failed|violation)\b"),
            // more coding
            new Rule("null reference", 14, @"\bnull\s*(pointer|reference)\b|\bcannot\s+read\s+propert(y|ies)\s+of\s+(undefined|null)\b"),
            new Rule("undefined thing", 9, @"\b(is\s+not\s+defined|is\s+not\s+a\s+function|undefined\s+reference\s+to|cannot\s+find\s+symbol)\b"),
            new Rule("module missing", 12, @"\b(module\s+not\s+found|cannot\s+find\s+module|no\s+module\s+named)\b"),
            new Rule("type error", 10, @"\bis\s+not\s+assignable\s+to\b|\btype\s+mismatch\b|\bincompatible\s+types\b"),
            new Rule("out of memory", 23, @"\b(out\s+of\s+memory|heap\s+out\s+of|stack\s*overflow\s*error|maximum\s+call\s+stack)\b"),
            new Rule("panic", 18, @"\bpanicked\s+at\b|\bkernel\s+panic\b|\bpanic:"),
            new Rule("git trouble", 14, @"\bfatal:\s|\b(push|pull)\s+rejected\b|\[rejected\]|\bnon-fast-forward\b|\bdetached\s+HEAD\b"),
            new Rule("pipeline failed", 18, @"\b(pipeline|deployment|deploy|job|workflow|checks?)\s+(has\s+)?failed\b|\bchecks\s+were\s+not\s+successful\b"),
            new Rule("exit code", 9, @"\b(exit(ed)?\s+(with\s+)?(code|status)|exit\s+code:?)\s+[1-9]\d*\b"),
            new Rule("port in use", 12, @"\bEADDRINUSE\b|\b(address|port)\s+(\d+\s+)?(is\s+)?already\s+in\s+use\b"),
            new Rule("connection refused", 12, @"\bECONNREFUSED\b|\bconnection\s+refused\b"),
            new Rule("server error", 12, @"\binternal\s+server\s+error\b|\bbad\s+gateway\b|\bservice\s+unavailable\b|\bgateway\s+time-?out\b"),
            new Rule("page not found", 7, @"\b(404\s+not\s+found|error\s+404|page\s+not\s+found)\b"),
            new Rule("timeout", 9, @"\b(request|operation)\s+timed\s*out\b|\btimeout\s+(error|exceeded)\b|\bETIMEDOUT\b"),
            new Rule("dependency hell", 17, @"\bERESOLVE\b|\b(dependency|version)\s+conflict\b|\bunable\s+to\s+resolve\s+dependency\b"),
            new Rule("file not found", 9, @"\bno\s+such\s+file\s+or\s+directory\b|\bfile\s+not\s+found\b|\bENOENT\b"),
            new Rule("database", 16, @"\b(deadlock\s+detected|duplicate\s+key|syntax\s+error\s+at\s+or\s+near|database\s+is\s+locked)\b"),
            new Rule("rate limited", 14, @"\b(rate\s+limit(ed)?\s*(exceeded|reached)?|too\s+many\s+requests|usage\s+limit\s+reached)\b"),
            // system
            new Rule("blue screen", 30, @"\byour\s+(pc|device)\s+ran\s+into\s+a\s+problem\b"),
            new Rule("disk full", 18, @"\b(not\s+enough\s+(disk\s+)?space|disk\s+(is\s+)?full|low\s+disk\s+space|no\s+space\s+left)\b"),
            new Rule("low memory", 14, @"\b(low\s+on\s+memory|not\s+enough\s+memory)\b"),
            new Rule("driver crash", 25, @"\b(driver\s+(stopped\s+responding|has\s+crashed|timeout)|device\s+removed|DXGI_ERROR\w*)\b"),
            new Rule("app crashed", 25, @"\b(has\s+crashed|crash\s+report(er)?|fatal\s+error|unexpectedly\s+(quit|closed|stopped))\b"),
            new Rule("file in use", 10, @"\b(file\s+(is\s+)?in\s+use|being\s+used\s+by\s+another\s+(process|program))\b"),
            new Rule("no internet", 22, @"\b(no\s+internet|you('?re|\s+are)\s+offline|ERR_INTERNET_DISCONNECTED|DNS_PROBE)\b"),
            new Rule("install failed", 17, @"\b(installation|install|update|download|upload)\s+(has\s+)?failed\b"),
            new Rule("printer", 18, @"\bprinter\s+(is\s+)?(offline|error|not\s+responding)\b|\bpaper\s+jam\b"),
            new Rule("battery", 9, @"\b(low\s+battery|battery\s+(is\s+)?(low|critically))\b"),
            // internet, work and school
            new Rule("captcha", 11, @"\b(i'?m\s+not\s+a\s+robot|verify\s+you\s+are\s+(a\s+)?human|select\s+all\s+(images|squares))\b"),
            new Rule("locked out", 22, @"\b(account\s+(has\s+been\s+)?(locked|disabled)|too\s+many\s+(failed\s+)?attempts)\b"),
            new Rule("session expired", 12, @"\b(session\s+(has\s+)?(expired|timed\s+out)|you\s+have\s+been\s+(logged|signed)\s+out)\b"),
            new Rule("password rules", 9, @"\b(password\s+must\s+(contain|be|include)|cannot\s+reuse|passwords?\s+do\s+not\s+match)\b"),
            new Rule("payment declined", 22, @"\b(payment|card|transaction)\s+(was\s+)?(declined|failed)\b"),
            new Rule("unsent", 12, @"\b(message\s+not\s+(sent|delivered)|failed\s+to\s+send|delivery\s+(has\s+)?failed|undeliverable)\b"),
            new Rule("meeting pain", 9, @"\b(you('?re|\s+are)\s+(on\s+)?mute|can\s+you\s+hear\s+me|quick\s+sync)\b"),
            new Rule("urgent", 8, @"\b(urgent|asap|as\s+per\s+my\s+last\s+email|per\s+my\s+last\s+email|circle\s+back)\b"),
            new Rule("rejected", 24, @"\b(we\s+regret\s+to\s+inform|unfortunately,?\s+we|not\s+been\s+selected|move\s+forward\s+with\s+other)\b"),
            new Rule("overdue", 16, @"\b(overdue|past\s+due|missing\s+assignment|submitted\s+late)\b"),
            new Rule("buffering", 14, @"\bbuffering\b|\bvideo\s+(is\s+)?unavailable\b"),
            new Rule("paywall", 12, @"\b(subscribe\s+to\s+continue|disable\s+your\s+ad\s*blocker|free\s+trial\s+(has\s+)?(ended|expired))\b"),

            // Gaming: platforms and launchers
            new Rule("steam file locked", 16, @"\bcontent\s+file\s+locked\b"),
            new Rule("steam disk write", 23, @"\bdisk\s+(write|read)\s+error\b"),
            new Rule("steam update error", 16, @"\bcorrupt\s+(update|content)\s+files\b"),
            new Rule("steam offline servers", 19, @"\b(could\s*n[o']?t|unable\s+to)\s+connect\s+to\s+(the\s+)?steam\s+(network|servers?)\b"),
            new Rule("steam init", 16, @"\bfailed\s+to\s+initiali[sz]e\s+steam\b|\bsteam\s+must\s+be\s+running\b"),
            new Rule("launch failed", 23, @"\b(failed|unable)\s+to\s+(launch|start)\s+(the\s+)?game\b"),
            new Rule("cloud sync", 25, @"\b(unable\s+to\s+sync|cloud\s+sync\s+(error|failed|conflict))\b"),
            new Rule("epic services", 12, @"\bwe('?re|\s+are)\s+having\s+trouble\s+connecting\s+to\b"),
            new Rule("verify game files", 10, @"\bverify(ing)?\s+(the\s+)?integrity\s+of\s+(the\s+)?game\s+files\b"),
            new Rule("shader compile", 10, @"\b(compiling|preparing|optimi[sz]ing)\s+shaders\b"),
            new Rule("vanguard restart", 15, @"\brequires\s+a\s+(system\s+)?restart\s+to\s+play\b"),
            new Rule("vanguard code", 18, @"\bVAN(\s*:\s*|\s+)-?\d{1,4}\b|\bVAN\s*:\s*RESTRICTION\b"),
            new Rule("login queue", 16, @"\byou\s+are\s+in\s+(the\s+|a\s+)?(login\s+)?queue\b|\bplayers?\s+ahead\s+of\s+you\b"),
            new Rule("maintenance", 17, @"\b(servers?\s+(are\s+)?(down|undergoing)\s+(for\s+)?maintenance|down\s+for\s+maintenance)\b"),
            new Rule("login servers", 19, @"\b(unable|failed)\s+to\s+(log\s*in|connect)\s+to\s+(the\s+)?(game|login|matchmaking)\s+(servers?|service)\b"),
            // Gaming: online and matches
            new Rule("roblox 277", 22, @"\berror\s+code:?\s*277\b"),
            new Rule("roblox 268", 24, @"\bunexpected\s+client\s+behaviou?r\b"),
            new Rule("roblox join", 19, @"\bfailed\s+to\s+connect\s+to\s+the\s+(game|experience)\b"),
            new Rule("idle kick", 21, @"\b(disconnected|kicked|removed)\s+(for\s+(being\s+)?|due\s+to\s+)(idle|inactivity|inactive|AFK)\b"),
            new Rule("fortnite full bus", 14, @"\bbattle\s+buses\s+headed\s+out\s+are\s+full\b"),
            new Rule("matchmaking failed", 22, @"\bmatchmaking\s+(error|failed)\b|\bcould\s*n[o']?t\s+connect\s+to\s+the\s+match\b"),
            new Rule("match cancelled", 22, @"\b(match|game)\s+(has\s+been\s+|was\s+)?cancell?ed\b"),
            new Rule("host left", 23, @"\bhost\s+(has\s+)?(left|quit|ended|closed)\s+(the\s+)?(game|match|session|lobby|server)\b"),
            new Rule("lobby gone", 12, @"\b(lobby|party|session)\s+(is\s+(full|no\s+longer\s+available)|has\s+been\s+disbanded)\b"),
            new Rule("version mismatch", 14, @"\b(version\s+mismatch|outdated\s+(server|client)|incompatible\s+client)\b"),
            new Rule("internal exception", 23, @"\bInternal\s+Exception:?\s*(java|io)\b|\bforcibly\s+closed\s+by\s+the\s+remote\s+host\b"),
            new Rule("not whitelisted", 11, @"\bnot\s+white-?listed\s+on\s+this\s+server\b"),
            new Rule("leaver penalty", 26, @"\b(leaver\s*(penalty|buster)|low\s+priority\s+queue|abandon(ed)?\s+penalty|matchmaking\s+cooldown)\b"),
            new Rule("team kill", 11, @"\b(friendly\s+fire|team\s*kill(ed|er)?)\b.{0,30}\b(warning|penalty|kick)\b"),
            // Gaming: single player and progress
            new Rule("wipe", 22, @"\b(your\s+(squad|team|party)\s+(was|has\s+been)\s+(wiped|eliminated|defeated)|party\s+wiped)\b"),
            new Rule("you failed", 20, @"\byou\s+(have\s+)?failed\b|\blevel\s+failed\b|\bstage\s+failed\b"),
            new Rule("desync death", 24, @"\bdesynchroni[sz](ed|ation)\b"),
            new Rule("out of lives", 13, @"\b(out\s+of\s+lives|no\s+lives\s+(left|remaining)|out\s+of\s+continues)\b"),
            new Rule("times up", 10, @"\b(time'?s\s+up!|you\s+ran\s+out\s+of\s+time|out\s+of\s+time!)"),
            new Rule("did not finish", 17, @"\b(did\s+not\s+finish|you\s+(were\s+)?disqualified|you\s+(have\s+been\s+)?wrecked)\b"),
            new Rule("low ammo", 8, @"\b(out\s+of\s+ammo|no\s+ammo)\b"),
            new Rule("inventory full", 9, @"\b(your\s+)?(inventory|backpack|bag)\s+is\s+full\b|\byou\s+are\s+(over-?encumbered|carrying\s+too\s+much)\b"),
            new Rule("broken gear", 11, @"\b(your\s+)?(weapon|pickaxe|shield|sword|armou?r)\s+(has\s+broken|broke\b|is\s+broken)"),
            new Rule("not enough currency", 9, @"\bnot\s+enough\s+(gold|coins|gems|credits|mana|resources|v-?bucks|robux)\b|\binsufficient\s+(funds|resources|balance)\b"),
            new Rule("energy wall", 13, @"\b(not\s+enough|out\s+of)\s+(energy|stamina)\b|\benergy\s+refills\s+in\b"),
            new Rule("unskippable", 12, @"\b(cannot|can'?t)\s+(be\s+skipped|skip\s+this\s+(cutscene|scene))\b|\bcannot\s+pause\s+(during|in)\s+(an?\s+)?online\b"),
            new Rule("autosave warning", 10, @"\bunsaved\s+(progress|data)\s+will\s+be\s+lost\b"),
            // Movies, series and streaming
            new Rule("netflix household", 21, @"\b(isn'?t|is\s+not)\s+part\s+of\s+(the|your)\s+netflix\s+household\b"),
            new Rule("screen limit", 20, @"\b(too\s+many\s+people\s+are\s+using|your\s+account\s+is\s+(already\s+)?in\s+use|being\s+used\s+on\s+too\s+many)\b"),
            new Rule("still watching", 11, @"\b(are\s+you\s+still\s+(watching|there|listening)|still\s+watching\?)"),
            new Rule("paused by youtube", 14, @"\bvideo\s+paused\.?\s+continue\s+watching\b"),
            new Rule("adblock wall", 22, @"\bad\s*blockers?\s+(are\s+not\s+allowed|violate)\b|\bad\s*blocker\s+detected\b"),
            new Rule("not a bot", 14, @"\bsign\s+in\s+to\s+confirm\s+(that\s+)?you('?re|\s+are)\s+not\s+a\s+bot\b"),
            new Rule("geo blocked", 18, @"\b(not|isn'?t)\s+(yet\s+)?available\s+(yet\s+)?in\s+your\s+(country|region|location|area)\b"),
            new Rule("prime location", 16, @"\blocation\s+where\s+we('?re|\s+are)\s+unable\s+to\s+offer\b"),
            new Rule("title unavailable", 16, @"\b(this\s+)?(title|content|movie|episode|show)\s+is\s+(currently\s+|no\s+longer\s+)(unavailable|available)\b"),
            new Rule("playback error", 18, @"\b(playback\s+error|an\s+error\s+occurred\.\s+please\s+try\s+again\s+later|trouble\s+playing\s+(this\s+)?(title|video))\b"),
            new Rule("cannot play video", 17, @"\b(unable\s+to\s+play|cannot\s+play|can'?t\s+play)\s+(this\s+)?(video|title|content|media)\b"),
            new Rule("vpn blocked", 18, @"\b(you\s+seem\s+to\s+be\s+using|turn\s+off\s+your|disable\s+your)\s+(an?\s+)?(VPN|unblocker)\b"),
            new Rule("drm error", 18, @"\b(HDCP\s+(error|is\s+not\s+supported)|DRM\s+(license\s+)?error)\b"),
            new Rule("plan upgrade", 16, @"\bupgrade\s+(your\s+plan|to\s+premium)\s+to\s+(watch|continue|unlock|keep)\b"),
            new Rule("ad break", 15, @"\b(your\s+video\s+will\s+(resume|play|begin)\s+after\s+(the\s+|this\s+)?ads?|ad\s+break\s+in\s+progress|video\s+will\s+play\s+after\s+ad)\b"),
            new Rule("removed video", 12, @"\bthis\s+video\s+(has\s+been\s+removed|is\s+private|is\s+no\s+longer\s+available)\b"),
            new Rule("price hike", 21, @"\b(price|subscription|membership)\s+(is\s+)?(going\s+up|will\s+increase|increasing)\b"),
            // Chill: social, chat, music and browsing
            new Rule("discord undelivered", 15, @"\byour\s+message\s+could\s+not\s+be\s+delivered\b"),
            new Rule("voice no route", 14, @"\bRTC\s+Connecting\b|\bNo\s+Route\b.{0,20}\b(voice|RTC)\b"),
            new Rule("slowmode", 9, @"\bslow\s*mode\s+(is\s+)?enabled\b|\byou\s+are\s+sending\s+messages\s+too\s+quickly\b"),
            new Rule("blocked you", 20, @"\b(has\s+blocked\s+you|you('?ve|\s+have)\s+been\s+blocked)\b"),
            new Rule("post removed", 22, @"\byour\s+(post|comment|tweet|video)\s+(has\s+been|was)\s+(removed|deleted|taken\s+down)\b"),
            new Rule("guidelines strike", 26, @"\b(violates?|violation\s+of|goes\s+against)\s+(our\s+)?community\s+(guidelines|standards)\b|\bcopyright\s+(strike|claim)\b"),
            new Rule("feed broken", 10, @"\b(could\s*n[o']?t\s+refresh\s+feed|posts\s+aren'?t\s+loading\s+right\s+now|failed\s+to\s+load\s+(posts|comments|messages))\b"),
            new Rule("waiting message", 8, @"\bwaiting\s+for\s+this\s+message\b"),
            new Rule("spotify cant play", 11, @"\bcan'?t\s+play\s+(this|the\s+current)\s+(right\s+now|song)\b"),
            new Rule("music upsell", 12, @"\b(go\s+premium|get\s+premium)\s+to\b|\byou('?ve|\s+have)\s+run\s+out\s+of\s+skips\b"),
            new Rule("connect to net", 15, @"\b(check\s+your\s+(internet\s+|network\s+)?connection|there\s+is\s+no\s+internet\s+connection)\b"),
            new Rule("site unreachable", 14, @"\bthis\s+site\s+can'?t\s+be\s+reached\b|\btook\s+too\s+long\s+to\s+respond\b"),
            new Rule("tab crashed", 24, @"\baw,?\s*snap\b|\bthis\s+page\s+isn'?t\s+working\b|\ba\s+problem\s+repeatedly\s+occurred\b"),
            new Rule("cert warning", 10, @"\byour\s+connection\s+is\s+not\s+private\b|\bNET::ERR_CERT\w*"),
            new Rule("site blocked", 19, @"\bERR_BLOCKED_BY\w*"),
            new Rule("checking browser", 10, @"\b(checking\s+your\s+browser\s+before|verifying\s+you\s+are\s+human|unusual\s+traffic\s+from\s+your)\b"),
            new Rule("article limit", 11, @"\byou('?ve|\s+have)\s+(reached\s+your\s+(free\s+)?(article\s+)?limit|read\s+all\s+your\s+free\s+articles)\b"),
            new Rule("cart problem", 17, @"\b(item\s+in\s+your\s+cart\s+is\s+no\s+longer\s+available|(promo|coupon|discount)\s+code\s+(is\s+)?(invalid|expired|not\s+valid))\b"),
            new Rule("delivery problem", 21, @"\b(your\s+(package|order)\s+(is\s+|has\s+been\s+)?(delayed|cancell?ed)|delivery\s+attempt(ed)?\s+(failed|unsuccessful))\b"),
            new Rule("username taken", 10, @"\b(username|user\s+name|handle)\s+(is\s+)?(already\s+)?(taken|not\s+available)\b"),
            new Rule("reset code", 12, @"\bverification\s+code\s+(you\s+entered\s+)?is\s+(incorrect|invalid)\b|\b(code|link)\s+has\s+expired\b"),
            // Coding: languages and tools
            new Rule("python indent", 11, @"\b(unexpected\s+indent|expected\s+an\s+indented\s+block|unindent\s+does\s+not\s+match)\b"),
            new Rule("pip managed", 15, @"\bexternally-?\s*managed-?\s*environment\b"),
            new Rule("pip no version", 14, @"\b(no\s+matching\s+distribution\s+found|could\s+not\s+find\s+a\s+version\s+that\s+satisfies)\b"),
            new Rule("java jvm", 13, @"\bcould\s+not\s+(find\s+or\s+load\s+main\s+class|create\s+the\s+Java\s+Virtual\s+Machine)\b"),
            new Rule("gradle failed", 18, @"\bexecution\s+failed\s+for\s+task\b"),
            new Rule("rust borrow", 13, @"\b(cannot\s+borrow\b.{0,60}\bas\s+(mutable|immutable)|borrow\s+of\s+moved\s+value|does\s+not\s+live\s+long\s+enough)\b"),
            new Rule("go unused", 8, @"\b(declared\s+(and|but)\s+not\s+used|imported\s+and\s+not\s+used)\b"),
            new Rule("cpp linker", 13, @"\b(unresolved\s+external\s+symbol|ld\s+returned\s+1\s+exit\s+status)\b"),
            new Rule("ts no property", 9, @"\bproperty\s+'[^'\n]{1,60}'\s+does\s+not\s+exist\s+on\s+type\b"),
            new Rule("react hooks", 14, @"\b(too\s+many\s+re-?renders|invalid\s+hook\s+call|hydration\s+failed)\b"),
            new Rule("js unexpected token", 10, @"\bunexpected\s+(token|end\s+of\s+(JSON\s+)?input)\b"),
            new Rule("dotnet unassigned", 9, @"\b(does\s+not\s+exist\s+in\s+the\s+current\s+context|use\s+of\s+unassigned\s+local\s+variable)\b"),
            new Rule("php fatal", 13, @"\bparse\s+error:.{0,100}\bon\s+line\s+\d+"),
            new Rule("sql missing", 10, @"\b(no\s+such\s+(table|column)\b|relation\s+""?\w+""?\s+does\s+not\s+exist\b|unknown\s+column\s+')"),
            new Rule("cors", 17, @"\bblocked\s+by\s+CORS\s+policy\b|\bAccess-Control-Allow-Origin\b.{0,40}\b(missing|header\s+is\s+present)\b"),
            new Rule("docker daemon", 17, @"\bcannot\s+connect\s+to\s+the\s+docker\s+daemon\b|\bis\s+the\s+docker\s+daemon\s+running\b"),
            new Rule("k8s crashloop", 20, @"\b(CrashLoopBackOff|ImagePullBackOff|ErrImagePull|OOMKilled)\b"),
            new Rule("ssh denied", 16, @"\bhost\s+key\s+verification\s+failed\b"),
            new Rule("git overwrite", 16, @"\bwould\s+be\s+overwritten\s+by\s+(merge|checkout)\b"),
            new Rule("git identity", 9, @"\bplease\s+tell\s+me\s+who\s+you\s+are\b|\bauthor\s+identity\s+unknown\b"),
            new Rule("git diverged", 13, @"\b(updates\s+were\s+rejected\s+because|have\s+diverged|need\s+to\s+specify\s+how\s+to\s+reconcile)"),
            new Rule("merge blocked", 15, @"\b(this\s+branch\s+has\s+conflicts|merging\s+is\s+blocked|changes\s+requested)\b"),
            new Rule("execution policy", 12, @"\brunning\s+scripts\s+is\s+disabled\s+on\s+this\s+system\b"),
            new Rule("context limit", 12, @"\b(prompt\s+is\s+too\s+long|context\s+(window|length)\s+(exceeded|limit\s+reached)|maximum\s+context\s+length)\b"),
            new Rule("intellisense dead", 15, @"\b(language\s+server\s+(has\s+)?crashed|extension\s+host\s+terminated\s+unexpectedly|window\s+is\s+not\s+responding)\b"),
            // Students
            new Rule("assignment locked", 19, @"\b(this\s+)?(assignment|quiz|test)\s+(was|is)\s+(now\s+)?(locked|closed)\b"),
            new Rule("no attempts", 23, @"\b(no\s+(more\s+)?attempts\s+(left|remaining)|you\s+have\s+used\s+all\s+(your\s+)?attempts)\b"),
            new Rule("autograder", 14, @"\b(wrong\s+answer|your\s+answer\s+is\s+incorrect|time\s+limit\s+exceeded)\b"),
            new Rule("plagiarism", 21, @"\b(similarity\s+(score|index)\s*:?\s*([3-9]\d|100)\s*%|flagged\s+for\s+(plagiarism|academic)|AI-?generated\s+content\s+detected)"),
            new Rule("failing grade", 25, @"\b(grade\s*:\s*F\b|you\s+did\s+not\s+pass|failing\s+grade)"),
            // Office work
            new Rule("excel resources", 20, @"\b(cannot\s+complete\s+this\s+task\s+with\s+available\s+resources|ran\s+out\s+of\s+resources\s+while)"),
            new Rule("excel circular", 10, @"\bcircular\s+references?\b.{0,80}\b(formula|warning|calculate)|\bthere\s+are\s+one\s+or\s+more\s+circular\s+references"),
            new Rule("excel formula", 9, @"#REF!|#VALUE!|#DIV/0!|#NAME\?"),
            new Rule("corrupt document", 28, @"\b(found\s+unreadable\s+content|file\s+is\s+corrupt(ed)?\s+and\s+cannot\s+be\s+opened|problem\s+with\s+its?\s+contents)"),
            new Rule("locked for editing", 13, @"\blocked\s+for\s+editing\s+by\b"),
            new Rule("save conflict", 27, @"\b(upload\s+blocked|sync\s+conflict|we\s+couldn'?t\s+merge\s+(your\s+)?changes|changes\s+could\s+not\s+be\s+saved)"),
            new Rule("read only", 11, @"\b(opened\s+(as|in)\s+read-?only|protected\s+view\b.{0,40}\bbe\s+careful)"),
            new Rule("call dropped", 22, @"\b(we\s+couldn'?t\s+connect\s+(you|the\s+call)|call\s+(was\s+)?dropped|your\s+internet\s+connection\s+is\s+unstable)\b"),
            new Rule("no mic", 18, @"\b(no\s+(microphone|camera|audio\s+device)\s+(was\s+)?(found|detected)|(microphone|camera)\s+is\s+(blocked|not\s+working))"),
            new Rule("mailbox full", 13, @"\b(mailbox|storage)\s+is\s+(almost\s+)?full\b|\bout\s+of\s+storage\b"),
            new Rule("outlook password", 13, @"\b(Need\s+Password|connection\s+to\s+Microsoft\s+Exchange\s+is\s+unavailable)\b"),
            new Rule("it lockout", 20, @"\b(your\s+organi[sz]ation('?s\s+policy)?\s+(has\s+)?(blocked|prevents)|blocked\s+by\s+your\s+((system|IT)\s+)?administrator|contact\s+your\s+((system|IT)\s+)?administrator)"),
            // Creative tools
            new Rule("scratch disk", 22, @"\bscratch\s+disks?\s+(is\s+|are\s+)?full\b"),
            new Rule("media offline", 22, @"\bmedia\s+offline\b|\bmissing\s+media\b.{0,30}\b(locate|relink)|\brelink\s+media\b"),
            new Rule("gpu memory full", 24, @"\bgpu\s+memory\s+is\s+full\b|\b(out\s+of\s+(gpu|video)\s+memory|CUDA\s+out\s+of\s+memory)"),
            new Rule("program error", 26, @"\b(could\s+not\s+complete\s+your\s+request\s+because|a\s+serious\s+error\s+has\s+occurred)"),
            new Rule("render failed", 29, @"\b(render|export|encoding)\s+(has\s+)?failed\b|\bfailed\s+to\s+(render|export)\b|\berror\s+compiling\s+movie\b"),
            new Rule("missing assets", 12, @"\b(missing\s+fonts?\b.{0,30}\b(document|replace|activate)|missing\s+(plug-?ins?|textures?)|fonts?\s+(are|is)\s+missing)"),
            new Rule("audio dropout", 18, @"\b(CPU\s+overload|audio\s+(drop\s*outs?\s+detected|device\s+(error|could\s+not\s+be\s+opened))|buffer\s+underrun)"),
            new Rule("license expired", 20, @"\b(your\s+)?(license|licence|subscription|trial)\s+(has\s+)?(expired|ended)\b|\bunlicensed\s+(app|product|copy)\b"),
            new Rule("autosave recover", 28, @"\b(recover(ed)?\s+(unsaved|the\s+auto-?saved)|quit\s+unexpectedly\s+last\s+time|did\s+not\s+shut\s+down\s+(properly|correctly))")
        };

        class Seen { public int Count; public int Misses; }
        readonly Dictionary<string, Seen> seen = new Dictionary<string, Seen>();

        public void Judge(string text, long window, Meter meter)
        {
            double budget = 35; // one scan can never add more than this
            foreach (Rule rule in Rules)
            {
                int count = rule.Pattern.Matches(text).Count;
                string key = window + "|" + rule.Label;
                Seen s;
                if (!seen.TryGetValue(key, out s)) { s = new Seen(); seen[key] = s; }

                if (count > s.Count)
                {
                    double extra = Math.Min(count - s.Count - 1, 3) * 0.2;
                    double points = Math.Min(budget, rule.Points * (1 + extra));
                    if (points > 0) { meter.Add(points, "saw \"" + rule.Label + "\""); budget -= points; }
                    s.Count = count;
                    s.Misses = 0;
                }
                else if (count == 0 && s.Count > 0)
                {
                    // OCR flickers, so wait for two misses before forgetting.
                    if (++s.Misses >= 2) { s.Count = 0; s.Misses = 0; }
                }
                else s.Misses = 0;
            }
            if (seen.Count > 2000) seen.Clear();
        }
    }

    // Watches the active window: reads its text and looks for sudden red flashes.
    // Images live in memory only and are thrown away right after.
    class ScreenWatcher
    {
        readonly Meter meter;
        readonly TextJudge judge = new TextJudge();
        readonly OcrEngine ocr;
        double redBaseline = -1;
        IntPtr redWindow;
        DateTime lastFlash = DateTime.MinValue;
        public volatile bool Paused;
        public string Problem;

        public ScreenWatcher(Meter m)
        {
            meter = m;
            ocr = OcrEngine.TryCreateFromUserProfileLanguages();
            if (ocr == null) Problem = "No Windows OCR language installed; screen text is off.";
        }

        public void Start()
        {
            Thread t = new Thread(Loop);
            t.IsBackground = true;
            t.Priority = ThreadPriority.BelowNormal;
            t.Start();
        }

        void Loop()
        {
            int tick = 0;
            while (true)
            {
                Thread.Sleep(700);
                if (Paused) continue;
                try
                {
                    IntPtr window = Native.GetForegroundWindow();
                    if (window == IntPtr.Zero) continue;
                    Native.RECT r;
                    if (!Native.GetWindowRect(window, out r)) continue;
                    Rectangle area = Rectangle.Intersect(
                        Rectangle.FromLTRB(r.Left, r.Top, r.Right, r.Bottom), SystemInformation.VirtualScreen);
                    if (area.Width < 100 || area.Height < 60) continue;

                    using (Bitmap shot = new Bitmap(area.Width, area.Height, PixelFormat.Format32bppArgb))
                    {
                        using (Graphics g = Graphics.FromImage(shot))
                            g.CopyFromScreen(area.Location, System.Drawing.Point.Empty, area.Size);
                        CheckFlash(shot, window);
                        if (ocr != null && tick++ % 4 == 0) judge.Judge(Read(shot), window.ToInt64(), meter);
                    }
                }
                catch (Exception e)
                {
                    // Lock screen, UAC prompt and some fullscreen games block capture.
                    Debug.WriteLine(e.Message);
                }
            }
        }

        static double RedShare(Bitmap shot)
        {
            int red = 0, total = 0;
            using (Bitmap small = new Bitmap(shot, new Size(64, 36)))
            {
                for (int y = 0; y < small.Height; y++)
                    for (int x = 0; x < small.Width; x++)
                    {
                        Color c = small.GetPixel(x, y);
                        if (c.R > 90 && c.R > c.G * 2 && c.R > c.B * 2) red++;
                        total++;
                    }
            }
            return (double)red / total;
        }

        void CheckFlash(Bitmap shot, IntPtr window)
        {
            double share = RedShare(shot);
            if (window != redWindow) { redWindow = window; redBaseline = share; return; }
            if (share - redBaseline > 0.18 && (DateTime.UtcNow - lastFlash).TotalSeconds > 6)
            {
                meter.Add(9, "screen flashed red");
                lastFlash = DateTime.UtcNow;
            }
            redBaseline = redBaseline * 0.7 + share * 0.3;
        }

        public string Read(Bitmap source)
        {
            double limit = Math.Min(2200, (double)OcrEngine.MaxImageDimension);
            double scale = Math.Min(1.0, limit / Math.Max(source.Width, source.Height));
            int w = Math.Max(1, (int)(source.Width * scale)), h = Math.Max(1, (int)(source.Height * scale));

            byte[] bytes = new byte[w * h * 4];
            using (Bitmap scaled = new Bitmap(source, new Size(w, h)))
            {
                BitmapData data = scaled.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
                Marshal.Copy(data.Scan0, bytes, 0, bytes.Length);
                scaled.UnlockBits(data);
            }

            using (SoftwareBitmap bitmap = SoftwareBitmap.CreateCopyFromBuffer(CryptographicBuffer.CreateFromByteArray(bytes), BitmapPixelFormat.Bgra8, w, h))
            {
                var task = ocr.RecognizeAsync(bitmap);
                while (task.Status == AsyncStatus.Started) Thread.Sleep(10);
                StringBuilder text = new StringBuilder();
                foreach (OcrLine line in task.GetResults().Lines) text.AppendLine(line.Text);
                return text.ToString();
            }
        }
    }

    // Counts rage-like behaviour. It only keeps counts and timestamps, never which
    // letters were typed.
    class InputWatcher
    {
        readonly Meter meter;
        readonly bool[] down = new bool[256];
        readonly Queue<DateTime> backspaces = new Queue<DateTime>();
        readonly Queue<DateTime> undos = new Queue<DateTime>();
        readonly Queue<DateTime> escapes = new Queue<DateTime>();
        readonly Queue<DateTime> clicks = new Queue<DateTime>();
        readonly Queue<DateTime> keys = new Queue<DateTime>();
        readonly Queue<DateTime> shakes = new Queue<DateTime>();
        readonly Queue<DateTime> switches = new Queue<DateTime>();
        Point lastCursor;
        int lastDirection;
        IntPtr lastWindow;
        DateTime lastHang = DateTime.MinValue;

        public InputWatcher(Meter m) { meter = m; }

        bool Pressed(int vk)
        {
            bool isDown = (Native.GetAsyncKeyState(vk) & 0x8000) != 0;
            bool fresh = isDown && !down[vk];
            down[vk] = isDown;
            return fresh;
        }

        static bool Held(int vk) { return (Native.GetAsyncKeyState(vk) & 0x8000) != 0; }

        void Burst(Queue<DateTime> q, DateTime now, double seconds, int limit, double points, string reason)
        {
            q.Enqueue(now);
            while ((now - q.Peek()).TotalSeconds > seconds) q.Dequeue();
            if (q.Count >= limit) { meter.Add(points, reason); q.Clear(); }
        }

        // Called every 30 ms.
        public void Poll()
        {
            DateTime now = DateTime.UtcNow;

            if (Pressed(0x73) && Held(0x12)) // Alt+F4
            {
                meter.AltF4Presses++;
                meter.Add(40, "ACTUAL Alt+F4");
            }
            if (Pressed(0x08)) Burst(backspaces, now, 4, 12, 6, "backspace rampage");
            if (Pressed(0x5A) && Held(0x11)) Burst(undos, now, 5, 6, 7, "undo spam");
            if (Pressed(0x1B)) Burst(escapes, now, 3, 5, 9, "escape mashing");

            bool left = Pressed(0x01), right = Pressed(0x02);
            if (left || right) Burst(clicks, now, 2, 12, 7, "rage clicking");

            bool typed = Pressed(0x0D) | Pressed(0x20);
            for (int vk = 0x30; vk <= 0x59; vk++) typed |= Pressed(vk);
            if (typed) Burst(keys, now, 3, 36, 6, "keyboard smashing");

            Point cursor = Cursor.Position;
            int dx = cursor.X - lastCursor.X;
            lastCursor = cursor;
            if (Math.Abs(dx) > 60)
            {
                int direction = Math.Sign(dx);
                if (lastDirection != 0 && direction != lastDirection) Burst(shakes, now, 1.5, 7, 6, "shaking the mouse");
                lastDirection = direction;
            }

            IntPtr window = Native.GetForegroundWindow();
            if (window != lastWindow)
            {
                lastWindow = window;
                Burst(switches, now, 8, 9, 6, "frantic window switching");
            }

            if (window != IntPtr.Zero && (now - lastHang).TotalSeconds > 3 && Native.IsHungAppWindow(window))
            {
                lastHang = now;
                meter.Add(9, "app is frozen");
            }
        }
    }

    // Optionally closes the active window when the meter hits 100, after a
    // countdown that Esc cancels. It sends the same request Alt+F4 does.
    class AutoClose
    {
        public const double CountdownSeconds = 5;
        public const double RearmBelow = 80;

        public bool Enabled;
        IntPtr target;
        DateTime deadline;
        bool armed = true;

        public bool Counting { get { return target != IntPtr.Zero; } }
        public int SecondsLeft(DateTime now) { return Math.Max(1, (int)Math.Ceiling((deadline - now).TotalSeconds)); }
        public void Cancel() { target = IntPtr.Zero; }

        // Returns the window to close now, or zero.
        public IntPtr Step(DateTime now, bool maxed, double score, IntPtr foreground, bool closable, bool escape)
        {
            if (!Enabled) { Cancel(); armed = true; return IntPtr.Zero; }
            if (Counting)
            {
                // Esc or leaving the window both call it off.
                if (escape || foreground != target) { Cancel(); return IntPtr.Zero; }
                if (now < deadline) return IntPtr.Zero;
                IntPtr close = target;
                Cancel();
                return close;
            }
            if (score < RearmBelow) armed = true;
            if (maxed && armed && closable)
            {
                armed = false;
                target = foreground;
                deadline = now.AddSeconds(CountdownSeconds);
            }
            return IntPtr.Zero;
        }

        // Never the desktop, the taskbar or the meter itself.
        public static bool Closable(IntPtr window)
        {
            if (window == IntPtr.Zero || !Native.IsWindow(window)) return false;
            uint pid;
            Native.GetWindowThreadProcessId(window, out pid);
            if (pid == (uint)Process.GetCurrentProcess().Id) return false;
            StringBuilder name = new StringBuilder(256);
            Native.GetClassName(window, name, name.Capacity);
            string c = name.ToString();
            return c != "Progman" && c != "WorkerW" && c != "Shell_TrayWnd" && c != "Shell_SecondaryTrayWnd";
        }

        public static void Close(IntPtr window)
        {
            Native.PostMessage(window, 0x0112, (IntPtr)0xF060, IntPtr.Zero); // WM_SYSCOMMAND, SC_CLOSE
        }
    }

    class Widget : Form
    {
        readonly Meter meter;
        public string Status;
        public string Hint;
        Theme theme = Theme.All[0];
        public Theme Theme
        {
            get { return theme; }
            set { theme = value; Resize(); Present(); }
        }
        public bool HideFromCapture = true;
        public bool CaptureHidden;
        float dpi = 1;

        public Widget(Meter m)
        {
            meter = m;
            Text = "Alt+F4 Meter";
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            TopMost = true;
            StartPosition = FormStartPosition.Manual;
            using (Graphics g = Graphics.FromHwnd(IntPtr.Zero)) dpi = g.DpiX / 96f;
            Resize();
            Rectangle work = Screen.PrimaryScreen.WorkingArea;
            Location = new Point(work.Right - Width - 16, work.Bottom - Height - 16);
        }

        // Switches between box and character size, keeping the bottom-right corner put.
        new void Resize()
        {
            Size next = theme.Shape == Shape.Box
                ? new Size((int)(250 * dpi), (int)(86 * dpi))
                : new Size((int)(140 * dpi), (int)(158 * dpi)); // characters at 70%
            Point corner = new Point(Right, Bottom);
            bool placed = Width > 0 && IsHandleCreated;
            Size = next;
            if (placed) Location = new Point(corner.X - next.Width, corner.Y - next.Height);
        }

        protected override bool ShowWithoutActivation { get { return true; } }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams p = base.CreateParams;
                p.ExStyle |= 0x08000000 | 0x00000080 | 0x00080000; // last one: see-through edges // no focus stealing, not in Alt+Tab
                return p;
            }
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            // Keeps the meter's own words out of the screen scan.
            if (HideFromCapture) CaptureHidden = Native.SetWindowDisplayAffinity(Handle, 0x11);
        }

        protected override void OnShown(EventArgs e) { base.OnShown(e); Present(); }
        protected override void OnVisibleChanged(EventArgs e) { base.OnVisibleChanged(e); Present(); }

        // Pushes a freshly drawn picture to the screen, transparency included.
        public void Present()
        {
            if (!IsHandleCreated || !Visible) return;
            using (Bitmap frame = Render())
            {
                IntPtr screenDc = Native.GetDC(IntPtr.Zero);
                IntPtr memory = Native.CreateCompatibleDC(screenDc);
                IntPtr bitmap = frame.GetHbitmap(Color.FromArgb(0));
                IntPtr old = Native.SelectObject(memory, bitmap);
                Native.XY position = new Native.XY(Left, Top), size = new Native.XY(frame.Width, frame.Height), origin = new Native.XY(0, 0);
                Native.Blend blend = new Native.Blend { Alpha = 255, Format = 1 };
                Native.UpdateLayeredWindow(Handle, screenDc, ref position, ref size, memory, ref origin, 0, ref blend, 2);
                Native.SelectObject(memory, old);
                Native.DeleteObject(bitmap);
                Native.DeleteDC(memory);
                Native.ReleaseDC(IntPtr.Zero, screenDc);
            }
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left)
            {
                Native.ReleaseCapture();
                Native.SendMessage(Handle, 0xA1, (IntPtr)2, IntPtr.Zero); // drag
            }
            base.OnMouseDown(e);
        }

        public Bitmap Render()
        {
            Bitmap frame = new Bitmap(Width, Height, PixelFormat.Format32bppPArgb);
            double s = meter.Score;
            Color tint = theme.Tint(s);
            using (Graphics g = Graphics.FromImage(frame))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                if (theme.Shape == Shape.Box)
                {
                    g.Clear(theme.Back);
                    g.ScaleTransform(Width / 250f, Width / 250f);
                    g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
                    DrawBox(g, s, tint);
                }
                else
                {
                    g.ScaleTransform(Width / 200f, Width / 200f);
                    Art.Draw(g, theme.Shape, s, meter.Peak, Environment.TickCount / 1000.0,
                        Status ?? Meter.Level(s), Hint ?? meter.LastReason);
                }
            }
            return frame;
        }

        void DrawBox(Graphics g, double s, Color tint)
        {

            using (Font title = new Font(theme.FontName, 13, FontStyle.Bold, GraphicsUnit.Pixel))
            using (Font big = new Font(theme.FontName, 22, FontStyle.Bold, GraphicsUnit.Pixel))
            using (Font small = new Font(theme.FontName, 11, FontStyle.Regular, GraphicsUnit.Pixel))
            using (Brush fill = new SolidBrush(tint))
            using (Brush track = new SolidBrush(theme.Track))
            using (Brush white = new SolidBrush(theme.Text))
            using (Brush grey = new SolidBrush(theme.Muted))
            using (StringFormat right = new StringFormat { Alignment = StringAlignment.Far })
            {
                g.DrawString(Status ?? Meter.Level(s), title, fill, 10, 10);
                g.DrawString(Meter.Format(s), big, white, new RectangleF(150, 3, 92, 30), right);
                g.FillRectangle(track, 12, 40, 226, 14);
                g.FillRectangle(fill, 12, 40, (float)(226 * s / 100), 14);
                g.DrawString(Hint ?? meter.LastReason, small, grey, 10, 62);
                if (meter.AltF4Presses > 0)
                    g.DrawString("F4 x" + meter.AltF4Presses, small, grey, new RectangleF(150, 62, 92, 18), right);
            }
        }
    }

    class App : ApplicationContext
    {
        const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        const string RunName = "AltF4Meter";

        readonly Meter meter = new Meter();
        readonly Widget widget;
        readonly ScreenWatcher screen;
        readonly InputWatcher input;
        readonly NotifyIcon tray = new NotifyIcon();
        readonly System.Windows.Forms.Timer fast = new System.Windows.Forms.Timer();
        readonly System.Windows.Forms.Timer slow = new System.Windows.Forms.Timer();
        readonly System.Windows.Forms.Timer animate = new System.Windows.Forms.Timer();
        DateTime lastCool = DateTime.UtcNow;
        DateTime lastBalloon = DateTime.MinValue;
        readonly AutoClose auto = new AutoClose();
        MicListener mic;
        readonly SpeakerJudge speakers = new SpeakerJudge();
        ToolStripMenuItem micItem, soundItem;
        ToolStripMenuItem show;
        Icon icon;
        bool paused;
        bool escapeWasDown;
        int lastBeep;

        public App()
        {
            widget = new Widget(meter);
            screen = new ScreenWatcher(meter);
            input = new InputWatcher(meter);
            mic = new MicListener(meter);

            ContextMenuStrip menu = new ContextMenuStrip();
            show = new ToolStripMenuItem("Show meter") { Checked = true };
            show.Click += delegate { show.Checked = !show.Checked; widget.Visible = show.Checked; };
            ToolStripMenuItem pause = new ToolStripMenuItem("Pause watching");
            pause.Click += delegate
            {
                paused = !paused;
                pause.Checked = paused;
                screen.Paused = paused;
                if (paused) mic.Stop(); else if (micItem.Checked) mic.Start();
                widget.Status = paused ? "PAUSED" : null;
                widget.Present();
            };
            ToolStripMenuItem startup = new ToolStripMenuItem("Start with Windows") { Checked = StartsWithWindows() };
            startup.Click += delegate { SetStartup(!startup.Checked); startup.Checked = StartsWithWindows(); };

            // Deliberately not remembered: it starts off on every launch.
            ToolStripMenuItem autoItem = new ToolStripMenuItem("Auto Alt+F4 at 100%");
            autoItem.Click += delegate { autoItem.Checked = !autoItem.Checked; auto.Enabled = autoItem.Checked; };

            menu.Items.Add(show);
            menu.Items.Add(autoItem);

            // Both are off on every launch, so the mic is never on by surprise.
            micItem = new ToolStripMenuItem("Listen to my mic (loudness only)");
            micItem.Click += delegate
            {
                micItem.Checked = !micItem.Checked;
                if (micItem.Checked && !paused) mic.Start(); else mic.Stop();
            };
            ToolStripMenuItem sensitivity = new ToolStripMenuItem("Mic sensitivity");
            string[] names = { "Low", "Normal", "High" };
            float[] values = { 0.65f, 1f, 1.8f };
            for (int i = 0; i < names.Length; i++)
            {
                float value = values[i];
                ToolStripMenuItem item = new ToolStripMenuItem(names[i]) { Checked = value == 1f };
                item.Click += delegate
                {
                    mic.Judge.Sensitivity = value;
                    foreach (ToolStripMenuItem other in sensitivity.DropDownItems) other.Checked = other == item;
                };
                sensitivity.DropDownItems.Add(item);
            }
            soundItem = new ToolStripMenuItem("Listen to PC sound (sudden blasts)");
            soundItem.Click += delegate { soundItem.Checked = !soundItem.Checked; };
            menu.Items.Add(micItem);
            menu.Items.Add(sensitivity);
            menu.Items.Add(soundItem);
            menu.Items.Add(pause);
            menu.Items.Add("Reset", null, delegate { meter.Reset(); });
            menu.Items.Add(startup);

            widget.Theme = Theme.Named(SavedTheme());
            ToolStripMenuItem themes = new ToolStripMenuItem("Theme");
            foreach (Theme each in Theme.All)
            {
                Theme choice = each;
                ToolStripMenuItem item = new ToolStripMenuItem(choice.Name) { Checked = choice == widget.Theme };
                item.Click += delegate
                {
                    widget.Theme = choice;
                    SaveTheme(choice.Name);
                    foreach (ToolStripMenuItem other in themes.DropDownItems) other.Checked = other == item;
                };
                themes.DropDownItems.Add(item);
            }
            menu.Items.Add(themes);
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("Quit", null, delegate { Quit(); });
            tray.ContextMenuStrip = menu;
            widget.ContextMenuStrip = menu;
            tray.Visible = true;

            widget.Show();
            Refresh();
            screen.Start();
            if (screen.Problem != null) tray.ShowBalloonTip(5000, "Alt+F4 Meter", screen.Problem, ToolTipIcon.Warning);

            fast.Interval = 30;
            fast.Tick += delegate
            {
                if (!paused) input.Poll();
                // not while our own countdown is beeping
                if (!paused && soundItem.Checked && !auto.Counting)
                {
                    float peak = Speakers.Peak();
                    if (peak >= 0) speakers.Feed(peak, DateTime.UtcNow, meter);
                }
                StepAutoClose();
            };
            fast.Start();
            slow.Interval = 500;
            slow.Tick += delegate { Refresh(); };
            slow.Start();
            animate.Interval = 60;
            animate.Tick += delegate { if (widget.Theme.Shape != Shape.Box) widget.Present(); };
            animate.Start();
        }

        void StepAutoClose()
        {
            DateTime now = DateTime.UtcNow;
            bool down = (Native.GetAsyncKeyState(0x1B) & 0x8000) != 0;
            bool escape = down && !escapeWasDown;
            escapeWasDown = down;
            if (paused) auto.Cancel();

            IntPtr foreground = Native.GetForegroundWindow();
            bool maxed = meter.TakeMaxed();
            bool wasCounting = auto.Counting;
            IntPtr close = auto.Step(now, maxed && !paused, meter.Score, foreground,
                maxed && AutoClose.Closable(foreground), escape);
            if (close != IntPtr.Zero) AutoClose.Close(close);

            if (auto.Counting)
            {
                int left = auto.SecondsLeft(now);
                if (!wasCounting) { widget.Visible = true; lastBeep = 0; }
                if (left != lastBeep) { lastBeep = left; System.Media.SystemSounds.Exclamation.Play(); }
                widget.Status = "CLOSING IN " + left;
                widget.Hint = "press Esc to cancel";
                widget.Present();
            }
            else if (wasCounting)
            {
                widget.Status = paused ? "PAUSED" : null;
                widget.Hint = null;
                widget.Visible = show.Checked;
                widget.Present();
            }
        }

        void Refresh()
        {
            DateTime now = DateTime.UtcNow;
            if (!paused) meter.Cool((now - lastCool).TotalSeconds);
            lastCool = now;
            double s = meter.Score;
            widget.Present();

            if (mic.On && mic.Failed)
            {
                mic.Stop();
                micItem.Checked = false;
                tray.ShowBalloonTip(5000, "Alt+F4 Meter", "Could not open the microphone. Check Windows microphone privacy settings.", ToolTipIcon.Warning);
            }

            using (Bitmap b = new Bitmap(32, 32))
            {
                using (Graphics g = Graphics.FromImage(b))
                using (Brush fill = new SolidBrush(widget.Theme.Tint(s)))
                using (Brush track = new SolidBrush(widget.Theme.Track))
                {
                    int h = Math.Max(4, (int)(32 * s / 100));
                    g.FillRectangle(track, 6, 0, 20, 32);
                    g.FillRectangle(fill, 6, 32 - h, 20, h);
                }
                IntPtr handle = b.GetHicon();
                Icon next = (Icon)Icon.FromHandle(handle).Clone();
                Native.DestroyIcon(handle);
                tray.Icon = next;
                if (icon != null) icon.Dispose();
                icon = next;
            }
            tray.Text = "Alt+F4 Meter: " + Meter.Format(s) + " (peak " + Meter.Format(meter.Peak) + ")";

            if (s >= 80 && (now - lastBalloon).TotalMinutes > 3)
            {
                lastBalloon = now;
                tray.ShowBalloonTip(4000, "ALT+F4 IMMINENT", "Unclench your jaw. Maybe stand up for a minute.", ToolTipIcon.Warning);
            }
        }

        const string SettingsKey = @"Software\AltF4Meter";

        static string SavedTheme()
        {
            using (RegistryKey key = Registry.CurrentUser.OpenSubKey(SettingsKey))
                return key == null ? null : key.GetValue("Theme") as string;
        }

        static void SaveTheme(string name)
        {
            using (RegistryKey key = Registry.CurrentUser.CreateSubKey(SettingsKey))
                key.SetValue("Theme", name);
        }

        static bool StartsWithWindows()
        {
            using (RegistryKey key = Registry.CurrentUser.OpenSubKey(RunKey))
                return key != null && key.GetValue(RunName) != null;
        }

        static void SetStartup(bool on)
        {
            using (RegistryKey key = Registry.CurrentUser.CreateSubKey(RunKey))
            {
                if (on) key.SetValue(RunName, "\"" + Application.ExecutablePath + "\"");
                else key.DeleteValue(RunName, false);
            }
        }

        void Quit()
        {
            fast.Stop();
            slow.Stop();
            animate.Stop();
            mic.Stop();
            tray.Visible = false;
            tray.Dispose();
            ExitThread();
        }
    }

    static class Program
    {
        [STAThread]
        static int Main(string[] args)
        {
            Native.SetProcessDPIAware();
            Application.EnableVisualStyles();
            if (args.Length == 2 && args[0] == "--selftest") return SelfTest(args[1]);

            bool first;
            using (Mutex mutex = new Mutex(true, "AltF4Meter.SingleInstance", out first))
            {
                if (!first) return 0;
                Application.Run(new App());
            }
            return 0;
        }

        // Writes report.txt and widget.png into the given folder.
        static int SelfTest(string folder)
        {
            StringBuilder report = new StringBuilder();
            int failures = 0;
            Action<string, bool> check = delegate(string name, bool ok)
            {
                report.AppendLine((ok ? "PASS " : "FAIL ") + name);
                if (!ok) failures++;
            };
            try
            {
                Meter meter = new Meter();
                TextJudge judge = new TextJudge();
                ScreenWatcher screen = new ScreenWatcher(meter);

                using (Bitmap b = new Bitmap(900, 300))
                {
                    using (Graphics g = Graphics.FromImage(b))
                    using (Font f = new Font("Consolas", 28, GraphicsUnit.Pixel))
                    {
                        g.Clear(Color.Black);
                        g.DrawString("Traceback (most recent call last):\nBUILD FAILED\nYOU DIED", f, Brushes.White, 30, 30);
                    }
                    string text = screen.Read(b);
                    report.AppendLine("OCR read: " + text.Replace("\r\n", " / "));
                    judge.Judge(text, 1, meter);
                    check("on-screen trouble raises score", meter.Score >= 30);
                    double before = meter.Score;
                    judge.Judge(text, 1, meter);
                    check("same text is not counted twice", meter.Score == before);
                }

                meter.Reset();
                judge.Judge("Everything is fine. 0 errors, all tests passed.", 2, meter);
                check("calm text adds nothing", meter.Score == 0);
                meter.Add(80, "test");
                meter.Cool(45);
                check("score halves after 45 s", Math.Abs(meter.Score - 40) < 0.01);
                meter.Add(500, "test");
                check("score is capped at 100", meter.Score == 100);

                string[,] samples = new string[,]
                {
                    { "respawn", "Respawning in 5" },
                    { "knocked out", "You were knocked out" },
                    { "headshot on you", "Killed by xXsniperXx" },
                    { "match lost", "YOU LOSE" },
                    { "demoted", "Demoted to Silver" },
                    { "kicked", "You were kicked from the server" },
                    { "banned", "You have been banned" },
                    { "surrender", "Your team voted to surrender" },
                    { "toxic chat", "gg ez skill issue" },
                    { "teammate left", "A teammate has disconnected" },
                    { "high ping", "Packet loss detected" },
                    { "server full", "The server is full" },
                    { "queue", "Position in queue: 4021" },
                    { "save lost", "Save data is corrupted" },
                    { "checkpoint", "Return to last checkpoint" },
                    { "try again", "Try again" },
                    { "anti-cheat", "EasyAntiCheat error" },
                    { "null reference", "Cannot read properties of undefined" },
                    { "undefined thing", "x is not a function" },
                    { "module missing", "No module named requests" },
                    { "type error", "Type string is not assignable to type number" },
                    { "out of memory", "JavaScript heap out of memory" },
                    { "panic", "thread main panicked at" },
                    { "git trouble", "fatal: not a git repository" },
                    { "pipeline failed", "Deployment failed" },
                    { "exit code", "Process exited with code 1" },
                    { "port in use", "Port 3000 is already in use" },
                    { "connection refused", "connect ECONNREFUSED" },
                    { "server error", "502 Bad Gateway" },
                    { "page not found", "404 Not Found" },
                    { "timeout", "The operation timed out" },
                    { "dependency hell", "npm ERESOLVE" },
                    { "file not found", "No such file or directory" },
                    { "database", "deadlock detected" },
                    { "rate limited", "429 Too Many Requests" },
                    { "blue screen", "Your PC ran into a problem" },
                    { "disk full", "There is not enough disk space" },
                    { "low memory", "Your computer is low on memory" },
                    { "driver crash", "DXGI_ERROR_DEVICE_REMOVED" },
                    { "app crashed", "Fatal error" },
                    { "file in use", "The file is being used by another process" },
                    { "no internet", "No internet" },
                    { "install failed", "Update failed" },
                    { "printer", "Printer offline" },
                    { "battery", "Low battery" },
                    { "captcha", "Select all images with traffic lights" },
                    { "locked out", "Your account has been locked" },
                    { "session expired", "Your session has expired" },
                    { "password rules", "Password must contain a symbol" },
                    { "payment declined", "Your card was declined" },
                    { "unsent", "Message not sent" },
                    { "meeting pain", "You're on mute" },
                    { "urgent", "As per my last email" },
                    { "rejected", "We regret to inform you" },
                    { "overdue", "3 assignments overdue" },
                    { "buffering", "Buffering" },
                    { "paywall", "Subscribe to continue" },
                    { "steam file locked", "Content file locked" },
                    { "steam disk write", "Disk write error" },
                    { "steam update error", "Corrupt update files" },
                    { "steam offline servers", "Could not connect to the Steam network" },
                    { "steam init", "Failed to initialize Steam" },
                    { "launch failed", "Failed to launch game" },
                    { "cloud sync", "Steam was unable to sync your files" },
                    { "epic services", "We're having trouble connecting to the Epic Games servers" },
                    { "verify game files", "Verify integrity of game files" },
                    { "shader compile", "Compiling shaders 12%" },
                    { "vanguard restart", "Your game requires a system restart to play" },
                    { "vanguard code", "Error VAN 9003" },
                    { "login queue", "2314 players ahead of you" },
                    { "maintenance", "Servers are down for maintenance" },
                    { "login servers", "Unable to connect to the game server" },
                    { "roblox 277", "(Error Code: 277)" },
                    { "roblox 268", "You have been kicked due to unexpected client behavior." },
                    { "roblox join", "Failed to connect to the Game. (ID = 17: Connection attempt failed.)" },
                    { "idle kick", "You were disconnected for being idle 20 minutes" },
                    { "fortnite full bus", "Looks like all the Battle Buses headed out are full." },
                    { "matchmaking failed", "Weird. We couldn't connect to the match." },
                    { "match cancelled", "Match has been cancelled" },
                    { "host left", "The host has left the game" },
                    { "lobby gone", "This session is no longer available" },
                    { "version mismatch", "Outdated client! Please use 1.21" },
                    { "internal exception", "An existing connection was forcibly closed by the remote host" },
                    { "not whitelisted", "You are not white-listed on this server!" },
                    { "leaver penalty", "You are in the low priority queue" },
                    { "team kill", "Friendly fire penalty warning" },
                    { "wipe", "Your squad was wiped" },
                    { "you failed", "Level failed" },
                    { "desync death", "Desynchronized" },
                    { "out of lives", "Out of lives" },
                    { "times up", "Time's up!" },
                    { "did not finish", "You were disqualified" },
                    { "low ammo", "Out of ammo" },
                    { "inventory full", "Your inventory is full" },
                    { "broken gear", "Your weapon has broken" },
                    { "not enough currency", "Not enough gems" },
                    { "energy wall", "Energy refills in 4:59" },
                    { "unskippable", "This cutscene cannot be skipped" },
                    { "autosave warning", "All unsaved progress will be lost" },
                    { "netflix household", "Your TV isn't part of the Netflix Household for this account" },
                    { "screen limit", "Too many people are using your account right now" },
                    { "still watching", "Are you still watching?" },
                    { "paused by youtube", "Video paused. Continue watching?" },
                    { "adblock wall", "Ad blockers are not allowed on YouTube" },
                    { "not a bot", "Sign in to confirm you're not a bot" },
                    { "geo blocked", "HBO Max isn't available in your region yet" },
                    { "prime location", "You're in a location where we're unable to offer our service" },
                    { "title unavailable", "This title is currently unavailable" },
                    { "playback error", "We're having trouble playing this title right now." },
                    { "cannot play video", "Unable to play video" },
                    { "vpn blocked", "You seem to be using an unblocker or proxy. Please turn off any of these services" },
                    { "drm error", "HDCP error: your display does not support protected content" },
                    { "plan upgrade", "Upgrade your plan to watch" },
                    { "ad break", "Your video will resume after this ad" },
                    { "removed video", "This video has been removed by the uploader" },
                    { "price hike", "Your membership price is going up" },
                    { "discord undelivered", "Your message could not be delivered." },
                    { "voice no route", "RTC Connecting" },
                    { "slowmode", "You are sending messages too quickly" },
                    { "blocked you", "You have been blocked" },
                    { "post removed", "Your comment has been removed" },
                    { "guidelines strike", "Your post goes against our Community Standards" },
                    { "feed broken", "Couldn't refresh feed" },
                    { "waiting message", "Waiting for this message. This may take a while." },
                    { "spotify cant play", "Spotify can't play this right now." },
                    { "music upsell", "You've run out of skips" },
                    { "connect to net", "Check your connection and refresh" },
                    { "site unreachable", "This site can't be reached" },
                    { "tab crashed", "Aw, Snap!" },
                    { "cert warning", "Your connection is not private" },
                    { "site blocked", "ERR_BLOCKED_BY_CLIENT" },
                    { "checking browser", "Our systems have detected unusual traffic from your computer network" },
                    { "article limit", "You've reached your free article limit" },
                    { "cart problem", "Promo code is invalid" },
                    { "delivery problem", "Your package is delayed" },
                    { "username taken", "That username is already taken" },
                    { "reset code", "This link has expired" },
                    { "python indent", "IndentationError unindent does not match any outer indentation level" },
                    { "pip managed", "error: externally-managed-environment" },
                    { "pip no version", "ERROR: No matching distribution found for torch" },
                    { "java jvm", "Error: Could not find or load main class Main" },
                    { "gradle failed", "Execution failed for task ':app:compileDebugKotlin'." },
                    { "rust borrow", "borrow of moved value: `name`" },
                    { "go unused", "declared and not used: x" },
                    { "cpp linker", "collect2: error: ld returned 1 exit status" },
                    { "ts no property", "Property 'foo' does not exist on type 'Bar'." },
                    { "react hooks", "Too many re-renders. React limits the number of renders" },
                    { "js unexpected token", "Unexpected token '<', is not valid JSON" },
                    { "dotnet unassigned", "The name 'x' does not exist in the current context" },
                    { "php fatal", "Parse error: missing semicolon in index.php on line 12" },
                    { "sql missing", "relation \"users\" does not exist" },
                    { "cors", "has been blocked by CORS policy" },
                    { "docker daemon", "Cannot connect to the Docker daemon at unix:///var/run/docker.sock" },
                    { "k8s crashloop", "api-7d9f 0/1 CrashLoopBackOff" },
                    { "ssh denied", "Host key verification failed." },
                    { "git overwrite", "Your local changes to the following files would be overwritten by merge" },
                    { "git identity", "*** Please tell me who you are." },
                    { "git diverged", "hint: Updates were rejected because the remote contains work that you do not have" },
                    { "merge blocked", "This branch has conflicts that must be resolved" },
                    { "execution policy", "File cannot be loaded because running scripts is disabled on this system." },
                    { "context limit", "This model's maximum context length is 128000 tokens" },
                    { "intellisense dead", "Extension host terminated unexpectedly" },
                    { "assignment locked", "This assignment was locked Dec 15 at 11:59pm." },
                    { "no attempts", "No attempts remaining" },
                    { "autograder", "Time Limit Exceeded" },
                    { "plagiarism", "Similarity index: 64%" },
                    { "failing grade", "Grade: F" },
                    { "excel resources", "Excel cannot complete this task with available resources." },
                    { "excel circular", "There are one or more circular references where a formula refers to its own cell" },
                    { "excel formula", "=SUM(A1) #REF!" },
                    { "corrupt document", "Word found unreadable content in report.docx" },
                    { "locked for editing", "report.xlsx is locked for editing by another user" },
                    { "save conflict", "UPLOAD BLOCKED Sign in to keep your changes" },
                    { "read only", "This workbook was opened as read-only" },
                    { "call dropped", "Your internet connection is unstable" },
                    { "no mic", "No microphone detected" },
                    { "mailbox full", "Your mailbox is almost full" },
                    { "outlook password", "Need Password" },
                    { "it lockout", "This app has been blocked by your system administrator" },
                    { "scratch disk", "Could not initialize Photoshop because the scratch disks are full" },
                    { "media offline", "Media Offline" },
                    { "gpu memory full", "Your GPU memory is full." },
                    { "program error", "Could not complete your request because of a program error." },
                    { "render failed", "Error compiling movie" },
                    { "missing assets", "Some fonts are missing" },
                    { "audio dropout", "CPU overload" },
                    { "license expired", "Your license has expired" },
                    { "autosave recover", "Photoshop did not shut down properly. Recover unsaved files?" }
                };
                for (int i = 0; i < samples.GetLength(0); i++)
                {
                    Rule rule = Array.Find(TextJudge.Rules, delegate(Rule r) { return r.Label == samples[i, 0]; });
                    if (rule == null || !rule.Pattern.IsMatch(samples[i, 1])) check("rule " + samples[i, 0], false);
                }
                report.AppendLine("checked " + samples.GetLength(0) + " rule samples of " + TextJudge.Rules.Length + " total");

                string calm = "Welcome back. 0 errors, 0 warnings. All 42 tests passed. Build succeeded. " +
                    "Settings saved. Download complete. The server started on port 3000. Exit code 0. " +
                    "Your message was sent. Payment received. Victory! You win. Now playing. Add to cart. Order confirmed.";
                foreach (Rule rule in TextJudge.Rules)
                    if (rule.Pattern.IsMatch(calm)) check("calm text matched " + rule.Label, false);

                meter.Reset();
                meter.Add(98, "test");
                meter.Add(11, "test");
                check("last 1% climbs in decimals", Math.Abs(meter.Score - 99.2) < 0.0001 && Meter.Format(meter.Score) == "99.20%");
                check("never shows 100 early", Meter.Format(99.999) == "99.99%" && Meter.Format(98.7) == "98%");
                meter.Cool(2);
                check("decimals cool slowly", Math.Abs(meter.Score - 99.1) < 0.0001);
                meter.Add(45, "test");
                check("enough trouble still reaches 100", meter.Score == 100 && meter.TakeMaxed());

                DateTime t = DateTime.UtcNow;

                meter.Reset();
                MicJudge ears = new MicJudge();
                for (int i = 0; i < 50; i++) ears.Feed(0.02f, 0.08f, t.AddMilliseconds(i * 100), meter);
                check("quiet room adds nothing", meter.Score == 0);
                for (int i = 0; i < 3; i++) ears.Feed(0.4f, 0.8f, t.AddSeconds(6 + i * 0.1), meter);
                check("shouting adds points", meter.Score == 10);
                ears.Feed(0.08f, 0.98f, t.AddSeconds(20), meter);
                check("a bang adds points", meter.Score == 18);
                SpeakerJudge blast = new SpeakerJudge();
                meter.Reset();
                for (int i = 0; i < 100; i++) blast.Feed(0.2f, t.AddSeconds(i * 0.03), meter);
                check("steady sound adds nothing", meter.Score == 0);
                blast.Feed(0.95f, t.AddSeconds(30), meter);
                check("sudden blast adds points", meter.Score == 6);
                check("speaker level can be read", Speakers.Peak() >= 0);
                MicListener probe = new MicListener(new Meter());
                probe.Start();
                Thread.Sleep(1200);
                probe.Stop();
                check("microphone opens and delivers audio (" + probe.BlocksHeard + " blocks)", !probe.Failed && probe.BlocksHeard > 5);
                IntPtr a = (IntPtr)1, other = (IntPtr)2, none = IntPtr.Zero;
                AutoClose auto = new AutoClose();
                auto.Step(t, true, 100, a, true, false);
                check("auto close is off by default", !auto.Counting);
                auto.Enabled = true;
                auto.Step(t, true, 100, a, true, false);
                check("100% starts a countdown", auto.Counting && auto.Step(t.AddSeconds(4.9), false, 95, a, false, false) == none);
                check("window closes after 5 s", auto.Step(t.AddSeconds(5), false, 93, a, false, false) == a);
                auto.Step(t.AddSeconds(6), true, 100, a, true, false);
                check("no repeat until score drops", !auto.Counting);
                auto.Step(t.AddSeconds(30), false, 50, a, false, false);
                auto.Step(t.AddSeconds(31), true, 100, a, true, false);
                auto.Step(t.AddSeconds(32), false, 99, a, false, true);
                check("Esc cancels", !auto.Counting && auto.Step(t.AddSeconds(40), false, 90, a, false, false) == none);
                auto.Step(t.AddSeconds(50), false, 50, a, false, false);
                auto.Step(t.AddSeconds(51), true, 100, a, true, false);
                auto.Step(t.AddSeconds(52), false, 99, other, false, false);
                check("switching window cancels", !auto.Counting);

                using (Form victim = new Form())
                {
                    bool closed = false;
                    victim.FormClosed += delegate { closed = true; };
                    victim.ShowInTaskbar = false;
                    victim.Show();
                    check("meter never targets itself", !AutoClose.Closable(victim.Handle));
                    AutoClose.Close(victim.Handle);
                    for (int i = 0; i < 50 && !closed; i++) { Application.DoEvents(); Thread.Sleep(10); }
                    check("close request closes a window", closed);
                }

                meter.Reset();
                meter.Add(72, "saw \"build failed\"");
                using (Widget w = new Widget(meter))
                {
                    w.HideFromCapture = false;
                    w.Show();
                    Application.DoEvents();
                    using (Bitmap shot = w.Render())
                    {
                        shot.Save(Path.Combine(folder, "widget.png"), ImageFormat.Png);
                    }

                    meter.Reset();
                    meter.Add(98, "test");
                    meter.Add(22, "saw \"segfault\"");
                    double[] levels = { 8, 50, 75, 99.42 };
                    Theme[] shapes = Array.FindAll(Theme.All, delegate(Theme x) { return x.Shape != Shape.Box; });
                    w.Theme = shapes[0];
                    using (Bitmap sheet = new Bitmap(w.Width * levels.Length, w.Height * shapes.Length * 2))
                    using (Graphics sg = Graphics.FromImage(sheet))
                    {
                        sg.Clear(Color.FromArgb(232, 234, 238));
                        sg.FillRectangle(Brushes.DimGray, 0, 0, w.Width * levels.Length, w.Height * shapes.Length);
                        for (int i = 0; i < shapes.Length * 2; i++)
                            for (int j = 0; j < levels.Length; j++)
                            {
                                meter.Reset();
                                meter.Add(Math.Min(levels[j], 99), "saw \"segfault\"");
                                if (levels[j] > 99) meter.Add((levels[j] - 99) * 50, "saw \"segfault\"");
                                w.Theme = shapes[i % shapes.Length];
                                using (Bitmap one = w.Render()) sg.DrawImage(one, j * w.Width, i * w.Height, one.Width, one.Height);
                            }
                        sheet.Save(Path.Combine(folder, "themes.png"), ImageFormat.Png);
                    }
                }
                using (Widget hidden = new Widget(meter))
                {
                    hidden.Theme = Theme.All[Theme.All.Length - 1];
                    hidden.Show();
                    Application.DoEvents();
                    check("meter stays out of its own screen scan", hidden.CaptureHidden);
                }
            }
            catch (Exception e) { check("no crash: " + e, false); }
            File.WriteAllText(Path.Combine(folder, "report.txt"), report.ToString());
            return failures;
        }
    }
}
