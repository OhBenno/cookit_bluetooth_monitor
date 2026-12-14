#nullable enable
using System.Globalization;
using System.Runtime.InteropServices.WindowsRuntime;
using Windows.Devices.Bluetooth;
using Windows.Devices.Bluetooth.Advertisement;
using Windows.Devices.Bluetooth.GenericAttributeProfile;

namespace Mw2Monitor;

// ------------------------------------------------------------------ theme
static class Theme
{
    public static readonly Color Bg        = Color.FromArgb(30, 26, 23);     // deep smoky brown
    public static readonly Color Panel     = Color.FromArgb(43, 37, 32);     // card brown
    public static readonly Color PanelEdge = Color.FromArgb(64, 54, 45);
    public static readonly Color Hover     = Color.FromArgb(58, 49, 41);
    public static readonly Color Text      = Color.FromArgb(244, 237, 228);  // warm cream
    public static readonly Color Dim       = Color.FromArgb(158, 143, 127);  // warm grey
    public static readonly Color Accent    = Color.FromArgb(244, 119, 46);   // burnt orange
    public static readonly Color Cyan      = Color.FromArgb(79, 195, 247);
    public static readonly Color Green     = Color.FromArgb(76, 201, 138);
    public static readonly Color Red       = Color.FromArgb(232, 64, 78);    // target red
    public static readonly Color Grid      = Color.FromArgb(56, 48, 41);

    public static Font F(float size, bool bold = false) =>
        new("Segoe UI", size, bold ? FontStyle.Bold : FontStyle.Regular);

    /// <summary>Rounded-rectangle path used for cards and pills.</summary>
    public static System.Drawing.Drawing2D.GraphicsPath RoundRect(Rectangle r, int radius)
    {
        int d = Math.Min(radius * 2, Math.Min(r.Width, r.Height));
        var p = new System.Drawing.Drawing2D.GraphicsPath();
        if (d <= 2) { p.AddRectangle(r); return p; }
        p.AddArc(r.X, r.Y, d, d, 180, 90);
        p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
    }
}

// ------------------------------------------------------------------ gauge
class TempGauge : Control
{
    public double TempC = double.NaN;
    public bool UseF;
    public double? TargetC;

    public TempGauge()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                 ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        BackColor = Theme.Panel;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        int w = Width, h = Height;
        int d = Math.Min(w, h) - 20;
        if (d < 60) return;
        var rect = new Rectangle((w - d) / 2, (h - d) / 2, d, d);

        double lo = UseF ? 32 : 0, hi = UseF ? 212 : 100;
        double start = 135, sweep = 270;

        using (var p = new System.Drawing.Pen(Theme.Grid, 10))
            g.DrawArc(p, rect, (float)start, (float)sweep);

        void Zone(double a, double b, Color c)
        {
            double f0 = (a - lo) / (hi - lo), f1 = (b - lo) / (hi - lo);
            if (f1 <= 0 || f0 >= 1) return;
            f0 = Math.Max(0, f0); f1 = Math.Min(1, f1);
            using var p = new System.Drawing.Pen(c, 10);
            g.DrawArc(p, rect, (float)(start + f0 * sweep), (float)((f1 - f0) * sweep));
        }
        Zone(lo, UseF ? 140 : 60, Color.FromArgb(94, 79, 66));   // muted smoke
        Zone(UseF ? 140 : 60, UseF ? 180 : 82, Theme.Accent);    // cooking orange
        Zone(UseF ? 180 : 82, hi, Theme.Red);                    // pull-it red

        using var tickPen = new System.Drawing.Pen(Theme.Dim, 1);
        using var brush = new SolidBrush(Theme.Dim);
        var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
        double step = UseF ? 30 : 20;
        for (double v = Math.Ceiling(lo / step) * step; v <= hi; v += step)
        {
            double a = (start + (v - lo) / (hi - lo) * sweep) * Math.PI / 180;
            double cx = rect.X + rect.Width / 2.0, cy = rect.Y + rect.Height / 2.0;
            double r1 = d / 2.0 - 8, r2 = d / 2.0 - 15;
            g.DrawLine(tickPen, (float)(cx + r1 * Math.Cos(a)), (float)(cy + r1 * Math.Sin(a)),
                                   (float)(cx + r2 * Math.Cos(a)), (float)(cy + r2 * Math.Sin(a)));
            double rt = d / 2.0 - 26;
            g.DrawString(v.ToString("0"), Font, brush,
                (float)(cx + rt * Math.Cos(a)), (float)(cy + rt * Math.Sin(a)), sf);
        }

        if (TargetC is double tc)
        {
            double tv = UseF ? tc * 9 / 5 + 32 : tc;
            if (tv >= lo && tv <= hi)
            {
                double a = (start + (tv - lo) / (hi - lo) * sweep) * Math.PI / 180;
                double cx = rect.X + rect.Width / 2.0, cy = rect.Y + rect.Height / 2.0;
                using var pen = new System.Drawing.Pen(Theme.Red, 3);
                g.DrawLine(pen, (float)(cx + (d / 2.0 - 3) * Math.Cos(a)), (float)(cy + (d / 2.0 - 3) * Math.Sin(a)),
                               (float)(cx + (d / 2.0 - 13) * Math.Cos(a)), (float)(cy + (d / 2.0 - 13) * Math.Sin(a)));
            }
        }

        double val = double.IsNaN(TempC) ? lo : (UseF ? TempC * 9 / 5 + 32 : TempC);
        val = Math.Clamp(val, lo, hi);
        {
            double a = (start + (val - lo) / (hi - lo) * sweep) * Math.PI / 180;
            double cx = rect.X + rect.Width / 2.0, cy = rect.Y + rect.Height / 2.0;
            using var pen = new System.Drawing.Pen(Theme.Text, 3);
            g.DrawLine(pen, (float)cx, (float)cy,
                (float)(cx + (d / 2.0 - 16) * Math.Cos(a)),
                (float)(cy + (d / 2.0 - 16) * Math.Sin(a)));
            using var b = new SolidBrush(Theme.Text);
            g.FillEllipse(b, (float)cx - 5, (float)cy - 5, 10, 10);
        }

        string txt = double.IsNaN(TempC) ? "--" : (UseF ? (TempC * 9 / 5 + 32).ToString("0.#") : TempC.ToString("0.#"));
        using var big = Theme.F(Math.Max(13, d / 9), true);
        using var tb = new SolidBrush(Theme.Text);
        var csf = new StringFormat { Alignment = StringAlignment.Center };
        g.DrawString(txt, big, tb, new RectangleF(rect.X, rect.Y + rect.Height / 2 - d / 11, rect.Width, d / 4), csf);
        using var small = Theme.F(Math.Max(8, d / 18));
        using var db = new SolidBrush(Theme.Dim);
        g.DrawString(UseF ? "\u00B0F" : "\u00B0C", small, db,
            new RectangleF(rect.X, rect.Y + rect.Height / 2 + d / 14, rect.Width, d / 8), csf);
    }
}

