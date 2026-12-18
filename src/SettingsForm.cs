namespace Bereke;

public class SettingsForm : Form
{
    static readonly Color Green = Color.FromArgb(11, 110, 79);
    static readonly Color Red = Color.FromArgb(198, 40, 40);

    private readonly AppCore _core;
    private readonly Panel _umagPanel;
    private TextBox _phone, _password, _pin;
    private ComboBox _storeCombo;
    private Button _storeSelectBtn;
    private Label _umagError;
    private TextBox _logBox;

    public SettingsForm(AppCore core)
    {
        _core = core;
        Text = "Баптаулар";
        Size = new Size(760, 720);
        StartPosition = FormStartPosition.CenterParent;
        BackColor = Color.White;
        Font = new Font("Segoe UI", 12);

        var scroll = new Panel { Dock = DockStyle.Fill, AutoScroll = true, Padding = new Padding(20) };
        Controls.Add(scroll);

        var layout = new FlowLayoutPanel
        {
            FlowDirection = FlowDirection.TopDown, WrapContents = false,
            AutoSize = true, Width = 690, Dock = DockStyle.Top
        };
        scroll.Controls.Add(layout);

        layout.Controls.Add(Section("1. UMag-пен онлайн синхронизация"));
        _umagPanel = new Panel { Width = 690, AutoSize = true };
        layout.Controls.Add(_umagPanel);
        BuildUmagPanel();

        layout.Controls.Add(Section("2. Әкімші PIN-коды"));
        _pin = new TextBox { Width = 300, UseSystemPasswordChar = true, Font = new Font("Segoe UI", 14) };
        layout.Controls.Add(Hint("Жаңа PIN (бос қалдырсаңыз — өшеді):"));
        var pinRow = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.LeftToRight };
        pinRow.Controls.Add(_pin);
        var pinSave = Btn("Сақтау", 110);
        pinSave.Click += (s, e) => { _core.Settings.AdminPin = _pin.Text.Trim(); _pin.Clear();
            MessageBox.Show("PIN сақталды", "БЕРЕКЕ"); };
        pinRow.Controls.Add(pinSave);
        layout.Controls.Add(pinRow);

        layout.Controls.Add(Section("3. Синхронизация журналы"));
        _logBox = new TextBox
        {
            Multiline = true, ReadOnly = true, Width = 690, Height = 200,
            ScrollBars = ScrollBars.Vertical, Font = new Font("Consolas", 10), BackColor = Color.FromArgb(248, 248, 248)
        };
        layout.Controls.Add(_logBox);

