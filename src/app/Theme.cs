using System.Drawing;
using System.Windows.Forms;

namespace ZorkCN
{
    static class Theme
    {
        public static readonly Color Page = Color.FromArgb(0x17, 0x19, 0x1b);
        public static readonly Color Bar = Color.FromArgb(0x24, 0x27, 0x2a);
        public static readonly Color Line = Color.FromArgb(0x3a, 0x3f, 0x43);
        public static readonly Color Text = Color.FromArgb(0xe4, 0xe1, 0xd8);
        public static readonly Color Dim = Color.FromArgb(0x9c, 0xa1, 0xa3);
        public static readonly Color Brass = Color.FromArgb(0xe0, 0xac, 0x4e);
        public static readonly Color Typed = Color.FromArgb(0x8c, 0xc7, 0xb5);
        public static readonly Color Accent = Color.FromArgb(0xf0, 0xd0, 0x8c);
        /// <summary>强调色是给深色底用的，浅色底上要压暗才看得清。</summary>
        public static Color OnPaper(Color c, Color paper)
        {
            return paper.GetBrightness() < 0.5 ? c : Color.FromArgb(c.R * 45 / 100, c.G * 40 / 100, c.B * 45 / 100);
        }
        public const string Face = "Microsoft YaHei UI";

        public sealed class MenuColors : ProfessionalColorTable
        {
            public override Color ToolStripDropDownBackground { get { return Bar; } }
            public override Color ImageMarginGradientBegin { get { return Bar; } }
            public override Color ImageMarginGradientMiddle { get { return Bar; } }
            public override Color ImageMarginGradientEnd { get { return Bar; } }
            public override Color MenuStripGradientBegin { get { return Bar; } }
            public override Color MenuStripGradientEnd { get { return Bar; } }
            public override Color MenuItemSelected { get { return Line; } }
            public override Color MenuItemSelectedGradientBegin { get { return Line; } }
            public override Color MenuItemSelectedGradientEnd { get { return Line; } }
            public override Color MenuItemPressedGradientBegin { get { return Line; } }
            public override Color MenuItemPressedGradientEnd { get { return Line; } }
            public override Color MenuItemBorder { get { return Line; } }
            public override Color MenuBorder { get { return Line; } }
            public override Color SeparatorDark { get { return Line; } }
            public override Color SeparatorLight { get { return Line; } }
        }
    }
}