// ------------------------------------------------------------------ chart
class TempChart : Control
{
    public readonly List<(DateTime T, double C)> Data = new();
    public bool UseF;
    public double? TargetC;
    public int WindowMinutes = 30;   // 0 = show all

    readonly System.Windows.Forms.Timer _tick = new() { Interval = 1000 };

    public TempChart()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                 ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        BackColor = Theme.Bg;
        Font = Theme.F(8);
        _tick.Tick += (_, _) => Invalidate();
        _tick.Start();
    }

    public void Add(double tempC)
    {
        Data.Add((DateTime.Now, tempC));
        if (Data.Count > 200000) Data.RemoveAt(0);
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        g.Clear(Theme.Bg);
        int mL = 52, mR = 14, mT = 26, mB = 30;
        var plot = new Rectangle(mL, mT, Math.Max(10, Width - mL - mR), Math.Max(10, Height - mT - mB));

        using var titleFont = Theme.F(10, true);
        using var dimB = new SolidBrush(Theme.Dim);
        g.DrawString("Temperature \u2014 live", titleFont, new SolidBrush(Theme.Text), mL, 6);
        string winTxt = WindowMinutes == 0 ? "window: all" : $"window: last {WindowMinutes} min";
        var wsf = new StringFormat { Alignment = StringAlignment.Far };
        g.DrawString(winTxt, Font, dimB, plot.Right - winTxt.Length * 2, 8, wsf);

        var pts = Data;
        using (var border = new System.Drawing.Pen(Theme.PanelEdge, 1))
            g.DrawRectangle(border, plot);
        if (pts.Count == 0)
        {
            g.DrawString("No data yet \u2014 waiting for the probe\u2026", Theme.F(11), dimB,
                new PointF(plot.X + 12, plot.Y + plot.Height / 2));
            return;
        }

        DateTime t1 = pts[^1].T;
        DateTime t0 = WindowMinutes == 0 ? pts[0].T : t1.AddMinutes(-WindowMinutes);
        if (t0 >= t1) t0 = t1.AddMinutes(-1);

        var visible = pts.FindAll(p => p.T >= t0);
        if (visible.Count < 2) visible = pts.TakeLast(2).ToList();
        double cMin = double.MaxValue, cMax = double.MinValue;
        foreach (var p in visible) { cMin = Math.Min(cMin, p.C); cMax = Math.Max(cMax, p.C); }
        if (TargetC is double tc) { cMin = Math.Min(cMin, tc); cMax = Math.Max(cMax, tc); }
        double pad = Math.Max(2, (cMax - cMin) * 0.15);
        cMin -= pad; cMax += pad;

        double ToDisp(double c) => UseF ? c * 9 / 5 + 32 : c;
        float Y(double c) => plot.Bottom - (float)((ToDisp(c) - ToDisp(cMin)) / (ToDisp(cMax) - ToDisp(cMin)) * plot.Height);
        float X(DateTime t) => plot.X + (float)((t - t0).TotalSeconds / (t1 - t0).TotalSeconds * plot.Width);

        using var gridPen = new System.Drawing.Pen(Theme.Grid, 1);
        double dLo = ToDisp(cMin), dHi = ToDisp(cMax);
        double ystep = UseF ? 10 : 5;
        while ((dHi - dLo) / ystep > 10) ystep *= 2;
        var ysf = new StringFormat { Alignment = StringAlignment.Far, LineAlignment = StringAlignment.Center };
        for (double v = Math.Ceiling(dLo / ystep) * ystep; v <= dHi; v += ystep)
        {
            float yy = plot.Bottom - (float)((v - dLo) / (dHi - dLo) * plot.Height);
            g.DrawLine(gridPen, plot.X, (int)yy, plot.Right, (int)yy);
            g.DrawString(v.ToString("0"), Font, dimB, new RectangleF(plot.X - 42, yy - 8, 34, 16), ysf);
        }

        double spanMin = (t1 - t0).TotalMinutes;
        double xstepMin = spanMin <= 6 ? 1 : spanMin <= 15 ? 2 : spanMin <= 40 ? 5 : spanMin <= 120 ? 15 : 30;
        var xsf = new StringFormat { Alignment = StringAlignment.Center };
        var tcur = new DateTime(t0.Year, t0.Month, t0.Day, t0.Hour, t0.Minute, 0)
                       .AddMinutes(Math.Floor(t0.Minute / xstepMin) * xstepMin);
        while (tcur <= t1)
        {
            if (tcur >= t0)
            {
                int xx = (int)X(tcur);
                g.DrawLine(gridPen, xx, plot.Y, xx, plot.Bottom);
                g.DrawString(tcur.ToString("HH:mm"), Font, dimB, new RectangleF(xx - 25, plot.Bottom + 6, 50, 16), xsf);
            }
            tcur = tcur.AddMinutes(xstepMin);
        }

        g.DrawString(UseF ? "\u00B0F" : "\u00B0C", Theme.F(8, true), dimB, 8, plot.Y - 2);

        if (TargetC is double tgt && tgt >= cMin && tgt <= cMax)
        {
            using var tp = new System.Drawing.Pen(Theme.Red, 1.5f)
            { DashStyle = System.Drawing.Drawing2D.DashStyle.Dash };
            int yy = (int)Y(tgt);
            g.DrawLine(tp, plot.X, yy, plot.Right, yy);
            g.DrawString($"remove at {ToDisp(tgt):0.#}\u00B0{(UseF ? "F" : "C")}", Theme.F(8, true),
                new SolidBrush(Theme.Red), plot.X + 6, yy - 18);
        }

        var path = new System.Drawing.Drawing2D.GraphicsPath();
        bool first = true;
        int stride = Math.Max(1, visible.Count / Math.Max(200, plot.Width * 2));
        for (int i = 0; i < visible.Count; i += stride)
        {
            var (t, c) = visible[i];
            if (t < t0) continue;
            var pt = new PointF(X(t), Y(c));
            if (first) { path.StartFigure(); path.AddLine(pt, pt); first = false; }
            else path.AddLine(path.GetLastPoint(), pt);
        }
        using (var pen = new System.Drawing.Pen(Theme.Accent, 2))
            g.DrawPath(pen, path);

        var (lt, lc) = pts[^1];
        string badge = $"{ToDisp(lc):0.#}\u00B0{(UseF ? "F" : "C")}";
        using var bf = Theme.F(12, true);
        var sz = g.MeasureString(badge, bf);
        var bgr = new RectangleF(plot.Right - sz.Width - 18, plot.Y + 6, sz.Width + 12, sz.Height + 6);
        using (var bb = new SolidBrush(Color.FromArgb(170, Theme.Panel)))
            g.FillRectangle(bb, bgr);
        g.DrawString(badge, bf, new SolidBrush(Theme.Accent), bgr.X + 6, bgr.Y + 3);

    }
}

