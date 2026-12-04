using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Windows.Data.Json;

namespace Shelf
{
    /// <summary>
    /// PC games (Shelf Ultimate Edition): every game folder in Tiramisu's library (D:\DevelopmentFiles\TiramisuGames, or
    /// the folder set in Tiramisu's settings) becomes a 460x215 banner, the size of a Steam store header. Steam games
    /// (steam_appid.txt) get their header straight from Steam; GOG games (goggame-*.info) get the same game's Steam
    /// header found by name, else GOG's own art. A compatibility badge comes from Tiramisu's proven-titles list and a
    /// look at the game's files (64-bit, 32-bit, anti-cheat, console-only builds). A plays it in the Tiramisu engine
    /// packed with this app.
    /// </summary>
    public static class PcGames
    {
        public const string DefaultRoot = @"D:\DevelopmentFiles\TiramisuGames";

        /// <summary>The games app's protocol (Chris Game Library declares it; Shelf only calls it).</summary>
        public const string Protocol = "shelfue-play";

        /// <summary>Where Tiramisu keeps games: its settings' games_storage_root, the default folder, and its own LocalState\games.</summary>
        public static List<string> Roots()
        {
            var roots = new List<string>();
            try
            {
                var ini = Windows.Storage.ApplicationData.Current.LocalFolder.Path + "\\settings.ini";
                if (Fs.Exists(ini))
                    foreach (var line in Fs.ReadAllText(ini).Split('\n'))
                    {
                        var l = line.Trim();
                        if (l.StartsWith("games_storage_root=", StringComparison.OrdinalIgnoreCase))
                        {
                            var v = l.Substring("games_storage_root=".Length).Trim();
                            if (v.Length > 0) roots.Add(v.TrimEnd('\\'));
                        }
                    }
            }
            catch { }
            roots.Add(DefaultRoot);
            try { roots.Add(Windows.Storage.ApplicationData.Current.LocalFolder.Path + "\\games"); } catch { }
            return roots.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        }

        static readonly string[] Junk = { "unitycrashhandler", "crashreport", "setup", "install", "ueprereq", "ue4prereq", "ue5prereq",
                                          "vcredist", "vc_redist", "dxsetup", "dotnet", "unins0", "uninstall", "easyanticheat", "battleye" };
        static readonly string[] Images = { ".iso", ".img", ".bin", ".cue" };

        /// <summary>Every game in Tiramisu's library, as library items.</summary>
        public static List<Item> Scan()
        {
            var items = new List<Item>();
            foreach (var root in Roots())
            {
                List<Fs.Entry> entries;
                try { entries = Fs.List(root); } catch { continue; }
                foreach (var e in entries)
                {
                    if (e.Name.StartsWith(".") || e.Name.StartsWith("_")) continue;
                    if (!e.IsDirectory && !Images.Contains(Path.GetExtension(e.Name).ToLowerInvariant())) continue;
                    var it = new Item
                    {
                        Kind = Kind.PcGame, Path = e.Path, Size = e.Size, Badge = "PC",
                        Title = Clean(e.IsDirectory ? e.Name : Path.GetFileNameWithoutExtension(e.Name)),
                        Added = e.Created > e.Modified ? e.Created : e.Modified,
                        GameFolder = e.Name,
                    };
                    try { Inspect(it, e.IsDirectory); } catch { }
                    items.Add(it);
                }
            }
            return items;
        }

        /// <summary>"Hollow_Knight-v1.5" → "Hollow Knight v1.5".</summary>
        static string Clean(string name) => System.Text.RegularExpressions.Regex.Replace(name.Replace('_', ' ').Replace('.', ' '), @"\s+", " ").Trim();

