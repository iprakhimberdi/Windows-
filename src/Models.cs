namespace Bereke;

/// <summary>Дерек көзінен келген бір тауар (сақталғанға дейінгі түрі).</summary>
public class CatalogItem
{
    public string Id { get; set; }
    public string Name { get; set; }
    public double Price { get; set; }
    public List<string> Barcodes { get; set; } = new();
    public List<string> Aliases { get; set; } = new();   // доп. кодтар
    public bool Active { get; set; } = true;
}

/// <summary>Базада сақталатын тауар.</summary>
public class Product
{
    public string Id { get; set; }
    public string Name { get; set; }
    public double Price { get; set; }
    public List<string> Barcodes { get; set; } = new();
    public List<string> Aliases { get; set; } = new();
    public bool Active { get; set; } = true;
    public double UpdatedAt { get; set; }
}

public enum MatchType { Barcode, Alias, WeightBarcode }
public enum SearchMode { Barcode, Alias, Any }

/// <summary>Іздеу нәтижесі.</summary>
public class LookupResult
{
    public Product Product;          // null — табылмады
    public string ScannedCode;
    public MatchType MatchedBy;
    public SearchMode Mode;
    public bool Found => Product != null;
}

public class SyncLog
{
    public double Time { get; set; }
    public bool Success { get; set; }
    public string Source { get; set; }
    public string Message { get; set; }
    public int Total { get; set; }
    public int Added { get; set; }
    public int Updated { get; set; }
    public int Removed { get; set; }
}

public class UmagStore
{
    public int Id { get; set; }
    public string Name { get; set; }
}
