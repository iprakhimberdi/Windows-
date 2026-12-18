using System.Text.Json;

namespace Bereke;

/// <summary>Тауарларды компьютерде сақтайды (JSON файл), жылдам іздеуді қамтамасыз етеді.</summary>
public class CatalogStore
{
    private Dictionary<string, Product> _products = new();
    private Dictionary<string, string> _barcodeIndex = new();   // код -> productId
    private Dictionary<string, string> _aliasIndex = new();     // доп.код -> productId
    private readonly string _filePath;

    public CatalogStore()
    {
        var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "BerekePriceChecker");
        Directory.CreateDirectory(dir);
        _filePath = Path.Combine(dir, "catalog.json");
    }

    public int ActiveCount => _products.Values.Count(p => p.Active);

    public void Load()
    {
        try
        {
            if (!File.Exists(_filePath)) return;
            var list = JsonSerializer.Deserialize<List<Product>>(File.ReadAllText(_filePath));
            if (list != null) Rebuild(list);
        }
        catch { /* бүлінген файл — бос базадан бастаймыз */ }
    }

    private void Save()
    {
        try
        {
            var tmp = _filePath + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(_products.Values.ToList()));
            if (File.Exists(_filePath)) File.Delete(_filePath);
            File.Move(tmp, _filePath);
        }
        catch { }
    }

    private void Rebuild(List<Product> list)
    {
        var p = new Dictionary<string, Product>(list.Count);
        var bc = new Dictionary<string, string>();
        var al = new Dictionary<string, string>();
        foreach (var prod in list)
        {
            p[prod.Id] = prod;
            foreach (var code in prod.Barcodes) if (!string.IsNullOrEmpty(code)) bc[code] = prod.Id;
            foreach (var code in prod.Aliases) if (!string.IsNullOrEmpty(code)) al[code] = prod.Id;
        }
        _products = p; _barcodeIndex = bc; _aliasIndex = al;
    }

    // ---------- Іздеу ----------

    public LookupResult Lookup(string input, SearchMode mode)
    {
        var code = (input ?? "").Trim().Replace(" ", "");
        if (code.Length == 0) return new LookupResult { Mode = mode, ScannedCode = code };
        var variants = CodeVariants(code);

        if (mode != SearchMode.Alias)
            foreach (var v in variants)
                if (_barcodeIndex.TryGetValue(v, out var id) && _products.TryGetValue(id, out var p))
                    return new LookupResult { Product = p, ScannedCode = code, MatchedBy = MatchType.Barcode, Mode = mode };

        if (mode != SearchMode.Barcode)
            foreach (var v in variants)
                if (_aliasIndex.TryGetValue(v, out var id) && _products.TryGetValue(id, out var p))
                    return new LookupResult { Product = p, ScannedCode = code, MatchedBy = MatchType.Alias, Mode = mode };

        // Салмақты тауар штрихкоды: 2X CCCCC WWWWW K
        if (mode != SearchMode.Alias && code.Length == 13 && code[0] == '2' && code.All(char.IsDigit))
        {
            var plu = code.Substring(2, 5);
            foreach (var v in CodeVariants(plu))
                if ((_aliasIndex.TryGetValue(v, out var id) || _barcodeIndex.TryGetValue(v, out id)) && _products.TryGetValue(id, out var p))
                    return new LookupResult { Product = p, ScannedCode = code, MatchedBy = MatchType.WeightBarcode, Mode = mode };
        }
        return new LookupResult { Mode = mode, ScannedCode = code };
    }

    /// <summary>Тауардың атымен іздеу. Бірнеше сөз берілсе, бәрі атауда болуы керек («ппр муфта»).</summary>
    public List<Product> SearchByName(string query, int limit)
    {
        var q = (query ?? "").Trim();
        if (q.Length < 2) return new List<Product>();
        var terms = q.ToLowerInvariant().Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var matches = new List<Product>();
        foreach (var p in _products.Values)
        {
            var name = (p.Name ?? "").ToLowerInvariant();
            bool ok = true;
            foreach (var t in terms) if (!name.Contains(t)) { ok = false; break; }
            if (ok) matches.Add(p);
            if (matches.Count >= 400) break;
        }
        matches.Sort((a, b) =>
            a.Active != b.Active
                ? (b.Active ? 1 : 0) - (a.Active ? 1 : 0)
                : string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase));
        return matches.Count > limit ? matches.GetRange(0, limit) : matches;
    }

    /// <summary>EAN-13 ↔ UPC-A (алдыңғы 0) және алдыңғы нөлдерсіз нұсқалар.</summary>
    private static List<string> CodeVariants(string code)
    {
        var set = new List<string> { code };
        if (code.All(char.IsDigit))
        {
            if (code.Length == 12) set.Add("0" + code);
            if (code.Length == 13 && code.StartsWith("0")) set.Add(code.Substring(1));
            var trimmed = code.TrimStart('0');
            if (trimmed.Length > 0 && trimmed != code) set.Add(trimmed);
        }
        return set;
    }

    // ---------- Синхронизация ----------

    public class TooFewException : Exception
    {
        public TooFewException(int incoming, int before)
            : base($"Жаңа тізімде тауар тым аз ({incoming}, бұрын {before}). Қате болуы мүмкін — база өзгертілмеді.") { }
    }

    /// <summary>Толық каталогты қолданады. Жоқ тауарлар «сатылымнан алынған» болады.</summary>
    public SyncLog Apply(List<CatalogItem> items, string source)
    {
        double now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        int activeBefore = ActiveCount;
        int incomingActive = items.Count(i => i.Active);
        if (activeBefore >= 100 && incomingActive < activeBefore / 5)
            throw new TooFewException(incomingActive, activeBefore);

        var next = new Dictionary<string, Product>(items.Count);
        int added = 0, updated = 0;
        var incomingIds = new HashSet<string>(items.Select(i => i.Id));

        foreach (var item in items)
        {
            _products.TryGetValue(item.Id, out var old);
            bool changed = old == null || old.Name != item.Name || old.Price != item.Price ||
                           !old.Aliases.SequenceEqual(item.Aliases) || old.Active != item.Active;
            if (old == null) added++; else if (changed) updated++;
            next[item.Id] = new Product
            {
                Id = item.Id, Name = item.Name, Price = item.Price,
                Barcodes = item.Barcodes, Aliases = item.Aliases, Active = item.Active,
                UpdatedAt = (old == null || changed) ? now : old.UpdatedAt
            };
        }
        int removed = 0;
        foreach (var kv in _products)
        {
            if (!incomingIds.Contains(kv.Key) && kv.Value.Active)
            {
                var o = kv.Value;
                next[kv.Key] = new Product
                {
                    Id = o.Id, Name = o.Name, Price = o.Price, Barcodes = o.Barcodes,
                    Aliases = o.Aliases, Active = false, UpdatedAt = now
                };
                removed++;
            }
        }

        Rebuild(next.Values.ToList());
        Save();
        return new SyncLog
        {
            Time = now, Success = true, Source = source, Message = "Сәтті",
            Total = incomingActive, Added = added, Updated = updated, Removed = removed
        };
    }
}