        /// <summary>Which store the game is from, its Steam / GOG id and name, and how well Tiramisu runs it.</summary>
        static void Inspect(Item it, bool isDir)
        {
            if (!isDir)
            {
                it.Store = "PC";
                it.Compat = Compat.Experimental; it.CompatNote = "Disc image: Tiramisu mounts it as D:";
                return;
            }
            var dir = it.Path;
            var top = Fs.List(dir);
            // Steam: steam_appid.txt (in the folder or Tiramisu's .tiramisu metadata from a Steam download).
            foreach (var p in new[] { dir + "\\steam_appid.txt", dir + "\\.tiramisu\\steam-appid.txt" })
                if (Fs.Exists(p))
                {
                    var t = Fs.ReadAllText(p).Trim();
                    if (uint.TryParse(new string(t.TakeWhile(char.IsDigit).ToArray()), out var id) && id > 0 && id != 480) { it.SteamId = id.ToString(); it.Store = "STEAM"; break; }
                }
            if (it.Store.Length == 0 && Fs.Exists(dir + "\\.tiramisu\\steam-launch-exe.txt")) it.Store = "STEAM";
            // GOG: goggame-<id>.info (JSON with the game's id and name).
            var gog = top.FirstOrDefault(f => !f.IsDirectory && f.Name.StartsWith("goggame-", StringComparison.OrdinalIgnoreCase) && f.Name.EndsWith(".info", StringComparison.OrdinalIgnoreCase));
            if (gog != null)
            {
                it.Store = it.Store.Length == 0 ? "GOG" : it.Store;
                try
                {
                    var o = JsonObject.Parse(Fs.ReadAllText(gog.Path));
                    it.GogId = o.GetNamedString("gameId", "");
                    var n = o.GetNamedString("name", "");
                    if (n.Length > 0) it.Title = n;
                }
                catch { it.GogId = gog.Name.Substring(8, gog.Name.Length - 13); }
            }
            if (it.Store.Length == 0) it.Store = "PC";
            CheckCompat(it, dir, top);
        }

        // ---------------- compatibility ----------------

        public enum Compat { Playable, Renders, Boots, Untested, Experimental, Unsupported }

        /// <summary>Tiramisu's proven titles (docs/title-matrix.md and COMPATIBILITY.md in the Tiramisu repo).</summary>
        static readonly (string Name, Compat Level, string Note)[] Known =
        {
            ("raccoin", Compat.Playable, "Playable on Xbox: menu and full runs"),
            ("celeste", Compat.Playable, "Playable on Xbox: title, menu, Chapter 1 (no sound yet)"),
            ("cuphead", Compat.Playable, "Playable on Xbox: opening gameplay and Forest Follies"),
            ("god of war", Compat.Renders, "Boots and renders the opening forest; gameplay not reached yet"),
            ("ultra pool", Compat.Boots, "Boots cleanly (tested offline), not yet on Xbox"),
            ("sekiro", Compat.Boots, "Starts, but no game picture yet"),
            ("go next", Compat.Boots, "Starts, stops during loading (being worked on)"),
        };

        static void CheckCompat(Item it, string dir, List<Fs.Entry> top)
        {
            var name = (it.Title + " " + it.GameFolder).ToLowerInvariant();
            foreach (var k in Known)
                if (name.Contains(k.Name)) { it.Compat = k.Level; it.CompatNote = k.Note; return; }
            // Console (GDK) packages and kernel anti-cheat never run.
            if (top.Any(f => f.Name.Equals("MicrosoftGame.Config", StringComparison.OrdinalIgnoreCase) || f.Name.Equals("gameos.xvd", StringComparison.OrdinalIgnoreCase)))
            { it.Compat = Compat.Unsupported; it.CompatNote = "Xbox GDK console build: not a PC game"; return; }
            if (top.Any(f => f.IsDirectory && (f.Name.Equals("EasyAntiCheat", StringComparison.OrdinalIgnoreCase) || f.Name.Equals("BattlEye", StringComparison.OrdinalIgnoreCase))))
            { it.Compat = Compat.Unsupported; it.CompatNote = "Kernel anti-cheat (EasyAntiCheat / BattlEye)"; return; }
            // The main exe: tiramisu_exe.txt, Steam's launch exe, else the biggest exe near the top.
            var exe = MainExe(dir);
            it.Exe = exe ?? "";
            if (exe == null) { it.Compat = Compat.Unsupported; it.CompatNote = "No Windows .exe found"; return; }
            var machine = PeMachine(dir + "\\" + exe);
            if (machine == 0x8664) { it.Compat = Compat.Untested; it.CompatNote = "64-bit Windows game: the supported kind, not tested yet"; }
            else if (machine == 0x14c) { it.Compat = Compat.Experimental; it.CompatNote = "32-bit Windows game: experimental"; }
            else if (machine == 0xAA64) { it.Compat = Compat.Unsupported; it.CompatNote = "ARM64 game: not supported"; }
            else { it.Compat = Compat.Untested; it.CompatNote = "Not tested yet"; }
            // Engines Tiramisu knows well.
            if (Fs.Exists(dir + "\\UnityPlayer.dll") || top.Any(f => f.IsDirectory && f.Name.EndsWith("_Data", StringComparison.OrdinalIgnoreCase))) it.CompatNote += " · Unity";
            else if (Fs.Exists(dir + "\\FNA.dll") || Fs.Exists(dir + "\\MonoGame.Framework.dll")) it.CompatNote += " · FNA / XNA";
        }

