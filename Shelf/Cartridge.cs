using Windows.Foundation;
using Windows.UI;
using Windows.UI.Text;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Media;
using Windows.UI.Xaml.Shapes;

namespace Shelf
{
    /// <summary>
    /// A retro game's cover drawn like its system's cartridge, with the title on the label: the same drawing (sizes,
    /// colours, ridges, the Game Boy arrow) as the Android TV version's Games.cover, so every system keeps its own shape:
    /// Game Boy Advance wide, NES tall, Super Nintendo and N64 in between.
    /// </summary>
    public sealed class Cartridge : UserControl
    {
        public sealed class Spec
        {
            public double W, H; public uint Body; public Rect Label; public uint LabelColor, Stripe; public bool Arrow, RidgesAtBottom; public int TitleLines;
        }

        static Spec S(double w, double h, uint body, double l, double t, double r, double b, uint label, uint stripe, bool arrow, bool ridges, int lines) =>
            new Spec { W = w, H = h, Body = body, Label = new Rect(l, t, r - l, b - t), LabelColor = label, Stripe = stripe, Arrow = arrow, RidgesAtBottom = ridges, TitleLines = lines };

        /// <summary>The cartridge for a system (Shelf's short names: GBA, GBC, GB, NES, SNES, N64…).</summary>
        public static Spec For(string system, uint color)
        {
            switch (system)
            {
                case "GBA": return S(420, 260, 0xFF4A4A55, 36, 44, 384, 230, 0xFFE8E4F6, 0xFF5A4FCF, false, false, 3);
                case "GBC": return S(420, 470, 0xFF5B3E8E, 40, 80, 380, 350, 0xFFFFF4D6, 0xFFE0457B, true, false, 5);
                case "NES": return S(420, 480, 0xFF8F8F95, 40, 40, 380, 330, 0xFFF4F1EA, 0xFF1E1E22, false, true, 5);
                case "SNES": return S(420, 300, 0xFFBDBCC5, 56, 40, 364, 250, 0xFFF6F3EC, 0xFF6E5BAA, false, false, 3);
                case "N64": return S(420, 290, 0xFF3C3C43, 52, 54, 368, 250, 0xFFF3F0E8, 0xFFD23C34, false, true, 3);
                case "GB": return S(420, 470, 0xFFA9A9AE, 40, 80, 380, 350, 0xFFF2EFE6, 0xFF8A2E5C, true, false, 5);
                // Other systems: a Game Boy-shaped cart in the system's colour (discs and arcade boards: the same, darker).
                default: return S(420, 470, 0xFF3C3C44, 40, 80, 380, 350, 0xFFF2EFE6, color, false, false, 5);
            }
        }

        public static double Aspect(string system) { var k = For(system, 0); return k.W / k.H; }

        static SolidColorBrush B(uint argb) => new SolidColorBrush(Color.FromArgb((byte)(argb >> 24), (byte)(argb >> 16), (byte)(argb >> 8), (byte)argb));

        public static readonly DependencyProperty ItemProperty =
            DependencyProperty.Register(nameof(Item), typeof(Item), typeof(Cartridge), new PropertyMetadata(null, (d, e) => ((Cartridge)d).Draw()));
        public Item Item { get => (Item)GetValue(ItemProperty); set => SetValue(ItemProperty, value); }

        void Draw()
        {
            var it = Item;
            if (it == null) { Content = null; return; }
            var k = For(it.SystemShort, it.SystemColor.Color.A == 0 ? 0xFF424242 : ToArgb(it.SystemColor.Color));
            var c = new Canvas { Width = k.W, Height = k.H };
            void Add(UIElement e, double x, double y) { Canvas.SetLeft(e, x); Canvas.SetTop(e, y); c.Children.Add(e); }

            Add(new Rectangle { Width = k.W, Height = k.H, RadiusX = 26, RadiusY = 26, Fill = B(k.Body) }, 0, 0);
            // grip ridges
            var ridge = B(0x22000000);
            if (k.RidgesAtBottom) for (int i = 0; i < 9; i++) Add(new Rectangle { Width = 18, Height = 20, Fill = ridge }, 60 + i * 36, k.H - 32);
            else for (int i = 0; i < 5; i++) Add(new Rectangle { Width = 40, Height = 10, Fill = ridge }, 40 + i * 70, 14);
            var l = k.Label;
            Add(new Rectangle { Width = l.Width, Height = l.Height, RadiusX = 12, RadiusY = 12, Fill = B(k.LabelColor) }, l.X, l.Y);
            Add(new Rectangle { Width = l.Width, Height = 34, Fill = B(k.Stripe) }, l.X, l.Bottom - 46);
            Add(new TextBlock { Text = it.SystemName.ToUpperInvariant(), Foreground = B(0xFFFFFFFF), FontSize = 20, FontWeight = FontWeights.Bold,
                                CharacterSpacing = 120, Width = l.Width - 32, TextTrimming = TextTrimming.CharacterEllipsis }, l.X + 16, l.Bottom - 42);
            // The title: 40px, smaller (down to 22px) until its longest word fits, at most a few lines.
            var size = 40.0;
            var longest = 0;
            foreach (var w in (it.Title ?? "").Split(' ')) if (w.Length > longest) longest = w.Length;
            while (size > 22 && longest * size * 0.6 > l.Width - 40) size -= 2;
            var titleBox = new TextBlock { Text = it.Title ?? "", Foreground = B(0xFF1C1C22), FontSize = size, FontWeight = FontWeights.Bold,
                                           TextWrapping = TextWrapping.WrapWholeWords, MaxLines = k.TitleLines, TextTrimming = TextTrimming.CharacterEllipsis,
                                           Width = l.Width - 40, MaxHeight = l.Height - 18 - 52, LineHeight = size * 1.17 };
            Add(titleBox, l.X + 20, l.Y + 18);
            if (k.Arrow) // the arrow moulded into Game Boy carts
            {
                var shade = B(0x33000000);
                var y = k.H - 70;
                Add(new Rectangle { Width = 20, Height = 34, Fill = shade }, k.W / 2 - 10, y - 30);
                var arrow = new Polygon { Fill = shade };
                arrow.Points.Add(new Point(k.W / 2 - 26, y)); arrow.Points.Add(new Point(k.W / 2 + 26, y)); arrow.Points.Add(new Point(k.W / 2, y + 30));
                c.Children.Add(arrow);
            }
            Content = new Viewbox { Stretch = Stretch.Fill, Child = c };
        }

        static uint ToArgb(Color c) => (uint)c.A << 24 | (uint)c.R << 16 | (uint)c.G << 8 | c.B;
    }
}
