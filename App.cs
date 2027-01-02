using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Net;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Microsoft.Win32;

[assembly: AssemblyTitle("BULY")]
[assembly: AssemblyProduct("BULY")]
[assembly: AssemblyVersion(Tuner.Updater.Version + ".0.0")]
[assembly: AssemblyDescription("Unofficial game launcher and tuner")]

namespace Tuner {

static class Program {
	[DllImport("user32.dll")] static extern bool SetProcessDPIAware();
	public static bool Fresh; // right after an update
	[STAThread]
	static void Main(string[] args) {
		if (args.Length > 0 && args[0] == "--tidy") { MainForm.TidyQuietly(); return; } // started by the installer
		try { SetProcessDPIAware(); } catch { }
		bool first;
		using (var gate = new System.Threading.Mutex(true, "Local\\NHL27Tuner", out first)) {
			if (!first && (args.Length == 0 || args[0] != "--updated" || !Wait(gate))) return;
			Application.EnableVisualStyles();
			Application.SetCompatibleTextRenderingDefault(false);
			Fresh = args.Length > 0 && args[0] == "--updated";
			Application.Run(new MainForm());
		}
	}
	// After an update wait a moment until the old version closes.
	static bool Wait(System.Threading.Mutex gate) { try { return gate.WaitOne(15000); } catch (System.Threading.AbandonedMutexException) { return true; } }
}

// The heading font is inside the app. If it does not load, Segoe UI stays.
static class Wide {
	[DllImport("gdi32.dll")] static extern IntPtr AddFontMemResourceEx(IntPtr data, int size, IntPtr reserved, out int count);
	static readonly System.Drawing.Text.PrivateFontCollection fonts = new System.Drawing.Text.PrivateFontCollection();
	static readonly FontFamily family = Load();
	static FontFamily Load() {
		try {
			foreach (var name in new[] { "BulyWide-Bold.ttf", "BulyWide-BoldItalic.ttf" }) using (var x = typeof(Wide).Assembly.GetManifestResourceStream(name)) {
				if (x == null) return null;
				var data = new byte[x.Length]; x.Read(data, 0, data.Length); var memory = Marshal.AllocCoTaskMem(data.Length); Marshal.Copy(data, 0, memory, data.Length); // the memory has to stay
				fonts.AddMemoryFont(memory, data.Length); int count; AddFontMemResourceEx(memory, data.Length, IntPtr.Zero, out count);
			}
			return fonts.Families.FirstOrDefault();
		} catch { return null; }
	}
	public static Font Make(float px, FontStyle style, float plain) { try { if (family != null) return new Font(family, px, style, GraphicsUnit.Pixel); } catch { } return new Font("Segoe UI", plain, style, GraphicsUnit.Pixel); }
}

// What PC this is. Read only, every item may be missing.
static class Pc {
	[StructLayout(LayoutKind.Sequential)]
	class Memory { public uint Length = 64, Load; public ulong Ram, FreeRam, Commit, FreeCommit, Virtual, FreeVirtual, Extended; }
	[DllImport("kernel32.dll")] static extern bool GlobalMemoryStatusEx([In, Out] Memory memory);
	[DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr window);
	[DllImport("user32.dll")] static extern int ReleaseDC(IntPtr window, IntPtr dc);
	[DllImport("gdi32.dll")] static extern int GetDeviceCaps(IntPtr dc, int index);
	public static string Gpu = "", Driver = "", Cpu = "";
	public static double Vram, Ram, Commit;
	public static int Hz, MaxHz;
	public static DateTime? DriverDate; public static bool Saver; public static string Os = "";
	[DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool EnumDisplaySettingsW(string device, int mode, IntPtr data);
	public static bool? Hags;
	[DllImport("winmm.dll")] static extern int waveOutGetNumDevs();
	[DllImport("winmm.dll", CharSet = CharSet.Unicode)] static extern int waveOutGetDevCapsW(IntPtr id, byte[] caps, int size);
	// Over USB a DualSense shows up in Windows as a sound device. The name is in its description from byte 8, 32 characters.
	public static bool PadSpeaker() {
		try { for (int i = 0; i < waveOutGetNumDevs(); i++) { var b = new byte[84]; if (waveOutGetDevCapsW((IntPtr)i, b, 84) != 0) continue; var name = System.Text.Encoding.Unicode.GetString(b, 8, 64); if (name.Contains("DualSense") || name.Contains("Wireless Contr")) return true; } } catch { }
		return false;
	}
	public static bool Runtime = true;
	static object Reg(string path, string name) { using (var key = Registry.LocalMachine.OpenSubKey(path)) return key == null ? null : key.GetValue(name); }
	// What Windows really uses. The registry has a value only after someone changed the switch by hand.
	[StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)] struct Adapter { [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Name; public uint Handle, Low; public int High; public uint Source; }
	[StructLayout(LayoutKind.Sequential)] struct Question { public uint Handle; public int Type; public IntPtr Data; public uint Size; }
	[DllImport("gdi32.dll")] static extern int D3DKMTOpenAdapterFromGdiDisplayName(ref Adapter a);
	[DllImport("gdi32.dll")] static extern int D3DKMTQueryAdapterInfo(ref Question q);
	[DllImport("gdi32.dll")] static extern int D3DKMTCloseAdapter(ref uint handle);
	static bool? Scheduling() {
		bool? result = null;
		try {
			foreach (var screen in Screen.AllScreens) {
				var a = new Adapter { Name = screen.DeviceName }; if (D3DKMTOpenAdapterFromGdiDisplayName(ref a) != 0) continue;
				var data = Marshal.AllocHGlobal(4);
				try {
					Marshal.WriteInt32(data, 0); var q = new Question { Handle = a.Handle, Type = 70, Data = data, Size = 4 }; // KMTQAITYPE_WDDM_2_7_CAPS, bit 1 = on
					if (D3DKMTQueryAdapterInfo(ref q) == 0) { bool on = (Marshal.ReadInt32(data) & 2) != 0; if (on) return true; result = false; }
				} finally { Marshal.FreeHGlobal(data); D3DKMTCloseAdapter(ref a.Handle); }
			}
		} catch { }
		return result;
	}
	public static void Read() {
		try {
			const string Class = @"SYSTEM\CurrentControlSet\Control\Class\{4d36e968-e325-11ce-bfc1-08002be10318}";
			using (var cards = Registry.LocalMachine.OpenSubKey(Class)) {
				if (cards != null) foreach (var name in cards.GetSubKeyNames().Where(n => n.Length == 4 && n.All(char.IsDigit))) {
					try {
						var size = Reg(Class + "\\" + name, "HardwareInformation.qwMemorySize");
						double gb = size == null ? 0 : Convert.ToInt64(size) / 1073741824.0;
						if (gb <= Vram) continue;
						Vram = gb; Gpu = Convert.ToString(Reg(Class + "\\" + name, "DriverDesc")).Replace("NVIDIA GeForce ", "").Replace("AMD Radeon ", "");
						var v = Convert.ToString(Reg(Class + "\\" + name, "DriverVersion"));
						DateTime date; if (DateTime.TryParseExact(Convert.ToString(Reg(Class + "\\" + name, "DriverDate")), "M-d-yyyy", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out date)) DriverDate = date;
						var digits = v.Replace(".", ""); // 32.0.16.2147 = NVIDIA 621.47
						Driver = Gpu.Contains("RTX") || Gpu.Contains("GTX") ? digits.Substring(digits.Length - 5, 3) + "." + digits.Substring(digits.Length - 2) : v;
					} catch { }
				}
			}
		} catch { }
		try {
			var data = Marshal.AllocHGlobal(220); // DEVMODEW: width 172, height 176, refresh rate 184
			try {
				for (int i = 0; i < 220; i++) Marshal.WriteByte(data, i, 0);
				Marshal.WriteInt16(data, 68, 220);
				if (EnumDisplaySettingsW(null, -1, data)) {
					int w = Marshal.ReadInt32(data, 172), h = Marshal.ReadInt32(data, 176); Core.ScreenHeight = h; MaxHz = Marshal.ReadInt32(data, 184);
					for (int i = 0; i < 2000 && EnumDisplaySettingsW(null, i, data); i++) if (Marshal.ReadInt32(data, 172) == w && Marshal.ReadInt32(data, 176) == h) MaxHz = Math.Max(MaxHz, Marshal.ReadInt32(data, 184));
				}
			} finally { Marshal.FreeHGlobal(data); }
		} catch { }
		try { Saver = Convert.ToString(Reg(@"SYSTEM\CurrentControlSet\Control\Power\User\PowerSchemes", "ActivePowerScheme")).ToLowerInvariant() == "a1841308-3541-4fab-bc81-f71556f20b4a"; } catch { }
		try { var number = Convert.ToInt32(Reg(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion", "CurrentBuildNumber")); Os = (number >= 22000 ? "Windows 11" : "Windows 10") + " · " + number; } catch { }
		try { Cpu = Convert.ToString(Reg(@"HARDWARE\DESCRIPTION\System\CentralProcessor\0", "ProcessorNameString")).Trim(); } catch { }
		try { var mode = Reg(@"SYSTEM\CurrentControlSet\Control\GraphicsDrivers", "HwSchMode"); Hags = Scheduling() ?? (mode != null ? Convert.ToInt32(mode) == 2 : (bool?)null); } catch { }
		try { var m = new Memory(); if (GlobalMemoryStatusEx(m)) { Ram = m.Ram / 1073741824.0; Commit = m.Commit / 1073741824.0; } } catch { }
		try { var dc = GetDC(IntPtr.Zero); Hz = GetDeviceCaps(dc, 116); ReleaseDC(IntPtr.Zero, dc); } catch { }
		try { if (Environment.OSVersion.Platform == PlatformID.Win32NT) Runtime = File.Exists(Path.Combine(Environment.SystemDirectory, "vcruntime140_1.dll")) && File.Exists(Path.Combine(Environment.SystemDirectory, "msvcp140.dll")); } catch { }
		Core.VramGb = Vram; Core.GpuName = Gpu;
	}
}

class Zone { public Rectangle Box; public Action Click; public string Id; public bool Body; }

class MainForm : Form {
	[DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr SendMessage(IntPtr window, int message, IntPtr wide, string text);
	static readonly Color Back = Color.FromArgb(12, 11, 10), Card = Color.FromArgb(20, 18, 17), Field = Color.FromArgb(31, 28, 26),
		Line = Color.FromArgb(48, 44, 41), Ink = Color.FromArgb(246, 242, 238), Soft = Color.FromArgb(168, 160, 152),
		Dim = Color.FromArgb(84, 77, 72), Hot = Color.FromArgb(255, 122, 26), Hot2 = Color.FromArgb(255, 154, 76), Warn = Color.FromArgb(255, 196, 92);
	const int W = 1180, Top = 140, SideX = 804, Strip = 28; int H = 780, Foot = 696; // a taller window gets more rows

	float s, begin; int ox, oy; // scale, and where the content starts in the window
	Font logo, nav, h1, h2, body, bold, small, big, play, tile, mono;
	readonly List<Zone> zones = new List<Zone>();
	readonly Dictionary<string, int> rows = new Dictionary<string, int>();
	// Black window frame: Windows 11 takes an exact colour, Windows 10 at least a dark frame.
	[DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr window, int what, ref int value, int size);
	static void Dark(Form f) {
		Action<int, int> set = (what, value) => { try { DwmSetWindowAttribute(f.Handle, what, ref value, 4); } catch { } };
		int back = Back.R | Back.G << 8 | Back.B << 16, edge = Line.R | Line.G << 8 | Line.B << 16, soft = Dim.R | Dim.G << 8 | Dim.B << 16;
		set(19, 1); set(20, 1); set(35, back); set(36, soft); set(34, edge);
	}
	protected override void OnHandleCreated(EventArgs e) {
		base.OnHandleCreated(e); if (InGame) return;
		Dark(this); try { var m = new Margins { Bottom = 1 }; DwmExtendFrameIntoClientArea(Handle, ref m); } catch { } // keeps the shadow
		SetWindowPos(Handle, IntPtr.Zero, 0, 0, 0, 0, 0x37); // the frame is counted again
	}
	void MakeIcon() {
		try {
			int n = 64; using (var bmp = new Bitmap(n, n)) {
				using (var g = Graphics.FromImage(bmp)) {
					g.SmoothingMode = SmoothingMode.AntiAlias; float k = n / 42f;
					using (var path = Round(new Rectangle(0, 0, n - 1, n - 1), 15)) using (var b = new SolidBrush(Hot)) g.FillPath(b, path);
					using (var pen = new Pen(Back, 4.6f * k) { StartCap = LineCap.Round, EndCap = LineCap.Round }) { g.DrawLine(pen, 9 * k, 11 * k, 17 * k, 31 * k); g.DrawLine(pen, 33 * k, 11 * k, 25 * k, 31 * k); }
					using (var b = new SolidBrush(Back)) g.FillEllipse(b, 15 * k, 10 * k, 12 * k, 7 * k);
				}
				Icon = Icon.FromHandle(bmp.GetHicon());
			}
		} catch { }
	}
	const string Invite = "https://discord.gg/f944x5NzYt"; string cueNow;
	readonly Timer timer = new Timer { Interval = 3000 };
	readonly TextBox search = new TextBox();
	Dictionary<string, string> v = Core.Defaults(), disk = Core.Defaults();
	readonly Dictionary<string, string> def = Core.Defaults();
	string hover, root, build, message = "", selected = "upscaler", page = "set";
	bool bad, onlyChanged, menu, dragging, unlocker;
	int scroll, content;
	LastRun run;
	Shaders shaders;
	Process game;
	DateTime began;
	readonly Hud hud;
	readonly MainForm host; // set = this is the F10 menu in the game
	bool killed, sure; string started; bool again; DateTime closing; DateTime? resume;
	bool InGame { get { return host != null; } }
	public string Root { get { return root; } }
	public string Started { get { return started; } } // the frame generation the game really runs with
	public string Option(string id) { return disk[id]; }
	long cache;
	string[] backups = new string[0];
	string tab = "Health", chip = "All"; Part[] parts = Parts.List(); bool padNeeded, verifying, sending, follow = true, preparing; int logScroll, picked = -1; long logSize = -1; List<Entry> log = new List<Entry>(), lines = new List<Entry>(); DateTime? prepared;
	DateTime? stamp;

	static string StatePath { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "NHL27-Tuner.txt"); } }

	public MainForm() : this(null) { }
	public MainForm(MainForm host) {
		this.host = host;
		using (var g = CreateGraphics()) s = Math.Max(1f, g.DpiX / 96f);
		var area = Screen.PrimaryScreen.WorkingArea; // the window has to fit on a small laptop too
		s = Math.Min(s, Math.Min(area.Width / (float)(W + 16), area.Height / (float)(H + Strip + 12)));
		var forced = Environment.GetEnvironmentVariable("TUNER_SCALE");
		if (forced != null) s = float.Parse(forced, System.Globalization.CultureInfo.InvariantCulture);
		begin = s; MakeFonts();
		Text = "BULY";
		AutoScaleMode = AutoScaleMode.None;
		if (host == null) { oy = P(Strip); FormBorderStyle = FormBorderStyle.Sizable; StartPosition = FormStartPosition.Manual; var size = new Size(P(W), P(H) + oy); Bounds = new Rectangle(area.X + (area.Width - size.Width) / 2, area.Y + (area.Height - size.Height) / 2, size.Width, size.Height); MinimumSize = new Size(P(W * .72f), P((H + Strip) * .72f)); }
		BackColor = Back;
		KeyPreview = true;
		SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer, true);
		search.BorderStyle = BorderStyle.None; search.BackColor = Field; search.ForeColor = Ink; search.Font = body;
		PlaceSearch();
		beat.Tick += delegate { Beat(); }; if (!InGame) beat.Start();
		untold.Tick += delegate { untold.Stop(); told = null; Invalidate(); };
		search.TextChanged += delegate { if (page == "sys") Filter(); else { scroll = 0; page = "set"; } Invalidate(); };
		search.TabStop = false;
		Controls.Add(search);
		try { SendMessage(search.Handle, 0x1501, (IntPtr)1, "Find a setting"); } catch { } // grey hint in an empty box
		ActiveControl = null;
		if (!InGame) { Pc.Read(); MakeIcon(); foreach (var old in new[] { "BULY.exe.old", Updater.OldName + ".old" }) try { File.Delete(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, old)); } catch { } }
		if (InGame) {
			root = host.root; FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; TopMost = true; StartPosition = FormStartPosition.Manual; Text = "BULY in-game settings"; search.Visible = false;
			ClientSize = new Size(P(W), P(H));
			return;
		}
		normal = Bounds; Fit(); LoadWindow();
		root = FindRoot();
		Reload();
		hud = new Hud(begin, this);
		timer.Tick += delegate { Watch(); };
		timer.Start();
	}
	void MakeFonts() {
		var bi = FontStyle.Bold | FontStyle.Italic;
		logo = D(25, bi, 31); nav = D(15.5f, bi, 20); h1 = D(19, FontStyle.Bold, 23); h2 = D(13.5f, FontStyle.Bold, 16); body = F(16, FontStyle.Regular);
		bold = F(15, FontStyle.Bold); small = F(13.5f, FontStyle.Regular); big = F(40, FontStyle.Bold); play = D(21, bi, 27); tile = D(13.5f, bi, 16.5f); mono = new Font("Consolas", 13.5f * s, FontStyle.Regular, GraphicsUnit.Pixel);
	}
	void PlaceSearch() { search.SetBounds(ox + P(846), oy + P(101), P(256), P(24)); }

	// --- the window: our own top edge, any size, full screen ---
	[StructLayout(LayoutKind.Sequential)] struct Margins { public int Left, Right, Top, Bottom; }
	[DllImport("dwmapi.dll")] static extern int DwmExtendFrameIntoClientArea(IntPtr window, ref Margins margins);
	[DllImport("user32.dll")] static extern int GetSystemMetrics(int what);
	[DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr window, IntPtr after, int x, int y, int w, int h, int flags);
	bool full, sizing, kept, wasMax; Rectangle normal; FormWindowState was; // normal: the last size of the plain window
	static string WindowPath { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "BULY-window.txt"); } }
	// Everything grows with the window. What is left at the sides belongs to the background.
	void Fit() {
		if (InGame || WindowState == FormWindowState.Minimized) return;
		int w = ClientSize.Width, h = ClientSize.Height; if (w < 100 || h < 100) return;
		float now = Math.Max(.5f, Math.Min(w / (float)W, h / (float)(780 + Strip)));
		if (Math.Abs(now - s) > .0005f) { var old = new[] { logo, nav, h1, h2, body, bold, small, big, play, tile, mono }; s = now; exact.Clear(); MakeFonts(); search.Font = body; foreach (var f in old) f.Dispose(); }
		oy = P(Strip); ox = Math.Max(0, (w - P(W)) / 2); H = Math.Max(780, (int)((h - oy) / s)); Foot = H - 84;
		PlaceSearch(); scroll = Math.Max(0, Math.Min(scroll, Math.Max(0, content - (Foot - Top))));
		if (page == "sys" && tab == "Logs") Filter();
		Invalidate();
	}
	protected override void OnResize(EventArgs e) { base.OnResize(e); if (InGame || search == null || logo == null) return; Fit();
		if (full || WindowState == FormWindowState.Minimized) return;
		if (WindowState == FormWindowState.Maximized) wasMax = true;
		else if (wasMax) { wasMax = false; Back2Normal(); }
	}
	// Windows Forms adds the title bar we don't have to the size when it restores the window.
	void Back2Normal() { if (IsHandleCreated && !normal.IsEmpty) BeginInvoke((Action)delegate { if (!full && WindowState == FormWindowState.Normal) Bounds = normal; }); }
	void Full() {
		if (InGame) return;
		if (!full) { was = WindowState; full = true; if (was == FormWindowState.Normal) normal = Bounds; else WindowState = FormWindowState.Normal; Bounds = Screen.FromControl(this).Bounds; }
		else { full = false; if (!normal.IsEmpty) Bounds = normal; if (was == FormWindowState.Maximized) WindowState = was; else Back2Normal(); }
		Fit();
	}
	void LoadWindow() {
		try {
			var x = File.ReadAllText(WindowPath).Split(' '); int w = int.Parse(x[1]), h = int.Parse(x[2]); var area = Screen.PrimaryScreen.WorkingArea;
			if (w >= MinimumSize.Width && h >= MinimumSize.Height && w <= area.Width && h <= area.Height) Bounds = new Rectangle(area.X + (area.Width - w) / 2, area.Y + (area.Height - h) / 2, w, h); normal = Bounds;
			if (x[0] == "max") WindowState = FormWindowState.Maximized; else if (x[0] == "full") kept = true;
		} catch { }
	}
	void SaveWindow() {
		try { var size = !full && WindowState == FormWindowState.Normal ? Bounds : normal; File.WriteAllText(WindowPath, (full ? "full" : WindowState == FormWindowState.Maximized ? "max" : "window") + " " + size.Width + " " + size.Height); } catch { }
	}
	protected override void WndProc(ref Message m) {
		if (InGame) { base.WndProc(ref m); return; }
		if (m.Msg == 0x83 && m.WParam != IntPtr.Zero) { // the whole window is ours, without the Windows title bar
			if (!full && (GetWindowLong(Handle, -16) & 0x01000000) != 0) { // maximized windows reach over the screen by their frame
				int pad = GetSystemMetrics(92), x = GetSystemMetrics(32) + pad, y = GetSystemMetrics(33) + pad;
				Marshal.WriteInt32(m.LParam, 0, Marshal.ReadInt32(m.LParam, 0) + x); Marshal.WriteInt32(m.LParam, 4, Marshal.ReadInt32(m.LParam, 4) + y);
				Marshal.WriteInt32(m.LParam, 8, Marshal.ReadInt32(m.LParam, 8) - x); Marshal.WriteInt32(m.LParam, 12, Marshal.ReadInt32(m.LParam, 12) - y);
			}
			m.Result = IntPtr.Zero; return;
		}
		if (m.Msg == 0x84) { m.Result = (IntPtr)Edge(PointToClient(new Point((short)((long)m.LParam & 0xFFFF), (short)((long)m.LParam >> 16 & 0xFFFF)))); return; }
		if (m.Msg == 0x86) { m.Result = (IntPtr)1; return; } // or Windows would paint its old title bar
		if (m.Msg == 0xA0 && hover != null) { hover = null; Invalidate(); }
		if (m.Msg == 0x231) sizing = true;
		if (m.Msg == 0x232) { sizing = false; if (!full && WindowState == FormWindowState.Normal) normal = Bounds; Invalidate(); }
		base.WndProc(ref m);
	}
	[DllImport("user32.dll")] static extern int GetWindowLong(IntPtr window, int what);
	int Edge(Point p) { // what Windows should do there: resize, move or nothing
		if (!full && WindowState == FormWindowState.Normal) {
			int d = Math.Max(5, P(6)), x = p.X < d ? 0 : p.X >= ClientSize.Width - d ? 2 : 1, y = p.Y < d ? 0 : p.Y >= ClientSize.Height - d ? 2 : 1;
			if (x != 1 || y != 1) return y == 0 ? 13 + x - (x == 1 ? 2 : x == 2 ? 1 : 0) : y == 2 ? (x == 0 ? 16 : x == 1 ? 15 : 17) : x == 0 ? 10 : 11;
		}
		return !full && p.Y < oy + P(84) && At(p) == null ? 2 : 1;
	}
	// The top edge with the three buttons, drawn last so it works over every card too.
	void TopStrip(Graphics g) {
		if (InGame) return;
		int w = P(44), h = oy, right = ClientSize.Width - ox; var names = new[] { "wmin", "wmax", "wclose" }; bool big2 = full || WindowState == FormWindowState.Maximized;
		for (int i = 0; i < 3; i++) {
			var id = names[i]; var r = new Rectangle(right - (3 - i) * w, -oy, w, h); bool on = hover == id;
			if (on) using (var b = new SolidBrush(i == 2 ? Color.FromArgb(214, 52, 38) : Color.FromArgb(40, 255, 226, 200))) g.FillRectangle(b, r);
			float cx = r.X + r.Width / 2f, cy = r.Y + r.Height / 2f, d = 5.2f * s; var soft = g.SmoothingMode; if (i < 2) g.SmoothingMode = SmoothingMode.None;
			using (var pen = new Pen(on ? Color.White : Covered ? Color.FromArgb(150, 150, 150) : Color.FromArgb(8, 6, 5), Math.Max(2, (float)Math.Round(2 * s))) { StartCap = i == 2 ? LineCap.Round : LineCap.Flat, EndCap = i == 2 ? LineCap.Round : LineCap.Flat }) {
				if (i == 0) g.DrawLine(pen, (int)(cx - d), (int)cy, (int)(cx + d), (int)cy);
				else if (i == 1 && !big2) g.DrawRectangle(pen, (int)(cx - d), (int)(cy - d), (int)(d * 2), (int)(d * 2));
				else if (i == 1) { int k = Math.Max(3, P(3)), a = (int)(d * 2) - k; g.DrawRectangle(pen, (int)(cx - d), (int)(cy - d) + k, a, a); g.DrawLines(pen, new[] { new Point((int)(cx - d) + k, (int)(cy - d) + k), new Point((int)(cx - d) + k, (int)(cy - d)), new Point((int)(cx - d) + k + a, (int)(cy - d)), new Point((int)(cx - d) + k + a, (int)(cy - d) + a), new Point((int)(cx - d) + a, (int)(cy - d) + a) }); }
				else { g.DrawLine(pen, cx - d, cy - d, cx + d, cy + d); g.DrawLine(pen, cx + d, cy - d, cx - d, cy + d); }
			}
			g.SmoothingMode = soft;
			Add(id, r, i == 0 ? (Action)delegate { hover = null; WindowState = FormWindowState.Minimized; } : i == 1 ? (Action)delegate { hover = null; if (full) Full(); else WindowState = WindowState == FormWindowState.Maximized ? FormWindowState.Normal : FormWindowState.Maximized; } : Close);
		}
	}
	Font D(float px, FontStyle style, float plain) { return Wide.Make(px * s, style, plain * s); }
	Font F(float px, FontStyle style) { return new Font("Segoe UI", (float)Math.Ceiling(px * s - .01f), style, GraphicsUnit.Pixel); } // whole pixels, so measuring and drawing agree
	int P(float x) { return (int)Math.Round(x * s); }
	Rectangle R(float x, float y, float w, float h) { return new Rectangle(P(x), P(y), P(w), P(h)); }