        static string MainExe(string dir)
        {
            foreach (var cfg in new[] { dir + "\\tiramisu_exe.txt", dir + "\\.tiramisu\\steam-launch-exe.txt" })
                if (Fs.Exists(cfg))
                {
                    var rel = Fs.ReadAllText(cfg).Split('\n')[0].Trim().Replace('/', '\\');
                    if (rel.Length > 0 && Fs.Exists(dir + "\\" + rel)) return rel;
                }
            Fs.Entry best = null; string bestRel = null; int bestDepth = 9;
            void Look(string d, string rel, int depth)
            {
                if (depth > 2) return;
                foreach (var f in Fs.List(d))
                {
                    if (f.IsDirectory) { if (!f.Name.StartsWith(".")) Look(f.Path, rel + f.Name + "\\", depth + 1); continue; }
                    if (!f.Name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) continue;
                    var low = f.Name.ToLowerInvariant();
                    if (Junk.Any(low.Contains)) continue;
                    if (best == null || depth < bestDepth || (depth == bestDepth && f.Size > best.Size)) { best = f; bestRel = rel + f.Name; bestDepth = depth; }
                }
            }
            Look(dir, "", 0);
            return bestRel;
        }

        /// <summary>The PE header's machine: 0x8664 x64, 0x14c x86, 0xAA64 ARM64; 0 when unreadable.</summary>
        static int PeMachine(string path)
        {
            try
            {
                using (var s = Fs.OpenRead(path))
                {
                    var h = new byte[1024];
                    var n = s.Read(h, 0, h.Length);
                    if (n < 64 || h[0] != 'M' || h[1] != 'Z') return 0;
                    var pe = BitConverter.ToInt32(h, 0x3C);
                    if (pe <= 0) return 0;
                    if (pe + 6 > n)
                    {
                        s.Seek(pe, SeekOrigin.Begin);
                        var b = new byte[6];
                        if (s.Read(b, 0, 6) < 6 || b[0] != 'P' || b[1] != 'E') return 0;
                        return BitConverter.ToUInt16(b, 4);
                    }
                    if (h[pe] != 'P' || h[pe + 1] != 'E') return 0;
                    return BitConverter.ToUInt16(h, pe + 4);
                }
            }
            catch { return 0; }
        }

        public static string CompatLabel(Compat c)
        {
            switch (c)
            {
                case Compat.Playable: return "PLAYABLE";
                case Compat.Renders: return "RENDERS";
                case Compat.Boots: return "BOOTS";
                case Compat.Experimental: return "EXPERIMENTAL";
                case Compat.Unsupported: return "NOT SUPPORTED";
                default: return "UNTESTED";
            }
        }

        public static uint CompatColor(Compat c)
        {
            switch (c)
            {
                case Compat.Playable: return 0xFF2E9E4F;
                case Compat.Renders: return 0xFF2F7FD0;
                case Compat.Boots: return 0xFF8A6BD1;
                case Compat.Experimental: return 0xFFC98A1A;
                case Compat.Unsupported: return 0xFFB33A3A;
                default: return 0xFF5A5A60;
            }
        }

        // ---------------- banners ----------------

        static readonly System.Threading.SemaphoreSlim Gate = new System.Threading.SemaphoreSlim(1, 1);

        static string IdsFile => Storage.DataFolder("pcgames") + "\\steam-ids.json";
        static JsonObject ids;