        Shown += (s, e) => { if (!CheckPin()) Close(); RefreshLog(); };
    }

    private bool CheckPin()
    {
        var pin = _core.Settings.AdminPin;
        if (string.IsNullOrEmpty(pin)) return true;
        var entered = InputBox("Әкімші PIN-коды", "PIN-кодты енгізіңіз:", true);
        return entered == pin;
    }

    private void BuildUmagPanel()
    {
        _umagPanel.Controls.Clear();
        var col = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoSize = true, Width = 690 };
        _umagPanel.Controls.Add(col);

        if (_core.IsUmagConfigured)
        {
            col.Controls.Add(new Label
            {
                Text = $"✓ UMag қосылған\nАккаунт: +{_core.Settings.UmagPhone}\nДүкен: {_core.Settings.UmagStoreName}",
                AutoSize = true, ForeColor = Green, Font = new Font("Segoe UI", 13, FontStyle.Bold)
            });
            var row = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.LeftToRight };
            var syncBtn = Btn("Қазір синхрондау", 200);
            syncBtn.Click += async (s, e) => { await _core.RunSyncAsync("Қолмен"); RefreshLog(); };
            var outBtn = Btn("Аккаунттан шығу", 200); outBtn.BackColor = Red;
            outBtn.Click += (s, e) => { _core.Settings.ClearUmag(); BuildUmagPanel(); };
            row.Controls.Add(syncBtn); row.Controls.Add(outBtn);
            col.Controls.Add(row);
            return;
        }

        col.Controls.Add(Hint("UMag телефоны мен құпиясөзін енгізіп, дүкенді таңдаңыз.\nДеректер тек осы компьютерде шифрланып сақталады."));
        _phone = new TextBox { Width = 360, Font = new Font("Segoe UI", 14), Text = _core.Settings.UmagPhone };
        _password = new TextBox { Width = 360, UseSystemPasswordChar = true, Font = new Font("Segoe UI", 14) };
        col.Controls.Add(Hint("Телефон (мысалы 77011234567):"));
        col.Controls.Add(_phone);
        col.Controls.Add(Hint("UMag құпиясөзі:"));
        col.Controls.Add(_password);

        var loginBtn = Btn("UMag-қа кіру", 200);
        loginBtn.Click += async (s, e) => await DoLogin(loginBtn);
        col.Controls.Add(loginBtn);

        _umagError = new Label { AutoSize = true, ForeColor = Red, Font = new Font("Segoe UI", 11) };
        col.Controls.Add(_umagError);

        _storeCombo = new ComboBox { Width = 360, DropDownStyle = ComboBoxStyle.DropDownList, Font = new Font("Segoe UI", 13), Visible = false };
        _storeSelectBtn = Btn("Дүкенді таңдау", 200); _storeSelectBtn.Visible = false;
        _storeSelectBtn.Click += async (s, e) =>
        {
            if (_storeCombo.SelectedItem is UmagStoreItem item)
            {
                _core.UmagSelectStore(item.Store);
                await _core.RunSyncAsync("Қолмен");
                BuildUmagPanel(); RefreshLog();
            }
        };
        col.Controls.Add(_storeCombo);
        col.Controls.Add(_storeSelectBtn);
    }

    private async Task DoLogin(Button loginBtn)
    {
        _umagError.Text = "";
        loginBtn.Enabled = false; loginBtn.Text = "Кіруде…";
        try
        {
            var stores = await _core.UmagLoginAsync(_phone.Text.Trim(), _password.Text);
            if (stores.Count == 0) { _umagError.Text = "Аккаунтта дүкен табылмады"; }
            else if (stores.Count == 1)
            {
                _core.UmagSelectStore(stores[0]);
                await _core.RunSyncAsync("Қолмен");
                BuildUmagPanel(); RefreshLog();
            }
            else
            {
                _storeCombo.Items.Clear();
                foreach (var st in stores) _storeCombo.Items.Add(new UmagStoreItem(st));
                _storeCombo.SelectedIndex = 0;
                _storeCombo.Visible = true; _storeSelectBtn.Visible = true;
            }
        }
        catch (Exception ex)
        {
            _umagError.Text = "Қате: " + ex.Message;
        }
        finally { loginBtn.Enabled = true; loginBtn.Text = "UMag-қа кіру"; }
    }

    private void RefreshLog()
    {
        var sb = new System.Text.StringBuilder();
        foreach (var l in _core.Settings.Logs)
        {
            sb.AppendLine($"{(l.Success ? "✓" : "✗")} {AppCore.TimeStr(l.Time)} · {l.Source}");
            sb.AppendLine(l.Success
                ? $"    барлығы {l.Total} · жаңа {l.Added} · өзгерген {l.Updated} · алынған {l.Removed}"
                : $"    {l.Message}");
        }
        if (_logBox != null) _logBox.Text = sb.ToString();
    }

    private class UmagStoreItem
    {
        public UmagStore Store;
        public UmagStoreItem(UmagStore s) { Store = s; }
        public override string ToString() => Store.Name;
    }

    // ---------- Көмекші ----------

    private static Label Section(string text) => new Label
    {
        Text = text, AutoSize = true, Font = new Font("Segoe UI", 15, FontStyle.Bold),
        ForeColor = Color.FromArgb(8, 76, 55), Margin = new Padding(0, 16, 0, 6)
    };
    private static Label Hint(string text) => new Label
    {
        Text = text, AutoSize = true, ForeColor = Color.DimGray, Margin = new Padding(0, 6, 0, 2)
    };
    private static Button Btn(string text, int w)
    {
        var b = new Button
        {
            Text = text, Width = w, Height = 44, Font = new Font("Segoe UI", 12, FontStyle.Bold),
            BackColor = Green, ForeColor = Color.White, FlatStyle = FlatStyle.Flat, Margin = new Padding(0, 8, 8, 0)
        };
        b.FlatAppearance.BorderSize = 0;
        return b;
    }

    private static string InputBox(string title, string prompt, bool password)
    {
        using var form = new Form
        {
            Text = title, Size = new Size(380, 200), StartPosition = FormStartPosition.CenterParent,
            FormBorderStyle = FormBorderStyle.FixedDialog, MaximizeBox = false, MinimizeBox = false
        };
        var lbl = new Label { Text = prompt, Left = 16, Top = 16, Width = 330, Font = new Font("Segoe UI", 12) };
        var txt = new TextBox { Left = 16, Top = 50, Width = 330, UseSystemPasswordChar = password, Font = new Font("Segoe UI", 14) };
        var ok = new Button { Text = "OK", DialogResult = DialogResult.OK, Left = 180, Top = 100, Width = 80 };
        var cancel = new Button { Text = "Болдырмау", DialogResult = DialogResult.Cancel, Left = 266, Top = 100, Width = 80 };
        form.Controls.AddRange(new Control[] { lbl, txt, ok, cancel });
        form.AcceptButton = ok; form.CancelButton = cancel;
        return form.ShowDialog() == DialogResult.OK ? txt.Text.Trim() : null;
    }
}
