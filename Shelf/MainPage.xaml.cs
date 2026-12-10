using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Windows.Media.Core;
using Windows.Media.Playback;
using Windows.System;
using Windows.UI;
using Windows.UI.Popups;
using Windows.UI.Text;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Media;
using Windows.UI.Xaml.Media.Animation;
using Windows.UI.Xaml.Navigation;

namespace Shelf
{
    /// <summary>
    /// Shelf Ultimate Edition's home: one cross menu for everything, PSP / PS3 style. The columns run across (Add media,
    /// Recently Added, All, Live TV, Sports, then each kind you have: Movies, TV Shows… PC Games, Games, Music…) and the
    /// selected column's items are stacked up and down through it: earlier ones above the row of columns, the selected
    /// one just under it (a little bigger), the rest below. Every picture keeps its own shape. Left / right (or LB / RB)
    /// change column, up / down move through it, A opens, B steps back out of a season. Soft sounds of Shelf's own
    /// mark each move.
    /// </summary>
    public sealed partial class MainPage : Page
    {
        List<Item> all = new List<Item>();
        Item openGroup;

        /// <summary>A thing in a column: a library item, or an action (Import from USB, Live TV…).</summary>
        sealed class Entry
        {
            public Item Item; public string Title, Detail, Glyph; public Func<Task> Run;
        }
        /// <summary>A column: its icon, its name and what's in it.</summary>
        sealed class Column
        {
            public string Name, Glyph; public Func<List<Entry>> Fill; public List<Entry> Entries = new List<Entry>(); public int Index;
        }
        readonly List<Column> columns = new List<Column>();
        int col = 2; // opens on All

        // Layout at 1080p
        const double SelX = 470;      // left edge of the selected column's icon and items
        const double CatY = 250;      // top of the column icons
        const double CellW = 170;     // column spacing
        const double SmallW = 176, SmallH = 99, BigW = 264, BigH = 149; // item pictures (each fits its box at its own shape)
        const double Gap = 20;        // between stacked items

        readonly DispatcherTimer clock = new DispatcherTimer { Interval = TimeSpan.FromSeconds(15) };

        public MainPage()
        {
            InitializeComponent();
            NavigationCacheMode = NavigationCacheMode.Required;
            Sounds.Load();
            clock.Tick += (s, e) => Tick();
            clock.Start();
            Tick();
            // The waves drift slowly back and forth.
            var drift = new DoubleAnimation { From = 0, To = -480, Duration = TimeSpan.FromSeconds(40), AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever };
            Storyboard.SetTarget(drift, WaveShift); Storyboard.SetTargetProperty(drift, "X");
            var sb = new Storyboard(); sb.Children.Add(drift); sb.Begin();

            Window.Current.CoreWindow.KeyDown += (s, e) =>
            {
                if (!Active) return;
                switch (e.VirtualKey)
                {
                    case VirtualKey.GamepadDPadLeft: case VirtualKey.GamepadLeftThumbstickLeft: case VirtualKey.Left: case VirtualKey.GamepadLeftShoulder:
                        e.Handled = true; MoveColumn(-1); break;
                    case VirtualKey.GamepadDPadRight: case VirtualKey.GamepadLeftThumbstickRight: case VirtualKey.Right: case VirtualKey.GamepadRightShoulder:
                        e.Handled = true; MoveColumn(+1); break;
                    case VirtualKey.GamepadDPadUp: case VirtualKey.GamepadLeftThumbstickUp: case VirtualKey.Up:
                        e.Handled = true; MoveItem(-1); break;
                    case VirtualKey.GamepadDPadDown: case VirtualKey.GamepadLeftThumbstickDown: case VirtualKey.Down:
                        e.Handled = true; MoveItem(+1); break;
                    case VirtualKey.GamepadLeftTrigger: e.Handled = true; MoveItem(-8); break;
                    case VirtualKey.GamepadA: case VirtualKey.Enter: case VirtualKey.Space: aDown = true; break;
                    case VirtualKey.GamepadRightTrigger: e.Handled = true; MoveItem(+8); break;
                }
            };
            // A opens on release, so the press doesn't carry into the page it opens.
            // Only when the press also started here (not the A that just closed a dialog or a page).
            Window.Current.CoreWindow.KeyUp += (s, e) =>
            {
                if (e.VirtualKey != VirtualKey.GamepadA && e.VirtualKey != VirtualKey.Enter && e.VirtualKey != VirtualKey.Space) return;
                var mine = aDown; aDown = false;
                if (!Active || !mine) return;
                e.Handled = true; var _ = Activate();
            };
            BuildColumns();
        }

