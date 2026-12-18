using System.Globalization;
using System.Text.RegularExpressions;

namespace Bereke;

/// <summary>Кодтарды оқу/тазалау логикасы (Android/iOS нұсқаларымен бірдей ережелер).</summary>
public static class CatalogParser
{
    private static readonly char[] CodeSeparators = { ',', ';', '|', '/', ' ', '\t', '\n', '\r' };
    private static readonly char[] ExtraSeparators = { ';', '|', '\t', '\n', '\r' };
    private static readonly Regex SciNotation = new(@"^\d+(\.\d+)?[eE]\+?\d+$", RegexOptions.Compiled);
    private static readonly Regex DotZeros = new(@"^\d+\.0+$", RegexOptions.Compiled);
    private static readonly Regex LongNumberGroup = new(@"^\d{3,}(\s*,\s*\d{3,})+$", RegexOptions.Compiled);

    /// <summary>Штрихкодтар: бір ұяшықта бірнешеу болса ; , | жаңа жол арқылы бөлінеді.</summary>
    public static List<string> SplitCodes(string s)
    {
        var result = new List<string>();
        foreach (var part in s.Split(CodeSeparators, StringSplitOptions.RemoveEmptyEntries))
        {
            var c = CleanCode(part);
            if (c.Length >= 3) result.Add(c);
        }
        return result;
    }

    /// <summary>
    /// Доп. кодтар. Бір код БҮТІН қалады: "8/5" немесе "29/2" бөлінбейді.
    /// Бірнешеу тек нақты бөлгішпен (; | жаңа жол Tab) бөлінеді.
    /// "10525, 10526" сияқты ҰЗЫН сандар тобы ғана үтір/бос орынмен бөлінеді.
    /// </summary>
    public static List<string> SplitExtra(string s)
    {
        var raw = (s ?? "").Replace("\uFEFF", " ").Trim();
        var result = new List<string>();
        if (raw.Length == 0) return result;
        foreach (var part in raw.Split(ExtraSeparators, StringSplitOptions.RemoveEmptyEntries))
        {
            var p = part.Trim();
            if (p.Length == 0) continue;
            if (LongNumberGroup.IsMatch(p))
            {
                foreach (var c in p.Split(','))
                {
                    var cc = CleanCode(c);
                    if (cc.Length > 0) result.Add(cc);
                }
            }
            else
            {
                var cc = CleanCode(p);
                if (cc.Length > 0) result.Add(cc);
            }
        }
        return result;
    }

    /// <summary>Excel-дің 4.87123456789E12 немесе 10525.0 түріндегі сандарын түзетеді.</summary>
    public static string CleanCode(string s)
    {
        var t = (s ?? "").Trim().Trim('"', '\'');
        if (SciNotation.IsMatch(t) && double.TryParse(t, NumberStyles.Float, CultureInfo.InvariantCulture, out var d))
            t = d.ToString("F0", CultureInfo.InvariantCulture);
        if (DotZeros.IsMatch(t))
            t = t.Substring(0, t.IndexOf('.'));
        return t;
    }

    /// <summary>"2 500,00 ₸" / "2500.5" / "2,500.00" -> double?</summary>
    public static double? ParsePrice(string s)
    {
        if (string.IsNullOrEmpty(s)) return null;
        var t = s.Replace("\u00A0", " ");
        t = Regex.Replace(t, "[^0-9,.-]", "");
        if (t.Length == 0) return null;
        int lastComma = t.LastIndexOf(',');
        int lastDot = t.LastIndexOf('.');
        if (lastComma >= 0 && lastDot >= 0)
            t = lastComma > lastDot ? t.Replace(".", "").Replace(',', '.') : t.Replace(",", "");
        else if (lastComma >= 0)
        {
            int decimals = t.Length - lastComma - 1;
            if (t.Count(c => c == ',') == 1 && decimals >= 1 && decimals <= 2)
                t = t.Replace(',', '.');
            else
                t = t.Replace(",", "");
        }
        return double.TryParse(t, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : null;
    }
}