// ------------------------------------------------------------------ BLE
class BleProbe
{
    public event Action<int, double, double, int, byte[]>? Reading;   // raw, auxC, battPct, statusByte, frame
    public event Action<string>? Status;
    public event Action<bool>? Connected;

    BluetoothLEDevice? _device;
    readonly List<GattCharacteristic> _subs = new();
    public bool IsConnected => _device?.ConnectionStatus == BluetoothConnectionStatus.Connected;

    public static BluetoothLEAdvertisementWatcher StartWatcher(Action<ulong, string> onDevice)
    {
        var watcher = new BluetoothLEAdvertisementWatcher
        {
            ScanningMode = BluetoothLEScanningMode.Active
        };
        watcher.Received += (_, e) =>
        {
            string? name = e.Advertisement.LocalName;
            if (!string.IsNullOrEmpty(name)) onDevice(e.BluetoothAddress, name);
        };
        watcher.Start();
        return watcher;
    }

    /// <summary>Returns number of notify channels subscribed; throws on failure.</summary>
    public async Task<int> ConnectAsync(ulong address)
    {
        Status?.Invoke("Connecting\u2026");
        var device = await BluetoothLEDevice.FromBluetoothAddressAsync(address);
        if (device == null) throw new Exception("device not found (out of range?)");

        _device = device;
        device.ConnectionStatusChanged += (_, _) =>
        {
            bool up = _device != null && _device.ConnectionStatus == BluetoothConnectionStatus.Connected;
            Connected?.Invoke(up);
            Status?.Invoke(up ? "Connected" : "Disconnected");
        };

        var res = await device.GetGattServicesAsync();
        if (res.Status != GattCommunicationStatus.Success)
            throw new Exception($"GATT discovery failed: {res.Status}");

        int n = 0;
        foreach (var svc in res.Services)
        {
            var chRes = await svc.GetCharacteristicsAsync();
            if (chRes.Status != GattCommunicationStatus.Success) continue;
            foreach (var ch in chRes.Characteristics)
            {
                if ((ch.CharacteristicProperties & (GattCharacteristicProperties.Notify | GattCharacteristicProperties.Indicate)) == 0)
                    continue;
                try
                {
                    await ch.WriteClientCharacteristicConfigurationDescriptorAsync(
                        GattClientCharacteristicConfigurationDescriptorValue.Notify);
                    ch.ValueChanged += (_, e) =>
                    {
                        try
                        {
                            byte[] data = e.CharacteristicValue.ToArray();
                            if (data.Length >= 8 && data[0] == 0x0A && data[1] != 0 && data[1] == 0x34)
                            {
                                int raw = (data[2] << 8) | data[3];                   // tip raw16
                                // data[4..5]: aux thermal channel - inverse-tracks tip temp (17.1 at room, ~10.3 at 224F).
                                // Verified by the 13:06 probe-removal curve in probe_log_20261214_125210.csv. NOT a battery.
                                double aux = ((data[4] << 8) | data[5]) / 100.0;
                                // data[6..7]: battery gauge - quantized 10%/level, % = raw/25.6 clipped to 0..100.
                                // Fits: 2440-2696=95-105% (charged), 2184/1928=85/75% (midday), 1672=65%, 1416=55%.
                                double battPct = Math.Clamp(((data[6] << 8) | data[7]) / 25.6, 0, 100);
                                int status = data.Length >= 14 ? data[13] : -1;       // status byte (constantly 0x50=80, not battery)
                                Reading?.Invoke(raw, aux, battPct, status, data);
                            }
                        }
                        catch { /* transient */ }
                    };
                    _subs.Add(ch);
                    n++;
                }
                catch { /* may not accept notify */ }
            }
        }
        if (n == 0) throw new Exception("connected but no notify channels found");
        Connected?.Invoke(true);
        return n;
    }

    public void Disconnect()
    {
        try { _device?.Dispose(); } catch { }
        _device = null;
        _subs.Clear();
    }
}

// ------------------------------------------------------------------ main form
class MainForm : Form
{
    // calibration 2026-12-14 (baseline: reference oven probe @ 225.0F):
    //   oven-air plateau 107.22C (225.0F) @ raw 298.3  +  room air 22.0C @ raw 1267
    //   (previous fit read 213.3F in this same 225F air)
    // previous 2026-12-13 fit — rolling boil 100.0C @ raw 307 + room 22.0C @ raw 1267:
    //   CalA = -0.08125, CalB = 124.94   (kept for revert)
    const double CalA = -0.087976, CalB = 133.465;

