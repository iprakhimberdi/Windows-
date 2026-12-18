using System.Globalization;

namespace Bereke;

/// <summary>Барлық логика бір жерде: база, баптаулар, UMag, синхронизация.</summary>
public class AppCore
{
    public readonly CatalogStore Store = new();
    public readonly AppSettings Settings = new();
    public readonly UmagApi Api = new();

    private bool _syncing;
    public bool IsSyncing => _syncing;

    public AppCore() { Store.Load(); }

    public LookupResult Lookup(string code, SearchMode mode) => Store.Lookup(code, mode);

    public int ProductCount => Store.ActiveCount;
    public bool IsUmagConfigured => Settings.IsUmagConfigured;

    // ---------- UMag кіру ----------

    public async Task<List<UmagStore>> UmagLoginAsync(string phone, string password)
    {
        var token = await Api.SignInAsync(phone, password);
        var stores = await Api.StoresAsync(token);
        Settings.UmagPhone = UmagApi.NormalizePhone(phone);
        Settings.UmagPassword = password;
        Settings.UmagToken = token;
        return stores;
    }

    public void UmagSelectStore(UmagStore s)
    {
        Settings.UmagStoreId = s.Id;
        Settings.UmagStoreName = s.Name;
    }

    // ---------- Синхронизация ----------

    public async Task<SyncLog> RunSyncAsync(string source)
    {
        if (_syncing) return null;
        _syncing = true;
        var label = $"{source} · {Settings.UmagStoreName}";
        try
        {
            var items = await FetchAllAsync();
            var log = Store.Apply(items, label);
            Settings.LastSyncTime = log.Time;
            Settings.AddLog(log);
            return log;
        }
        catch (Exception e)
        {
            var log = new SyncLog
            {
                Time = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
                Success = false, Source = label, Message = e.Message
            };
            Settings.AddLog(log);
            return log;
        }
        finally { _syncing = false; }
    }

    private async Task<List<CatalogItem>> FetchAllAsync()
    {
        var all = new List<CatalogItem>();
        int first = 0, total = int.MaxValue, guard = 0;
        while (first < total && guard++ < 2000)
        {
            var page = await WithTokenAsync(token =>
                Api.ProductsPageAsync(token, Settings.UmagStoreId, first, UmagApi.PageSize));
            if (page.Total >= 0) total = page.Total;
            if (page.Items.Count == 0) break;
            all.AddRange(page.Items);
            first += page.Items.Count;
            if (page.Total < 0 && page.Items.Count < UmagApi.PageSize) break;
        }
        if (all.Count == 0) throw new UmagException("UMag бұл дүкен үшін тауар қайтармады");
        return all;
    }

    private async Task<T> WithTokenAsync<T>(Func<string, Task<T>> block)
    {
        if (string.IsNullOrEmpty(Settings.UmagToken))
            Settings.UmagToken = await Api.SignInAsync(Settings.UmagPhone, Settings.UmagPassword);
        try
        {
            return await block(Settings.UmagToken);
        }
        catch (UmagException e) when (e.Code == 401)
        {
            try { Settings.UmagToken = await Api.RefreshAsync(Settings.UmagToken, Settings.UmagStoreId); }
            catch { Settings.UmagToken = await Api.SignInAsync(Settings.UmagPhone, Settings.UmagPassword); }
            return await block(Settings.UmagToken);
        }
    }

    // ---------- Форматтау ----------

    public static string Money(double v)
    {
        string s = v.ToString("#,##0.##", new NumberFormatInfo
        {
            NumberGroupSeparator = "\u00A0",
            NumberDecimalSeparator = ","
        });
        return s + "\u00A0₸";
    }

    public static string TimeStr(double unixMs) =>
        DateTimeOffset.FromUnixTimeMilliseconds((long)unixMs).LocalDateTime.ToString("dd.MM.yyyy HH:mm");
}