        /// <summary>Only while the menu is on screen, with no dialog open.</summary>
        bool Active => Frame?.Content == this && VisualTreeHelper.GetOpenPopups(Window.Current).Count == 0 && !busy;
        bool busy, aDown;

        void Tick()
        {
            var now = DateTime.Now;
            ClockText.Text = now.ToString("h:mm tt");
            DateText.Text = now.ToString("M/d");
        }

        static Entry Action(string glyph, string title, string detail, Func<Task> run) => new Entry { Glyph = glyph, Title = title, Detail = detail, Run = run };

        void BuildColumns()
        {
            columns.Clear();
            columns.Add(new Column { Name = "Add media", Glyph = "\uE710", Fill = () => new List<Entry>
            {
                Action("\uE88E", "Import from USB", "Copy videos from a USB drive into the library", ImportUsbAsync),
                Action("\uE958", "Check for a disc", "See what's in the disc drive", async () => await new MessageDialog(await UsbImport.DiscCheckAsync(), "Disc check").ShowAsync()),
                Action("\uE701", "Add over Wi-Fi", UploadServer.Address == null ? "Connect the Xbox to your home network first" : "On your phone or computer, open " + UploadServer.Address, ShowWifiAsync),
                Action("\uE7F8", "Add PC games", @"Put each game's folder in D:\DevelopmentFiles\TiramisuGames", async () => await new MessageDialog(
                    "Put each game's folder in D:\\DevelopmentFiles\\TiramisuGames (Device Portal's File Explorer). They show under PC Games and play in Chris Game Library.", "PC games").ShowAsync()),
            }});
            foreach (var c in Library.Categories)
            {
                var kinds = c.Kinds;
                var name = c.Name;
                columns.Add(new Column { Name = name, Glyph = c.Glyph, Fill = () =>
                {
                    var items = Seasons.Group(all.Where(x => kinds == null || kinds.Contains(x.Kind)).ToList());
                    if (name == "Recently Added") items = items.Take(60).ToList();
                    else if (name == "All") items = items.OrderBy(x => x.Title, StringComparer.CurrentCultureIgnoreCase).ToList();
                    return items.Select(x => new Entry { Item = x }).ToList();
                }});
                // Live TV and Sports come right after All, as on the old menu's buttons.
                if (name == "All")
                {
                    columns.Add(new Column { Name = "Live TV", Glyph = "\uE7F4", Fill = () => new List<Entry>
                    {
                        Action("\uE7F4", "Live TV", "Watch and record channels", () => { Frame.Navigate(typeof(LiveTvPage)); return Task.CompletedTask; }),
                    }});
                    columns.Add(new Column { Name = "Sports", Glyph = "\uE805", Fill = () => new List<Entry>
                    {
                        Action("\uE805", "Sports", "Scores, schedules and games on now", () => { Frame.Navigate(typeof(SportsPage)); return Task.CompletedTask; }),
                    }});
                }
            }
        }

        /// <summary>The columns that show: the actions always, a kind only when you have some.</summary>
        IEnumerable<int> Visible()
        {
            for (int i = 0; i < columns.Count; i++)
                if (columns[i].Fill != null && (IsFixed(columns[i]) || columns[i].Entries.Count > 0)) yield return i;
        }
        static bool IsFixed(Column c) => c.Name == "Add media" || c.Name == "Recently Added" || c.Name == "All" || c.Name == "Live TV" || c.Name == "Sports";

        void Refill()
        {
            foreach (var c in columns)
            {
                var keep = c.Index < c.Entries.Count ? c.Entries[c.Index] : null;
                c.Entries = c.Fill();
                var again = keep?.Item == null ? -1 : c.Entries.FindIndex(e => e.Item == keep.Item || (e.Item?.Path != null && e.Item.Path == keep.Item.Path && e.Item.Title == keep.Item.Title));
                c.Index = again >= 0 ? again : Math.Min(c.Index, Math.Max(0, c.Entries.Count - 1));
            }
            if (!Visible().Contains(col)) col = 2;
            Subtitle.Text = "Shelf Ultimate Edition  ·  " + all.Count + (all.Count == 1 ? " item" : " items");
        }

