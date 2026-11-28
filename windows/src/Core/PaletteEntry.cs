using System;
using System.Windows.Media;

namespace Duet
{
    public sealed class PaletteEntry
    {
        public PaletteEntry(string title, string detail, Geometry glyph, Action open)
        {
            Title = title;
            Detail = detail;
            Glyph = glyph;
            Open = open;
        }

        public string Title { get; }

        public string Detail { get; }

        public Geometry Glyph { get; }

        public Action Open { get; }
    }
}
