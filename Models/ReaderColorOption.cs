namespace EREAD.Models;

public sealed class ReaderColorOption
{
    public string Name { get; }
    public string Hex { get; } // #RRGGBB

    public ReaderColorOption(string name, string hex)
    {
        Name = name;
        Hex = NormalizeHex(hex);
    }

    public override string ToString() => $"{Name} ({Hex})";

    private static string NormalizeHex(string hex)
    {
        hex = (hex ?? "").Trim();
        if (!hex.StartsWith("#")) hex = "#" + hex;
        if (hex.Length == 4) // #RGB -> #RRGGBB
        {
            var r = hex[1];
            var g = hex[2];
            var b = hex[3];
            return $"#{r}{r}{g}{g}{b}{b}".ToUpperInvariant();
        }
        return hex.ToUpperInvariant();
    }
}