        protected override async void OnNavigatedTo(NavigationEventArgs e)
        {
            base.OnNavigatedTo(e);
            if (all.Count > 0 && e.NavigationMode == NavigationMode.Back) { Render(0); return; }
            try
            {
                await UploadServer.StartAsync();
                UploadServer.Uploaded -= OnUploaded;
                UploadServer.Uploaded += OnUploaded;
                Library.Changed -= OnUploaded; Library.Changed += OnUploaded;
                all = await Library.ScanAsync();
                Refill();
                Render(0);
            }
            catch (Exception ex) { Crash.Report(ex, "loading the library"); }
        }

        void OnUploaded()
        {
            var _ = Dispatcher.RunAsync(Windows.UI.Core.CoreDispatcherPriority.Low, async () =>
            {
                try { all = await Library.ScanAsync(); if (openGroup == null) { Refill(); Render(0); } }
                catch (Exception ex) { Crash.Report(ex, "refreshing the library"); }
            });
        }

        // ---------- Moving ----------

        void MoveColumn(int by)
        {
            if (openGroup != null) { Sounds.Play("nope"); return; }
            var vis = Visible().ToList();
            var at = vis.IndexOf(col);
            var to = at + by;
            if (to < 0 || to >= vis.Count) { Sounds.Play("nope"); return; }
            col = vis[to];
            Sounds.Play("column");
            Render(0, by);
        }

        void MoveItem(int by)
        {
            var c = Current;
            if (c.Entries.Count == 0) { Sounds.Play("nope"); return; }
            var to = Math.Max(0, Math.Min(c.Entries.Count - 1, c.Index + by));
            if (to == c.Index) { Sounds.Play("nope"); return; }
            var moved = to - c.Index;
            c.Index = to;
            Sounds.Play("move");
            Render(Math.Sign(moved));
        }

        /// <summary>The column on screen: the selected one, or a season's episodes while one is open.</summary>
        Column Current => openGroup != null ? groupColumn : columns[col];
        Column groupColumn;

        async Task Activate()
        {
            var c = Current;
            if (c.Entries.Count == 0)
            {
                if (c.Name == "Recently Added" || c.Name == "All") { Sounds.Play("open"); col = 0; Render(0); }
                else Sounds.Play("nope");
                return;
            }
            var e = c.Entries[c.Index];
            Sounds.Play("open");
            busy = true;
            try
            {
                if (e.Run != null) await e.Run();
                else if (e.Item.IsGroup) OpenGroup(e.Item);
                else await Open(e.Item);
            }
            catch (Exception ex) { Crash.Report(ex, "opening " + e.Title); }
            finally { busy = false; }
        }

        /// <summary>Opens a season / series: its episodes take the column's place (B goes back).</summary>
        void OpenGroup(Item g)
        {
            openGroup = g;
            groupColumn = new Column { Name = g.Title, Glyph = columns[col].Glyph, Entries = g.Children.Select(x => new Entry { Item = x }).ToList() };
            Render(0);
        }

        /// <summary>B inside a season: back to the column. False when no season is open.</summary>
        public bool CloseGroup()
        {
            if (openGroup == null) return false;
            openGroup = null;
            Sounds.Play("back");
            Render(0);
            return true;
        }

        async Task Open(Item it)
        {
            switch (it.Kind)
            {
                case Kind.Movie:
                case Kind.TvShow:
                case Kind.SportsEvent:
                case Kind.Recording:
                case Kind.SportsRecording:
                case Kind.Music:
                case Kind.Podcast:
                case Kind.Audiobook:
                    Frame.Navigate(typeof(PlayerPage), it);
                    break;
                case Kind.Photo:
                    Frame.Navigate(typeof(ImagePage), it);
                    break;
                case Kind.Pdf:
                case Kind.Comic:
                case Kind.Manga:
                    Frame.Navigate(typeof(PagesPage), it);
                    break;
                case Kind.Book:
                case Kind.Text:
                    Frame.Navigate(typeof(ReaderPage), it);
                    break;
                case Kind.Game:
                    Frame.Navigate(typeof(GamePage), it);
                    break;
                case Kind.PcGame:
                    if (it.Compat == PcGames.Compat.Unsupported)
                    {
                        var warn = new ContentDialog { Title = it.Title, Content = "Tiramisu can't run this one: " + it.CompatNote + ".", PrimaryButtonText = "Try anyway", CloseButtonText = "Close" };
                        if (await warn.ShowAsync() != ContentDialogResult.Primary) break;
                    }
                    if (!await PcGames.PlayAsync(it))
                        await new MessageDialog("PC games play in the games app (Chris Game Library), which isn't installed. " +
                                                "Install its newest release, then try again.", it.Title).ShowAsync();
                    break;
                default:
                    await new MessageDialog("Shelf can't open this file.", it.Title).ShowAsync();
                    break;
            }
        }

