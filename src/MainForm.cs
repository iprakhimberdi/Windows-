using System.Net.NetworkInformation;

namespace Bereke;

public class MainForm : Form
{
    static readonly Color Green = Color.FromArgb(11, 110, 79);
    static readonly Color GreenDark = Color.FromArgb(8, 76, 55);
    static readonly Color Gold = Color.FromArgb(255, 193, 7);
    static readonly Color Red = Color.FromArgb(198, 40, 40);
    static readonly Color LightBg = Color.FromArgb(244, 246, 245);

    private readonly AppCore _core = new();

    private TextBox _search, _nameSearch;
    private ListBox _nameList;
    private Panel _resultPanel;
    private Label _nameLabel, _priceLabel, _infoLabel;
    private Label _statusOnline, _statusStore, _statusSync, _statusCount, _statusLast;
    private Button _syncButton;
    private System.Windows.Forms.Timer _hourly, _clearTimer;

    public MainForm()
    {
        Text = "БЕРЕКЕ Прайс Чекер";
        BackColor = LightBg;
        WindowState = FormWindowState.Maximized;
        MinimumSize = new Size(900, 650);
        StartPosition = FormStartPosition.CenterScreen;
        try { Icon = new Icon(Path.Combine(AppContext.BaseDirectory, "app.ico")); } catch { }

        BuildUi();

        _hourly = new System.Windows.Forms.Timer { Interval = 60 * 60 * 1000 }; // 1 сағат
        _hourly.Tick += async (s, e) => await DoSync("Авто (1 сағат)");
        _hourly.Start();

        _clearTimer = new System.Windows.Forms.Timer { Interval = 30000 };
        _clearTimer.Tick += (s, e) => { _clearTimer.Stop(); ShowIdle(); };

        Shown += async (s, e) =>
        {
            _search.Focus();
            UpdateStatus();
            if (_core.IsUmagConfigured) await DoSync("Ашылғанда");
        };
    }

