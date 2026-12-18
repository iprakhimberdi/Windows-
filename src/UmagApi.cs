using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;

namespace Bereke;

public class UmagException : Exception
{
    public int Code;
    public bool Retryable;
    public UmagException(string message, int code = 0, bool retryable = false) : base(message)
    { Code = code; Retryable = retryable; }
}

/// <summary>
/// UMag серверімен байланыс (https://api.umag.kz).
/// Әдістер UMag-тың uScan прайс-чекерімен бірдей (API ішінен анықталған).
/// UMag ресми рұқсат бергенде ClientVersion-ды өз мәнге/кілтке ауыстыру керек.
/// </summary>
public class UmagApi
{
    private const string BaseUrl = "https://api.umag.kz";
    private const string ApiVersion = "1.3";
    private const string ClientVersion = "android_ikiosk_1.3.2";
    public const int PageSize = 500;

    private static readonly HttpClient Http = new(new HttpClientHandler())
    {
        Timeout = TimeSpan.FromMinutes(3)
    };

    public static string NormalizePhone(string phone)
    {
        var d = new string((phone ?? "").Where(char.IsDigit).ToArray());
        if (d.Length == 11 && d.StartsWith("8")) return "7" + d.Substring(1);
        if (d.Length == 10) return "7" + d;
        return d;
    }

    public async Task<string> SignInAsync(string phone, string password)
    {
        var creds = Convert.ToBase64String(Encoding.UTF8.GetBytes($"{NormalizePhone(phone)}:{password}"));
        using var doc = await GetAsync("/rest/cabinet/org/login/signin", "Basic " + creds,
            new() { ["reCaptchaToken"] = "" }, isLogin: true);
        var token = GetString(doc.RootElement, "sessionToken");
        if (string.IsNullOrEmpty(token)) throw new UmagException("UMag кіру жауабында токен жоқ");
        return token;
    }

    public async Task<string> RefreshAsync(string token, int storeId)
    {
        using var doc = await GetAsync("/rest/cabinet/auth/refresh-token", token,
            new() { ["storeId"] = storeId.ToString() });
        var t = GetString(doc.RootElement, "session_token");
        if (string.IsNullOrEmpty(t)) throw new UmagException("Токенді жаңарту мүмкін болмады", 401);
        return t;
    }

    public async Task<List<UmagStore>> StoresAsync(string token)
    {
        using var doc = await GetAsync("/rest/cabinet/org/store/list", token, new());
        var arr = AsArray(doc.RootElement, "list", "content", "items");
        var result = new List<UmagStore>();
        foreach (var o in arr)
        {
            int id = GetInt(o, "id");
            if (id == 0) continue;
            result.Add(new UmagStore { Id = id, Name = GetString(o, "name") ?? $"Дүкен {id}" });
        }
        return result;
    }

    public class Page { public int Total; public List<CatalogItem> Items; }

    public async Task<Page> ProductsPageAsync(string token, int storeId, int first, int pageSize)
    {
        using var doc = await GetAsync("/rest/cabinet/nom/product-info/all", token, new()
        {
            ["storeId"] = storeId.ToString(),
            ["first"] = first.ToString(),
            ["pageSize"] = pageSize.ToString()
        });
        var root = doc.RootElement;
        var items = new List<CatalogItem>();
        if (root.TryGetProperty("list", out var list) && list.ValueKind == JsonValueKind.Array)
        {
            foreach (var p in list.EnumerateArray())
            {
                var barcode = CatalogParser.CleanCode(GetString(p, "barcode") ?? "");
                var name = (GetString(p, "name") ?? "").Trim();
                if (name.Length == 0 && barcode.Length == 0) continue;
                double price = CatalogParser.ParsePrice(GetString(p, "sellingPrice") ?? "") ?? 0;
                var aliases = new List<string>();
                if (p.TryGetProperty("aliasList", out var al) && al.ValueKind == JsonValueKind.Array)
                    foreach (var el in al.EnumerateArray())
                        foreach (var code in CatalogParser.SplitExtra(ElementToString(el)))
                            if (code != "0" && !aliases.Contains(code)) aliases.Add(code);

                items.Add(new CatalogItem
                {
                    Id = "u:" + (barcode.Length == 0 ? name : barcode),
                    Name = name.Length == 0 ? barcode : name,
                    Price = price,
                    Barcodes = barcode.Length == 0 ? new() : new() { barcode },
                    Aliases = aliases,
                    Active = true
                });
            }
        }
        int total = root.TryGetProperty("totalCount", out var tc) && tc.TryGetInt32(out var t) ? t : -1;
        return new Page { Total = total, Items = items };
    }