        // ---------- Drawing ----------

        static SolidColorBrush White(byte a) => new SolidColorBrush(Color.FromArgb(a, 255, 255, 255));

        /// <summary>Draws the columns and the stacked items. dir: which way the items just moved (-1 up, +1 down), or
        /// the column change (for the slide).</summary>
        void Render(int dir, int colDir = 0)
        {
            DrawColumns(colDir);
            DrawItems(dir, colDir != 0);
            AHint.Text = Current.Entries.Count > 0 && Current.Entries[Current.Index].Item?.Kind == Kind.PcGame || Current.Entries.Count > 0 && Current.Entries[Current.Index].Item?.Kind == Kind.Game ? "Play" : "Open";
            BHintPanel.Visibility = openGroup != null ? Visibility.Visible : Visibility.Collapsed;
        }

        void DrawColumns(int colDir)
        {
            CatLayer.Children.Clear();
            var vis = Visible().ToList();
            var at = Math.Max(0, vis.IndexOf(col));
            for (int n = 0; n < vis.Count; n++)
            {
                var c = columns[vis[n]];
                var on = n == at;
                var x = SelX + (n - at) * CellW + (n > at ? 40 : 0);
                var icon = new FontIcon { Glyph = c.Glyph, FontSize = on ? 76 : 56, Foreground = White(255), Opacity = openGroup != null && !on ? 0.15 : on ? 1 : 0.55 };
                var box = new Grid { Width = on ? 110 : 90, Height = 96 };
                icon.VerticalAlignment = VerticalAlignment.Bottom; icon.HorizontalAlignment = HorizontalAlignment.Left;
                box.Children.Add(icon);
                Canvas.SetLeft(box, x); Canvas.SetTop(box, CatY);
                CatLayer.Children.Add(box);
                if (on)
                {
                    var label = new TextBlock { Text = openGroup != null ? openGroup.Title : c.Name, FontSize = 26, Foreground = White(255) };
                    Canvas.SetLeft(label, x); Canvas.SetTop(label, CatY + 104);
                    CatLayer.Children.Add(label);
                }
            }
            if (colDir != 0) Slide(CatShift, "X", colDir * CellW, 160);
        }

        void DrawItems(int dir, bool fade)
        {
            ListLayer.Children.Clear();
            var c = Current;
            if (c.Entries.Count == 0)
            {
                var none = new TextBlock { Text = c.Name == "Recently Added" || c.Name == "All" ? "Nothing here yet. Press A to add media." : "Nothing here yet.", FontSize = 28, Foreground = White(220) };
                Canvas.SetLeft(none, SelX); Canvas.SetTop(none, CatY + 170);
                ListLayer.Children.Add(none);
                return;
            }
            var sel = c.Index;
            var selTop = CatY + 160;
            // The selected item, then the ones after it below, then the ones before it stacked above the columns.
            Place(c.Entries[sel], true, selTop, 1);
            var y = selTop + BigH + Gap + 10;
            for (int i = sel + 1; i < c.Entries.Count && y < 1080; i++, y += SmallH + Gap)
                Place(c.Entries[i], false, y, Math.Max(0.25, 0.8 - (i - sel - 1) * 0.12));
            y = CatY - 30 - SmallH;
            for (int i = sel - 1; i >= 0 && y > -SmallH; i--, y -= SmallH + Gap)
                Place(c.Entries[i], false, y, Math.Max(0.25, 0.7 - (sel - 1 - i) * 0.15));
            if (dir != 0) Slide(ListShift, "Y", dir * (SmallH + Gap), 140);
            if (fade)
            {
                var a = new DoubleAnimation { From = 0, To = 1, Duration = TimeSpan.FromMilliseconds(180) };
                Storyboard.SetTarget(a, ListLayer); Storyboard.SetTargetProperty(a, "Opacity");
                var sb = new Storyboard(); sb.Children.Add(a); sb.Begin();
            }
        }