    private void BuildUi()
    {
        var root = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 4 };
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 74));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 168));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 120));
        Controls.Add(root);

        // --- Тақырып
        var header = new Panel { Dock = DockStyle.Fill, BackColor = Green };
        var title = new Label
        {
            Text = "БЕРЕКЕ — ПРАЙС ЧЕКЕР",
            ForeColor = Gold, Font = new Font("Segoe UI", 24, FontStyle.Bold),
            AutoSize = true, Location = new Point(18, 16)
        };
        header.Controls.Add(title);
        var settingsBtn = new Button
        {
            Text = "⚙ Баптаулар", Font = new Font("Segoe UI", 13, FontStyle.Bold),
            ForeColor = Color.White, BackColor = GreenDark, FlatStyle = FlatStyle.Flat,
            Size = new Size(170, 46), Anchor = AnchorStyles.Right | AnchorStyles.Top,
            Location = new Point(header.Width - 186, 14)
        };
        settingsBtn.FlatAppearance.BorderSize = 0;
        settingsBtn.Click += (s, e) => OpenSettings();
        header.Resize += (s, e) => settingsBtn.Location = new Point(header.Width - 186, 14);
        header.Controls.Add(settingsBtn);
        root.Controls.Add(header, 0, 0);

        // --- Екі іздеу жолы
        var searchTable = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 4, Padding = new Padding(18, 6, 18, 6)
        };
        searchTable.RowStyles.Add(new RowStyle(SizeType.Absolute, 24));
        searchTable.RowStyles.Add(new RowStyle(SizeType.Absolute, 52));
        searchTable.RowStyles.Add(new RowStyle(SizeType.Absolute, 24));
        searchTable.RowStyles.Add(new RowStyle(SizeType.Absolute, 52));

        // 1-жол: штрихкод / доп. код (USB сканер осы жолға жазады)
        _search = new TextBox
        {
            Dock = DockStyle.Fill, Font = new Font("Segoe UI", 24, FontStyle.Regular),
            BorderStyle = BorderStyle.FixedSingle
        };
        _search.KeyDown += Search_KeyDown;
        searchTable.Controls.Add(new Label
        {
            Dock = DockStyle.Fill, Text = "Штрихкод / доп. код (сканерлеңіз немесе теріңіз):",
            Font = new Font("Segoe UI", 11), ForeColor = Color.DimGray, TextAlign = ContentAlignment.BottomLeft
        }, 0, 0);
        searchTable.Controls.Add(_search, 0, 1);

        // 2-жол: тауардың атымен іздеу
        _nameSearch = new TextBox
        {
            Dock = DockStyle.Fill, Font = new Font("Segoe UI", 22, FontStyle.Regular),
            BorderStyle = BorderStyle.FixedSingle
        };
        _nameSearch.TextChanged += (s, e) => NameSearch();
        searchTable.Controls.Add(new Label
        {
            Dock = DockStyle.Fill, Text = "Тауардың атымен іздеу (бағасын білу үшін):",
            Font = new Font("Segoe UI", 11), ForeColor = Color.DimGray, TextAlign = ContentAlignment.BottomLeft
        }, 0, 2);
        searchTable.Controls.Add(_nameSearch, 0, 3);

        root.Controls.Add(searchTable, 0, 1);

        // --- Нәтиже
        _resultPanel = new Panel { Dock = DockStyle.Fill, Padding = new Padding(18, 6, 18, 6) };
        _nameLabel = new Label
        {
            Dock = DockStyle.Top, Height = 70, TextAlign = ContentAlignment.MiddleCenter,
            Font = new Font("Segoe UI", 30, FontStyle.Bold), AutoEllipsis = true
        };
        _infoLabel = new Label
        {
            Dock = DockStyle.Bottom, Height = 70, TextAlign = ContentAlignment.MiddleCenter,
            Font = new Font("Segoe UI", 16)
        };
        _priceLabel = new Label
        {
            Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleCenter,
            Font = new Font("Segoe UI", 96, FontStyle.Bold), ForeColor = Green
        };
        // Ат бойынша іздеу нәтижелерінің тізімі (сол жақта, қажет кезде ғана көрінеді)
        _nameList = new ListBox
        {
            Dock = DockStyle.Left, Width = 440, Font = new Font("Segoe UI", 14),
            Visible = false, IntegralHeight = false
        };
        _nameList.SelectedIndexChanged += NameList_Selected;
        _resultPanel.Controls.Add(_nameList);
        _resultPanel.Controls.Add(_nameLabel);
        _resultPanel.Controls.Add(_infoLabel);
        _resultPanel.Controls.Add(_priceLabel);
        _resultPanel.Resize += (s, e) => FitPrice();
        root.Controls.Add(_resultPanel, 0, 2);

        // --- Күй жолағы
        var status = new Panel { Dock = DockStyle.Fill, BackColor = Color.White, Padding = new Padding(16, 8, 16, 8) };
        var statusLayout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 3 };
        statusLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 70));
        statusLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 30));
        _statusOnline = MakeStatus();
        _statusCount = MakeStatus();
        _statusStore = MakeStatus();
        _statusSync = MakeStatus();
        _statusLast = MakeStatus();
        _statusLast.ForeColor = Color.DimGray;
        statusLayout.Controls.Add(_statusSync, 0, 0);
        statusLayout.Controls.Add(_statusOnline, 0, 1);
        statusLayout.Controls.Add(_statusStore, 0, 2);
        _syncButton = new Button
        {
            Text = "⟳ Синхронизация", Font = new Font("Segoe UI", 14, FontStyle.Bold),
            BackColor = Green, ForeColor = Color.White, FlatStyle = FlatStyle.Flat,
            Dock = DockStyle.Fill, Height = 60
        };
        _syncButton.FlatAppearance.BorderSize = 0;
        _syncButton.Click += async (s, e) => await DoSync("Қолмен");
        statusLayout.Controls.Add(_syncButton, 1, 0);
        statusLayout.SetRowSpan(_syncButton, 2);
        statusLayout.Controls.Add(_statusCount, 1, 2);
        status.Controls.Add(statusLayout);
        root.Controls.Add(status, 0, 3);

        ShowIdle();
    }

    private Label MakeStatus() => new Label
    {
        Dock = DockStyle.Fill, Font = new Font("Segoe UI", 12), TextAlign = ContentAlignment.MiddleLeft, AutoEllipsis = true
    };

    // ---------- Іздеу ----------

    private void Search_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.KeyCode == Keys.Enter || e.KeyCode == Keys.Return)
        {
            e.SuppressKeyPress = true;
            DoSearch();
        }
    }

    private void DoSearch()
    {
        var code = _search.Text.Trim();
        _search.Clear();
        if (code.Length == 0) { _search.Focus(); return; }
        // Код бойынша іздегенде ат тізімін жасырамыз (карточка толық еніне шығады)
        _nameSearch.Clear();
        _nameList.Visible = false; _nameList.Items.Clear();
        var r = _core.Lookup(code, SearchMode.Any);
        ShowResult(r);
        _clearTimer.Stop(); _clearTimer.Start();
        _search.Focus();
    }

    private void ShowResult(LookupResult r)
    {
        if (!r.Found)
        {
            _nameLabel.Text = "Тауар табылмады";
            _nameLabel.ForeColor = Red;
            _priceLabel.Text = "";
            _infoLabel.Text = $"Код: {r.ScannedCode}  ·  сатушыдан сұраңыз";
            return;
        }
        ShowProduct(r.Product, r.MatchedBy == MatchType.Alias ? r.ScannedCode : null);
    }

    private void ShowProduct(Product p, string aliasScanned)
    {
        _nameLabel.ForeColor = Color.Black;
        _nameLabel.Text = (p.Active ? "" : "⛔ САТЫЛЫМНАН АЛЫНҒАН  ·  ") + p.Name;
        _priceLabel.ForeColor = p.Active ? Green : Color.Gray;
        _priceLabel.Text = AppCore.Money(p.Price);

        string primary = p.Barcodes.Count > 0 ? p.Barcodes[0] : "—";
        string aliases = p.Aliases.Count > 0 ? string.Join(", ", p.Aliases) : "—";
        string extra = aliasScanned != null ? $"   (доп. код арқылы: {aliasScanned})" : "";
        _infoLabel.Text = $"Штрихкод: {primary}      Доп. код: {aliases}{extra}";
        FitPrice();
    }

    // ---------- Атымен іздеу ----------

    private void NameSearch()
    {
        var q = _nameSearch.Text.Trim();
        if (q.Length < 2)
        {
            _nameList.Visible = false;
            _nameList.Items.Clear();
            return;
        }
        var matches = _core.Store.SearchByName(q, 100);
        _nameList.BeginUpdate();
        _nameList.Items.Clear();
        foreach (var p in matches) _nameList.Items.Add(new NameItem(p));
        _nameList.EndUpdate();
        _nameList.Visible = matches.Count > 0;
        if (matches.Count > 0)
        {
            _clearTimer.Stop();
            _nameList.SelectedIndex = 0;   // бірінші сәйкестіктің бағасын бірден көрсету
        }
        else
        {
            _nameLabel.Text = "Тауар табылмады";
            _nameLabel.ForeColor = Red;
            _priceLabel.Text = "";
            _infoLabel.Text = $"«{q}» деген атаумен тауар жоқ";
        }
    }

    private void NameList_Selected(object sender, EventArgs e)
    {
        if (_nameList.SelectedItem is NameItem item) ShowProduct(item.Product, null);
    }

    private class NameItem
    {
        public readonly Product Product;
        public NameItem(Product p) { Product = p; }
        public override string ToString() =>
            $"{Product.Name}   —   {AppCore.Money(Product.Price)}" + (Product.Active ? "" : "  (алынған)");
    }

    private void ShowIdle()
    {
        if (_nameList != null) { _nameList.Visible = false; _nameList.Items.Clear(); }
        _nameLabel.Text = "";
        _nameLabel.ForeColor = Color.Black;
        _priceLabel.Text = "";
        _infoLabel.Text = "Тауардың штрихкодын сканерлеңіз";
        _infoLabel.ForeColor = Color.DimGray;
    }

    /// <summary>Баға жолға сыймаса, қаріпті кішірейтеді.</summary>
    private void FitPrice()
    {
        if (string.IsNullOrEmpty(_priceLabel.Text)) return;
        int maxW = _priceLabel.Width - 20;
        int maxH = _priceLabel.Height - 10;
        if (maxW < 50 || maxH < 30) return;
        float size = 160;
        while (size > 20)
        {
            using var f = new Font("Segoe UI", size, FontStyle.Bold);
            var sz = TextRenderer.MeasureText(_priceLabel.Text, f);
            if (sz.Width <= maxW && sz.Height <= maxH) break;
            size -= 4;
        }
        _priceLabel.Font = new Font("Segoe UI", size, FontStyle.Bold);
    }

    // ---------- Синхронизация ----------

    private async Task DoSync(string source)
    {
        if (_core.IsSyncing) return;
        if (!_core.IsUmagConfigured)
        {
            if (source == "Қолмен")
                MessageBox.Show("Алдымен Баптауларда UMag-қа кіріп, дүкенді таңдаңыз.", "БЕРЕКЕ",
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        _syncButton.Enabled = false;
        _syncButton.Text = "⟳ Жүктелуде…";
        var log = await _core.RunSyncAsync(source);
        _syncButton.Enabled = true;
        _syncButton.Text = "⟳ Синхронизация";
        UpdateStatus();
        _search.Focus();
    }

    private void UpdateStatus()
    {
        bool online = NetworkInterface.GetIsNetworkAvailable();
        _statusOnline.Text = online ? "● Интернет: бар" : "● Интернет: жоқ (сақталған бағалар)";
        _statusOnline.ForeColor = online ? Green : Red;
        _statusStore.Text = _core.IsUmagConfigured
            ? $"UMag: {_core.Settings.UmagStoreName} (әр сағат сайын жаңарады)"
            : "UMag қосылмаған — Баптауларда кіріңіз";
        _statusStore.ForeColor = _core.IsUmagConfigured ? Color.DimGray : Color.FromArgb(230, 81, 0);
        double last = _core.Settings.LastSyncTime;
        _statusSync.Text = "Соңғы жаңарту: " + (last > 0 ? AppCore.TimeStr(last) : "әлі болған жоқ");
        _statusSync.Font = new Font("Segoe UI", 12, FontStyle.Bold);
        _statusCount.Text = $"Тауар саны: {_core.ProductCount}";
        var logs = _core.Settings.Logs;
        if (logs.Count > 0)
        {
            var l = logs[0];
            _statusLast.Text = (l.Success ? "✓ " : "✗ ") + l.Message;
        }
    }

    private void OpenSettings()
    {
        using var f = new SettingsForm(_core);
        f.ShowDialog(this);
        UpdateStatus();
        _search.Focus();
    }
}
