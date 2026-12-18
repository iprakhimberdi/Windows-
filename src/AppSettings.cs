using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Bereke;

/// <summary>
/// Баптаулар %APPDATA%\BerekePriceChecker\settings.json ішінде сақталады.
/// UMag құпиясөзі Windows DPAPI арқылы шифрланады (тек осы Windows пайдаланушысы аша алады).
/// </summary>
public class AppSettings
{
    private class Data
    {
        public string UmagPhone { get; set; } = "";
        public string UmagPasswordEnc { get; set; } = "";   // DPAPI base64
        public string UmagToken { get; set; } = "";
        public int UmagStoreId { get; set; }
        public string UmagStoreName { get; set; } = "";
        public string AdminPin { get; set; } = "";
        public double LastSyncTime { get; set; }
        public List<SyncLog> Logs { get; set; } = new();
    }

    private readonly string _path;
    private Data _d = new();

    public AppSettings()
    {
        var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "BerekePriceChecker");
        Directory.CreateDirectory(dir);
        _path = Path.Combine(dir, "settings.json");
        Load();
    }

    private void Load()
    {
        try { if (File.Exists(_path)) _d = JsonSerializer.Deserialize<Data>(File.ReadAllText(_path)) ?? new(); }
        catch { _d = new(); }
    }
    private void Save()
    {
        try { File.WriteAllText(_path, JsonSerializer.Serialize(_d)); } catch { }
    }

    public string UmagPhone { get => _d.UmagPhone; set { _d.UmagPhone = value; Save(); } }
    public string UmagToken { get => _d.UmagToken; set { _d.UmagToken = value; Save(); } }
    public int UmagStoreId { get => _d.UmagStoreId; set { _d.UmagStoreId = value; Save(); } }
    public string UmagStoreName { get => _d.UmagStoreName; set { _d.UmagStoreName = value; Save(); } }
    public string AdminPin { get => _d.AdminPin; set { _d.AdminPin = value; Save(); } }
    public double LastSyncTime { get => _d.LastSyncTime; set { _d.LastSyncTime = value; Save(); } }
    public List<SyncLog> Logs => _d.Logs;

    public string UmagPassword
    {
        get
        {
            if (string.IsNullOrEmpty(_d.UmagPasswordEnc)) return "";
            try
            {
                var bytes = ProtectedData.Unprotect(Convert.FromBase64String(_d.UmagPasswordEnc), null, DataProtectionScope.CurrentUser);
                return Encoding.UTF8.GetString(bytes);
            }
            catch { return ""; }
        }
        set
        {
            if (string.IsNullOrEmpty(value)) { _d.UmagPasswordEnc = ""; Save(); return; }
            try
            {
                var enc = ProtectedData.Protect(Encoding.UTF8.GetBytes(value), null, DataProtectionScope.CurrentUser);
                _d.UmagPasswordEnc = Convert.ToBase64String(enc);
            }
            catch { _d.UmagPasswordEnc = ""; }
            Save();
        }
    }

    public bool IsUmagConfigured =>
        !string.IsNullOrEmpty(UmagPhone) && !string.IsNullOrEmpty(UmagPassword) && UmagStoreId != 0;

    public void ClearUmag()
    {
        _d.UmagPhone = ""; _d.UmagPasswordEnc = ""; _d.UmagToken = "";
        _d.UmagStoreId = 0; _d.UmagStoreName = ""; Save();
    }

    public void AddLog(SyncLog log)
    {
        _d.Logs.Insert(0, log);
        if (_d.Logs.Count > 30) _d.Logs = _d.Logs.Take(30).ToList();
        Save();
    }
}