        static void Slide(TranslateTransform t, string prop, double from, int ms)
        {
            var a = new DoubleAnimation { From = from, To = 0, Duration = TimeSpan.FromMilliseconds(ms), EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } };
            Storyboard.SetTarget(a, t); Storyboard.SetTargetProperty(a, prop);
            var sb = new Storyboard(); sb.Children.Add(a); sb.Begin();
        }

        /// <summary>One stacked item: its picture (at its own shape, fitting the box) and its name, with a line about it
        /// when selected.</summary>
        void Place(Entry e, bool big, double top, double opacity)
        {
            double boxW = big ? BigW : SmallW, boxH = big ? BigH : SmallH;
            var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 28, Opacity = opacity };
            var box = new Grid { Width = boxW, Height = boxH };
            box.Children.Add(Picture(e, boxW, boxH, big));
            row.Children.Add(box);
            var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center, MaxWidth = 1100 };
            text.Children.Add(new TextBlock { Text = e.Item?.Title ?? e.Title, FontSize = big ? 38 : 28, Foreground = White(255), TextTrimming = TextTrimming.CharacterEllipsis, MaxLines = 1 });
            if (big)
            {
                var d = e.Item != null ? DetailOf(e.Item) : e.Detail;
                if (!string.IsNullOrEmpty(d))
                    text.Children.Add(new TextBlock { Text = d, FontSize = 22, Foreground = White(220), Margin = new Thickness(0, 4, 0, 0), TextTrimming = TextTrimming.CharacterEllipsis, MaxLines = 1 });
            }
            row.Children.Add(text);
            Canvas.SetLeft(row, SelX); Canvas.SetTop(row, top);
            ListLayer.Children.Add(row);
        }

        /// <summary>The item's line without its own name at the front.</summary>
        static string DetailOf(Item it)
        {
            var d = it.Detail ?? "";
            var head = it.Title + "  ·  ";
            return d.StartsWith(head) ? d.Substring(head.Length) : d;
        }

        readonly HashSet<Item> loading = new HashSet<Item>();

        FrameworkElement Picture(Entry e, double boxW, double boxH, bool big)
        {
            var glow = big ? new Windows.UI.Xaml.Media.SolidColorBrush(Colors.White) : null;
            if (e.Item == null)
            {
                // An action: its symbol on a soft disc
                var g = new Grid { Width = boxH, Height = boxH, HorizontalAlignment = HorizontalAlignment.Left };
                g.Children.Add(new Border { CornerRadius = new CornerRadius(boxH / 2), Background = White(40), BorderBrush = glow, BorderThickness = new Thickness(big ? 3 : 0) });
                g.Children.Add(new FontIcon { Glyph = e.Glyph, FontSize = boxH * 0.42, Foreground = White(255) });
                return g;
            }
            var it = e.Item;
            // Fit the box at the item's own shape (the same shape the library uses).
            var aspect = it.ArtWidth / Math.Max(1, it.ArtHeight);
            double w = boxW, h = boxW / aspect;
            if (h > boxH) { h = boxH; w = boxH * aspect; }
            var frame = new Grid { Width = w, Height = h, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center, CornerRadius = new CornerRadius(6) };
            if (it.Art != null) frame.Children.Add(new Image { Source = it.Art, Stretch = Stretch.Fill });
            else if (it.IsGame) frame.Children.Add(new Cartridge { Item = it });
            else
            {
                frame.Background = it.TileBrush ?? White(40);
                frame.Children.Add(new TextBlock { Text = it.Title, FontSize = big ? 18 : 14, FontWeight = FontWeights.Bold, Foreground = White(255), TextWrapping = TextWrapping.Wrap,
                                                   TextAlignment = TextAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8), MaxLines = 4, TextTrimming = TextTrimming.CharacterEllipsis });
                if (!loading.Contains(it))
                {
                    loading.Add(it);
                    var _ = LoadThen(it);
                }
            }
            if (big) frame.Children.Add(new Border { BorderBrush = glow, BorderThickness = new Thickness(3), CornerRadius = new CornerRadius(6) });
            return frame;
        }

        async Task LoadThen(Item it)
        {
            try
            {
                await Library.LoadCoverAsync(it);
                if (it.Art != null && Frame?.Content == this) DrawItems(0, false);
            }
            catch { }
        }

        async Task ShowWifiAsync()
        {
            var address = UploadServer.Address;
            await new MessageDialog(address == null ? "Connect the Xbox to your home network first."
                                                    : "On your phone or computer, open " + address + " and choose Movies, TV Shows or Sports. Big files are faster from a USB drive.",
                                    "Add over Wi-Fi").ShowAsync();
        }

        /// <summary>Copies every video on the USB drive(s) into the library, showing progress; Cancel stops it.</summary>
        async System.Threading.Tasks.Task ImportUsbAsync()
        {
            List<Windows.Storage.StorageFile> files;
            try { files = await UsbImport.FindAsync(); } catch { files = new List<Windows.Storage.StorageFile>(); }
            if (files.Count == 0)
            {
                await new MessageDialog("No videos found on a USB drive. Plug in a drive with .mp4, .mkv, .ts (or similar) files and try again.", "Import from USB").ShowAsync();
                return;
            }
            var status = new TextBlock { TextWrapping = TextWrapping.Wrap, FontSize = 20 };
            var bar = new ProgressBar { Maximum = 1, Margin = new Thickness(0, 16, 0, 0), Foreground = (Brush)Application.Current.Resources["ShelfAccent"] };
            var panel = new StackPanel { MinWidth = 560 }; panel.Children.Add(status); panel.Children.Add(bar);
            var cts = new System.Threading.CancellationTokenSource();
            var progress = new ProgressDialog(panel, cts);
            var show = progress.Dialog.ShowAsync();
            int copied = 0, skipped = 0, failed = 0;
            for (int i = 0; i < files.Count && !cts.IsCancellationRequested; i++)
            {
                var f = files[i];
                status.Text = $"Copying {i + 1} of {files.Count} to {UsbImport.FolderFor(f.Name)}:\n{f.Name}";
                bar.Value = 0;
                try
                {
                    var ok = await UsbImport.CopyAsync(f, new Progress<double>(v => bar.Value = v), cts.Token);
                    if (ok) copied++; else skipped++;
                }
                catch (OperationCanceledException) { break; }
                catch { failed++; }
            }
            progress.Dialog.Hide();
            try { await show; } catch { }
            all = await Library.ScanAsync(); Refill(); Render(0);
            var msg = $"{copied} video{(copied == 1 ? "" : "s")} added." + (skipped > 0 ? $" {skipped} already in your library." : "") +
                      (failed > 0 ? $" {failed} couldn't be copied." : "") + (cts.IsCancellationRequested ? " Stopped." : "");
            await new MessageDialog(msg, "Import from USB").ShowAsync();
        }

        sealed class ProgressDialog
        {
            public readonly ContentDialog Dialog;
            public ProgressDialog(UIElement content, System.Threading.CancellationTokenSource cts)
            {
                Dialog = new ContentDialog { Title = "Importing from USB", Content = content, CloseButtonText = "Cancel" };
                Dialog.CloseButtonClick += (s, a) => cts.Cancel();
            }
        }

    }

    /// <summary>Shelf's own menu sounds (Assets\Sounds), short and quiet.</summary>
    static class Sounds
    {
        static readonly Dictionary<string, MediaPlayer[]> players = new Dictionary<string, MediaPlayer[]>();
        static readonly Dictionary<string, int> next = new Dictionary<string, int>();

        public static void Load()
        {
            if (players.Count > 0) return;
            foreach (var name in new[] { "move", "column", "open", "back", "nope" })
            {
                try
                {
                    var src = new Uri("ms-appx:///Assets/Sounds/" + name + ".wav");
                    // Two players each, so quick presses overlap instead of cutting off.
                    players[name] = Enumerable.Range(0, 2).Select(_ => new MediaPlayer
                    {
                        Source = MediaSource.CreateFromUri(src), AudioCategory = MediaPlayerAudioCategory.SoundEffects, Volume = 0.8,
                    }).ToArray();
                    next[name] = 0;
                }
                catch { }
            }
        }

        public static void Play(string name)
        {
            try
            {
                if (!players.TryGetValue(name, out var p)) return;
                var m = p[next[name]];
                next[name] = (next[name] + 1) % p.Length;
                m.PlaybackSession.Position = TimeSpan.Zero;
                m.Play();
            }
            catch { }
        }
    }
}