        /// <summary>A Steam app id for a game known only by name (GOG and other PC games): Steam's store search, remembered.</summary>
        static async Task<string> SteamIdByNameAsync(string title)
        {
            await Gate.WaitAsync();
            try
            {
                if (ids == null) { try { ids = Fs.Exists(IdsFile) ? JsonObject.Parse(Fs.ReadAllText(IdsFile)) : new JsonObject(); } catch { ids = new JsonObject(); } }
                var key = title.ToLowerInvariant();
                if (ids.ContainsKey(key)) return ids.GetNamedString(key, "");
                string found = "";
                try
                {
                    var q = System.Text.RegularExpressions.Regex.Replace(title, @"\b(v?\d+(\.\d+)+|GOG|Steam|Repack)\b", "", System.Text.RegularExpressions.RegexOptions.IgnoreCase).Trim();
                    var json = await LiveTv.Client.GetStringAsync("https://store.steampowered.com/api/storesearch/?cc=US&l=english&term=" + Uri.EscapeDataString(q));
                    var arr = JsonObject.Parse(json).GetNamedArray("items", new JsonArray());
                    string Norm(string s) => new string(s.ToLowerInvariant().Where(char.IsLetterOrDigit).ToArray());
                    var want = Norm(q);
                    JsonObject pick = null;
                    foreach (var v in arr.Where(v => v.ValueType == JsonValueType.Object).Select(v => v.GetObject()))
                    {
                        if (Norm(v.GetNamedString("name", "")) == want) { pick = v; break; }
                        if (pick == null) pick = v;
                    }
                    if (pick != null) found = ((long)pick.GetNamedNumber("id", 0)).ToString();
                    if (found == "0") found = "";
                }
                catch { return ""; } // offline: ask again next time
                ids[key] = JsonValue.CreateStringValue(found);
                try { Fs.WriteAllText(IdsFile, ids.Stringify()); } catch { }
                return found;
            }
            finally { Gate.Release(); }
        }

        /// <summary>GOG's own art for a game: its store background (cropped to the banner).</summary>
        static async Task<string> GogArtAsync(string gogId)
        {
            try
            {
                var o = JsonObject.Parse(await LiveTv.Client.GetStringAsync("https://api.gog.com/products/" + gogId));
                var img = o.GetNamedObject("images", null);
                var u = img?.GetNamedString("logo2x", "") ?? "";
                if (u.Length == 0) u = img?.GetNamedString("background", "") ?? "";
                if (u.StartsWith("//")) u = "https:" + u;
                return u;
            }
            catch { return ""; }
        }

        /// <summary>The game's 460x215 banner: your own (banner.jpg / header.jpg in its folder), Steam's header, or GOG's art.</summary>
        public static async Task LoadBannerAsync(Item it)
        {
            if (it.Cover != null) return;
            try
            {
                foreach (var own in new[] { "banner.jpg", "banner.png", "header.jpg", "header.png", ".tiramisu\\header.jpg" })
                {
                    var p = it.Path + "\\" + own;
                    if (Fs.Exists(p)) { var b = await Task.Run(() => Fs.ReadAllBytes(p)); it.Cover = await Covers.FromBytesAsync(b, 215); if (it.Cover != null) return; }
                }
                var id = it.SteamId;
                if (string.IsNullOrEmpty(id)) id = await SteamIdByNameAsync(it.Title);
                if (!string.IsNullOrEmpty(id))
                {
                    foreach (var u in new[]
                    {
                        "https://shared.fastly.steamstatic.com/store_item_assets/steam/apps/" + id + "/header.jpg",
                        "https://cdn.akamai.steamstatic.com/steam/apps/" + id + "/header.jpg",
                    })
                    {
                        var b = await LiveTv.ImageBytesAsync(u);
                        if (b != null) { it.Cover = await Covers.FromBytesAsync(b, 215); if (it.Cover != null) return; }
                    }
                }
                if (!string.IsNullOrEmpty(it.GogId))
                {
                    var u = await GogArtAsync(it.GogId);
                    if (u.Length > 0) it.Cover = await Covers.FromBytesAsync(await LiveTv.ImageBytesAsync(u), 215);
                }
            }
            catch { }
        }

        // ---------------- playing ----------------

        /// <summary>Starts the game in the Tiramisu engine (the engine app in this package). False if the engine isn't there.</summary>
        public static async Task<bool> PlayAsync(Item it)
        {
            var uri = Protocol + ":launch?game=" + Uri.EscapeDataString(it.GameFolder ?? "") +
                      (string.IsNullOrEmpty(it.Exe) ? "" : "&exe=" + Uri.EscapeDataString(it.Exe)) +
                      "&dir=" + Uri.EscapeDataString(it.Path ?? "");
            try
            {
                // The games app (Chris Game Library, its own app with its own tile) answers shelfue-play:.
                var u = new Uri(uri);
                if (await Windows.System.Launcher.QueryUriSupportAsync(u, Windows.System.LaunchQuerySupportType.Uri) != Windows.System.LaunchQuerySupportStatus.Available) return false;
                return await Windows.System.Launcher.LaunchUriAsync(u);
            }
            catch { return false; }
        }
    }
}
