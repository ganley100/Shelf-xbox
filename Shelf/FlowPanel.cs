using System;
using Windows.Foundation;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;

namespace Shelf
{
    /// <summary>
    /// Lays tiles of different sizes left to right, wrapping into rows (Recently Added mixes posters, thumbnails, square
    /// album art and PC game banners, each at its own size). Each row is as tall as its tallest tile; tiles sit at its top.
    /// </summary>
    public sealed class FlowPanel : Panel
    {
        protected override Size MeasureOverride(Size available)
        {
            double x = 0, y = 0, row = 0, widest = 0;
            foreach (var c in Children)
            {
                c.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                var d = c.DesiredSize;
                if (x > 0 && x + d.Width > available.Width) { y += row; x = 0; row = 0; }
                x += d.Width; row = Math.Max(row, d.Height); widest = Math.Max(widest, x);
            }
            return new Size(double.IsInfinity(available.Width) ? widest : available.Width, y + row);
        }

        protected override Size ArrangeOverride(Size final)
        {
            double x = 0, y = 0, row = 0;
            foreach (var c in Children)
            {
                var d = c.DesiredSize;
                if (x > 0 && x + d.Width > final.Width) { y += row; x = 0; row = 0; }
                c.Arrange(new Rect(x, y, d.Width, d.Height));
                x += d.Width; row = Math.Max(row, d.Height);
            }
            return final;
        }
    }

    /// <summary>Picks each item's tile by its shape: poster, 16:9 thumbnail, square, or PC game banner.</summary>
    public sealed class TileSelector : DataTemplateSelector
    {
        public DataTemplate Poster { get; set; }
        public DataTemplate Wide { get; set; }
        public DataTemplate Square { get; set; }
        public DataTemplate Banner { get; set; }

        DataTemplate For(object item)
        {
            if (!(item is Item it)) return Poster;
            switch (it.Shape)
            {
                case Shelf.Shape.Wide: return Wide;
                case Shelf.Shape.Square: return Square;
                case Shelf.Shape.Banner: return Banner;
                default: return Poster;
            }
        }

        protected override DataTemplate SelectTemplateCore(object item) => For(item);
        protected override DataTemplate SelectTemplateCore(object item, DependencyObject container) => For(item);
    }
}