	// --- state ---
	static string FindRoot() { return new[] { Engine.Home, AppDomain.CurrentDomain.BaseDirectory, SavedRoot(), "C:\\NHL" }.FirstOrDefault(Core.IsFaceoffFolder); }
	public static void TidyQuietly() {
		var found = FindRoot(); if (!Engine.CanTidy(found) || Running("kyty_emulator") || Running("Faceoff")) return;
		try { File.WriteAllText(StatePath, Engine.Tidy(found, Engine.Home)); } catch { } // if it can't be done, everything stays and BULY uses the original folder
	}
	static string SavedRoot() { try { return File.ReadAllLines(StatePath)[0]; } catch { return null; } }
	static bool Running(string name) {
		var all = Process.GetProcessesByName(name);
		foreach (var p in all) p.Dispose();
		return all.Length > 0;
	}
	void Say(string text, bool error) { message = text; bad = error; if (text != "" && !InGame) Journal.Add(root, text); Invalidate(); }
	bool Dirty { get { return v.Any(x => disk[x.Key] != x.Value); } }
	int Changed { get { return v.Count(x => def[x.Key] != x.Value); } }

	void Reload() {
		if (root == null) { Say("Pick the folder with Faceoff.exe.", true); return; }
		try {
			build = Core.SelectedBuild(root);
			Core.LoadLearned(root); disk = Core.Load(root);
			v = new Dictionary<string, string>(disk); past.Clear();
			unlocker = Core.HasUnlocker(root);
			Core.OldNames(root); foreach (var x in new[] { "nhl27-tuner-secret.dat", "nhl27-tuner-webhook.txt", "nhl27-tuner-repo.txt", "nhl27-tuner-token.txt" }) try { File.Delete(Path.Combine(root, x)); } catch { } // addresses and keys of older versions
			ReadRun();
			if (Core.Known == null && !InGame) try { Core.Learn(root, run, disk); } catch { } // a match played earlier
			padNeeded = Report.PadPort(Path.Combine(root, "play_log.txt"));
			backups = Core.Backups(root);
			if (!Running("kyty_emulator")) Journal.Archive(root);
			VerifyParts(); LoadMaps();
		} catch (Exception e) { Say(e.Message, true); }
		Invalidate();
	}
	void ReadRun() {
		var log = Path.Combine(root, "play_log.txt");
		var now = File.Exists(log) ? File.GetLastWriteTimeUtc(log) : DateTime.MinValue;
		if (stamp != now) { run = Core.ReadRun(root); shaders = Core.ReadShaders(root); cache = Core.FolderSize(Path.Combine(root, "_PipelineCache")); stamp = now; try { if (!Running("kyty_emulator")) Journal.Archive(root); } catch { } Invalidate(); }
	}
	void VerifyParts() {
		if (root == null || build == null || verifying) return;
		verifying = true; var fresh = Parts.List(); string r = root, b = build; Invalidate();
		System.Threading.ThreadPool.QueueUserWorkItem(delegate {
			foreach (var p in fresh) { try { Parts.Verify(p, r, b); } catch (Exception e) { p.Level = 2; p.State = "Can't be read"; p.Detail = e.Message; } }
			try { BeginInvoke((Action)delegate { parts = fresh; verifying = false; Invalidate(); }); } catch (InvalidOperationException) { }
		});
	}
	string Facts() {
		return "Graphics: " + Pc.Gpu + ", " + Pc.Vram.ToString("0") + " GB, driver " + Pc.Driver + "\nCPU: " + Pc.Cpu + "\nRAM: " + Pc.Ram.ToString("0") + " GB, with paging file " + Pc.Commit.ToString("0") + " GB\nMonitor: " + Pc.Hz + " of " + Pc.MaxHz + " Hz\n" + Pc.Os + "\n" +
			string.Join("\n", Advice2().Select(a => (a.Ok ? "ok   " : "!    ") + a.Name + ": " + a.Text));
	}
	// In the background: cleaning a long log takes a moment. then gets the file, or null.
	void MakeReport(Action<string> then) {
		if (root == null || build == null) { Say("Pick the folder with Faceoff.exe first.", true); return; }
		if (sending) return; sending = true; Say("Making the report…", false);
		string folder = root, facts = Facts(); var values = new Dictionary<string, string>(disk); var list = parts;
		System.Threading.ThreadPool.QueueUserWorkItem(delegate {
			string file = null, error = null; try { file = Report.Make(folder, values, facts, list); } catch (Exception e) { error = e.Message; }
			try { BeginInvoke((Action)delegate { sending = false; if (file == null) Say("The report could not be made: " + error, true); else then(file); }); } catch (InvalidOperationException) { }
		});
	}
	void OneReport() { if (!sending) SendReport("hand"); }
	string told; readonly Timer untold = new Timer { Interval = 4000 };
	void Told(string button, string text) { told = button; untold.Stop(); untold.Start(); Say(text, false); }
	void ReportButton(Graphics g, Rectangle r) { Button(g, "report", sending ? "Working…" : told ?? "Send report", r, OneReport, true); }
	void SendReport(string why) { // crash, game or hand
		MakeReport(file => {
			sending = true; Say("Sending the report…", false);
			System.Threading.ThreadPool.QueueUserWorkItem(delegate {
				var error = Report.Send(file, why);
				try { BeginInvoke((Action)delegate { sending = false; if (error == null) Told("Sent", "Report sent."); else Say("Could not send the report: " + error + ". It is saved, see Open logs folder.", true); }); } catch (InvalidOperationException) { }
			});
		});
	}

	// Runs the game only until the emulator has built all known shaders, then closes it.
	void Prepare() {
		if (game != null || !Free()) return;
		if (Live.Stored(root) == 0) { Say("No shaders are known yet. Play one full match first, then they can be prepared.", true); return; }
		var folder = Core.GameFolder(root);
		if (folder == "" || !File.Exists(Path.Combine(folder, "eboot.bin"))) { PickGame(Prepare); return; }
		try {
			var plain = new Dictionary<string, string>(disk); plain["frame_gen"] = "off"; plain["dlss5"] = "false"; plain["fullscreen"] = "false";
			game = Starter.Run(root, plain, new Dictionary<string, string> { { Core.Find("prebuild").Key, "120000" } });
			began = DateTime.Now; started = "off"; prepared = null; preparing = game != null; timer.Interval = 1000;
			if (game == null) Ended(null); else Say("Preparing shaders. The game window closes by itself.", false);
		} catch (Exception e) { game = null; Say("Could not start the game: " + e.Message, true); }
	}
	void PrepareStep() {
		var live = hud.Now;
		if (closing > began) { if ((DateTime.Now - closing).TotalSeconds > 25) { preparing = false; timer.Interval = 3000; Say("Shaders are ready, but the game did not close. Close it yourself.", true); } return; }
		if (prepared == null && live != null && live.Phase >= Phase.Done) prepared = DateTime.Now;
		if (prepared != null && (DateTime.Now - prepared.Value).TotalSeconds >= 8) { closing = DateTime.Now; try { game.Refresh(); game.CloseMainWindow(); } catch { } } // wait a little so the game can get going
	}
	class Tip { public bool Ok; public string Name, Text; }
	List<Tip> tipList; DateTime tipTime; string tipFor;
	// Drawn on every mouse move, so the checks run at most once in 5 s.
	const string MemoryTip = "Memory and paging file";
	List<Tip> Advice2() {
		var now = v["frame_gen"] + unlocker + Pc.Hz + Pc.Commit + root;
		if (tipList == null || tipFor != now || (DateTime.Now - tipTime).TotalSeconds > 5) { tipList = MakeTips(); tipTime = DateTime.Now; tipFor = now; }
		return tipList;
	}
	List<Tip> MakeTips() {
		var list = new List<Tip>(); Action<bool, string, string> t = (ok, name, text) => list.Add(new Tip { Ok = ok, Name = name, Text = text });
		if (Pc.Commit > 0) t(Pc.Commit >= 34, MemoryTip, Pc.Commit.ToString("0") + " GB in total" + (Pc.Commit >= 34 ? "" : ". A match needs about 28 GB"));
		if (Pc.Ram > 0) t(Pc.Ram > 15, "RAM", Pc.Ram.ToString("0") + " GB" + (Pc.Ram > 15 ? "" : ". The game needs at least 16 GB"));
		if (Pc.MaxHz > 0) t(Pc.Hz >= Pc.MaxHz - 1 || Pc.Hz < 24, "Monitor", "Runs at " + Pc.Hz + " of " + Pc.MaxHz + " Hz" + (Pc.Hz >= Pc.MaxHz - 1 ? "" : ". Raise it in Windows, Display, Advanced display"));
		t(!Pc.Saver, "Power plan", Pc.Saver ? "Power saver is on. Switch to Balanced or High performance" : "Not saving power");
		if (Pc.DriverDate != null) { bool ok = (DateTime.Now - Pc.DriverDate.Value).TotalDays < 180; t(ok, "Graphics driver", "From " + Pc.DriverDate.Value.ToString("yyyy-MM-dd") + (ok ? "" : ". Install a newer one")); }
		if (padNeeded) { bool pad = Pc.PadSpeaker(); t(pad, "Controller speaker", pad ? "DualSense found" : "No DualSense sound device. Use a USB cable and enable it in Windows, Sound"); }
		bool rtss = false; try { rtss = Running("RTSS"); } catch { }
		t(!rtss, "Overlays", rtss ? "RivaTuner is running and can cause trouble. Close it" : "None that cause trouble");
		if (root != null) try { double free = new DriveInfo(Path.GetPathRoot(Path.GetFullPath(root))).AvailableFreeSpace / 1073741824.0; t(free > 5, "Disk", free.ToString("0") + " GB free" + (free > 5 ? "" : ". Free at least 5 GB")); } catch { }
		if (v["frame_gen"] != "off") {
			if (Pc.Hags != null) t(Pc.Hags == true, "GPU scheduling", Pc.Hags == true ? "On" : "Turn on Hardware-accelerated GPU scheduling in Windows");
			t(Pc.Hz > 60 || Pc.Hz < 24, "Frame generation", Pc.Hz > 60 || Pc.Hz < 24 ? "The monitor can show the extra frames" : "The monitor runs at 60 Hz and can't show more frames");
			if (Pc.Gpu.Contains("RTX 20") || Pc.Gpu.Contains("RTX 30")) t(unlocker, "Frame generation unlocker", unlocker ? "Selected" : "Choose MFGUnlocker.dll in Runtimes");
		}
		return list;
	}
	bool asked; // the invite only above the finished window
	protected override void OnShown(EventArgs e) { base.OnShown(e); if (!InGame) { Fit(); if (kept) Full(); } if (!InGame && !asked && root != null) { asked = true; if (Program.Fresh) fresh = true; if (Program.Fresh) Say("Updated to BULY " + Updater.Version + ".", false); FirstTime(); BeginInvoke((Action)delegate { AskConsent(); Invalidate(); }); } }
	// The very first time, settings are picked for this PC. The original ones stay in the Profile menu.
	// Recommended starts borderless. The display mode is still a matter of taste: changing it does not make the profile Custom.
	static Dictionary<string, string> Profile(string name, IDictionary<string, string> now) { var x = Core.Preset(name, now); if (name == "Recommended") x["fullscreen"] = "true"; return x; }
	void FirstTime() {
		if (build == null || File.Exists(Path.Combine(root, "nhl27-tuner.json"))) return;
		var next = Profile("Recommended", disk); v = next;
		try { if (!Running("Faceoff") && !Running("kyty_emulator")) { Store(next); Say("Set up for your PC: " + Core.Why(next), false); } else Say(Core.Why(next) + " Save to use it.", false); } catch (Exception e) { Say(e.Message, true); }
	}
	void Watch() {
		StopStep(); Install();
		if (root != null && disk["update"] == "on" && !InGame && (DateTime.Now - lastLook).TotalHours > 3) { lastLook = DateTime.Now; Look(false); }
		if (!InGame && root != null && !Covered) LookPack();
		if (page == "sys" && tab == "Logs") LoadLog(false);
		if (preparing && game != null) PrepareStep();
		if (resume != null) { if (DateTime.Now < resume) return; resume = null; if (game == null) Play(); return; }
		if (game != null) {
			int? code = null; bool over = false;
			try { over = game.HasExited; if (over) code = game.ExitCode; } catch { over = !Running("kyty_emulator"); }
			if (!over) {
				if (again && (DateTime.Now - closing).TotalSeconds > 20) { again = false; timer.Interval = 3000; Say("The game did not close. Close it yourself and press PLAY.", true); }
				return;
			}
			game.Dispose();
			if (preparing) {
				preparing = false; timer.Interval = 3000; game = null; started = null; try { ReadRun(); } catch { }
				Say(prepared == null ? "The game closed before the shaders were ready. See Logs." : shaders == null ? "Shaders are prepared." : "Shaders are prepared: " + Pane.N(shaders.Built) + " of " + Pane.N(shaders.Stored) + " in " + shaders.Seconds.ToString("0") + " s.", prepared == null);
				return;
			}
			if (again) { again = false; timer.Interval = 3000; game = null; resume = DateTime.Now.AddSeconds(4); Invalidate(); return; } // the emulator needs a moment to free its memory
			Ended(code);
		}
		if (root == null || Running("kyty_emulator")) return;
		try {
			ReadRun();
			var now = Core.SelectedBuild(root);
			bool fixedUp = Core.Repair(root);
			if (now != build || fixedUp) {
				var edits = v.Where(x => disk[x.Key] != x.Value).ToList(); // keep unsaved changes
				build = now; disk = Core.Load(root); v = new Dictionary<string, string>(disk);
				foreach (var e in edits) v[e.Key] = e.Value;
				if (fixedUp) Say("Build " + build + ": your settings were added.", false);
				Invalidate();
			}
		} catch (Exception e) { Say(e.Message, true); }
	}
	bool Free() {
		if (root == null) { Say("Pick the folder with Faceoff.exe first.", true); return false; }
		if (Running("kyty_emulator")) { Say("NHL 27 is running. Close the game and try again.", true); return false; }
		if (Running("Faceoff")) { Say("Faceoff is open. Close it and try again.", true); return false; }
		return true;
	}
	bool Save() {
		if (root == null) { Say("Pick the folder with Faceoff.exe first.", true); return false; }
		if (Running("Faceoff")) { Say("Faceoff is open. Close it and try again.", true); return false; }
		try {
			Store(v);
			try { File.WriteAllText(StatePath, root); } catch { }
			bool on = Running("kyty_emulator");
			Say(on ? "Saved. The rest applies after the game restarts." : "Saved.", false);
			return true;
		} catch (Exception e) { Say("Could not save: " + e.Message, true); return false; }
	}
	void Store(Dictionary<string, string> values) {
		Core.Save(root, values);
		if (File.Exists(Path.Combine(root, Core.LiveFile))) Core.WriteLive(root, values);
		var keep = values == v ? null : v.Where(x => values[x.Key] != x.Value).ToList(); // keep unsaved changes
		disk = Core.Load(root); v = new Dictionary<string, string>(disk);
		if (keep != null) foreach (var x in keep) v[x.Key] = x.Value;
		if (InGame) host.Follow(disk); else hud.SetCounter(disk["fps"]);
	}
	// The in-game menu saved something: the main window takes it over.
	void Follow(Dictionary<string, string> values) {
		var edits = v.Where(x => disk[x.Key] != x.Value).ToList(); disk = new Dictionary<string, string>(values); v = new Dictionary<string, string>(values);
		foreach (var x in edits) v[x.Key] = x.Value;
		Invalidate();
	}
	// These options work at once, even during play. The emulator reads the scene from a file only when BULY started the game.
	bool Instant(Setting x) { return x.Kind == Kind.App && x.Id != "start" && !x.Id.StartsWith("pad_") || x.Kind == Kind.Scene && (InGame ? host.game : game) != null; }

