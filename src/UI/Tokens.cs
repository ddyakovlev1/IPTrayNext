using System.Drawing;

namespace IPTray.UI
{
    // Apricot design tokens. Only this file may contain raw color values.
    public static class Tokens
    {
        public static readonly Color Bg = Color.FromArgb(0x0f, 0x0f, 0x10);
        public static readonly Color Surface = Color.FromArgb(0x1c, 0x1c, 0x1e);
        public static readonly Color Surface2 = Color.FromArgb(0x2c, 0x2c, 0x2e);
        public static readonly Color Surface3 = Color.FromArgb(0x3a, 0x3a, 0x3c);
        public static readonly Color Line = Color.FromArgb(0x38, 0x38, 0x3a);
        public static readonly Color ControlBorder = Color.FromArgb(0x8a, 0x8a, 0x8e);
        public static readonly Color TrackOff = Color.FromArgb(0x48, 0x48, 0x4c);
        public static readonly Color Knob = Color.FromArgb(0xff, 0xff, 0xff);
        public static readonly Color Ink = Color.FromArgb(0xf5, 0xf5, 0xf7);
        public static readonly Color Ink2 = Color.FromArgb(0xa1, 0xa1, 0xa6);
        public static readonly Color Ink3 = Color.FromArgb(0x8a, 0x8a, 0x8e);
        public static readonly Color Accent = Color.FromArgb(0xff, 0x7a, 0x1a);
        public static readonly Color AccentHover = Color.FromArgb(0xff, 0x8c, 0x3a);
        public static readonly Color AccentFill = Color.FromArgb(0xc4, 0x50, 0x0a);
        public static readonly Color AccentFillHover = Color.FromArgb(0xa8, 0x42, 0x0a);
        public static readonly Color OnAccent = Color.FromArgb(0xff, 0xff, 0xff);
        public static readonly Color AccentText = Color.FromArgb(0xff, 0x9a, 0x4d);
        public static readonly Color AccentSoft = Color.FromArgb(0x3a, 0x24, 0x14);
        public static readonly Color FocusRing = Color.FromArgb(140, 255, 122, 26);
        public static readonly Color Danger = Color.FromArgb(0xff, 0x6b, 0x61);
        public static readonly Color Success = Color.FromArgb(0x3d, 0xd1, 0x6a);
        public static readonly Color Warning = Color.FromArgb(0xff, 0xcc, 0x33);

        public const int Space1 = 4;
        public const int Space2 = 8;
        public const int Space3 = 12;
        public const int Space4 = 16;
        public const int Space6 = 24;
        public const int Space8 = 32;
        public const int SpaceIconGap = 10;

        public const int RadiusSm = 6;
        public const int RadiusMd = 10;
        public const int RadiusLg = 14;
        public const int RadiusXl = 20;
        public const int RadiusFull = 999;

        public const int DurationHover = 140;
        public const int DurationCheck = 150;
        public const int DurationTrack = 200;
        public const int DurationSwitch = 220;
        public const int DurationAppear = 320;
        public const int DurationFlip = 380;
        public const int DurationSpin = 750;

        public const float IconStroke = 1.75f;

        public const string FontSans = "Segoe UI Variable Text";
        public const string FontSansFallback = "Segoe UI";
    }
}