    static readonly string ConfigFile = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "MW2Monitor", "last_device.txt");

    bool _useF, _alarmOn, _alarmFired, _ledOn, _connecting;
    ulong _lastAddr;               // remembered device for auto-reconnect
    string _lastDevName = "";
    bool _userDisconnect, _reconnecting;

    readonly BleProbe _ble = new();
    readonly Dictionary<ulong, string> _found = new();   // address -> name
    StreamWriter? _csv;

    // widgets
    Label _bigTemp = null!, _subInfo = null!, _status = null!, _devLabel = null!;
    Label _minLbl = null!, _maxLbl = null!, _avgLbl = null!, _cntLbl = null!;
    Panel _led = null!, _alarmLed = null!;
    TempGauge _gauge = null!;
    TempChart _chart = null!;
    ListBox _devices = null!;
    Button _scanBtn = null!, _connBtn = null!, _unitBtn = null!;
    NumericUpDown _target = null!;
    CheckBox _alarmChk = null!, _csvChk = null!;
    ComboBox _meat = null!, _done = null!;
    Label _removeLbl = null!, _estLbl = null!;
    readonly List<(DateTime T, double F)> _ramp = new();   // rolling 10-min tip-F window for the estimator
    TextBox _log = null!;
    readonly List<double> _all = new();
    double _min = double.MaxValue, _max = double.MinValue, _sum;
    readonly System.Windows.Forms.Timer _blink = new() { Interval = 400 };

    public static MainForm? Instance;

    public MainForm()
    {
        Instance = this;
        Text = "CookIt Bluetooth Monitor";
        Size = new Size(1300, 840);
        MinimumSize = new Size(1180, 790);
        StartPosition = FormStartPosition.CenterScreen;
        BackColor = Theme.Bg;
        Font = Theme.F(9);

        BuildUi();

        _ble.Reading += OnReading;
        _ble.Status += s => Ui(() => _status.Text = s);
        _ble.Connected += up => Ui(() =>
        {
            DrawLed(_led, up ? Theme.Green : Theme.Red);
            _connBtn.Enabled = !up && !_connecting;
            _scanBtn.Enabled = !up;
            if (up) { _connecting = false; _userDisconnect = false; }
            else if (!_userDisconnect && _lastAddr != 0)
                ReconnectLoopAsync();   // link dropped mid-session -> auto-retry
        });
        _blink.Tick += (_, _) =>
        {
            _ledOn = !_ledOn;
            DrawLed(_alarmLed, _alarmFired && _ledOn ? Theme.Red : Theme.PanelEdge);
        };

        Shown += (_, _) => AutoConnect();
    }

    static void Ui(Action a) => Instance?.BeginInvoke(a);

    // ------------------------------------------------------------- layout
    Panel Section(string title, out Panel content)
    {
        var box = new Panel
        {
            Dock = DockStyle.Fill, BackColor = Theme.Panel,
            Margin = new Padding(6, 5, 4, 5), Padding = new Padding(12, 4, 12, 10)
        };
        void Round() { if (box.Width > 24 && box.Height > 24) box.Region = new Region(Theme.RoundRect(new Rectangle(0, 0, box.Width, box.Height), 12)); }
        box.Resize += (_, _) => Round();
        box.Layout += (_, _) => Round();
        var tlp = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1 };
        tlp.RowStyles.Add(new RowStyle(SizeType.Absolute, 26));
        tlp.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        var head = new Label
        {
            Text = title.ToUpperInvariant(), Dock = DockStyle.Fill,
            ForeColor = Theme.Dim, Font = Theme.F(8.5f, true),
            TextAlign = ContentAlignment.BottomLeft
        };
        var body = new Panel { Dock = DockStyle.Fill };
        tlp.Controls.Add(head, 0, 0);
        tlp.Controls.Add(body, 0, 1);
        box.Controls.Add(tlp);
        content = body;
        return box;
    }

    static TableLayoutPanel Grid(int cols, params RowStyle[] rows)
    {
        var t = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = cols, RowCount = rows.Length };
        for (int i = 0; i < cols; i++)
            t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f / cols));
        foreach (var r in rows) t.RowStyles.Add(r);
        return t;
    }

    void BuildUi()
    {
        var root = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 3, RowCount = 2 };
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 300));
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 290));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 56));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        Controls.Add(root);

        // ================= top bar
        var top = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Panel };
        var title = new Label
        {
            Text = "CookIt Bluetooth Monitor", Font = Theme.F(14, true),
            ForeColor = Theme.Text, AutoSize = true, Location = new Point(16, 15)
        };
        _led = MakeLed(); _led.Location = new Point(240, 20);
        _status = new Label
        {
            Text = "Starting\u2026", ForeColor = Theme.Dim, AutoSize = true,
            Font = Theme.F(9.5f), Location = new Point(268, 21)
        };
        _unitBtn = new Button
        {
            Text = "\u00B0C", Width = 64, Height = 34, FlatStyle = FlatStyle.Flat,
            ForeColor = Theme.Accent, BackColor = Theme.Bg, Font = Theme.F(11, true),
            Anchor = AnchorStyles.Top | AnchorStyles.Right
        };
        _unitBtn.FlatAppearance.BorderColor = Theme.PanelEdge;
        _unitBtn.Click += (_, _) => ToggleUnit();
        top.Controls.AddRange(new Control[] { title, _led, _status, _unitBtn });
        top.Resize += (_, _) => _unitBtn.Location = new Point(top.Width - 80, 11);
        root.Controls.Add(top, 0, 0);
        root.SetColumnSpan(top, 3);

        // ================= left column
        var left = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1 };
        left.RowStyles.Add(new RowStyle(SizeType.Absolute, 214));   // probe readout
        left.RowStyles.Add(new RowStyle(SizeType.Percent, 100));    // gauge (absorbs slack)
        left.RowStyles.Add(new RowStyle(SizeType.Absolute, 190));   // cook plan
        root.Controls.Add(left, 0, 1);

        // -- probe readout
        var probeBox = Section("Probe", out var probeBody);
        var pGrid = Grid(1,
            new RowStyle(SizeType.Absolute, 84),
            new RowStyle(SizeType.Absolute, 24),
            new RowStyle(SizeType.Percent, 100));
        _bigTemp = new Label
        {
            Text = "--", Font = Theme.F(42, true), ForeColor = Theme.Text,
            Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleCenter
        };
        _subInfo = new Label
        {
            Text = "raw -----", ForeColor = Theme.Dim, Dock = DockStyle.Fill,
            Font = new Font("Consolas", 9), TextAlign = ContentAlignment.MiddleCenter
        };
        var stats = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 4, RowCount = 2 };
        for (int i = 0; i < 4; i++) stats.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 25));
        stats.RowStyles.Add(new RowStyle(SizeType.Absolute, 16));
        stats.RowStyles.Add(new RowStyle(SizeType.Absolute, 24));
        stats.Controls.Add(Cap("MIN"), 0, 0); stats.Controls.Add(Cap("MAX"), 1, 0);
        stats.Controls.Add(Cap("AVG"), 2, 0); stats.Controls.Add(Cap("READINGS"), 3, 0);
        _minLbl = Val(); _maxLbl = Val(); _avgLbl = Val(); _cntLbl = Val();
        stats.Controls.Add(_minLbl, 0, 1); stats.Controls.Add(_maxLbl, 1, 1);
        stats.Controls.Add(_avgLbl, 2, 1); stats.Controls.Add(_cntLbl, 3, 1);
        pGrid.Controls.Add(_bigTemp, 0, 0);
        pGrid.Controls.Add(_subInfo, 0, 1);
        pGrid.Controls.Add(stats, 0, 2);
        probeBody.Controls.Add(pGrid);
        left.Controls.Add(probeBox, 0, 0);

        // -- gauge
        var gaugeBox = Section("Gauge", out var gaugeBody);
        _gauge = new TempGauge { Dock = DockStyle.Fill };
        gaugeBody.Controls.Add(_gauge);
        left.Controls.Add(gaugeBox, 0, 1);

        // -- cook plan (meat + desired finish + estimator)
        var planBox = Section("Cook plan", out var planBody);
        var pg = Grid(1,
            new RowStyle(SizeType.Absolute, 30),
            new RowStyle(SizeType.Absolute, 30),
            new RowStyle(SizeType.Absolute, 24),
            new RowStyle(SizeType.Absolute, 26),
            new RowStyle(SizeType.Absolute, 36));

        var mRow = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1 };
        mRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 50));
        mRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        mRow.Controls.Add(FieldCap("Meat"), 0, 0);
        _meat = MkCombo();
        mRow.Controls.Add(_meat, 1, 0);

        var dRow = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1 };
        dRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 50));
        dRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        dRow.Controls.Add(FieldCap("Done"), 0, 0);
        _done = MkCombo();
        dRow.Controls.Add(_done, 1, 0);

        _removeLbl = new Label
        {
            Text = "Remove at \u2014", ForeColor = Theme.Red, Dock = DockStyle.Fill,
            Font = Theme.F(10, true), TextAlign = ContentAlignment.MiddleLeft,
            Margin = new Padding(3, 2, 0, 0)
        };
        _estLbl = new Label
        {
            Text = "Est. time \u2014", ForeColor = Theme.Dim, Dock = DockStyle.Fill,
            Font = Theme.F(9), TextAlign = ContentAlignment.MiddleLeft,
            Margin = new Padding(3, 0, 0, 0)
        };

        var aRow = new FlowLayoutPanel { Dock = DockStyle.Fill };
        _alarmChk = new CheckBox { Text = "alarm", ForeColor = Theme.Text, AutoSize = true, Margin = new Padding(0, 8, 4, 0) };
        _target = new NumericUpDown
        {
            Minimum = 0, Maximum = 300, Value = 74, Width = 64, DecimalPlaces = 1,
            BackColor = Theme.Bg, ForeColor = Theme.Text, BorderStyle = BorderStyle.FixedSingle,
            Margin = new Padding(0, 4, 8, 0)
        };
        _alarmLed = MakeLed(); _alarmLed.Margin = new Padding(6, 6, 8, 0);
        var armBtn = MkBtn("Arm", ArmTarget);
        armBtn.Height = 28;
        aRow.Controls.AddRange(new Control[] { _alarmChk, _target, _alarmLed, armBtn });

        pg.Controls.Add(mRow, 0, 0);
        pg.Controls.Add(dRow, 0, 1);
        pg.Controls.Add(_removeLbl, 0, 2);
        pg.Controls.Add(_estLbl, 0, 3);
        pg.Controls.Add(aRow, 0, 4);
        planBody.Controls.Add(pg);
        left.Controls.Add(planBox, 0, 2);

        foreach (var pr in Presets) _meat.Items.Add(pr.Name);
        _meat.SelectedIndexChanged += (_, _) => MeatChanged();
        _done.SelectedIndexChanged += (_, _) => DoneChanged();
        _meat.SelectedIndex = 1;   // default: St. Louis-Style Ribs


        // ================= centre: chart
        var centre = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1 };
        centre.RowStyles.Add(new RowStyle(SizeType.Absolute, 38));
        centre.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        root.Controls.Add(centre, 1, 1);

        var winRow = new FlowLayoutPanel { Dock = DockStyle.Fill, Margin = new Padding(6, 4, 2, 0) };
        foreach (var (txt, mins) in new[] { ("5 min", 5), ("30 min", 30), ("2 h", 120), ("All", 0) })
        {
            int m = mins;
            var b = MkBtn(txt, () => { _chart.WindowMinutes = m; _chart.Invalidate(); });
            b.Width = 70; b.Height = 28;
            winRow.Controls.Add(b);
        }
        centre.Controls.Add(winRow, 0, 0);
        _chart = new TempChart { Dock = DockStyle.Fill, Margin = new Padding(6, 2, 2, 4) };
        centre.Controls.Add(_chart, 0, 1);

        // ================= right column
        var right = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1 };
        right.RowStyles.Add(new RowStyle(SizeType.Absolute, 260));
        right.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        root.Controls.Add(right, 2, 1);

        var connBox = Section("Connection", out var connBody);
        var cGrid = Grid(1,
            new RowStyle(SizeType.Percent, 100),
            new RowStyle(SizeType.Absolute, 36),
            new RowStyle(SizeType.Absolute, 20));
        _devices = new ListBox
        {
            Dock = DockStyle.Fill, BackColor = Theme.Bg, ForeColor = Theme.Text,
            BorderStyle = BorderStyle.FixedSingle, Font = Theme.F(9), IntegralHeight = false
        };
        _devices.DoubleClick += (_, _) => DoConnect();
        _devices.SelectedIndexChanged += (_, _) =>
            _connBtn.Enabled = _devices.SelectedItem is DeviceItem && !_connecting;
        var btnRow = new FlowLayoutPanel { Dock = DockStyle.Fill };
        _scanBtn = MkBtn("Scan", () => DoScan());
        _connBtn = MkBtn("Connect", () => DoConnect());
        _connBtn.Enabled = false;
        var discBtn = MkBtn("Disconnect", () => { _userDisconnect = true; _ble.Disconnect(); });
        foreach (var b in new[] { _scanBtn, _connBtn, discBtn }) { b.Height = 28; btnRow.Controls.Add(b); }
        _devLabel = new Label
        {
            Text = "auto-connects to MW2 on startup", ForeColor = Theme.Dim,
            Dock = DockStyle.Fill, Font = Theme.F(8), TextAlign = ContentAlignment.MiddleCenter
        };
        cGrid.Controls.Add(_devices, 0, 0);
        cGrid.Controls.Add(btnRow, 0, 1);
        cGrid.Controls.Add(_devLabel, 0, 2);
        connBody.Controls.Add(cGrid);
        right.Controls.Add(connBox, 0, 0);

        var logBox = Section("Event log", out var logBody);
        var lGrid = Grid(1, new RowStyle(SizeType.Percent, 100), new RowStyle(SizeType.Absolute, 34));
        _log = new TextBox
        {
            Dock = DockStyle.Fill, Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical,
            BackColor = Theme.Bg, ForeColor = Theme.Dim, BorderStyle = BorderStyle.FixedSingle, Font = Theme.F(8)
        };
        var csvRow = new FlowLayoutPanel { Dock = DockStyle.Fill };
        _csvChk = new CheckBox { Text = "log to CSV", ForeColor = Theme.Text, AutoSize = true, Margin = new Padding(0, 6, 8, 0) };
        var openBtn = MkBtn("Log folder", () =>
            System.Diagnostics.Process.Start("explorer.exe", AppContext.BaseDirectory));
        openBtn.Height = 28;
        csvRow.Controls.AddRange(new Control[] { _csvChk, openBtn });
        lGrid.Controls.Add(_log, 0, 0);
        lGrid.Controls.Add(csvRow, 0, 1);
        logBody.Controls.Add(lGrid);
        right.Controls.Add(logBox, 0, 1);

        _blink.Start();
        Log("ready \u2014 keeping the phone app disconnected (probe allows one connection).");
    }

    static Label Cap(string s) => new()
    {
        Text = s, ForeColor = Theme.Dim, Font = Theme.F(7.5f, true),
        AutoSize = true, Margin = new Padding(4, 2, 0, 0)
    };

    static Label Val() => new()
    {
        Text = "\u2014", ForeColor = Theme.Text, Font = Theme.F(10, true),
        AutoSize = true, Margin = new Padding(4, 2, 0, 0)
    };

    Button MkBtn(string text, Action onClick)
    {
        var b = new Button
        {
            Text = text, Width = 82, Height = 28, FlatStyle = FlatStyle.Flat,
            BackColor = Theme.Bg, ForeColor = Theme.Text, Font = Theme.F(9),
            Margin = new Padding(0, 2, 4, 0)
        };
        b.FlatAppearance.BorderColor = Theme.PanelEdge;
        b.FlatAppearance.BorderSize = 1;
        b.FlatAppearance.MouseOverBackColor = Theme.Hover;
        b.FlatAppearance.MouseDownBackColor = Theme.PanelEdge;
        b.Resize += (_, _) => { if (b.Width > 28 && b.Height > 28) b.Region = new Region(Theme.RoundRect(new Rectangle(0, 0, b.Width, b.Height), 14)); };
        b.Click += (_, _) => onClick();
        return b;
    }

    static Label FieldCap(string s) => new()
    {
        Text = s, ForeColor = Theme.Dim, Font = Theme.F(8.5f, true),
        Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft, Margin = new Padding(0, 0, 6, 0)
    };

    static ComboBox MkCombo()
    {
        var c = new ComboBox
        {
            DropDownStyle = ComboBoxStyle.DropDownList,
            BackColor = Theme.Bg, ForeColor = Theme.Text, Font = Theme.F(9),
            Margin = new Padding(0, 3, 0, 3), FlatStyle = FlatStyle.Flat
        };
        c.FlatAppearance.BorderColor = Theme.PanelEdge;
        return c;
    }

    sealed record MeatPreset(string Name, (string Label, double TargetF)[] Doneness);

    static readonly MeatPreset[] Presets =
    {
        new("Free cook (manual)",   new[] { ("manual \u2014 set target below", -1.0) }),
        new("St. Louis-Style Ribs", new[] { ("Tender (195\u00B0F)", 195.0), ("Fall-off-bone (203\u00B0F)", 203.0), ("Competition-style (205\u00B0F)", 205.0) }),
        new("Pork Butt / Shoulder", new[] { ("Sliced (190\u00B0F)", 190.0), ("Pulled (200\u00B0F)", 200.0), ("Burnt Ends (205\u00B0F)", 205.0) }),
        new("Beef Brisket",         new[] { ("Sliced (195\u00B0F)", 195.0), ("Pulled (203\u00B0F)", 203.0), ("Competition (205\u00B0F)", 205.0) }),
        new("Beef Rib / Prime Rib", new[] { ("Rare (126\u00B0F)", 126.0), ("Med-Rare (133\u00B0F)", 133.0), ("Medium (143\u00B0F)", 143.0), ("Well (152\u00B0F)", 152.0) }),
        new("Steak (Beef)",         new[] { ("Med-Rare (133\u00B0F)", 133.0), ("Medium (143\u00B0F)", 143.0), ("Med-Well (150\u00B0F)", 150.0) }),
        new("Pork Loin / Chops",    new[] { ("Medium (145\u00B0F)", 145.0), ("Well (152\u00B0F)", 152.0) }),
        new("Chicken (Whole)",      new[] { ("Breast (165\u00B0F)", 165.0), ("Thigh & Legs (175\u00B0F)", 175.0) }),
        new("Turkey",               new[] { ("Breast (165\u00B0F)", 165.0), ("Thigh (175\u00B0F)", 175.0) }),
        new("Lamb",                 new[] { ("Med-Rare (138\u00B0F)", 138.0), ("Medium (145\u00B0F)", 145.0) }),
        new("Fish",                 new[] { ("Flaky (130\u00B0F)", 130.0), ("Well Done (140\u00B0F)", 140.0) }),
        new("Potato / Veg",         new[] { ("Tender (190\u00B0F)", 190.0), ("Baked (205\u00B0F)", 205.0) }),
    };

    void MeatChanged()
    {
        _done.Items.Clear();
        if (_meat.SelectedItem is not MeatPreset pr) return;
        foreach (var d in pr.Doneness) _done.Items.Add(d.Label);
        _done.SelectedIndex = pr.Name.StartsWith("Free cook") ? 0 : Math.Min(1, _done.Items.Count - 1);
    }

    void DoneChanged()
    {
        if (_meat.SelectedItem is not MeatPreset pr || _done.SelectedIndex < 0) return;
        var (label, tF) = pr.Doneness[_done.SelectedIndex];
        if (tF < 0) { Log("manual cook \u2014 set target with the spinner"); UpdatePlan(null); return; }
        _target.Value = (decimal)Math.Round((tF - 32) * 5 / 9, 1);
        _alarmChk.Checked = true;
        ArmTarget();
        Log($"cook plan: {pr.Name} \u2014 {label}");
        UpdatePlan(null);
    }

    void ArmTarget()
    {
        _alarmOn = _alarmChk.Checked;
        _gauge.TargetC = _chart.TargetC = _alarmOn ? (double)_target.Value : null;
        _alarmFired = false;
        if (!_alarmOn) { _blink.Stop(); DrawLed(_alarmLed, Theme.PanelEdge); }
        Log(_alarmOn ? $"alarm armed at {Disp((double)_target.Value):0.#}\u00B0{(_useF ? "F" : "C")}" : "alarm disarmed");
        _gauge.Invalidate(); _chart.Invalidate();
        UpdatePlan(null);
    }

    /// <summary>Removes-at label + minutes-to-target estimate from the recent ramp rate.</summary>
    void UpdatePlan(double? tempF)
    {
        if (_removeLbl == null || _estLbl == null) return;
        double tC = (double)_target.Value;
        string u = _useF ? "F" : "C";
        _removeLbl.Text = $"Remove at {Disp(tC):0.#}\u00B0{u}";
        if (tempF is not double tf) { _estLbl.Text = "Est. time \u2014 (waiting for readings)"; return; }
        double tF = tC * 9 / 5 + 32;
        double slope = 0;
        if (_ramp.Count >= 2)
        {
            double mins = (_ramp[^1].T - _ramp[0].T).TotalMinutes;
            if (mins > 0.5) slope = (_ramp[^1].F - _ramp[0].F) / mins;
        }
        string rampTxt = $"{(slope >= 0 ? "+" : "")}{slope:0.##}\u00B0{u}/min";
        if (_alarmChk.Checked && tf >= tF)
        {
            _estLbl.Text = $"DONE \u2014 pull it now   \u00B7   ramp {rampTxt}";
            _estLbl.ForeColor = Theme.Red;
        }
        else if (slope < 0.1)
        {
            _estLbl.Text = $"Est. \u2014 (ramp {rampTxt})";
            _estLbl.ForeColor = Theme.Dim;
        }
        else
        {
            double mins = (tF - tf) / slope;
            string m = mins > 999 ? "999+" : ((int)Math.Round(mins)).ToString();
            _estLbl.Text = $"Est. time {m} min   \u00B7   ramp {rampTxt}";
            _estLbl.ForeColor = Theme.Accent;
        }
    }

    void DrawLed(Panel p, Color c)
    {
        p.Tag = c;
        p.Invalidate();
        using var gr = Graphics.FromHwnd(p.Handle);
        gr.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        using (var bg = new SolidBrush(Theme.Panel)) gr.FillRectangle(bg, 0, 0, p.Width, p.Height);
        using var b = new SolidBrush(c);
        int d = Math.Min(p.Width, p.Height) - 6;
        gr.FillEllipse(b, (p.Width - d) / 2, (p.Height - d) / 2, d, d);
    }

    Panel MakeLed()
    {
        var p = new Panel { Size = new Size(18, 18), BackColor = Theme.Panel };
        p.Paint += (_, e) =>
        {
            Color c = p.Tag is Color cc ? cc : Theme.PanelEdge;
            using var b = new SolidBrush(c);
            e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            e.Graphics.FillEllipse(b, 3, 3, p.Width - 6, p.Height - 6);
        };
        return p;
    }

    // ------------------------------------------------------------- auto-connect
    async void AutoConnect()
    {
        _userDisconnect = false;
        _status.Text = "Auto-connecting\u2026";

        // 1) try the last successful address first (instant, no scan)
        if (File.Exists(ConfigFile))
        {
            try
            {
                string[] parts = (await File.ReadAllTextAsync(ConfigFile)).Split('|');
                ulong addr = ulong.Parse(parts[0], NumberStyles.HexNumber);
                if (await TryConnectAsync(addr, parts.Length > 1 ? parts[1] : "saved device"))
                    return;
            }
            catch { /* bad config -> fall through to scan */ }
        }

        // 2) scan for an MW2 device for up to 10 s
        _status.Text = "Looking for MW2 probe\u2026";
        var found = new TaskCompletionSource<(ulong Addr, string Name)>();
        BluetoothLEAdvertisementWatcher? watcher = null;
        try
        {
            watcher = BleProbe.StartWatcher((addr, name) =>
            {
                if (name.Contains("MW2", StringComparison.OrdinalIgnoreCase))
                    found.TrySetResult((addr, name));
                else
                {
                    lock (_found) _found[addr] = name;
                    BeginInvoke(() => RefreshDeviceList());
                }
            });
            var winner = await Task.WhenAny(found.Task, Task.Delay(10000));
            if (winner == found.Task)
            {
                var (addr, name) = found.Task.Result;
                await TryConnectAsync(addr, name);
                return;
            }
        }
        catch (Exception ex) { Log($"scan failed: {ex.Message}"); }
        finally { try { watcher?.Stop(); } catch { } }

        _status.Text = "Probe not found \u2014 press Scan";
        Log("auto-connect failed: no MW2 seen in 10 s. Is the probe awake / phone app disconnected?");
    }

    async Task<bool> TryConnectAsync(ulong addr, string name)
    {
        if (_connecting) return false;
        _connecting = true;
        _status.Text = $"Connecting to {name}\u2026";
        Log($"connecting to {name} \u2026");
        try
        {
            int n = await _ble.ConnectAsync(addr);
            _devLabel.Text = name;
            _connBtn.Enabled = false;
            _scanBtn.Enabled = false;
            _status.Text = $"Connected \u2014 {n} channel(s)";
            _devLabel.InvokeIfNeeded(() => { });
            _lastAddr = addr; _lastDevName = name;
            Log($"connected ({n} channel(s)); saved for next start");
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(ConfigFile)!);
                File.WriteAllText(ConfigFile, $"{addr:X12}|{name}");
            }
            catch { }
            // also show it in the list
            lock (_found) _found[addr] = name;
            BeginInvoke(() => { RefreshDeviceList(); _devices.SelectedItem = _devices.Items.Cast<DeviceItem>().FirstOrDefault(i => i.Addr == addr); });
            return true;
        }
        catch (Exception ex)
        {
            _connecting = false;
            Log($"connect to {name} failed: {ex.Message}");
            _status.Text = "Not connected \u2014 press Scan";
            _ble.Disconnect();
            return false;
        }
    }

    /// <summary>Retries the last connection with growing backoff while the link stays down.</summary>
    async void ReconnectLoopAsync()
    {
        if (_reconnecting) return;
        _reconnecting = true;
        int attempt = 0;
        try
        {
            while (!_userDisconnect && _lastAddr != 0)
            {
                attempt++;
                int wait = Math.Min(attempt * 4, 15);   // 4 s, 8 s, 12 s… capped at 15 s
                _status.Text = $"Connection lost \u2014 retrying in {wait}s\u2026";
                Log($"link lost \u2014 reconnect attempt {attempt} in {wait}s");
                for (int i = 0; i < wait && !_userDisconnect; i++)
                    await Task.Delay(1000);
                if (_userDisconnect) break;
                try { _ble.Disconnect(); } catch { }     // clear the stale GATT object
                _status.Text = $"Reconnecting to {_lastDevName}\u2026";
                if (await TryConnectAsync(_lastAddr, _lastDevName))
                {
                    Log("reconnected \u2014 back online");
                    break;
                }
            }
        }
        finally { _reconnecting = false; }
    }

    // ------------------------------------------------------------- scanning / manual connect
    async void DoScan()
    {
        _devices.Items.Clear();
        lock (_found) _found.Clear();
        Log("scanning 12 s\u2026");
        _status.Text = "Scanning\u2026";
        try
        {
            var watcher = BleProbe.StartWatcher((addr, name) =>
            {
                lock (_found) _found[addr] = name;
                try { BeginInvoke(() => RefreshDeviceList()); } catch { }
            });
            await Task.Delay(12000);
        }
        catch (Exception ex) { Log($"scan failed: {ex.Message}"); return; }
        Log("scan done");
        // if the MW2 probe showed up, just connect to it \u2014 no select/press needed
        ulong? mw2Addr = null; string mw2Name = null;
        lock (_found)
            foreach (var kv in _found)
                if (kv.Value.Contains("MW2", StringComparison.OrdinalIgnoreCase)) { mw2Addr = kv.Key; mw2Name = kv.Value; break; }
        if (mw2Addr is ulong a)
        {
            _devices.SelectedItem = _devices.Items.Cast<DeviceItem>().FirstOrDefault(i => i.Addr == a);
            await TryConnectAsync(a, mw2Name);
            return;
        }
        _status.Text = _found.Count > 0 ? "Select a device, then Connect" : "No devices found \u2014 is the probe awake?";
    }

    void RefreshDeviceList()
    {
        var sel = (_devices.SelectedItem as DeviceItem)?.Addr;
        _devices.Items.Clear();
        List<(ulong, string)> list;
        lock (_found) list = _found.Select(kv => (kv.Key, kv.Value)).ToList();
        foreach (var (addr, name) in list
                     .OrderByDescending(kv => kv.Item2.Contains("MW2", StringComparison.OrdinalIgnoreCase) ? 1 : 0)
                     .ThenBy(kv => kv.Item2))
        {
            _devices.Items.Add(new DeviceItem($"{name}   {addr:X12}", addr, name));
        }
        if (sel is ulong s)
            _devices.SelectedItem = _devices.Items.Cast<DeviceItem>().FirstOrDefault(i => i.Addr == s);
    }

    sealed record DeviceItem(string Text, ulong Addr, string Name)
    {
        public override string ToString() => Text;
    }

    async void DoConnect()
    {
        if (_devices.SelectedItem is not DeviceItem item)
        {
            Log("select a device first (double-click connects)");
            return;
        }
        await TryConnectAsync(item.Addr, item.Name);
    }

    void ToggleUnit()
    {
        _useF = !_useF;
        _unitBtn.Text = _useF ? "\u00B0F" : "\u00B0C";
        _gauge.UseF = _useF;
        _chart.UseF = _useF;
        UpdatePlan(null);
        _gauge.Invalidate(); _chart.Invalidate();
        UpdateReadoutLabels();
        Log($"units: {(_useF ? "\u00B0F" : "\u00B0C")}");
    }

    double Disp(double c) => _useF ? c * 9 / 5 + 32 : c;

    void UpdateReadoutLabels()
    {
        string u = _useF ? "\u00B0F" : "\u00B0C";
        if (_all.Count > 0)
        {
            _minLbl.Text = $"{Disp(_min):0.#}{u}";
            _maxLbl.Text = $"{Disp(_max):0.#}{u}";
            _avgLbl.Text = $"{Disp(_sum / _all.Count):0.#}{u}";
        }
        _cntLbl.Text = _all.Count.ToString("N0");
    }

    // ------------------------------------------------------------- readings
    void OnReading(int raw, double aux, double battPct, int status, byte[] frame)
    {
        double tempC = CalA * raw + CalB;
        BeginInvoke(() =>
        {
            _bigTemp.Text = $"{Disp(tempC):0.#}";
            _subInfo.Text = $"raw {raw,5}   bat {battPct,3:0}%   {DateTime.Now:HH:mm:ss}";
            _all.Add(tempC);
            _min = Math.Min(_min, tempC);
            _max = Math.Max(_max, tempC);
            _sum += tempC;
            UpdateReadoutLabels();
            _gauge.TempC = tempC;
            _gauge.Invalidate();
            _chart.Add(tempC);

            // estimator feed: rolling 10-min ramp window
            _ramp.Add((DateTime.Now, tempC * 9 / 5 + 32));
            while (_ramp.Count > 2 && _ramp[0].T < DateTime.Now.AddMinutes(-10)) _ramp.RemoveAt(0);
            UpdatePlan(tempC * 9 / 5 + 32);

            if (_csvChk.Checked && _csv == null) StartCsv();
            _csv?.WriteLine($"{DateTime.Now:yyyy-MM-dd HH:mm:ss},{raw},{battPct:0.0},{aux:0.00},{status},{tempC:0.00},{tempC * 9 / 5 + 32:0.00}");

            if (_alarmOn && !_alarmFired && tempC >= (double)_target.Value)
            {
                _alarmFired = true;
                Log($"*** TARGET {Disp((double)_target.Value):0.#}\u00B0{(_useF ? "F" : "C")} REACHED ***");
                System.Media.SystemSounds.Exclamation.Play();
                Task.Run(async () =>
                {
                    for (int i = 0; i < 6 && _alarmFired; i++)
                    {
                        Console.Beep(1200, 250);
                        await Task.Delay(350);
                    }
                });
            }
        });
    }

    void StartCsv()
    {
        try
        {
            string path = Path.Combine(AppContext.BaseDirectory,
                $"probe_log_{DateTime.Now:yyyyMMdd_HHmmss}.csv");
            _csv = new StreamWriter(path) { AutoFlush = true };
            _csv.WriteLine("time,raw,batt_pct,aux,status_byte,temp_c,temp_f");
            Log($"logging to {Path.GetFileName(path)}");
        }
        catch (Exception ex) { Log($"CSV failed: {ex.Message}"); _csvChk.Checked = false; }
    }

    void Log(string msg)
    {
        if (_log.InvokeRequired) { _log.BeginInvoke(() => Log(msg)); return; }
        _log.AppendText($"[{DateTime.Now:HH:mm:ss}] {msg}\r\n");
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        _userDisconnect = true;
        _csv?.Dispose();
        _ble.Disconnect();
        base.OnFormClosed(e);
    }
}

// tiny helper used above
static class UiExt
{
    public static void InvokeIfNeeded(this Control c, Action a) { try { c.BeginInvoke(a); } catch { } }
}

// ------------------------------------------------------------------ entry
static class Program
{
    [STAThread]
    static void Main()
    {
        ApplicationConfiguration.Initialize();

        // crash logging: any unhandled exception goes to crash.log instead of vanishing
        var crashLog = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "MW2Monitor", "crash.log");
        try { Directory.CreateDirectory(Path.GetDirectoryName(crashLog)!); } catch { }
        void Crash(string src, Exception ex) =>
            File.AppendAllText(crashLog,
                $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] {src}: {ex}\r\n\r\n");
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
        Application.ThreadException += (_, e) => { try { Crash("UI thread", e.Exception); } catch { } };
        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
        { try { Crash("AppDomain", e.ExceptionObject as Exception ?? new Exception(e.ExceptionObject?.ToString() ?? "unknown")); } catch { } };
        TaskScheduler.UnobservedTaskException += (_, e) =>
        { try { Crash("Background task", e.Exception); } catch { } e.SetObserved(); };

        Application.Run(new MainForm());
    }
}