	// --- in-game menu ---
	public void OpenOver(Rectangle area) {
		root = host.root; build = host.build; unlocker = host.unlocker; page = "set"; menu = false; sure = false; message = "";
		disk = Core.Load(root); v = new Dictionary<string, string>(disk);
		Location = new Point(area.X + (area.Width - ClientSize.Width) / 2, Math.Max(area.Y, area.Y + (area.Height - ClientSize.Height) / 2));
		Show(); TakeFocus(); Invalidate();
	}
	public void TakeFocus() { BringToFront(); Activate(); try { Win.SetForegroundWindow(Handle); } catch { } }
	public void Back2() { if (menu) { menu = false; Invalidate(); } else host.hud.CloseMenu(); } // Esc: first the list, then the whole menu
	public void Kill() { killed = true; Close(); Dispose(); }
	void RestartGame() {
		if (!sure) { sure = true; Say("Unsaved progress in the game will be lost. Press once more to restart.", true); return; }
		sure = false;
		if (!Save()) return;
		host.hud.CloseMenu(); host.Again();
	}
	void Again() {
		if (game == null) return;
		again = true; closing = DateTime.Now; timer.Interval = 500;
		try { game.Refresh(); game.CloseMainWindow(); } catch { } // without Refresh it remembers that the game had no window yet
		Say("Restarting the game…", false);
	}
	void Play() {
		if (game != null) return;
		if (!Save()) return;
		if (v["start"] == "faceoff") { OpenFaceoff(); return; }
		var folder = Core.GameFolder(root);
		if (folder == "" || !File.Exists(Path.Combine(folder, "eboot.bin"))) { PickGame(Play); return; }
		try {
			if (!warned && NoShaders()) { first = true; menu = false; Invalidate(); return; }
			// New shaders from the last game, or some left over from the last start: this start gets the time to build all of them.
			int wait = NoShaders() ? 0 : shaders != null && shaders.Late > 0 ? shaders.Late : run != null && run.FirstUse >= 50 ? run.FirstUse : 0;
			played = new Dictionary<string, string>(v); game = Starter.Run(root, v, wait > 0 ? new Dictionary<string, string> { { Core.Find("prebuild").Key, "120000" } } : null); began = DateTime.Now; started = v["frame_gen"];
			mapWas = null; if (game == null) Ended(null); else Say(wait > 0 ? "NHL 27 is starting and prepares " + Pane.N(wait) + " new shaders. Keep BULY open." : "NHL 27 is starting. Keep BULY open for the in-game panel.", false);
		} catch (Exception e) { game = null; Say("Could not start the game: " + e.Message, true); }
	}
	// Closes the window politely, so the game and the shader list can finish writing. By force only on another click.
	Dictionary<string, string> played;
	bool outside, stopping, force, ended; DateTime stopped;
	Process Emulator() {
		if (game != null) return game;
		foreach (var p in Process.GetProcessesByName("kyty_emulator")) { try { if (root != null && p.MainModule.FileName.StartsWith(Path.Combine(root, "builds"), StringComparison.OrdinalIgnoreCase)) return p; } catch { } }
		return null;
	}
	void Stop() {
		if (stopping) return;
		var p = Emulator(); if (p == null) { outside = false; return; }
		if (!sure && !force) { sure = true; Say("Unsaved progress in the game will be lost. Click again to stop the game.", true); return; }
		try {
			ended = game != null;
			if (force) { p.Kill(); Say("The game was stopped.", false); }
			else { p.Refresh(); if (!p.CloseMainWindow()) { force = true; Say("The game has no window to close yet. Click again to end it by force.", true); return; } stopping = true; stopped = DateTime.Now; timer.Interval = 500; Say("Closing the game…", false); }
		} catch (Exception e) { Say("Could not stop the game: " + e.Message, true); }
		sure = false;
	}
	void StopStep() {
		bool now = game == null && !preparing && Emulator() != null; if (now != outside) { outside = now; Invalidate(); }
		if (game == null && !outside) { if (stopping || force || sure && page != "saves") { stopping = force = sure = false; timer.Interval = 3000; Invalidate(); } return; }
		if (stopping && (DateTime.Now - stopped).TotalSeconds > 12) { stopping = false; force = true; timer.Interval = 3000; Say("The game does not answer. Click again to end it by force. New shaders may not be saved.", true); }
	}
	// --- updates ---
	// Looks for a new version, the arrows turn meanwhile. With automatic updates off this is the way to get one.
	int spun = 99; float turn; Rectangle UpdateBox { get { return R(878, Top + 12, 128, 38); } }
	bool Turning { get { return looking || spun < 24; } }
	void UpdateButton(Graphics g, Rectangle r) {
		bool on = hover == "update"; Box(g, r, 8, Field, on || Turning ? Hot : Color.FromArgb(62, 56, 51));
		Arrows(g, r.X + 26 * s, r.Y + r.Height / 2f, 20 * s, turn, Turning ? Hot : Ink); T(g, Turning ? "Checking…" : "Update", bold, Ink, new Rectangle(r.X + P(Turning ? 42 : 46), r.Y, r.Width - P(46), r.Height));
		Add("update", r, delegate { if (!Turning) Look(true); });
	}
	void Arrows(Graphics g, float cx, float cy, float size, float angle, Color color) { // two bent arrows in a circle
		var kept = g.Save(); g.TranslateTransform(cx, cy); g.RotateTransform(angle); g.ScaleTransform(size / 262, size / 262);
		using (var path = new GraphicsPath()) using (var b = new SolidBrush(color)) {
			Func<float, float, PointF> at = (x, y) => new PointF(x - 175, y - 175);
			path.AddBeziers(new[] { at(82, 118), at(105, 80), at(135, 54), at(178, 54), at(240, 54), at(284, 92), at(288, 142) });
			path.AddLines(new[] { at(308, 142), at(265, 204), at(222, 142), at(242, 142) });
			path.AddBeziers(new[] { at(242, 142), at(236, 108), at(212, 88), at(180, 88), at(140, 88), at(105, 100), at(82, 118) }); path.CloseFigure();
			g.FillPath(b, path); g.RotateTransform(180); g.FillPath(b, path);
		}
		g.Restore(kept);
	}
	bool looking; DateTime lastLook; string ready; Updater.News news;
	void Look(bool asked) {
		if (root == null) return;
		if (looking || ready != null) return;
		looking = true; spun = 0; string folder = root; if (asked) LookPack(true); if (asked) Say("Looking for updates…", false);
		System.Threading.ThreadPool.QueueUserWorkItem(delegate {
			var found = Updater.Check(); if (found != null && found.Error == null) try { BeginInvoke((Action)delegate { coming = found.Version; step = done = 0; total = found.Files.Count; menu = false; Invalidate(); }); } catch (InvalidOperationException) { }
			string made = null, error = found == null ? null : found.Error;
			if (found != null && error == null) try { made = Updater.Build(folder, found, (n, all) => { try { BeginInvoke((Action)delegate { step = n < 0 ? 1 : 0; done = n < 0 ? all : n; total = all; Invalidate(); }); } catch (InvalidOperationException) { } }); } catch (Exception e) { error = e.Message; }
			try { BeginInvoke((Action)delegate {
				looking = false; coming = null;
				if (made != null) {
					ready = made; news = found; coming = found.Version; step = 2; installAt = DateTime.Now.AddSeconds(1.2);
					var soon = new Timer { Interval = 1400 }; soon.Tick += delegate { soon.Dispose(); coming = null; Install(); Invalidate(); }; soon.Start(); Say("BULY " + found.Version + " is ready" + (game != null || outside ? ". It installs when the game ends." : Dirty ? ". Save your changes to install it." : "."), false);
				}
				else if (error != null) { if (asked) Say("Update failed: " + error + ".", true); else Journal.Add(root, "Update failed: " + error); }
				else if (asked) Say("BULY " + Updater.Version + " is the newest version.", false);
				Invalidate();
			}); } catch (InvalidOperationException) { }
		});
	}
	// Update progress over the whole window. Stays out of the way during play and with unsaved changes, the line below is enough then.
	string coming; int step, done, total; DateTime installAt; bool fresh;
	bool Covered { get { return !InGame && (fresh || first || picking || consent || grab != null && grab.StartsWith("pad:") || root == null || coming != null && game == null && !outside && !Dirty); } }
	void Cover(Graphics g) {
		zones.Clear();
		using (var b = new SolidBrush(Color.FromArgb(205, 6, 5, 5))) g.FillRectangle(b, -ox, -oy, ClientSize.Width, ClientSize.Height);
		if (fresh) { News(g); return; }
		if (grab != null && grab.StartsWith("pad:")) { PadPicker(g); return; }
		if (consent && root != null) { Consent(g); return; }
		if (picking && root != null) { GamePicker(g); return; }
		if (first) { FirstGame(g); return; }
		if (coming == null) { Setup(g); return; }
		Box(g, R(320, 196, 540, 372), 16, Card, Line);
		bool face = root == null || renewing; T(g, renewing ? "UPDATING" : face ? "SETTING UP" : "UPDATING", h2, Hot, R(356, 222, 300, 28)); T(g, face ? coming : "BULY " + coming, logo, Ink, R(356, 250, 460, 50));
		var names = face ? new[] { "Download from its GitHub page", "Unpack", "Ready" } : new[] { "Download and check", "Build for this PC", "Restart" };
		for (int i = 0; i < 3; i++) {
			int y = 326 + i * 48; bool was = i < step, now = i == step; var dot = R(356, y, 30, 30);
			Box(g, dot, 15, was ? Hot : Field, now ? Hot : Color.Empty);
			if (was) using (var pen = new Pen(Back, 2.6f * s) { StartCap = LineCap.Round, EndCap = LineCap.Round }) { g.DrawLine(pen, P(364), P(y + 15), P(369), P(y + 20)); g.DrawLine(pen, P(369), P(y + 20), P(379), P(y + 10)); }
			else T(g, (i + 1).ToString(), bold, now ? Hot : Soft, dot, Mid);
			T(g, names[i], now ? bold : body, was || now ? Ink : Soft, R(402, y, 300, 30));
			if (now) T(g, i == 0 ? done + " of " + total + (face ? " MB" : " files") : "Working…", small, Soft, R(640, y, 184, 30), One | TextFormatFlags.Right);
		}
		float part = step == 0 ? .7f * done / Math.Max(1, total) : step == 1 ? .82f : 1; Box(g, R(356, 482, 468, 10), 5, Field, Color.Empty); Box(g, R(356, 482, Math.Max(10, 468 * part), 10), 5, Hot, Color.Empty);
		T(g, renewing ? "Your saves, shaders and settings stay." : face ? "This happens only once. You can leave it running." : "BULY closes and opens again by itself.", small, Soft, R(356, 508, 468, 30));
	}
	// First start without Faceoff
	string setupError = "";
	void Setup(Graphics g) {
		Box(g, R(290, 206, 600, 352), 16, Card, Line);
		T(g, "WELCOME", h2, Hot, R(326, 232, 300, 28)); T(g, "Let's set up BULY", logo, Ink, R(326, 260, 528, 50));
		Para(g, "BULY runs on the free emulator package of Faceoff by Puck Peak. It can download the newest one from its official GitHub page and keep it in one hidden folder.", body, Soft, 326, 324, 528);
		if (setupError != "") T(g, setupError, small, Warn, R(326, 410, 528, 44), TextFormatFlags.WordBreak);
		Button(g, "getface", "Download", R(326, 480, 220, 46), GetFaceoff, true); Button(g, "haveface", "I already have it", R(558, 480, 180, 46), delegate { Browse(); if (root != null) { FirstTime(); AskConsent(); } });
	}
	void GetFaceoff() {
		if (looking) return; looking = true; setupError = ""; coming = "Emulator package"; step = done = 0; total = 1; Invalidate();
		System.Threading.ThreadPool.QueueUserWorkItem(delegate {
			string error = null, home = null; var last = DateTime.MinValue;
			try { home = Engine.Get(Engine.Home, (s2, n, all) => { if ((DateTime.Now - last).TotalMilliseconds < 80 && n != all) return; last = DateTime.Now; try { BeginInvoke((Action)delegate { step = s2; done = n; total = all; Invalidate(); }); } catch (InvalidOperationException) { } }); }
			catch (WebException e) { error = e.Response is HttpWebResponse ? "GitHub answered " + (int)((HttpWebResponse)e.Response).StatusCode : "no connection"; } catch (Exception e) { error = e.Message; }
			try { BeginInvoke((Action)delegate {
				looking = false; coming = null;
				if (home == null) setupError = "Faceoff could not be set up: " + error + ".";
				else { root = home; try { File.WriteAllText(StatePath, root); } catch { } stamp = null; Reload(); FirstTime(); AskConsent(); }
				Invalidate();
			}); } catch (InvalidOperationException) { }
		});
	}
	// The emulator package: BULY tells about a newer one and puts it in after a click. The same way repairs the files.
	Engine.Release newer; bool renewing; DateTime lastPack;
	void LookPack(bool asked = false) { // by itself only with automatic updates on
		if (root == null || !asked && (disk["update"] != "on" || (DateTime.Now - lastPack).TotalHours < 6)) return; lastPack = DateTime.Now; var here = root;
		System.Threading.ThreadPool.QueueUserWorkItem(delegate { try { var x = Engine.Newest(); if (Engine.Newer(x.Version, Engine.Installed(here))) BeginInvoke((Action)delegate { newer = x; Invalidate(); }); } catch { } });
	}
	void NewPack() { RenewPack(false); }
	void RenewPack(bool repair) {
		if (looking || renewing || !Free()) return; if (Dirty) { Say("Save your changes first.", true); return; }
		renewing = looking = true; coming = "Emulator package"; step = done = 0; total = 1; var here = root; var last = DateTime.MinValue; Invalidate();
		System.Threading.ThreadPool.QueueUserWorkItem(delegate {
			string error = null; Engine.Release got = null;
			try { got = Engine.Newest(); Engine.Renew(here, got, (n, a, b) => { if ((DateTime.Now - last).TotalMilliseconds < 80 && a != b) return; last = DateTime.Now; try { BeginInvoke((Action)delegate { step = n; done = a; total = b; Invalidate(); }); } catch (InvalidOperationException) { } }); }
			catch (WebException e) { error = e.Response is HttpWebResponse ? "GitHub answered " + (int)((HttpWebResponse)e.Response).StatusCode : "no connection"; } catch (Exception e) { error = e.Message; }
			try { BeginInvoke((Action)delegate {
				renewing = looking = false; coming = null; if (error == null) newer = null; stamp = null; packOf = "?"; try { Core.Repair(root); } catch { } Reload();
				Say(error != null ? "The emulator could not be " + (repair ? "repaired" : "updated") + ": " + error + "." : "The emulator is " + (repair ? "repaired" : "updated to " + got.Version) + ". Your saves and shaders are untouched.", error != null);
			}); } catch (InvalidOperationException) { }
		});
	}
	// The paging file: a match needs about 28 GB of memory with it. Windows asks for the permission itself.
	void FixMemory() {
		const string where = @"SYSTEM\CurrentControlSet\Control\Session Manager\Memory Management", all = @"?:\pagefile.sys"; string[] now;
		try { using (var k = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(where)) now = k.GetValue("PagingFiles") as string[] ?? new string[0]; } catch (Exception e) { Say(e.Message, true); return; }
		if (now.Length == 1 && now[0].Trim().Equals(all, StringComparison.OrdinalIgnoreCase)) { Say("Windows already manages the paging file. Restart the PC, free up space on drive C and close other large programs.", true); return; }
		if (MessageBox.Show(this, "BULY lets Windows manage the size of the paging file, so there is enough memory for a match.\n\nWindows will ask for permission. Restart the PC afterwards.\n\nThe setting now: " + (now.Length == 0 ? "off" : string.Join(", ", now)), "Paging file", MessageBoxButtons.OKCancel, MessageBoxIcon.Information) != DialogResult.OK) return;
		try { File.WriteAllLines(Path.Combine(root, "nhl27-tuner-paging.txt"), now); } catch { }
		System.Threading.ThreadPool.QueueUserWorkItem(delegate {
			bool ok = false; try { using (var p = Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "reg.exe"), "add \"HKLM\\" + where + "\" /v PagingFiles /t REG_MULTI_SZ /d \"" + all + "\" /f") { UseShellExecute = true, Verb = "runas", WindowStyle = ProcessWindowStyle.Hidden })) { p.WaitForExit(); ok = p.ExitCode == 0; } } catch { }
			try { BeginInvoke((Action)delegate { Say(ok ? "Done. Restart the PC and the memory will be enough." : "The paging file was not changed.", !ok); }); } catch (InvalidOperationException) { }
		});
	}
	void PickDlss5() {
		if (!Free()) return;
		using (var dialog = new OpenFileDialog { Title = "Pick nvngx_dlssnr.dll", Filter = "DLSS 5 (nvngx_dlssnr.dll)|*.dll" }) {
			if (dialog.ShowDialog(this) != DialogResult.OK) return;
			try { Core.SetDlss5(root, dialog.FileName); Say("DLSS 5 is ready. Turn it on in Graphics.", false); } catch (Exception e) { Say(e.Message, true); } VerifyParts();
		}
	}
	void TidyUp() {
		if (!Free()) return;
		if (MessageBox.Show(this, "BULY moves Faceoff, your saves, shaders and logs into one hidden folder next to BULY.exe. Nothing is deleted.\n\nOld shortcuts to Faceoff stop working, open it from BULY instead.", "Tidy up", MessageBoxButtons.OKCancel, MessageBoxIcon.Information) != DialogResult.OK) return;
		try { root = Engine.Tidy(root, Engine.Home); try { File.WriteAllText(StatePath, root); } catch { } stamp = null; Reload(); Say("All tidy. Only BULY.exe is left to see.", false); } catch (Exception e) { Say("Could not tidy up, everything is where it was: " + e.Message, true); }
	}
	// Reports go out only after a yes. Asked once, the answer can be changed in Settings, Game.
	string AskedPath { get { return Path.Combine(root, "nhl27-tuner-asked.txt"); } }
	bool consent;
	void AskConsent() { try { consent = root != null && build != null && !InGame && !File.Exists(AskedPath); } catch { consent = false; } }
	void Answer(bool yes) {
		consent = false; try { File.WriteAllText(AskedPath, yes ? "yes" : "no"); } catch { }
		if (yes) {
			if (Running("Faceoff")) { v["report"] = "always"; Say("Close Faceoff and press Save to turn reports on.", true); }
			else try { var next = new Dictionary<string, string>(disk); next["report"] = "always"; v["report"] = "always"; Store(next); Say("Thank you. A report goes out after every game.", false); } catch (Exception e) { Say(e.Message, true); }
		} else { try { if (disk["report"] != "off" && !Running("Faceoff")) { var next = new Dictionary<string, string>(disk); next["report"] = "off"; v["report"] = "off"; Store(next); } } catch { } Say("No reports will be sent. You can turn them on in Settings, Game.", false); }
		Invalidate();
	}
	void Consent(Graphics g) {
		Box(g, R(270, 156, 640, 468), 16, Card, Line);
		T(g, "YOUR CHOICE", h2, Hot, R(306, 182, 300, 28)); T(g, "Help make BULY better?", logo, Ink, R(306, 210, 568, 50));
		Para(g, "BULY can send a report after every game. It shows what caused the stutters, so the settings and the shaders can be tuned better for PCs like yours.", body, Soft, 306, 266, 568);
		var rows = new[] { new[] { "What is in it", "Game logs, your settings, FPS and stutters, graphics card, processor, memory" }, new[] { "What is not", "Your name, PC name, folders and addresses are removed before it leaves your PC" }, new[] { "Where it goes", "Through Cloudflare to a private Discord channel of BULY" } };
		for (int i = 0; i < 3; i++) { int y = 336 + i * 60; Tick(g, 306, y + 3, 18); T(g, rows[i][0], bold, Ink, R(328, y, 546, 24)); T(g, rows[i][1], small, Soft, R(328, y + 23, 546, 22), One | TextFormatFlags.EndEllipsis); }
		T(g, "You can change this any time in Settings, Game.", small, Soft, R(306, 520, 568, 24));
		Button(g, "noreports", "No, thanks", R(568, 558, 142, 42), delegate { Answer(false); }); Button(g, "yesreports", "Send reports", R(722, 558, 152, 42), delegate { Answer(true); }, true);
	}
	// Before the very first match: why it stutters and what helps.
	bool first, warned;
	bool NoShaders() { try { var d = new DirectoryInfo(Path.Combine(root, "_PipelineCache")); return !d.Exists || !d.GetFiles("*.pipelines").Any(f => f.Length > 200); } catch { return false; } }
	void FirstGame(Graphics g) {
		Box(g, R(270, 186, 640, 408), 16, Card, Line);
		T(g, "YOUR FIRST GAME", h2, Hot, R(306, 212, 300, 28)); T(g, "The first match will stutter", logo, Ink, R(306, 240, 568, 50));
		Para(g, "The game makes its shaders while you play and each new one can stop the picture for a moment. BULY keeps them, so the next matches run smoother.", body, Soft, 306, 296, 568);
		var steps = new[] { "Play one full match", "Don't skip the cutscenes, they have shaders too", "The next start prepares everything by itself" };
		for (int i = 0; i < 3; i++) { int y = 372 + i * 44; Slant(g, R(306, y, 44, 28), false); T(g, (i + 1).ToString("00"), tile, Back, R(306, y, 44, 28), Mid); T(g, steps[i], bold, Ink, R(368, y, 506, 28)); }
		Button(g, "nofirst", "Not now", R(600, 528, 120, 42), delegate { first = false; }); Button(g, "gofirst", "Let's play", R(732, 528, 142, 42), GoFirst, true);
	}
	void GoFirst() { first = false; warned = true; Play(); }
	void News(Graphics g) {
		var list = WhatsNew.Items; float h = 214 + list.Length * 58, top = (H - h) / 2;
		Box(g, R(270, top, 640, h), 16, Card, Line);
		T(g, "WHAT'S NEW", h2, Hot, R(306, top + 26, 300, 28)); T(g, "BULY " + Updater.Version, logo, Ink, R(306, top + 54, 560, 50));
		for (int i = 0; i < list.Length; i++) {
			float y = top + 122 + i * 58; Slant(g, R(306, y + 4, 44, 28), false); T(g, (i + 1).ToString("00"), tile, Back, R(306, y + 4, 44, 28), Mid);
			T(g, list[i][0], bold, Ink, R(368, y - 2, 506, 24), One | TextFormatFlags.EndEllipsis); T(g, list[i][1], small, Soft, R(368, y + 21, 506, 22), One | TextFormatFlags.EndEllipsis);
		}
		Button(g, "news", "Let's go", R(746, top + h - 66, 128, 42), delegate { fresh = false; }, true);
	}
	void Install() {
		if (ready == null || DateTime.Now < installAt || game != null || outside || Dirty || sending || again || resume != null) return;
		var made = ready; ready = null;
		try { Journal.Add(root, "Installing BULY " + news.Version); Updater.Swap(root, made, news); Close(); } catch (Exception e) { Say("Update failed: " + e.Message, true); }
	}
	void OpenFaceoff() {
		if (root == null) { Say("Pick the folder with Faceoff.exe first.", true); return; }
		try {
			Process.Start(new ProcessStartInfo(Path.Combine(root, "Faceoff.exe")) { WorkingDirectory = root, UseShellExecute = true });
			Say(v["auto_start"] == "true" ? "Faceoff is starting and the game will follow. Keep BULY open." : "Faceoff is starting. Press Play NHL 27 there and keep BULY open.", false);
		} catch (Exception e) { Say("Could not start Faceoff: " + e.Message, true); }
	}
	// Picks the game: BULY looks for it on the drives and shows what it found.
	bool picking, searching; Action after; readonly List<string> games = new List<string>(); string pickError = "";
	void PickGame(Action then = null) {
		if (root == null) { Say("Pick the folder with Faceoff.exe first.", true); return; }
		picking = true; menu = false; after = then; pickError = ""; Invalidate();
		if (searching) return; searching = true; games.Clear();
		System.Threading.ThreadPool.QueueUserWorkItem(delegate {
			try { Finder.Everywhere(dir => { try { BeginInvoke((Action)delegate { if (!games.Contains(dir)) games.Add(dir); Invalidate(); }); } catch (InvalidOperationException) { } }); } catch { }
			try { BeginInvoke((Action)delegate { searching = false; Invalidate(); }); } catch (InvalidOperationException) { }
		});
	}
	void TakeGame(string dir) {
		try { Core.SetGameFolder(root, dir); picking = false; Say("Game folder saved.", false); var then = after; after = null; if (then != null) BeginInvoke(then); }
		catch (Exception e) { pickError = e.Message; Invalidate(); }
	}
	void BrowseGame() {
		var dir = Finder.Ask(this, "Pick your NHL 27 folder"); if (dir == null) return;
		string game = null; try { game = Finder.Near(dir); } catch { }
		if (game == null) { pickError = "There is no eboot.bin in that folder, so it is not the game."; Invalidate(); } else TakeGame(game);
	}
	// The game's own icon, read from its folder on this PC. BULY does not carry it.
	readonly Dictionary<string, Bitmap> icons = new Dictionary<string, Bitmap>();
	Bitmap GameIcon(string dir) {
		Bitmap made; if (icons.TryGetValue(dir, out made)) return made;
		try {
			var file = new FileInfo(Path.Combine(dir, "sce_sys", "icon0.png"));
			if (file.Exists && file.Length < 8 << 20) using (var m = new MemoryStream(File.ReadAllBytes(file.FullName))) using (var whole = Image.FromStream(m)) {
				int n = 160; made = new Bitmap(n, n); using (var g = Graphics.FromImage(made)) { g.InterpolationMode = InterpolationMode.HighQualityBicubic; g.PixelOffsetMode = PixelOffsetMode.HighQuality; g.DrawImage(whole, 0, 0, n, n); }
			}
		} catch { made = null; }
		return icons[dir] = made;
	}
	void GamePicker(Graphics g) {
		int n = Math.Max(1, Math.Min(4, games.Count)); float h = 236 + n * 74, top = (H - h) / 2;
		Box(g, R(250, top, 680, h), 16, Card, Line);
		T(g, "YOUR GAME", h2, Hot, R(286, top + 26, 300, 28)); T(g, games.Count == 1 ? "Is this your NHL 27?" : games.Count > 1 ? "Which one is your NHL 27?" : searching ? "Looking for your NHL 27" : "Where is your NHL 27?", logo, Ink, R(286, top + 54, 608, 50));
		float y = top + 118; var now = Core.GameFolder(root);
		for (int i = 0; i < Math.Min(4, games.Count); i++, y += 74) {
			var dir = games[i]; var id = "game" + i; bool on = hover == id; var row = R(286, y, 608, 64);
			Box(g, row, 10, Field, on ? Hot : Color.FromArgb(62, 56, 51)); var face = GameIcon(dir); var spot = R(294, y + 7, 50, 50);
			if (face == null) Mark(g, 304, y + 15, 34, Hot);
			else using (var path = Round(spot, P(9))) { var kept = g.Save(); g.SetClip(path, CombineMode.Intersect); g.InterpolationMode = InterpolationMode.HighQualityBicubic; g.DrawImage(face, spot); g.Restore(kept); using (var pen = new Pen(Color.FromArgb(90, 255, 220, 190), s)) g.DrawPath(pen, path); }
			T(g, Path.GetFileName(dir.TrimEnd('\\')) == "" ? dir : Path.GetFileName(dir.TrimEnd('\\')), bold, Ink, R(356, y + 10, 400, 24), One | TextFormatFlags.EndEllipsis); T(g, dir, small, Soft, R(356, y + 34, 400, 20), One | TextFormatFlags.PathEllipsis);
			T(g, string.Equals(now, dir, StringComparison.OrdinalIgnoreCase) ? "In use" : "Use this", bold, on ? Hot : Soft, R(766, y, 108, 64), One | TextFormatFlags.Right); Add(id, row, delegate { TakeGame(dir); });
		}
		if (games.Count == 0) { T(g, searching ? "BULY is going through your drives. It takes a few seconds." : "BULY did not find it on your drives. Pick the folder with eboot.bin yourself.", body, Soft, R(286, y, 608, 50), TextFormatFlags.WordBreak); }
		T(g, pickError != "" ? pickError : games.Count > 0 && searching ? "Still looking…" : "", small, pickError != "" ? Warn : Soft, R(286, top + h - 104, 608, 24), One | TextFormatFlags.EndEllipsis);
		Button(g, "gbrowse", "Browse…", R(286, top + h - 68, 130, 42), BrowseGame, games.Count == 0 && !searching); Button(g, "gcancel", "Cancel", R(774, top + h - 68, 120, 42), delegate { picking = false; after = null; });
	}
	void Ended(int? code) {
		var seconds = (DateTime.Now - began).TotalSeconds; game = null; started = null; bool wanted = ended; ended = stopping = force = false;
		try { if (root != null) ReadRun(); } catch { }
		try { if (root != null) Journal.Archive(root); } catch { }
		bool crashed = !wanted && (seconds < 60 || code != null && code != 0);
		if (File.Exists(AskedPath) && (disk["report"] == "always" || disk["report"] == "crash" && crashed)) BeginInvoke((Action)delegate { SendReport(crashed ? "crash" : "game"); });
		if (wanted) Say("The game was stopped.", false);
		else if (seconds < 60) Say("The game closed after " + seconds.ToString("0") + " s. Usually files are missing in the game folder. See play_log.txt.", true);
		else if (code != null && code != 0) Say("The game crashed (code " + code + "). See play_log.txt.", true);
		else Say(run != null && !run.Previous && run.FirstUse >= 50 ? "The game ended. " + Pane.N(run.FirstUse) + " new shaders were kept, the next start prepares them." : "The game ended. Look at Last game.", false);
		if (!crashed || wanted) Tune();
	}
	// Tunes Recommended after a full game. Whoever uses it gets the new settings right away.
	void Tune() {
		try {
			bool on = Core.PresetName(disk) == "Recommended"; if (!Core.Learn(root, run, played ?? disk)) return;
			if (!Core.Known.Changed) return;
			var next = Core.Preset("Recommended", disk); if (Core.PresetName(disk) == "Recommended") return;
			if (on && !Dirty && !Running("Faceoff") && !Running("kyty_emulator")) { Store(next); Say("Recommended was tuned by this game: " + Core.Why(next), false); }
			else Say("Recommended has new settings for you: " + Core.Why(next), false);
		} catch (Exception e) { Journal.Add(root, "Tuning failed: " + e.Message); }
	}
	void Browse() {
		var dir = Finder.Ask(this, "Pick the folder with Faceoff.exe"); if (dir == null) return;
		if (!Core.IsFaceoffFolder(dir)) { Say("That folder has no Faceoff.exe and builds folder.", true); return; }
		root = dir; run = null; stamp = null;
		Say("", false); Reload();
	}
	void PickUnlocker() {
		if (!Free()) return;
		using (var dialog = new OpenFileDialog { Title = "Pick MFGUnlocker.dll", Filter = "MFG Unlocker (*.dll)|*.dll" }) {
			if (dialog.ShowDialog(this) != DialogResult.OK) return;
			try { Core.SetUnlocker(root, dialog.FileName); Say("MFG Unlocker is ready. Now turn on frame generation.", false); }
			catch (Exception e) { Say(e.Message, true); }
			unlocker = Core.HasUnlocker(root); VerifyParts();
		}
	}
	void DropUnlocker() {
		if (!Free()) return;
		try { Core.RemoveUnlocker(root); Say("The unlocker was removed.", false); } catch (Exception e) { Say(e.Message, true); }
		unlocker = Core.HasUnlocker(root); VerifyParts();
	}
	void BackupNow() {
		if (!Free()) return;
		try { Core.BackupSaves(root); Say("Saves backed up.", false); } catch (Exception e) { Say("Backup failed: " + e.Message, true); }
		backups = Core.Backups(root);
	}
	void Restore(string name) {
		if (!Free()) return;
		if (MessageBox.Show(this, "Restore the saves from " + name + "?\n\nYour current saves are not deleted, they move to the backups.", Text, MessageBoxButtons.OKCancel, MessageBoxIcon.Question) != DialogResult.OK) return;
		try { Core.RestoreSaves(root, name); Say("Saves restored.", false); } catch (Exception e) { Say("Restore failed: " + e.Message, true); }
		backups = Core.Backups(root);
	}
	void OpenFolder(string path) {
		try { if (!Directory.Exists(path)) { Say("That folder doesn't exist yet.", true); return; } Process.Start(new ProcessStartInfo(path) { UseShellExecute = true }); }
		catch (Exception e) { Say(e.Message, true); }
	}
	// Undo: takes back unsaved changes one step at a time. After Save there is nothing to take back.
	readonly List<Dictionary<string, string>> past = new List<Dictionary<string, string>>(); bool keeping;
	void Keep(Action change, bool profile = false) {
		if (keeping) { change(); return; }
		if (!Dirty) past.Clear();
		var before = new Dictionary<string, string>(v); keeping = true;
		try { change(); } finally { keeping = false; }
		var old = before.Where(x => v[x.Key] != x.Value).ToDictionary(x => x.Key, x => x.Value);
		if (old.Count > 0 && !old.All(x => Instant(Core.Find(x.Key)) && disk[x.Key] == v[x.Key])) { // what the click saved right away is not kept
			 if (profile) old[""] = Core.PresetName(before); past.Add(old); if (past.Count > 50) past.RemoveAt(0); }
	}
	void Undo() {
		if (past.Count == 0 || !Dirty) return;
		var old = past[past.Count - 1]; past.RemoveAt(past.Count - 1); var back = UndoText(old); bool profile = old.Remove(""); sure = false;
		foreach (var x in old) v[x.Key] = x.Value;
		if (!profile) { selected = old.Keys.First(); if (!Whole && Core.Find(selected).Section != part) { part = Core.Find(selected).Section; scroll = 0; } }
		message = back; bad = false; Invalidate();
	}
	string UndoText(Dictionary<string, string> old) {
		string name; if (old.TryGetValue("", out name)) return "Back to profile: " + name;
		var then = new Dictionary<string, string>(v); foreach (var x in old) then[x.Key] = x.Value;
		var first = Core.Find(old.Keys.First()); return "Back to " + first.Label + ": " + Core.NameOf(first, then);
	}
	void Set(string id, string value) { Keep(delegate { Change(id, value); }); }
	void Change(string id, string value) {
		v[id] = value; sure = false;
		if (Instant(Core.Find(id)) && !Running("Faceoff")) {
			var only = new Dictionary<string, string>(disk); only[id] = value;
			try { Store(only); if (InGame && id == "fps") host.hud.SetCounter(value); selected = id; message = ""; Invalidate(); return; } catch (Exception e) { Say(e.Message, true); return; }
		}
		if (id == "upscaler" && !Core.QualityValues(value).Contains(v["quality"])) v["quality"] = value == "off" ? "native" : "quality";
		// Without DLSS these two options would do nothing.
		if ((id == "frame_gen" && value != "off" || id == "dlss5" && value == "true") && v["upscaler"] != "dlss") Set("upscaler", "dlss");
		selected = id; message = ""; Invalidate();
	}
	void Step(string id, int by) {
		var x = Core.Find(id);
		if (x.Kind == Kind.File) return;
		var values = Core.ValuesOf(x, v);
		int at = Array.IndexOf(values, v[id]);
		if (at < 0) { // a value outside the list (25 % for example): the nearest one in that direction
			int n;
			at = x.Kind == Kind.Int && int.TryParse(v[id], out n) ? (by > 0 ? Array.FindLastIndex(values, a => int.Parse(a) < n) : values.TakeWhile(a => int.Parse(a) < n).Count()) : by > 0 ? -1 : 1;
		}
		at += by;
		if (at >= 0 && at < values.Length) Set(id, values[at]); else { selected = id; Invalidate(); }
	}

	// --- drawing ---
	static GraphicsPath Round(Rectangle r, int radius) {
		var p = new GraphicsPath(); int d = Math.Max(2, Math.Min(radius * 2, Math.Min(r.Width, r.Height)));
		p.AddArc(r.X, r.Y, d, d, 180, 90); p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
		p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90); p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
		p.CloseFigure(); return p;
	}
	void Box(Graphics g, Rectangle r, float radius, Color fill, Color edge) {
		if (r.Width < 1 || r.Height < 1) return;
		bool deep = fill == Card || fill == Field && r.Height > P(24); // cards and fields are lit from above
		using (var path = Round(r, P(radius))) using (var pen = new Pen(edge, s)) {
			if (deep) using (var b = new LinearGradientBrush(new Rectangle(r.X, r.Y - 1, r.Width, r.Height + 2), fill == Card ? Color.FromArgb(Covered ? 255 : 236, 32, 28, 25) : Color.FromArgb(47, 42, 38), fill == Card ? Color.FromArgb(Covered ? 255 : 236, 19, 17, 16) : Color.FromArgb(33, 29, 27), 90f)) g.FillPath(b, path);
			else using (var b = new SolidBrush(fill)) g.FillPath(b, path);
			if (deep && edge == Color.Empty) using (var rim = new Pen(Color.FromArgb(22, 255, 236, 220), s)) g.DrawPath(rim, path);
			if (edge != Color.Empty) g.DrawPath(pen, path);
		}
	}
	// The rink behind everything: drawn once, then only copied.
	Bitmap scene;
	void Glow(Graphics g, float cx, float cy, float rx, float ry, Color color) {
		using (var path = new GraphicsPath()) {
			path.AddEllipse((cx - rx) * s, (cy - ry) * s, rx * 2 * s, ry * 2 * s);
			using (var b = new PathGradientBrush(path)) {
				b.CenterPoint = new PointF(cx * s, cy * s); b.CenterColor = color; b.SurroundColors = new[] { Color.FromArgb(0, color) };
				b.Blend = new Blend { Positions = new[] { 0f, .25f, .5f, .75f, 1f }, Factors = new[] { 0f, .06f, .27f, .62f, 1f } }; g.FillPath(b, path);
			}
		}
	}
	void Mark(Graphics g, float x, float y, float size, Color color) { // two sticks and a puck
		float u = size * s / 542; Func<float, float, PointF> at = (px, py) => new PointF(x * s + (px - 241) * u, y * s + (py - 279) * u);
		using (var path = new GraphicsPath(FillMode.Winding)) using (var b = new SolidBrush(color)) {
			using (var one = new GraphicsPath()) using (var pen = new Pen(Color.Black, 87 * u) { StartCap = LineCap.Round, EndCap = LineCap.Round }) { one.AddLine(at(285, 322), at(436, 702)); one.Widen(pen); path.AddPath(one, false); }
			using (var one = new GraphicsPath()) using (var pen = new Pen(Color.Black, 87 * u) { StartCap = LineCap.Round, EndCap = LineCap.Round }) { one.AddLine(at(740, 322), at(587, 702)); one.Widen(pen); path.AddPath(one, false); }
			var p = at(398, 303); path.AddEllipse(p.X, p.Y, 228 * u, 133 * u); g.FillPath(b, path);
		}
	}
	void MakeScene() {
		int w = ClientSize.Width, h = ClientSize.Height; float wide = w / s, tall = h / s, shift = wide - W; if (scene != null) scene.Dispose(); scene = new Bitmap(w, h, System.Drawing.Imaging.PixelFormat.Format32bppPArgb); var dice = new Random(27);
		using (var g = Graphics.FromImage(scene)) {
			g.SmoothingMode = SmoothingMode.AntiAlias;
			using (var b = new LinearGradientBrush(new Rectangle(0, -1, w, h + 2), Color.FromArgb(18, 14, 12), Color.FromArgb(9, 8, 8), 90f)) g.FillRectangle(b, 0, 0, w, h);
			Glow(g, wide - 60, 20, 760 + shift * .5f, 460, Color.FromArgb(132, 214, 84, 12)); Glow(g, wide, tall - 60, 620 + shift * .5f, 380, Color.FromArgb(76, 190, 72, 10)); Glow(g, 40, 0, 420, 260, Color.FromArgb(46, 200, 80, 14));
			Mark(g, 800 + shift / 2, 350, 350, Color.FromArgb(9, 255, 190, 130));
			using (var pen = new Pen(Color.FromArgb(34, 255, 140, 60), 3 * s)) { g.DrawEllipse(pen, (wide - 800) * s, (tall - 220) * s, 1080 * s, 330 * s); g.DrawEllipse(pen, (wide - 320) * s, (tall - 90) * s, 120 * s, 38 * s); }
			for (int i = 0; i < 70; i++) { // skate marks
				float x = dice.Next((int)wide), y = tall * .48f + dice.Next((int)(tall * .52f)), l = 40 + dice.Next(170), bend = dice.Next(-14, 15);
				using (var pen = new Pen(Color.FromArgb(5 + dice.Next(12), 255, 214, 180), s)) g.DrawBezier(pen, x * s, y * s, (x + l * .3f) * s, (y + bend) * s, (x + l * .7f) * s, (y + bend) * s, (x + l) * s, (y + bend * .3f) * s);
			}
			for (int i = 0; i < 46; i++) { // sparks
				float x = wide - (float)Math.Pow(dice.NextDouble(), 1.6) * wide * .65f, y = (float)Math.Pow(dice.NextDouble(), .9) * tall, d = 1.2f + (float)dice.NextDouble() * 2.6f;
				using (var b = new SolidBrush(Color.FromArgb(30 + dice.Next(110), 255, 150 + dice.Next(60), 80))) g.FillEllipse(b, x * s, y * s, d * s, d * s);
			}
		}
		// A little grain, or the dark gradients would show bands.
		var data = scene.LockBits(new Rectangle(0, 0, w, h), System.Drawing.Imaging.ImageLockMode.ReadWrite, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
		var px = new byte[data.Stride * h]; Marshal.Copy(data.Scan0, px, 0, px.Length);
		for (int i = 0; i + 3 < px.Length; i += 4) { int n = dice.Next(5) - 2; for (int c = 0; c < 3; c++) px[i + c] = (byte)Math.Max(0, Math.Min(255, px[i + c] + n)); }
		Marshal.Copy(px, 0, data.Scan0, px.Length); scene.UnlockBits(data);
	}
	void Scene(Graphics g, Rectangle part, bool shifted = true) { // part of the window, not of the shifted content
		bool fits = scene != null && scene.Width == ClientSize.Width && scene.Height == ClientSize.Height;
		if (!fits && (scene == null || !sizing)) { MakeScene(); fits = true; }
		var at = part; if (shifted) at.Offset(-ox, -oy);
		if (fits) { g.DrawImage(scene, at, part, GraphicsUnit.Pixel); return; }
		float kx = scene.Width / (float)ClientSize.Width, ky = scene.Height / (float)ClientSize.Height; // while the edge is being pulled
		g.DrawImage(scene, at, new Rectangle((int)(part.X * kx), (int)(part.Y * ky), Math.Max(1, (int)(part.Width * kx)), Math.Max(1, (int)(part.Height * ky))), GraphicsUnit.Pixel);
	}
	Point[] Leaning(Rectangle r) { int k = P(12); return new[] { new Point(r.X + k, r.Y), new Point(r.Right, r.Y), new Point(r.Right - k, r.Bottom), new Point(r.X, r.Bottom) }; }
	void Halo(Graphics g, Rectangle r, int strength) { // light around a slanted button
		for (int i = 1; i <= 7; i++) { var q = r; q.Inflate(P(i * 2), P(i * 2)); using (var b = new SolidBrush(Color.FromArgb(strength, 255, 122, 26))) g.FillPolygon(b, Leaning(q)); }
	}
	void Tick(Graphics g, float x, float y, float h) { using (var b = new SolidBrush(Hot)) g.FillPolygon(b, new[] { new PointF((x + 4) * s, y * s), new PointF((x + 9) * s, y * s), new PointF((x + 5) * s, (y + h) * s), new PointF(x * s, (y + h) * s) }); }
	void Fade(Graphics g, float x, float y, float w, Color from) { var r = new RectangleF(x * s, y * s, w * s, Math.Max(1, s)); using (var b = new LinearGradientBrush(new RectangleF(r.X - 1, r.Y, r.Width + 2, r.Height), from, Color.FromArgb(0, from), 0f)) g.FillRectangle(b, r); }
	// Slanted buttons
	void Slant(Graphics g, Rectangle r, bool lit) {
		int k = P(12);
		using (var path = new GraphicsPath()) {
			path.AddPolygon(new[] { new Point(r.X + k, r.Y), new Point(r.Right, r.Y), new Point(r.Right - k, r.Bottom), new Point(r.X, r.Bottom) });
			using (var brush = new LinearGradientBrush(new Rectangle(r.X, r.Y - 1, r.Width, r.Height + 2), lit ? Color.FromArgb(255, 178, 112) : Hot2, lit ? Hot2 : Hot, 90f)) g.FillPath(brush, path);
		}
	}
	const TextFormatFlags One = TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter;
	const TextFormatFlags Mid = One | TextFormatFlags.HorizontalCenter;
	void T(Graphics g, string text, Font font, Color color, Rectangle r, TextFormatFlags flags = One) {
		TextRenderer.DrawText(g, text, font, r, color, flags | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding | TextFormatFlags.PreserveGraphicsClipping | TextFormatFlags.PreserveGraphicsTranslateTransform);
	}
	int Width(string text, Font font) { return TextRenderer.MeasureText(text, font, new Size(9999, 999), TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix).Width; }
	int Para(Graphics g, string text, Font font, Color color, float x, float y, float w) {
		var size = TextRenderer.MeasureText(text, font, new Size(P(w), 9999), TextFormatFlags.WordBreak | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
		T(g, text, font, color, new Rectangle(P(x), P(y), P(w), size.Height + P(4)), TextFormatFlags.WordBreak);
		return (int)Math.Ceiling(size.Height / s);
	}
	void Dot(Graphics g, float x, float y) { using (var b = new SolidBrush(Hot)) g.FillEllipse(b, R(x, y, 9, 9)); }
	void Chevron(Graphics g, Rectangle r, int way, Color color) { // -1 left, 1 right, 2 down, -2 up
		float cx = r.X + r.Width / 2f, cy = r.Y + r.Height / 2f, d = 4.5f * s;
		using (var pen = new Pen(color, 1.8f * s) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round }) {
			if (Math.Abs(way) == 1) g.DrawLines(pen, new[] { new PointF(cx - way * d / 2, cy - d), new PointF(cx + way * d / 2, cy), new PointF(cx - way * d / 2, cy + d) });
			else g.DrawLines(pen, new[] { new PointF(cx - d, cy - way * d / 4), new PointF(cx, cy + way * d / 4), new PointF(cx + d, cy - way * d / 4) });
		}
	}
	void Add(string id, Rectangle r, Action click, bool inBody = false) { zones.Add(new Zone { Id = id, Box = r, Click = click, Body = inBody }); }
	void Button(Graphics g, string id, string text, Rectangle r, Action click, bool light = false, bool inBody = false) {
		bool on = hover == id;
		if (light) using (var path = Round(r, P(8))) using (var b = new LinearGradientBrush(new Rectangle(r.X, r.Y - 1, r.Width, r.Height + 2), Color.White, on ? Color.White : Color.FromArgb(226, 217, 208), 90f)) g.FillPath(b, path);
		else Box(g, r, 8, Field, on ? Hot : Color.FromArgb(62, 56, 51));
		T(g, text, bold, light ? Back : Ink, r, Mid);
		Add(id, r, click, inBody);
	}

	bool Shown(Setting x) {
		var q = search.Text.Trim();
		if (q != "" && (x.Label + " " + x.Group + " " + x.Section).IndexOf(q, StringComparison.CurrentCultureIgnoreCase) < 0) return false;
		if (!Whole && x.Section != part) return false;
		return !onlyChanged || (x.Kind == Kind.File ? unlocker : v[x.Id] != def[x.Id]);
	}

	protected override void OnPaintBackground(PaintEventArgs e) { Scene(e.Graphics, e.ClipRectangle, false); }
	protected override void OnPaint(PaintEventArgs e) {
		var g = e.Graphics;
		g.SmoothingMode = SmoothingMode.AntiAlias;
		if (ox != 0 || oy != 0) g.TranslateTransform(ox, oy);
		if (!InGame && !Covered && Real(JoinBox).Contains(e.ClipRectangle)) { Scene(g, Real(JoinBox)); Join(g); return; } // only the button moves
		zones.Clear();
		// The content is drawn first and clipped, the header and footer go over it.
		if (OnControls) KeysPage(g); else if (page == "set") { Settings(g); Side(g); } else if (page == "saves") SavesPage(g); else if (page == "sys") SystemPage(g); else RunPage(g);
		Header(g); Footer(g);
		if (menu) Menu(g);
		if (Covered) Cover(g);
		TopStrip(g);
	}

	// The way to the Discord server: its icon, alive under the mouse, with a short gleam now and then.
	readonly Timer beat = new Timer { Interval = 33 }; float warm; int gleam = -1, calm; const int Sweep = 26;
	Rectangle JoinBox { get { return R(952, 20, 192, 54); } }
	Rectangle Real(Rectangle r) { r.Offset(ox, oy); return r; }
	void Beat() {
		bool on = hover == "chat"; float want = on ? 1 : 0; bool move = Math.Abs(warm - want) > 0.01f;
		warm = move ? warm + (want - warm) * 0.28f : want;
		if (gleam >= 0) { move = true; if (++gleam > Sweep) gleam = -1; }
		else if (++calm > 240) { calm = 0; if (!on && ActiveForm == this && game == null && !outside && !Covered) gleam = 0; }
		if (move || on) Invalidate(Real(JoinBox));
		if (Turning || turn != 0) { spun++; turn = Turning ? (turn + 15) % 360 : 0; if (page == "sys" && tab == "Health") Invalidate(Real(UpdateBox)); }
	}
	static Color Blend(Color a, Color b, float t) { return Color.FromArgb((int)(a.R + (b.R - a.R) * t), (int)(a.G + (b.G - a.G) * t), (int)(a.B + (b.B - a.B) * t)); }
	void Join(Graphics g) {
		var r = JoinBox; r.Inflate(-P(2), -P(2)); bool lit = hover == "chat"; var ink = Blend(Ink, Back, warm);
		using (var path = Round(r, P(12))) {
			using (var b = new LinearGradientBrush(new Rectangle(r.X, r.Y - 1, r.Width, r.Height + 2), Blend(Color.FromArgb(58, 32, 14), Hot2, warm), Blend(Color.FromArgb(34, 20, 11), Hot, warm), 90f)) g.FillPath(b, path);
			if (gleam >= 0) {
				var kept = g.Save(); g.SetClip(path, CombineMode.Intersect); float x = r.X - 60 * s + (r.Width + 90 * s) * gleam / Sweep;
				using (var b = new SolidBrush(Color.FromArgb(70, 255, 214, 170))) g.FillPolygon(b, new[] { new PointF(x + 18 * s, r.Y), new PointF(x + 46 * s, r.Y), new PointF(x + 28 * s, r.Bottom), new PointF(x, r.Bottom) });
				g.Restore(kept);
			}
			using (var pen = new Pen(Hot, 1.6f * s)) g.DrawPath(pen, path);
		}
		// The server icon: a puck between two sticks. Under the mouse the puck jumps like at a faceoff.
		float side = 38 * s, left = r.X + 7 * s, top = r.Y + (r.Height - side) / 2, unit = side / 720f; var front = Blend(Back, Hot, warm);
		Box(g, new Rectangle((int)left, (int)top, (int)side, (int)side), 9, Blend(Hot, Back, warm), Color.Empty);
		Func<float, float, PointF> at = (px, py) => new PointF(left + (px - 152) * unit, top + (py - 152) * unit);
		float open = 26 * warm, jump = lit ? (float)Math.Abs(Math.Sin(Environment.TickCount / 170.0)) * 90 * warm : 0;
		using (var pen = new Pen(front, 87 * unit) { StartCap = LineCap.Round, EndCap = LineCap.Round }) { g.DrawLine(pen, at(285 - open, 322), at(436, 702)); g.DrawLine(pen, at(740 + open, 322), at(587, 702)); }
		var puck = at(398, 303 - jump); using (var b = new SolidBrush(front)) g.FillEllipse(b, puck.X, puck.Y, 228 * unit, 133 * unit);
		T(g, "Join server", tile, ink, R(1006, 25, 132, 26)); T(g, "BULY on Discord", small, Blend(Soft, Back, warm), R(1006, 47, 132, 20));
	}
	void OpenServer() { try { Process.Start(Invite); } catch (Exception e) { Say("Could not open the browser: " + e.Message, true); } }

	void Header(Graphics g) {
		int all = ClientSize.Width; Scene(g, new Rectangle(0, 0, all, oy + P(Top)));
		using (var b = new SolidBrush(Color.FromArgb(26, 255, 220, 190))) g.FillRectangle(b, -ox, P(Top - 1), all, Math.Max(1, P(1)));
		Fade(g, -ox / s, Top - 1, 760 + ox / s, Color.FromArgb(190, Hot));
		// The mark: a puck between two blades
		Box(g, R(36, 26, 42, 42), 10, Hot, Color.Empty);
		using (var pen = new Pen(Back, 4.2f * s) { StartCap = LineCap.Round, EndCap = LineCap.Round }) {
			g.DrawLine(pen, P(45), P(36), P(53), P(56)); g.DrawLine(pen, P(69), P(36), P(61), P(56));
		}
		using (var b = new SolidBrush(Back)) g.FillEllipse(b, R(51, 36, 12, 7));
		T(g, "BULY", logo, Ink, R(90, 24, 110, 46));
		if (InGame) { GameHeader(g); return; }
		float x = 206;
		foreach (var t in new[] { new[] { "set", "SETTINGS" }, new[] { "saves", "SAVES" }, new[] { "sys", "SYSTEM" }, new[] { "run", "LAST GAME" } }) {
			var id = t[0]; float w = Width(t[1], nav) / s + 40; var r = R(x, 26, w, 42);
			bool sel = page == id;
			if (sel) { Halo(g, r, 7); Slant(g, r, false); } else if (hover == "page" + id) using (var b = new SolidBrush(Color.FromArgb(18, 255, 220, 190))) g.FillPolygon(b, Leaning(r));
			T(g, t[1], nav, sel ? Back : hover == "page" + id ? Ink : Soft, r, Mid);
			Add("page" + id, r, delegate { if (page != id) search.Text = ""; page = id; if (id == "saves" && root != null) backups = Core.Backups(root); Invalidate(); });
			x += w + 2;
		}
		bool find = !Covered && (page == "set" || page == "sys" && tab == "Logs"); if (search.Visible != find) search.Visible = find; // only on a change, or the window would redraw forever and the timers would never get their turn
		if (root == null) T(g, "Not set up yet", small, Warn, R(x + 10, 28, 936 - x - 10, 38), One | TextFormatFlags.Right);
		Join(g); Add("chat", JoinBox, OpenServer);
		var cue = page == "sys" ? "Filter lines" : "Find a setting"; if (cue != cueNow) { cueNow = cue; try { SendMessage(search.Handle, 0x1501, (IntPtr)1, cue); } catch { } }
		if (page == "sys") {
			x = 36;
			foreach (var name in new[] { "Health", "Runtimes", "Logs" }) {
				var n = name; float w; var r = TabTitle(g, n, x, tab == n, hover == "tab" + n, out w);
				Add("tab" + n, r, delegate { tab = n; search.Text = ""; if (n == "Logs") LoadLog(true); Invalidate(); }); x += w + 32;
			}
			if (tab != "Logs") return;
		}
		else if (page != "set") { T(g, page == "saves" ? "Back up and restore your saves" : "How it really ran", body, Soft, R(36, 95, 600, 36)); return; }
		if (page == "set") {
		// Sections
		x = 36;
		string current = Current;
		foreach (var name in Core.Sections.Concat(new[] { ControlsTab })) {
			var n = name; float w; var r = TabTitle(g, n, x, n == current, hover == "sec" + n, out w);
			Add("sec" + n, r, delegate { Section(n); });
			x += w + 32;
		}
		}
		var box = R(SideX, 92, 340, 38);
		using (var path = Round(box, P(8))) using (var b = new SolidBrush(Field)) using (var pen = new Pen(search.Focused ? Hot : Color.FromArgb(62, 56, 51), s)) { g.FillPath(b, path); g.DrawPath(pen, path); } Add("find", box, delegate { search.Focus(); }); // flat, the text box in it has one colour
		using (var pen = new Pen(Soft, 1.6f * s)) { g.DrawEllipse(pen, R(819, 104, 11, 11)); g.DrawLine(pen, P(829), P(114), P(833), P(118)); }
		if (search.Text != "") { var r = R(1108, 96, 30, 30); T(g, "×", h1, Soft, r, Mid); Add("clear", r, delegate { search.Text = ""; }); }
	}

	// The width as GDI really draws it: MeasureText adds a reserve, which the line under a tab would show.
	[DllImport("gdi32.dll", CharSet = CharSet.Unicode)] static extern bool GetTextExtentPoint32W(IntPtr dc, string text, int length, out Size size);
	[DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr dc, IntPtr what);
	[DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr what);
	[DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr window);
	[DllImport("user32.dll")] static extern int ReleaseDC(IntPtr window, IntPtr dc);
	readonly Dictionary<string, int> exact = new Dictionary<string, int>();
	int Exact(string text, Font font) {
		int w; if (exact.TryGetValue(text, out w)) return w;
		IntPtr dc = GetDC(IntPtr.Zero), f = font.ToHfont(), old = SelectObject(dc, f); Size size; w = GetTextExtentPoint32W(dc, text, text.Length, out size) ? size.Width : Width(text, font);
		SelectObject(dc, old); DeleteObject(f); ReleaseDC(IntPtr.Zero, dc); return exact[text] = w;
	}
	// A tab with the line exactly under its text
	Rectangle TabTitle(Graphics g, string text, float x, bool on, bool over, out float w) {
		w = Exact(text, bold) / s;
		T(g, text, on ? bold : body, on || over ? Ink : Soft, R(x - 12, 95, w + 24, 36), Mid);
		if (on) using (var path = Round(R(x, Top - 5, w, 5), P(2))) using (var b = new SolidBrush(Hot)) g.FillPath(b, path);
		return R(x - 12, 90, w + 24, Top - 92);
	}

	void GameHeader(Graphics g) {
		float x = 206;
		string current = Current;
		foreach (var name in Core.Sections) {
			var n = name; float w = Width(n, nav) / s + 40; var r = R(x, 26, w, 42); bool sel = n == current;
			if (sel) Slant(g, r, false);
			T(g, n, nav, sel ? Back : hover == "sec" + n ? Ink : Soft, r, Mid);
			Add("sec" + n, r, delegate { Section(n); });
			x += w + 2;
		}
		Button(g, "close", "Close  Esc", R(1024, 28, 120, 38), delegate { host.hud.CloseMenu(); });
		var live = host.hud.Now;
		bool made = live != null && live.Generating && host.hud.Times > 1;
		string limit = live == null || live.Limit == null ? "Measuring…" : live.Limit == "GPU" ? "Limited by the GPU" : live.Limit == "CPU" ? "Limited by the CPU" : live.Limit == "other program" ? "Another program uses the GPU" : "Capped at " + live.Cap + " FPS";
		T(g, limit, h2, Ink, R(36, 82, 500, 26));
		T(g, live == null ? "" : "1% low " + live.Low1.ToString("0") + "  ·  " + Pane.N(live.Ready) + " shaders ready", small, Soft, R(36, 107, 500, 22));
		if (live != null && live.Real > 0) T(g, (live.Real * (made ? host.hud.Times : 1)).ToString("0") + " FPS" + (made ? "  (" + live.Real.ToString("0") + " real)" : ""), logo, Ink, R(644, 84, 500, 46), One | TextFormatFlags.Right);
	}
	void Section(string n) { part = n; page = "set"; onlyChanged = false; search.Text = ""; scroll = 0; grab = null; if (n != ControlsTab && Core.Find(selected).Section != n) selected = Core.All.First(x => x.Section == n).Id; Invalidate(); }

	void Settings(Graphics g) {
		var view = R(0, Top, SideX - 16, Foot - Top);
		g.SetClip(view);
		rows.Clear();
		float y0 = Top + 18, y = y0 - scroll;
		string section = null, group = null;
		if (!Whole && part == Core.Sections[0]) {
			T(g, Pc.Gpu == "" ? "Profile" : "Profile for " + Pc.Gpu, h1, Ink, R(54, y, 600, 34)); y += 44;
			var current = Core.PresetName(v); var names = Core.Presets.Concat(new[] { "Custom" }).ToArray();
			for (int i = 0; i < names.Length; i++) {
				var n = names[i]; var r = R(48 + (i == 0 ? 0 : 54 + i * 130), y, i == 0 ? 186 : 132, 58); bool sel = n == current, own = n == "Custom";
				if (sel) { Halo(g, r, 8); Slant(g, r, false); }
				else {
					bool over = hover == "tile" + n && !own;
					using (var b = new LinearGradientBrush(new Rectangle(r.X, r.Y - 1, r.Width, r.Height + 2), over ? Color.FromArgb(66, 52, 42) : Color.FromArgb(own ? 90 : 236, 44, 39, 35), over ? Color.FromArgb(44, 34, 28) : Color.FromArgb(own ? 90 : 236, 27, 24, 22), 90f)) g.FillPolygon(b, Leaning(r));
					using (var pen = new Pen(over ? Hot : Color.FromArgb(own ? 40 : 80, 120, 108, 98), s)) g.DrawPolygon(pen, Leaning(r));
				}
				T(g, n, tile, sel ? Back : own ? Dim : Ink, R(r.X / s, y + 9, r.Width / s, 22), Mid);
				T(g, n == "Recommended" ? "Made for your PC" : n == "Smooth" ? "Even frames" : n == "Max FPS" ? "Speed first" : n == "Quality" ? "Looks first" : "Your own mix", small, sel ? Color.FromArgb(70, 32, 8) : own ? Dim : Soft, R(r.X / s, y + 31, r.Width / s, 18), Mid);
				if (!own) Add("tile" + n, r, delegate { Keep(delegate { v = Profile(n, v); }, true); Say(n == "Recommended" ? Core.Why(v) : "", false); }, true);
			}
			y += 68; T(g, Core.Reason(), small, Core.Known == null ? Soft : Ink, R(54, y, 714, 22), One | TextFormatFlags.EndEllipsis); y += 34;
		}
		foreach (var x in Core.All) {
			if (!Shown(x)) continue;
			if (x.Section != section) {
				if (section != null) y += 26;
				section = x.Section; group = null;
				if (Whole || section != Core.Sections[0]) { Tick(g, 42, y + 8, 18); T(g, section, h1, Ink, R(60, y, 500, 34)); y += 42; } // under the profiles the tab says it
			}
			if (x.Group != group) {
				group = x.Group; y += 4;
				T(g, group, h2, Soft, R(54, y, 500, 26)); float after = 54 + Width(group, h2) / s + 14; Fade(g, after, y + 13, 772 - after, Color.FromArgb(70, 190, 170, 150)); y += 32;
			}
			rows[x.Id] = (int)(y + scroll - y0);
			if (y > Top - 60 && y < Foot) Row(g, x, y);
			y += 56;
		}
		content = (int)(y + scroll - y0) + 30;
		if (section == null) T(g, onlyChanged ? "Everything is at its default." : "Nothing found.", body, Soft, R(54, Top + 24, 600, 30));
		// Scroll bar
		int visible = Foot - Top;
		if (content > visible) {
			float size = Math.Max(50, visible * visible / (float)content), at = Top + (visible - size) * scroll / (content - visible);
			g.ResetClip();
			Box(g, R(SideX - 14, at + 4, 5, size - 8), 3, dragging ? Soft : Dim, Color.Empty);
		}
		g.ResetClip();
	}

	void Row(Graphics g, Setting x, float y) {
		var id = x.Id; var row = R(36, y, 736, 52);
		bool sel = selected == id;
		using (var path = Round(row, P(9))) {
			if (sel) {
				using (var b = new LinearGradientBrush(new Rectangle(row.X - 1, row.Y, row.Width + 2, row.Height), Color.FromArgb(96, 200, 88, 20), Color.FromArgb(150, 34, 29, 26), 0f)) g.FillPath(b, path);
				using (var pen = new Pen(Color.FromArgb(150, Hot), s)) g.DrawPath(pen, path);
			} else using (var b = new SolidBrush(hover != null && hover.EndsWith(id) ? Color.FromArgb(190, 40, 35, 31) : Color.FromArgb(150, 25, 22, 20))) g.FillPath(b, path);
		}
		Add("row" + id, row, delegate { selected = id; Invalidate(); }, true);
		var warn = Core.Warning(x, v, unlocker);
		T(g, x.Label, body, warn != null && warn.StartsWith("Not active") ? Dim : Ink, R(54, y, 300, 52));
		bool changed = x.Kind == Kind.File ? unlocker : v[id] != def[id];
		if (changed) Dot(g, 54 + Width(x.Label, body) / s + 10, y + 22);
		if (x.Kind == Kind.File) {
			if (!InGame) Button(g, "pick", "Browse", R(660, y + 7, 100, 38), PickUnlocker, false, true);
			T(g, unlocker ? "MFGUnlocker.dll" : "not selected", body, unlocker ? Ink : Soft, R(476, y, 146, 52), One | TextFormatFlags.Right);
			if (unlocker && !InGame) { var r = R(626, y + 7, 30, 38); T(g, "×", h1, hover == "drop" ? Ink : Soft, r, Mid); Add("drop", r, DropUnlocker, true); }
			return;
		}
		if (x.Values.Length == 2 && x.Names[0] == "Off") {
			bool lit = v[id] == x.Values[1]; var sw = R(708, y + 14, 52, 26);
			if (x.Names[1] != "On") T(g, "test", small, Soft, R(600, y, 96, 52), One | TextFormatFlags.Right);
			Box(g, sw, 13, lit ? (hover == "switch" + id ? Hot2 : Hot) : hover == "switch" + id ? Dim : Line, Color.Empty);
			using (var b = new SolidBrush(lit ? Back : Ink)) g.FillEllipse(b, R(lit ? 737 : 711, y + 17, 20, 20));
			Add("switch" + id, sw, delegate { Set(id, x.Values[lit ? 0 : 1]); }, true);
			return;
		}
		var field = R(476, y + 6, 284, 40);
		Box(g, field, 8, Field, Color.Empty);
		var values = Core.ValuesOf(x, v); int at = Array.IndexOf(values, v[id]);
		T(g, Core.NameOf(x, v), bold, Ink, R(510, y + 6, 216, 32), Mid | TextFormatFlags.EndEllipsis);
		float w = Math.Min(16, 190f / values.Length - 3), start = 618 - (values.Length * (w + 3) - 3) / 2;
		for (int i = 0; i < values.Length; i++) Box(g, R(start + i * (w + 3), y + 39, w, 3), 1.5f, i == at ? Hot : Line, Color.Empty);
		var left = R(476, y + 6, 40, 40); var right = R(720, y + 6, 40, 40);
		Chevron(g, left, -1, at == 0 ? Dim : hover == "left" + id ? Hot : Ink);
		Chevron(g, right, 1, at == values.Length - 1 ? Dim : hover == "right" + id ? Hot : Ink);
		Add("left" + id, left, delegate { Step(id, -1); }, true); Add("right" + id, right, delegate { Step(id, 1); }, true);
	}

	// --- controls: which key or button does what. Saved right away, the game takes them at its start. ---
	const string ControlsTab = "Controls"; string grab; List<KeyValuePair<string, string>> keyMap = new List<KeyValuePair<string, string>>(), padMap = new List<KeyValuePair<string, string>>();
	bool OnControls { get { return page == "set" && !Whole && part == ControlsTab; } }
	static readonly string[][] Moves = {
		new[] { "Sticks", "LeftStickUp=Left stick up", "LeftStickDown=Left stick down", "LeftStickLeft=Left stick left", "LeftStickRight=Left stick right", "L3=Left stick press, L3", "RightStickUp=Right stick up", "RightStickDown=Right stick down", "RightStickLeft=Right stick left", "RightStickRight=Right stick right", "R3=Right stick press, R3" },
		new[] { "Buttons", "Cross=Cross", "Circle=Circle", "Square=Square", "Triangle=Triangle", "L1=L1", "R1=R1", "L2=L2", "R2=R2" },
		new[] { "Directions", "Up=D-pad up", "Down=D-pad down", "Left=D-pad left", "Right=D-pad right" },
		new[] { "Menu", "Options=Options", "TouchPad=Touchpad press", "TouchPadRight=Touchpad press, right side", "TouchPadMode=Touchpad mode", "SpeakerVolume=Controller speaker volume", "VibrationIntensity=Vibration strength", "TriggerEffectIntensity=Trigger strength" } };
	static readonly Dictionary<string, string> PadWords = new Dictionary<string, string> { { "South", "A / Cross" }, { "East", "B / Circle" }, { "West", "X / Square" }, { "North", "Y / Triangle" }, { "LeftShoulder", "LB / L1" }, { "RightShoulder", "RB / R1" }, { "LeftTrigger", "LT / L2" }, { "RightTrigger", "RT / R2" },
		{ "DpadUp", "D-pad up" }, { "DpadDown", "D-pad down" }, { "DpadLeft", "D-pad left" }, { "DpadRight", "D-pad right" }, { "LeftStick", "Left stick press" }, { "RightStick", "Right stick press" }, { "Start", "Menu / Options" }, { "Back", "View / Create" }, { "Touchpad", "Touchpad" }, { "Guide", "Xbox / PS" }, { "Misc1", "Share / Mic" } };
	void LoadMaps() { try { keyMap = Starter.Mapping(root, true); padMap = Starter.Mapping(root, false); } catch { } }
	void SetMap(bool keys, string what, string value) { // null = everything back to the defaults
		if (Running("Faceoff")) { Say("Faceoff is open. Close it and try again.", true); return; }
		Dictionary<string, string> next = null; string lost = null;
		if (what != null) {
			next = (keys ? keyMap : padMap).ToDictionary(x => x.Key, x => x.Value); var before = next[what];
			if (value != "") foreach (var k in next.Keys.ToList()) if (k != what && next[k] == value) { next[k] = before; lost = k; } // one key does one thing, so the two trade places
			next[what] = value;
		}
		bool game = Running("kyty_emulator"); if (!game) mapWas = null; else if (mapWas == null) mapWas = MapText(); // what the running game uses
		var late = game ? " It applies after the game restarts." : "";
		try { Core.SetMap(root, keys ? "keys" : "pad", next); LoadMaps(); Say((what == null ? "The default " + (keys ? "keys" : "buttons") + " are back." : lost == null ? "Saved." : next[lost] == "" ? Word(lost) + " has no " + (keys ? "key" : "button") + " now. Saved." : Word(what) + " and " + Word(lost) + " traded places. Saved.") + late, lost != null && next[lost] == ""); } catch (Exception e) { Say(e.Message, true); }
	}
	string mapWas; string MapText() { return string.Join("|", keyMap.Concat(padMap).Select(x => x.Key + "=" + x.Value)); }
	bool MapWaits { get { if (mapWas == null) return false; if (!Running("kyty_emulator")) { mapWas = null; return false; } return mapWas != MapText(); } }
	static string Word(string id) { foreach (var group in Moves) foreach (var x in group.Skip(1)) if (x.StartsWith(id + "=")) return x.Substring(id.Length + 1); return id; }
	void KeysPage(Graphics g) {
		var view = R(0, Top, SideX - 16, Foot - Top); g.SetClip(view); rows.Clear();
		float y0 = Top + 18, y = y0 - scroll;
		T(g, "Action", small, Soft, R(54, y, 200, 24)); T(g, "Keyboard and mouse", small, Soft, R(354, y, 200, 24), Mid); T(g, "Controller", small, Soft, R(566, y, 200, 24), Mid); y += 32;
		foreach (var group in Moves) {
			T(g, group[0], h2, Soft, R(54, y, 300, 26)); float after = 54 + Width(group[0], h2) / s + 14; Fade(g, after, y + 13, 772 - after, Color.FromArgb(70, 190, 170, 150)); y += 32;
			foreach (var x in group.Skip(1)) {
				var id = x.Substring(0, x.IndexOf('=')); var name = x.Substring(x.IndexOf('=') + 1);
				if (y > Top - 60 && y < Foot) {
					using (var path = Round(R(36, y, 736, 46), P(9))) using (var b = new SolidBrush(Color.FromArgb(150, 25, 22, 20))) g.FillPath(b, path);
					T(g, name, body, Ink, R(54, y, 292, 46), One | TextFormatFlags.EndEllipsis);
					Cell(g, true, id, R(354, y + 5, 200, 36)); if (padMap.Any(a => a.Key == id)) Cell(g, false, id, R(566, y + 5, 200, 36));
				}
				y += 50;
			}
			y += 10;
		}
		content = (int)(y + scroll - y0) + 20; int visible = Foot - Top;
		g.ResetClip(); if (content > visible) { float size = Math.Max(50, visible * visible / (float)content), at = Top + (visible - size) * scroll / (content - visible); Box(g, R(SideX - 14, at + 4, 5, size - 8), 3, dragging ? Soft : Dim, Color.Empty); }
		// what to do
		Box(g, R(SideX, Top + 18, 340, 196), 10, Card, Line); T(g, "How it works", h1, Ink, R(SideX + 18, Top + 30, 304, 34));
		Para(g, "Click a field, then press the key or the mouse button you want. Esc cancels, right click empties the field.", body, Soft, SideX + 18, Top + 70, 304);
		Para(g, "The names are those of the PS5 controller. What they do on the ice is set in the game.", small, Soft, SideX + 18, Top + 158, 304);
		Button(g, "defkeys", "Default keys", R(SideX, Top + 230, 164, 42), delegate { SetMap(true, null, null); }); Button(g, "defpad", "Default buttons", R(SideX + 176, Top + 230, 164, 42), delegate { SetMap(false, null, null); });
		if (MapWaits) { Box(g, R(SideX, Top + 290, 340, 92), 10, Card, Hot); T(g, "Restart the game", h2, Hot, R(SideX + 18, Top + 300, 304, 26)); Para(g, "It still runs with the old controls. The new ones work after you close it and start it again.", small, Ink, SideX + 18, Top + 328, 304); }
	}
	void Cell(Graphics g, bool keys, string id, Rectangle r) {
		var zone = (keys ? "key:" : "pad:") + id; bool wait = grab == zone, on = hover == zone; var now = (keys ? keyMap : padMap).Where(x => x.Key == id).Select(x => x.Value).FirstOrDefault() ?? "";
		Box(g, r, 8, Field, wait || on ? Hot : Color.FromArgb(62, 56, 51)); string word;
		T(g, wait ? "Press a key…" : now == "" ? "–" : keys ? now.Replace("Mouse:", "Mouse ").Replace("Return", "Enter") : PadWords.TryGetValue(now, out word) ? word : now, bold, wait ? Hot : now == "" ? Dim : Ink, r, Mid | TextFormatFlags.EndEllipsis);
		Add(zone, r, delegate { grab = zone; }, true);
	}
	// The emulator gets a button from a list, so it works with every controller, connected or not.
	void PadPicker(Graphics g) {
		var id = grab.Substring(4); int n = Starter.PadButtons.Length, lines = (n + 2) / 3; float h = 190 + lines * 48, top = (H - h) / 2;
		Box(g, R(270, top, 640, h), 16, Card, Line); T(g, "CONTROLLER", h2, Hot, R(306, top + 26, 300, 28)); T(g, Word(id), logo, Ink, R(306, top + 54, 560, 50), One | TextFormatFlags.EndEllipsis);
		var now = padMap.Where(x => x.Key == id).Select(x => x.Value).FirstOrDefault();
		for (int i = 0; i < n; i++) { var b = Starter.PadButtons[i]; string word; Button(g, "pick" + b, PadWords.TryGetValue(b, out word) ? word : b, R(306 + i % 3 * 192, top + 116 + i / 3 * 48, 184, 40), delegate { grab = null; SetMap(false, id, b); }, b == now); }
		Button(g, "padnone", "Nothing", R(306, top + h - 62, 120, 40), delegate { grab = null; SetMap(false, id, ""); }); Button(g, "padback", "Cancel", R(754, top + h - 62, 120, 40), delegate { grab = null; });
	}
	[DllImport("user32.dll")] static extern short GetKeyState(int key);
	[DllImport("user32.dll")] static extern uint MapVirtualKeyW(uint code, uint how);
	static string KeyName(Keys k, bool extended) { // null = this key can't be used
		if (k == Keys.ShiftKey) return GetKeyState(0xA0) < 0 ? "Left Shift" : null; if (k == Keys.ControlKey) return GetKeyState(0xA2) < 0 ? "Left Ctrl" : null; if (k == Keys.Menu) return GetKeyState(0xA4) < 0 ? "Left Alt" : null;
		if (k == Keys.Return) return extended ? "Keypad Enter" : "Return"; if (k >= Keys.NumPad0 && k <= Keys.NumPad9) return "Keypad " + (k - Keys.NumPad0); if (k == Keys.F9 || k == Keys.F10 || k == Keys.F11) return null; // BULY and the emulator use them
		var names = new Dictionary<Keys, string> { { Keys.Back, "Backspace" }, { Keys.Capital, "CapsLock" }, { Keys.Prior, "PageUp" }, { Keys.Next, "PageDown" }, { Keys.Divide, "Keypad /" }, { Keys.Multiply, "Keypad *" }, { Keys.Subtract, "Keypad -" }, { Keys.Add, "Keypad +" }, { Keys.Decimal, "Keypad ." } };
		string name; if (names.TryGetValue(k, out name)) return name; if (Starter.GoodKey(k.ToString()) && k.ToString().Length > 1) return k.ToString();
		uint c = MapVirtualKeyW((uint)k, 2); if (c == 0 || (c & 0x80000000) != 0) return null; name = char.ToUpperInvariant((char)c).ToString(); if (!Starter.GoodKey(name)) return null; return c > 127 ? ((char)c).ToString() : name;
	}
	bool GrabKey(Keys key, bool extended) {
		if (grab == null) return false; var k = key & Keys.KeyCode; if (k == Keys.Escape) { grab = null; Invalidate(); return true; } if (!grab.StartsWith("key:")) return true;
		var name = KeyName(k, extended); if (name == null) { Say("That key can't be used. Try another one.", true); return true; }
		var id = grab.Substring(4); grab = null; SetMap(true, id, name); Invalidate(); return true;
	}
	void GrabMouse(MouseEventArgs e) { // a click while a field waits
		var id = grab.Substring(4); var z = At(e.Location); if (e.Button == MouseButtons.Left && (z == null || z.Id != grab)) { grab = null; if (z != null && z.Id != "find") z.Click(); Invalidate(); return; }
		var name = e.Button == MouseButtons.Left ? "Mouse:Left" : e.Button == MouseButtons.Right ? "Mouse:Right" : e.Button == MouseButtons.Middle ? "Mouse:Middle" : e.Button == MouseButtons.XButton1 ? "Mouse:X1" : "Mouse:X2"; grab = null; SetMap(true, id, name); Invalidate();
	}

	void Side(Graphics g) {
		// What is really drawn
		Box(g, R(SideX, Top + 18, 340, 84), 10, Card, Line);
		T(g, "Rendered at", small, Soft, R(SideX + 18, Top + 28, 150, 22)); T(g, Core.RenderSize(v), logo, Ink, R(SideX + 18, Top + 50, 190, 42));
		int real = v["fps_limit"] == "0" ? 0 : int.Parse(v["fps_limit"]), times = v["frame_gen"] == "off" ? 1 : int.Parse(v["frame_gen"]);
		T(g, times == 1 ? "FPS limit" : "Real / on screen", small, Soft, R(SideX + 172, Top + 28, 150, 22), One | TextFormatFlags.Right);
		T(g, real == 0 ? "unlimited" : times == 1 ? real.ToString() : real + " / up to " + real * times, times == 1 && real != 0 ? logo : h2, times == 1 ? Ink : Hot, R(SideX + 200, Top + 50, 122, 42), One | TextFormatFlags.Right);
		// The selected option
		var x = Core.Find(selected);
		var warn = Core.Warning(x, v, unlocker);
		float y = Top + 118, inner = 304;
		Func<string, Font, int> tall = (text, font) => (int)Math.Ceiling(TextRenderer.MeasureText(text, font, new Size(P(inner), 9999), TextFormatFlags.WordBreak | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix).Height / s);
		bool canReset = x.Kind != Kind.File && v[x.Id] != def[x.Id];
		
		int fpsTall = x.Fps == "" ? 0 : tall(x.Fps, bold) + 26, delayTall = x.Delay == "" ? 0 : tall(x.Delay, bold) + 26;
		float height = 58 + tall(x.Help, body) + 12 + (warn == null ? 0 : tall(warn, small) + 12) + fpsTall + delayTall + (canReset ? 52 : 6) + (InGame ? tall("Now", bold) + 26 : 0);
		Box(g, R(SideX, y, 340, height), 10, Card, Line);
		T(g, x.Label, Width(x.Label, h1) > P(inner) ? h2 : h1, Ink, R(SideX + 18, y + 12, inner, 34), One | TextFormatFlags.EndEllipsis);
		float at = y + 52;
		at += Para(g, x.Help, body, Soft, SideX + 18, at, inner) + 12;
		if (warn != null) at += Para(g, warn, small, Warn, SideX + 18, at, inner) + 12;
		if (InGame) { T(g, "Applies", small, Soft, R(SideX + 18, at, inner, 20)); at += 20; at += Para(g, Instant(x) ? "Now" : "After the game restarts", bold, Instant(x) ? Hot : Ink, SideX + 18, at, inner) + 6; }
		Action<string, string> fact = (name, text) => { T(g, name, small, Soft, R(SideX + 18, at, inner, 20)); at += 20; at += Para(g, text, bold, Ink, SideX + 18, at, inner) + 6; };
		if (x.Fps != "") fact("Affects FPS", x.Fps);
		if (x.Delay != "") fact("Input delay", x.Delay);
		if (canReset) {
			var id = x.Id;
			Button(g, "reset", "Reset", R(SideX + 18, at + 4, 100, 36), delegate { Set(id, id == "quality" ? Core.QualityValues(v["upscaler"])[v["upscaler"] == "off" || v["upscaler"] == "fsr" ? 0 : Array.IndexOf(Core.QualityValues(v["upscaler"]), "quality")] : def[id]); });
		}
		Button(g, "changed", onlyChanged ? "Show all" : "Show changed (" + Changed + ")", R(SideX, y + height + 14, 190, 42), delegate { onlyChanged = !onlyChanged; if (!onlyChanged) part = Core.Find(selected).Section; scroll = 0; Invalidate(); }, true);
	}

	void SavesPage(Graphics g) {
		if (backups.Length == 0) {
			Box(g, R(250, Top + 92, 680, 330), 16, Card, Line); Mark(g, 540, Top + 128, 100, Hot);
			T(g, "No backups yet", logo, Ink, R(250, Top + 226, 680, 44), Mid);
			T(g, "A backup keeps your progress, careers and game settings in a safe place. Make one before every update.", body, Soft, R(330, Top + 276, 520, 48), TextFormatFlags.WordBreak | TextFormatFlags.HorizontalCenter);
			Button(g, "backup", "Back up now", R(446, Top + 344, 140, 44), BackupNow, true); Button(g, "opensaves", "Open saves", R(598, Top + 344, 136, 44), delegate { if (root != null) OpenFolder(Core.SaveFolder(root)); });
			return;
		}
		Tick(g, 42, Top + 36, 18); T(g, "Backups (" + backups.Length + ")", h1, Ink, R(60, Top + 28, 500, 34));
		Button(g, "opensaves", "Open saves", R(850, Top + 26, 130, 40), delegate { if (root != null) OpenFolder(Core.SaveFolder(root)); });
		Button(g, "backup", "Back up now", R(992, Top + 26, 134, 40), BackupNow, true);
		for (int i = 0; i < Math.Min(7, backups.Length); i++) {
			var n = backups[i]; float y = Top + 88 + i * 60;
			using (var path = Round(R(46, y, 1098, 55), P(9))) using (var b = new SolidBrush(Color.FromArgb(150, 25, 22, 20))) g.FillPath(b, path); Tick(g, 60, y + 19, 18);
			T(g, n, bold, Ink, R(82, y, 700, 56));
			Button(g, "restore" + n, "Restore", R(1020, y + 9, 106, 38), delegate { Restore(n); });
		}
		if (backups.Length > 7) T(g, "Older backups are in the _SaveData_backups folder.", small, Soft, R(54, Foot - 40, 600, 24));
	}

	void Check(Graphics g, ref float y, bool? ok, string name, string text, string button = null, Action click = null) {
		using (var path = Round(R(46, y, 740, 56), P(9))) using (var b = new SolidBrush(Color.FromArgb(150, 25, 22, 20))) g.FillPath(b, path);
		Box(g, R(58, y + 11, 34, 34), 17, ok == true ? Color.FromArgb(40, 94, 208, 122) : ok == false ? Color.FromArgb(46, 255, 196, 92) : Field, Color.Empty);
		using (var pen = new Pen(ok == true ? Color.FromArgb(94, 208, 122) : ok == false ? Warn : Soft, 2.2f * s) { StartCap = LineCap.Round, EndCap = LineCap.Round }) {
			if (ok == true) g.DrawLines(pen, new[] { new Point(P(68), P(y + 28)), new Point(P(73), P(y + 33)), new Point(P(82), P(y + 23)) });
			else if (ok == false) { g.DrawLine(pen, P(75), P(y + 20), P(75), P(y + 29)); g.DrawLine(pen, P(75), P(y + 35), P(75), P(y + 35.5f)); }
			else g.DrawLine(pen, P(70), P(y + 28), P(80), P(y + 28));
		}
		T(g, name, bold, Ink, R(104, y + 7, 460, 24));
		T(g, text, small, ok == false ? Warn : Soft, R(104, y + 31, button == null ? 666 : 520, 22), One | TextFormatFlags.EndEllipsis);
		if (button != null) Button(g, "do" + name, button, R(638, y + 9, 136, 38), click);
		y += 60;
	}
	void SystemPage(Graphics g) { if (tab == "Runtimes") RuntimesPage(g); else if (tab == "Logs") LogsPage(g); else HealthPage(g); }

	string packOf = "?", packIs, gameOf, gameGone; DateTime gameAt;
	void HealthPage(Graphics g) {
		var tips = Advice2(); var wrong = tips.Where(t => !t.Ok).ToList();
		var game2 = root == null ? "" : Core.GameFolder(root); bool hasGame = game2 != "" && File.Exists(Path.Combine(game2, "eboot.bin"));
		int need = parts.Count(p => !p.Optional), fine = parts.Count(p => !p.Optional && p.Level == 1); bool checkedAll = parts.All(p => p.Level != 0);
		bool ready = root != null && build != null && hasGame && !parts.Any(p => !p.Optional && p.Level == 2 && p.State != "Changed");
		T(g, ready ? wrong.Count == 0 ? "Ready to play" : "Ready to play, with " + wrong.Count + (wrong.Count == 1 ? " tip" : " tips") : "Something is missing", h1, Ink, R(54, Top + 12, 700, 34));
		UpdateButton(g, UpdateBox);
		T(g, "BULY " + Updater.Version, small, Soft, R(690, Top + 12, 176, 38), One | TextFormatFlags.Right);
		Button(g, "recheck", "Recheck all", R(1016, Top + 12, 128, 38), delegate { Pc.Vram = 0; Pc.Read(); stamp = null; Reload(); Say("Checked again.", false); });
		var facts = new[] { new[] { "Graphics", Pc.Gpu }, new[] { "VRAM", Pc.Vram == 0 ? "" : Pc.Vram.ToString("0") + " GB" }, new[] { "Driver", Pc.Driver }, new[] { "RAM", Pc.Ram == 0 ? "" : Pc.Ram.ToString("0") + " GB" }, new[] { "CPU", Pc.Cpu }, new[] { "OS", Pc.Os } };
		Box(g, R(46, Top + 54, 1098, 54), 10, Card, Color.Empty); float[] at = { 62, 234, 334, 450, 540, 920 };
		for (int i = 0; i < 6; i++) {
			T(g, facts[i][0], small, Soft, R(at[i], Top + 60, 200, 20));
			T(g, facts[i][1] == "" ? "?" : facts[i][1], bold, Ink, R(at[i], Top + 80, (i == 5 ? 1144 : at[i + 1]) - at[i] - 10, 24), One | TextFormatFlags.EndEllipsis);
		}
		float y = Top + 120;
		var shade = preparing ? "Preparing, " + (hud.Now == null || hud.Now.Total == 0 ? "please wait" : Pane.N(hud.Now.Ready) + " of " + Pane.N(hud.Now.Total)) : shaders == null ? "The list is made during your first match. Don't skip the cutscenes." :
			Pane.N(shaders.Stored) + " stored, " + Pane.N(shaders.Built) + " built at the last start" + (shaders.Late > 0 ? ", " + shaders.Late + " not finished" : "") + "  ·  " + (cache / 1048576.0).ToString("0") + " MB";
		Check(g, ref y, preparing || shaders == null ? (bool?)null : shaders.Late == 0, "Shaders", shade, preparing ? "Working…" : "Prepare shaders", Prepare);
		if (gameOf != game2 || (DateTime.Now - gameAt).TotalSeconds > 20) { gameOf = game2; gameAt = DateTime.Now; gameGone = hasGame ? Finder.Missing(game2) : null; }
		Check(g, ref y, hasGame && gameGone == null, "Game folder", hasGame ? gameGone != null ? "Missing: " + gameGone : game2 : game2 == "" ? "Pick your NHL 27 folder, the one with eboot.bin" : "eboot.bin is missing in: " + game2, "Change", delegate { PickGame(); });
		if (packOf != root) { packOf = root; packIs = root == null ? null : Engine.Installed(root); }
		Check(g, ref y, newer != null ? (bool?)null : root != null && build != null, "Emulator" + (packIs == null ? "" : "  " + packIs), newer != null ? "Version " + newer.Version + " is out, " + (newer.Size >> 20) + " MB" : root == null ? "Not found" : root + (build == null ? " – no build" : "  ·  build " + build), newer != null ? "Update emulator" : Engine.CanTidy(root) ? "Tidy up" : "Change", newer != null ? (Action)NewPack : Engine.CanTidy(root) ? (Action)TidyUp : Browse);
		Check(g, ref y, verifying || !checkedAll ? (bool?)null : fine == need, "Runtimes", verifying ? "Checking…" : fine + " of " + need + " verified", "Show", delegate { tab = "Runtimes"; });
		y += 14; T(g, "PC recommendations", h2, Ink, R(54, y, 400, 26)); y += 32;
		int shown = Math.Min(3, wrong.Count);
		for (int i = 0; i < shown; i++) { T(g, wrong[i].Name, bold, Warn, R(54, y, 210, 24), One | TextFormatFlags.EndEllipsis); T(g, wrong[i].Text, small, Ink, R(268, y, 502, 24), One | TextFormatFlags.EndEllipsis); if (wrong[i].Name == MemoryTip) Button(g, "fixmem", "Fix it", R(692, y - 2, 82, 28), FixMemory); y += 28; }
		T(g, (wrong.Count > shown ? "+" + (wrong.Count - shown) + " more in the report  ·  " : "") + tips.Count(t => t.Ok) + " checks passed", small, Color.FromArgb(94, 208, 122), R(54, y, 600, 24));
		Box(g, R(SideX, Top + 120, 340, 250), 10, Card, Line);
		T(g, "Need help?", h1, Ink, R(SideX + 18, Top + 136, 304, 34));
		Para(g, "A report sends BULY the logs, your settings and the PC check. Names and folders are removed first.", body, Soft, SideX + 18, Top + 174, 304);
		ReportButton(g, R(SideX + 18, Top + 262, 304, 40));
		Button(g, "olog", "Open logs folder", R(SideX + 18, Top + 314, 304, 40), delegate { if (root != null) OpenFolder(Path.Combine(root, Journal.Folder)); });
	}

	void RuntimesPage(Graphics g) {
		int need = parts.Count(p => !p.Optional), fine = parts.Count(p => !p.Optional && p.Level == 1); var green = Color.FromArgb(94, 208, 122);
		T(g, "Runtimes", h1, Ink, R(54, Top + 12, 300, 34)); T(g, verifying ? "Checking…" : fine + "/" + need + " verified", bold, fine == need ? green : Warn, R(186, Top + 14, 300, 34));
		Button(g, "verify", verifying ? "Checking…" : "Verify all", R(1016, Top + 12, 128, 38), VerifyParts);
		Box(g, R(42, Top + 54, 1116, Foot - Top - 60), 10, Card, Line); float y = Top + 58; bool optional = false;
		foreach (var p in parts) {
			if (p.Optional && !optional) { optional = true; y += 8; T(g, "Optional", h2, Soft, R(54, y, 300, 24)); y += 26; }
			T(g, p.Name + (p.Version == "" ? "" : "  " + p.Version), bold, Ink, R(54, y + 3, 420, 22), One | TextFormatFlags.EndEllipsis); T(g, p.Text, small, Soft, R(54, y + 23, 420, 20), One | TextFormatFlags.EndEllipsis);
			T(g, p.Detail, small, p.Level == 2 ? Warn : Soft, R(490, y, 500, 46), One | TextFormatFlags.Right | TextFormatFlags.EndEllipsis);
			if (p.Name == Parts.Unlocker && p.Level == 3) Button(g, "pickmfg", "Choose file", R(1026, y + 5, 118, 36), PickUnlocker);
			else if (p.Name == Parts.Dlss5 && p.Level == 3) Button(g, "pickd5", "Choose file", R(1026, y + 5, 118, 36), PickDlss5);
			else T(g, p.State == "" ? "…" : p.State, bold, p.Level == 1 ? green : p.Level == 2 ? Warn : Soft, R(1004, y, 140, 46), One | TextFormatFlags.Right);
			y += 46; if (p != parts[parts.Length - 1]) using (var pen = new Pen(Color.FromArgb(130, Line), s)) g.DrawLine(pen, P(54), P(y), P(1144), P(y));
		}
		if (parts.Any(p => p.Level == 2 && !p.Optional)) Button(g, "repair", "Repair files", R(876, Top + 12, 130, 38), delegate { RenewPack(true); }, true);
	}

	// --- logs ---
	void LoadLog(bool force) {
		if (root == null) return;
		long size = 0; foreach (var n in new[] { "play_log.txt", "play_log_errors.txt", Path.Combine(Journal.Folder, "buly.log") }) try { var f = new FileInfo(Path.Combine(root, n)); if (f.Exists) size += f.Length + f.LastWriteTimeUtc.Ticks % 100000; } catch { }
		if (size == logSize && !force) return;
		logSize = size; try { log = Journal.Read(root); } catch (Exception e) { log = new List<Entry> { new Entry { Source = "launcher", Text = e.Message, Problem = true } }; }
		Filter();
	}
	bool In(Entry e, string c) { return c == "All" || c == "Game" && e.Source == "game" || c == "Shaders" && e.Shader || c == "Launcher" && e.Source == "launcher" || c == "Problems" && e.Problem; }
	const int LogRow = 21, LogTop = Top + 58; int LogEnd { get { return Foot - 122; } }
	int LogFit { get { return (LogEnd - LogTop) / LogRow; } }
	void Filter() {
		var q = page == "sys" ? search.Text.Trim() : ""; lines = log.Where(e => In(e, chip) && (q == "" || e.Text.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0)).ToList();
		picked = -1; logScroll = follow ? Math.Max(0, lines.Count - LogFit) : Math.Min(logScroll, Math.Max(0, lines.Count - LogFit)); Invalidate();
	}
	void LogsPage(Graphics g) {
		float x = 54;
		foreach (var c in new[] { "All", "Game", "Shaders", "Launcher", "Problems" }) {
			var n = c; var text = n + "  " + log.Count(e => In(e, n)); float w = Width(text, bold) / s + 28; var r = R(x, Top + 12, w, 36); bool sel = chip == n;
			if (sel) Box(g, r, 8, Hot, Color.Empty); T(g, text, bold, sel ? Back : hover == "chip" + n ? Ink : Soft, r, Mid); Add("chip" + n, r, delegate { chip = n; Filter(); }); x += w + 6;
		}
		Box(g, R(46, LogTop - 4, 1098, LogEnd - LogTop + 8), 8, Card, Color.Empty);
		if (lines.Count == 0) T(g, "Nothing here yet.", body, Soft, R(64, LogTop + 4, 500, 30));
		for (int i = 0; i < LogFit && logScroll + i < lines.Count; i++) {
			int k = logScroll + i; var e = lines[k]; float y = LogTop + i * LogRow; var row = R(46, y, 1080, LogRow);
			if (k == picked) using (var b = new SolidBrush(Line)) g.FillRectangle(b, row);
			T(g, e.Time, mono, Soft, R(58, y, 70, LogRow)); T(g, e.Source, mono, Soft, R(130, y, 74, LogRow)); T(g, e.Text, mono, e.Problem ? Warn : Ink, R(208, y, 914, LogRow), One | TextFormatFlags.EndEllipsis);
			Add("line" + i, row, delegate { picked = k; follow = false; Invalidate(); });
		}
		if (lines.Count > LogFit) { float all = LogEnd - LogTop, size = Math.Max(30, all * LogFit / lines.Count); Box(g, R(1132, LogTop + (all - size) * logScroll / (lines.Count - LogFit), 5, size), 3, Dim, Color.Empty); }
		if (picked >= 0 && picked < lines.Count) T(g, lines[picked].Text, mono, Ink, R(54, LogEnd + 10, 1090, 52), TextFormatFlags.WordBreak | TextFormatFlags.EndEllipsis);
		else T(g, "Click a line to read all of it. The logs of the last 15 games are kept in the BULY_logs folder.", small, Soft, R(54, LogEnd + 10, 1090, 24));
		var sw = R(54, LogEnd + 76, 52, 26); Box(g, sw, 13, follow ? Hot : Line, Color.Empty); using (var b = new SolidBrush(follow ? Back : Ink)) g.FillEllipse(b, R(follow ? 83 : 57, LogEnd + 79, 20, 20)); Add("follow", sw, delegate { follow = !follow; Filter(); }); T(g, "Auto-scroll", body, Ink, R(116, LogEnd + 70, 120, 38));
		Button(g, "copy", "Copy", R(766, LogEnd + 70, 90, 38), delegate { try { if (lines.Count > 0) { Clipboard.SetText(Report.Clean(string.Join(Environment.NewLine, (picked >= 0 ? lines.Skip(picked).Take(1) : lines.Skip(Math.Max(0, lines.Count - 3000))).Select(e => (e.Time + " " + e.Source).Trim() + " " + e.Text)), root, Core.GameFolder(root))); Say("Copied. Names and folders are removed.", false); } } catch (Exception e) { Say(e.Message, true); } });
		Button(g, "olog", "Open folder", R(868, LogEnd + 70, 124, 38), delegate { if (root != null) OpenFolder(Path.Combine(root, Journal.Folder)); });
		ReportButton(g, R(1004, LogEnd + 70, 140, 38));
	}

	void RunPage(Graphics g) {
		if (run == null) {
			Box(g, R(250, Top + 92, 680, 300), 16, Card, Line); Mark(g, 540, Top + 132, 100, Hot);
			T(g, "No game yet", logo, Ink, R(250, Top + 234, 680, 44), Mid); T(g, Core.Advice(null, v), body, Soft, R(330, Top + 288, 520, 60), TextFormatFlags.WordBreak | TextFormatFlags.HorizontalCenter); return;
		}
		Tick(g, 42, Top + 36, 18); T(g, run.Previous ? "Game before last" : "Last game", h1, Ink, R(60, Top + 28, 500, 34));
		var limit = run.Limit == "cap" ? "frame rate limit" : run.Limit == "card" ? "GPU" : run.Limit == "processor" ? "CPU" : run.Limit == "other" ? "other program" : "unknown";
		var cells = new[] { run.Fps.ToString("0"), run.Low1.ToString("0"), run.Stutters + " / " + run.Scenes, run.FirstUse < 0 ? "?" : run.FirstUse.ToString(), limit, run.Minutes + " min" };
		var names = new[] { "average real FPS in play", "1% low (FPS)", "stutters in play / in cutscenes and menus", "shaders built during play", "what limited the FPS", "time in play" };
		for (int i = 0; i < 6; i++) {
			float x = 54 + i % 3 * 363, y = Top + 80 + i / 3 * 136;
			Box(g, R(x, y, 347, 120), 12, Card, Line);
			if (i < 2) { float full = Math.Max(60, run.Cap), part = (float)Math.Max(.02, Math.Min(1, (i == 0 ? run.Fps : run.Low1) / full)); Box(g, R(x + 20, y + 104, 307, 5), 2.5f, Line, Color.Empty); Box(g, R(x + 20, y + 104, 307 * part, 5), 2.5f, Hot, Color.Empty); }
			T(g, cells[i], i >= 4 ? h1 : big, i == 4 && run.Limit != "cap" ? Hot : Ink, R(x + 20, y + 12, 307, 54));
			T(g, names[i], small, Soft, R(x + 20, y + 72, 307, 24));
		}
		Box(g, R(54, Top + 358, 1073, 96), 12, Card, Line); T(g, "What to do", h2, Hot, R(74, Top + 370, 300, 26));
		Para(g, Core.Advice(run, v), body, Ink, 74, Top + 400, 1030);
		if (run.Unknown.Count > 0) Para(g, "The game doesn't know these settings, reset them: " + string.Join(", ", run.Unknown), body, Warn, 74, Top + 466, 1030);
	}

	void Footer(Graphics g) {
		int all = ClientSize.Width, rest = ClientSize.Height - oy - P(Foot); Scene(g, new Rectangle(0, oy + P(Foot), all, rest));
		using (var b = new SolidBrush(Color.FromArgb(120, 16, 13, 12))) g.FillRectangle(b, -ox, P(Foot), all, rest + 2);
		using (var b = new SolidBrush(Color.FromArgb(34, 255, 220, 190))) g.FillRectangle(b, -ox, P(Foot), all, Math.Max(1, P(1)));
		var pick = R(36, Foot + 15, 250, 54);
		Box(g, pick, 8, Field, hover == "preset" ? Hot : Color.FromArgb(62, 56, 51));
		T(g, "Profile", small, Soft, R(52, Foot + 20, 200, 20));
		T(g, Core.PresetName(v), bold, Ink, R(52, Foot + 40, 200, 24), One | TextFormatFlags.EndEllipsis);
		Chevron(g, R(250, Foot + 15, 30, 54), -2, Ink);
		Add("preset", pick, delegate { menu = !menu; Invalidate(); });
		bool dirty = Dirty;
		bool undo = past.Count > 0 && dirty && page == "set" && !Covered;
		if (undo) Button(g, "undo", "Undo", R(686, Foot + 20, 108, 44), Undo);
		var text = undo && hover == "undo" ? UndoText(past[past.Count - 1]) : message != "" ? message : dirty ? "Unsaved changes" : InGame ? "↑ ↓ select   ← → change   Tab next section" : "Ready to play";
		T(g, text, bold, bad && message != "" ? Warn : dirty && message == "" ? Hot : Ink, R(308, Foot + 12, undo ? 366 : 476, 38), TextFormatFlags.WordBreak | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
		T(g, Core.NameOf(Core.Find("upscaler"), v) + " " + Core.NameOf(Core.Find("quality"), v) + ", " + Core.NameOf(Core.Find("resolution"), v) +
			(v["frame_gen"] == "off" ? "" : ", frame generation " + v["frame_gen"] + "×"), small, Soft, R(308, Foot + 50, undo ? 366 : 480, 22), One | TextFormatFlags.EndEllipsis);
		if (InGame) {
			if (dirty) Button(g, "save", "Save", R(800, Foot + 20, 100, 44), delegate { Save(); });
			if (host.game != null) { var rr = R(912, Foot + 14, 232, 56); Slant(g, rr, hover == "again"); T(g, sure ? "SURE?" : "RESTART GAME", tile, Back, rr, Mid); Add("again", rr, RestartGame); }
			return;
		}
		if (dirty) Button(g, "save", "Save", R(812, Foot + 20, 116, 44), delegate { Save(); });
		var r = R(944, Foot + 12, 200, 60);
		Halo(g, r, hover == "play" ? 14 : 8); Slant(g, r, hover == "play");
		bool on = game != null || outside;
		if (on) using (var b = new SolidBrush(Back)) g.FillRectangle(b, R(980, Foot + 33, 18, 18));
		else using (var b = new SolidBrush(Back)) g.FillPolygon(b, new[] { new Point(P(984), P(Foot + 32)), new Point(P(984), P(Foot + 52)), new Point(P(1001), P(Foot + 42)) });
		T(g, on ? stopping ? "WAIT" : force ? "FORCE" : sure ? "SURE?" : "STOP" : "PLAY", play, Back, R(1012, Foot + 12, 130, 60));
		Add("play", r, on ? (Action)Stop : Play);
	}

	void Menu(Graphics g) {
		var names = Core.Presets.ToList(); names.Add("Faceoff defaults");
		if (root != null && Core.HasOriginal(root)) names.Add("Before my first change");
		zones.Clear();
		Add("away", new Rectangle(-ox, -oy, ClientSize.Width, ClientSize.Height), delegate { menu = false; Invalidate(); });
		float h = names.Count * 44 + 12, top = Foot + 8 - h;
		Box(g, R(36, top, 300, h), 10, Field, Dim);
		for (int i = 0; i < names.Count; i++) {
			var n = names[i]; var r = R(42, top + 6 + i * 44, 288, 44);
			if (hover == "m" + n) Box(g, r, 7, Line, Color.Empty);
			T(g, n, body, Core.PresetName(v) == n ? Hot : Ink, R(58, top + 6 + i * 44, 260, 44));
			Add("m" + n, r, delegate {
				menu = false;
				try { Keep(delegate { v = n == "Faceoff defaults" ? Core.Defaults() : n == "Before my first change" ? Core.Original(root) : Profile(n, v); }, true); Say(n == "Recommended" ? Core.Why(v) : "", false); }
				catch (Exception e) { Say(e.Message, true); }
			});
		}
	}

	// --- controls ---
	// Every section is a page of its own. A search and Show changed go through all of them, then no tab is marked.
	string part = Core.Sections[0];
	bool Whole { get { return onlyChanged || search.Text.Trim() != ""; } }
	string Current { get { return page == "set" && !Whole ? part : ""; } }
	void ScrollTo(int y) { scroll = Math.Max(0, Math.Min(y, Math.Max(0, content - (Foot - Top)))); Invalidate(); }
	Zone At(Point p) {
		p.Offset(-ox, -oy);
		bool inBody = p.Y >= P(Top) && p.Y < P(Foot);
		return zones.LastOrDefault(z => z.Box.Contains(p) && (!z.Body || inBody));
	}
	void Drag(int y) {
		int visible = Foot - Top; float size = Math.Max(50, visible * visible / (float)content);
		ScrollTo((int)(((y - oy) / s - Top - size / 2) / (visible - size) * (content - visible)));
	}
	protected override void OnMouseDown(MouseEventArgs e) {
		ActiveControl = null;
		if (!menu && !Covered && page == "set" && content > Foot - Top && e.X - ox >= P(SideX - 20) && e.X - ox < P(SideX - 4) && e.Y - oy > P(Top) && e.Y - oy < P(Foot)) { dragging = true; Drag(e.Y); }
	}
	protected override void OnMouseUp(MouseEventArgs e) { if (dragging) { dragging = false; Invalidate(); } }
	protected override void OnMouseMove(MouseEventArgs e) {
		if (dragging) { Drag(e.Y); return; }
		var z = At(e.Location); var id = z == null ? null : z.Id;
		if (id == hover) return;
		hover = id; Cursor = z == null || id == "away" || id.StartsWith("row") || id.StartsWith("line") ? Cursors.Default : Cursors.Hand; Invalidate();
	}
	protected override void OnMouseLeave(EventArgs e) { hover = null; Invalidate(); }
	protected override void OnMouseClick(MouseEventArgs e) {
		if (dragging) return;
		if (grab != null && grab.StartsWith("key:")) { GrabMouse(e); return; }
		if (e.Button == MouseButtons.Right && OnControls && !Covered) { var a = At(e.Location); if (a != null && (a.Id.StartsWith("key:") || a.Id.StartsWith("pad:"))) { SetMap(a.Id[0] == 'k', a.Id.Substring(4), ""); Invalidate(); } return; }
		if (e.Button != MouseButtons.Left) return;
		var z = At(e.Location);
		if (z != null) { z.Click(); Invalidate(); }
	}
	protected override void OnMouseDoubleClick(MouseEventArgs e) { OnMouseClick(e); } // fast clicking on the arrows
	protected override void OnMouseWheel(MouseEventArgs e) {
		if (Covered) return;
		if (page == "sys" && tab == "Logs" && !menu) { follow = false; logScroll = Math.Max(0, Math.Min(Math.Max(0, lines.Count - LogFit), logScroll - e.Delta / 120 * 4)); if (logScroll == lines.Count - LogFit) follow = true; Invalidate(); return; } if (page == "set" && !menu) ScrollTo(scroll - e.Delta / 120 * 84); }
	protected override bool ProcessCmdKey(ref Message msg, Keys key) {
		if (GrabKey(key, ((long)msg.LParam >> 24 & 1) != 0)) return true;
		if (OnControls && (key == Keys.Left || key == Keys.Right || key == Keys.Up || key == Keys.Down)) { if (key == Keys.Up || key == Keys.Down) ScrollTo(scroll + (key == Keys.Up ? -50 : 50)); return true; }
		if (consent && !fresh) return key != (Keys.Alt | Keys.F4); // a choice needs a click
		if (picking && !fresh) { if (key == Keys.Escape) { picking = false; after = null; Invalidate(); } return key != (Keys.Alt | Keys.F4); }
		if (first && !fresh) { if (key == Keys.Enter) GoFirst(); else if (key == Keys.Escape) first = false; if (key != (Keys.Alt | Keys.F4)) { Invalidate(); return true; } }
		if (Covered) { if (fresh && (key == Keys.Enter || key == Keys.Escape || key == Keys.Space)) { fresh = false; Invalidate(); } return key != (Keys.Alt | Keys.F4); }
		if (InGame && key == Keys.Escape) { Back2(); return true; }
		if (InGame && key == Keys.F10) { host.hud.CloseMenu(); return true; }
		if (InGame && key == Keys.F9) { host.hud.Cycle(); return true; }
		if (InGame && key == Keys.Tab) {
			Section(Core.Sections[(Array.IndexOf(Core.Sections, part) + 1) % Core.Sections.Length]); return true;
		}
		if (key == Keys.F11 && !InGame) { Full(); return true; }
		if (key == Keys.Escape && full && !menu && search.Text == "") { Full(); return true; }
		if (key == (Keys.Control | Keys.Z) && page == "set" && !(search.Focused && search.Text != "")) { Undo(); return true; }
		if (key == Keys.Escape) { menu = false; search.Text = ""; ActiveControl = null; Invalidate(); return true; }
		if (page != "set" || menu || search.Focused && (key == Keys.Left || key == Keys.Right)) return base.ProcessCmdKey(ref msg, key);
		if (key == Keys.Left || key == Keys.Right) { Step(selected, key == Keys.Left ? -1 : 1); return true; }
		if (key == Keys.Up || key == Keys.Down) {
			var list = Core.All.Where(Shown).Select(x => x.Id).ToList();
			if (list.Count == 0) return true;
			int i = Math.Max(0, Math.Min(list.Count - 1, list.IndexOf(selected) + (key == Keys.Up ? -1 : 1)));
			selected = list[i];
			int y; if (rows.TryGetValue(selected, out y)) { if (y < scroll + 80) ScrollTo(y - 80); else if (y + 80 > scroll + Foot - Top) ScrollTo(y + 80 - (Foot - Top)); }
			Invalidate(); return true;
		}
		return base.ProcessCmdKey(ref msg, key);
	}
	protected override void OnFormClosing(FormClosingEventArgs e) {
		if (InGame) { if (!killed) { e.Cancel = true; host.hud.CloseMenu(); } return; }
		if (e.CloseReason == CloseReason.UserClosing && root != null && Dirty) {
			var answer = MessageBox.Show(this, "You have unsaved changes. Save them?", Text, MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question);
			if (answer == DialogResult.Cancel || answer == DialogResult.Yes && !Save()) e.Cancel = true;
		}
		if (!e.Cancel) { SaveWindow(); hud.Dispose(); }
		base.OnFormClosing(e);
	}
}
}
