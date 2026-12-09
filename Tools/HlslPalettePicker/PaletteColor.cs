using System;
using System.Drawing;
using System.Globalization;
using System.Text.RegularExpressions;

namespace Shura.HlslPalettePicker
{
    internal sealed class PaletteColor
    {
        private const string Number = @"[+-]?(?:[0-9]+(?:\.[0-9]*)?|\.[0-9]+)(?:[eE][+-]?[0-9]+)?[fFhH]?";
        private static readonly Regex Definition = new Regex(
            @"^[ \t]*#[ \t]*define[ \t]+(?<name>[A-Za-z_][A-Za-z0-9_]*_COLOR)[ \t]+(?<type>float3)[ \t]*\([ \t]*"
            + @"(?<r>" + Number + @")[ \t]*,[ \t]*(?<g>" + Number + @")[ \t]*,[ \t]*(?<b>" + Number + @")[ \t]*\)"
            + @"(?=[ \t]*(?://|/\*|$))", RegexOptions.CultureInvariant);
        private static readonly CultureInfo Culture = CultureInfo.InvariantCulture;

        private readonly double red;
        private readonly double green;
        private readonly double blue;
        private readonly double scale;
        private readonly bool normalize;

        private PaletteColor(Match match, double red, double green, double blue)
        {
            Name = match.Groups["name"].Value;
            LiteralStart = match.Groups["type"].Index;
            RedSpan = match.Groups["r"];
            GreenSpan = match.Groups["g"];
            BlueSpan = match.Groups["b"];
            this.red = red;
            this.green = green;
            this.blue = blue;
            normalize = Name == "FIRE_LOW_COLOR" || Name == "FIRE_CORE_COLOR"
                || Name == "LIGHTNING_LOW_COLOR" || Name == "LIGHTNING_CORE_COLOR";
            scale = Math.Max(1, Math.Max(red, Math.Max(green, blue)));
            Preview = Color.FromArgb(ToSrgbByte(red / scale), ToSrgbByte(green / scale), ToSrgbByte(blue / scale));
        }

        public string Name { get; }
        public int LiteralStart { get; }
        public Group RedSpan { get; }
        public Group GreenSpan { get; }
        public Group BlueSpan { get; }
        public Color Preview { get; }

        public static PaletteColor Parse(string line)
        {
            Match match = Definition.Match(line);
            if (!match.Success
                || !TryParseChannel(match.Groups["r"].Value, out double red)
                || !TryParseChannel(match.Groups["g"].Value, out double green)
                || !TryParseChannel(match.Groups["b"].Value, out double blue))
            {
                return null;
            }

            return new PaletteColor(match, red, green, blue);
        }

        public string[] GetChannels(Color picked)
        {
            // A picker channel that did not move can keep its original linear precision.
            double r = picked.R == Preview.R ? red / scale : ToLinear(picked.R);
            double g = picked.G == Preview.G ? green / scale : ToLinear(picked.G);
            double b = picked.B == Preview.B ? blue / scale : ToLinear(picked.B);
            double peak = Math.Max(r, Math.Max(g, b));
            double multiplier = normalize && peak > 0 ? 1 / peak : scale;
            return new[]
            {
                Format(r * multiplier, red, RedSpan),
                Format(g * multiplier, green, GreenSpan),
                Format(b * multiplier, blue, BlueSpan)
            };
        }

        private static bool TryParseChannel(string text, out double channel)
        {
            return double.TryParse(text.TrimEnd('f', 'F', 'h', 'H'), NumberStyles.Float, Culture, out channel)
                && channel >= 0 && channel <= float.MaxValue;
        }

        private static int ToSrgbByte(double value)
        {
            double encoded = value <= 0.0031308
                ? 12.92 * value
                : 1.055 * Math.Pow(value, 1 / 2.4) - 0.055;
            return (int)Math.Round(encoded * 255);
        }

        private static double ToLinear(byte value)
        {
            double encoded = value / 255.0;
            return encoded <= 0.04045
                ? encoded / 12.92
                : Math.Pow((encoded + 0.055) / 1.055, 2.4);
        }

        private static string Format(double value, double original, Group span)
        {
            if (value == original)
                return span.Value;

            char last = span.Value[span.Length - 1];
            string formatted = value.ToString("G9", Culture);
            return char.IsLetter(last) ? formatted + last : formatted;
        }
    }
}