    // ---------- Көмекші ----------

    private async Task<JsonDocument> GetAsync(string path, string auth, Dictionary<string, string> query, bool isLogin = false)
    {
        var sb = new StringBuilder(BaseUrl + path);
        if (query.Count > 0)
        {
            sb.Append('?');
            sb.Append(string.Join("&", query.Select(kv => $"{Uri.EscapeDataString(kv.Key)}={Uri.EscapeDataString(kv.Value)}")));
        }
        using var req = new HttpRequestMessage(HttpMethod.Get, sb.ToString());
        req.Headers.TryAddWithoutValidation("Authorization", auth);
        req.Headers.TryAddWithoutValidation("api-ver", ApiVersion);
        req.Headers.TryAddWithoutValidation("client-ver", ClientVersion);
        req.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));

        HttpResponseMessage resp;
        string text;
        try
        {
            resp = await Http.SendAsync(req);
            text = await resp.Content.ReadAsStringAsync();
        }
        catch (Exception e)
        {
            throw new UmagException("UMag-пен байланыс жоқ: " + e.Message, 0, retryable: true);
        }

        if (!resp.IsSuccessStatusCode)
        {
            int c = (int)resp.StatusCode;
            string msg = c switch
            {
                400 => "UMag қатесі 400: " + Trunc(text),
                401 => isLogin ? "Телефон немесе құпиясөз қате" : "UMag сессиясы аяқталды",
                403 => "UMag-та рұқсат жоқ (403)",
                429 => "UMag-қа сұрау тым көп, кейін қайталанады",
                >= 500 => $"UMag серверінде қате ({c}), кейін қайталанады",
                _ => $"UMag қатесі HTTP {c}: " + Trunc(text)
            };
            throw new UmagException(msg, c, retryable: c >= 500 || c == 429);
        }
        return JsonDocument.Parse(text);
    }

    private static string Trunc(string s) => s.Length > 200 ? s.Substring(0, 200) : s;

    private static string GetString(JsonElement o, string key)
    {
        if (o.ValueKind == JsonValueKind.Object && o.TryGetProperty(key, out var v))
            return ElementToString(v);
        return null;
    }

    private static int GetInt(JsonElement o, string key)
    {
        if (o.ValueKind == JsonValueKind.Object && o.TryGetProperty(key, out var v))
        {
            if (v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out var i)) return i;
            if (v.ValueKind == JsonValueKind.String && int.TryParse(v.GetString(), out var j)) return j;
        }
        return 0;
    }

    private static string ElementToString(JsonElement v) => v.ValueKind switch
    {
        JsonValueKind.String => v.GetString(),
        JsonValueKind.Number => v.ToString(),
        JsonValueKind.Null => "",
        _ => v.ToString()
    };

    private static List<JsonElement> AsArray(JsonElement root, params string[] keys)
    {
        var result = new List<JsonElement>();
        if (root.ValueKind == JsonValueKind.Array)
        {
            foreach (var e in root.EnumerateArray()) result.Add(e);
            return result;
        }
        if (root.ValueKind == JsonValueKind.Object)
            foreach (var k in keys)
                if (root.TryGetProperty(k, out var a) && a.ValueKind == JsonValueKind.Array)
                {
                    foreach (var e in a.EnumerateArray()) result.Add(e);
                    return result;
                }
        return result;
    }
}
