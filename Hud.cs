// Windows over the game: shader progress, FPS counter (F9) and settings (F10). Nothing is injected into the game, these are plain windows above it.
using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace Tuner {

static class Win {
	[StructLayout(LayoutKind.Sequential)] public struct Rect { public int Left, Top, Right, Bottom; }
	[DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr window, out Rect r);
	[DllImport("user32.dll")] public static extern bool IsIconic(IntPtr window);
	[DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr window, IntPtr after, int x, int y, int w, int h, uint flags);
	[DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
	[DllImport("user32.dll")] static extern bool IsHungAppWindow(IntPtr window);
	[DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassNameW(IntPtr window, System.Text.StringBuilder name, int size);
	// Windows covers a game that does not answer with a copy of its window that belongs to another program.
	public static bool Ghost(IntPtr front, IntPtr game) { var name = new System.Text.StringBuilder(32); return game != IntPtr.Zero && IsHungAppWindow(game) && GetClassNameW(front, name, 32) > 0 && name.ToString() == "Ghost"; }
	[DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr window);
	[DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr window, out int process);
	[DllImport("user32.dll")] public static extern bool RegisterHotKey(IntPtr window, int id, uint modifiers, uint key);
	[DllImport("user32.dll")] public static extern bool UnregisterHotKey(IntPtr window, int id);
	public static Rectangle Area(IntPtr window) {
		try {
			Rect r;
			if (window != IntPtr.Zero && !IsIconic(window) && GetWindowRect(window, out r) && r.Right - r.Left > 300) return Rectangle.Intersect(Rectangle.FromLTRB(r.Left, r.Top, r.Right, r.Bottom), Screen.FromHandle(window).Bounds);
		} catch { }
		return Screen.PrimaryScreen.Bounds;
	}
}

// A window that lets clicks through to the game and never takes focus.
class Pane : Form {
	protected static readonly Color Ink = Color.FromArgb(246, 242, 238), Soft = Color.FromArgb(178, 170, 162), Line = Color.FromArgb(62, 56, 52), Hot = Color.FromArgb(255, 122, 26), Bad = Color.FromArgb(255, 104, 92);
	protected readonly float s;
	protected readonly Font h, t, b, big;
	public Pane(float scale, string name, int w, int height) {
		s = scale;
		h = F(16.5f, FontStyle.Bold); t = F(13.5f, FontStyle.Regular); b = F(13.5f, FontStyle.Bold); big = F(46, FontStyle.Bold | FontStyle.Italic);
		FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; TopMost = true; StartPosition = FormStartPosition.Manual;
		AutoScaleMode = AutoScaleMode.None; BackColor = Color.FromArgb(16, 14, 13); Opacity = .93; Text = name;
		SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer, true);
		Resize2(w, height);
	}
	Font F(float px, FontStyle style) { return new Font("Segoe UI", px * s, style, GraphicsUnit.Pixel); }
	protected void Resize2(int w, int height) {
		var size = new Size(P(w), P(height));
		if (Size == size) return;
		Size = size;
		using (var path = Shape(new Rectangle(0, 0, size.Width, size.Height), P(10))) Region = new Region(path);
	}
	protected int P(float x) { return (int)Math.Round(x * s); }
	protected Rectangle R(float x, float y, float w, float height) { return new Rectangle(P(x), P(y), P(w), P(height)); }
	protected override bool ShowWithoutActivation { get { return true; } }
	protected override CreateParams CreateParams { get { var p = base.CreateParams; p.ExStyle |= 0x80000 | 0x20 | 0x8000000 | 0x80 | 0x8; return p; } }
	protected static GraphicsPath Shape(Rectangle r, int radius) {
		var p = new GraphicsPath(); int d = Math.Max(2, Math.Min(radius * 2, Math.Min(r.Width, r.Height)));
		p.AddArc(r.X, r.Y, d, d, 180, 90); p.AddArc(r.Right - d - 1, r.Y, d, d, 270, 90); p.AddArc(r.Right - d - 1, r.Bottom - d - 1, d, d, 0, 90); p.AddArc(r.X, r.Bottom - d - 1, d, d, 90, 90);
		p.CloseFigure(); return p;
	}
	public static string N(int n) { return n.ToString("#,0", CultureInfo.InvariantCulture); }
	protected void T(Graphics g, string text, Font font, Color color, Rectangle r, bool right = false) {
		TextRenderer.DrawText(g, text, font, r, color, TextFormatFlags.SingleLine | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis | (right ? TextFormatFlags.Right : TextFormatFlags.Left));
	}
	protected void Bar(Graphics g, Rectangle r, double part, Color color) {
		using (var brush = new SolidBrush(Line)) using (var path = Shape(r, r.Height / 2)) g.FillPath(brush, path);
		r.Width = Math.Max(r.Height + 1, (int)(r.Width * Math.Max(0, Math.Min(1, part))));
		using (var brush = new SolidBrush(color)) using (var path = Shape(r, r.Height / 2)) g.FillPath(brush, path);
	}
	protected void Edge(Graphics g) {
		g.SmoothingMode = SmoothingMode.AntiAlias;
		using (var path = Shape(new Rectangle(0, 0, Width, Height), P(10))) using (var pen = new Pen(Line, 1.5f * s)) g.DrawPath(pen, path);
	}
	public void Put(int x, int y) {
		Location = new Point(x, y);
		if (!Visible) Show();
		try { Win.SetWindowPos(Handle, (IntPtr)(-1), 0, 0, 0, 0, 0x1 | 0x2 | 0x10); } catch { } // stay above the game, do not take focus
		Invalidate();
	}
}

class ShaderPane : Pane {
	string title = "", text = "", right = ""; double part = -1;
	public ShaderPane(float scale) : base(scale, "BULY shaders", 388, 88) { }
	public bool Compose(Live live, bool always, double age, double sinceNew) {
		part = -1; right = "";
		switch (live.Phase) {
			case Phase.Waiting: title = "The game is starting"; text = "Waiting for shaders"; return age < 60;
			case Phase.Programs: title = "Preparing shaders"; text = "Compiling programs"; return true;
			case Phase.Building:
				title = "Loading shaders"; part = live.Total == 0 ? 0 : live.Ready / (double)live.Total; right = (int)(part * 100) + "%";
				text = N(live.Ready) + " of " + N(live.Total) + " ready"; return true;
			case Phase.Done:
				part = 1; title = live.Late > 0 ? "Shaders loaded, some are missing" : "Shaders loaded"; right = live.Late > 0 ? "" : "100%";
				text = live.Total == 0 ? "The game can start" : N(live.Ready) + " of " + N(live.Total) + " in " + live.Seconds.ToString("0") + " s" + (live.Late > 0 ? ", " + N(live.Late) + " not finished" : "");
				return age < 6;
			case Phase.FirstGame:
				title = "First game"; text = "Collecting shaders: " + N(live.New) + ". Ready ahead next time."; return always || age < 12;
			default:
				title = "Building new shaders"; text = "Stored, ready ahead next time"; right = "+" + N(live.New); return always && sinceNew < 3;
		}
	}
	protected override void OnPaint(PaintEventArgs e) {
		var g = e.Graphics; Edge(g);
		T(g, title, h, Ink, R(18, 12, 280, 26)); T(g, right, h, Hot, R(290, 12, 80, 26), true); T(g, text, t, Soft, R(18, 39, 352, 22));
		if (part >= 0) Bar(g, R(18, 68, 352, 6), part, Hot);
	}
}

class CounterPane : Pane {
	Live live; bool full; int times; double ram;
	public CounterPane(float scale) : base(scale, "BULY FPS", 270, 158) { }
	public void Feed(Live live, bool full, int times, double ram) { this.live = live; this.full = full; this.times = times; this.ram = ram; Resize2(full ? 304 : 270, full ? 476 : 158); }
	void Graph(Graphics g, Rectangle r) {
		var data = live.History.ToArray();
		if (data.Length < 2) return;
		float top = Math.Max(50, data.Max(d => Math.Max(d[0], d[1])));
		Func<int, float, PointF> at = (i, ms) => new PointF(r.X + r.Width * i / 59f, r.Bottom - r.Height * Math.Min(1, ms / top));
		if (full) using (var pen = new Pen(Line, s)) { float y = at(0, 33.3f).Y; g.DrawLine(pen, r.X, y, r.Right, y); T(g, "33 ms", t, Soft, new Rectangle(r.X, (int)y - P(20), P(60), P(20))); }
		int first = 60 - data.Length;
		using (var pen = new Pen(Bad, 2 * s)) for (int i = 0; i < data.Length; i++) if (data[i][1] > 0) g.DrawLine(pen, at(first + i, data[i][0]), at(first + i, data[i][1]));
		using (var pen = new Pen(Hot, 1.8f * s) { LineJoin = LineJoin.Round }) g.DrawLines(pen, data.Select((d, i) => at(first + i, d[0])).ToArray());
	}
	void Meter(Graphics g, float y, string name, int percent, string text = null) {
		T(g, name, t, Soft, R(16, y, 100, 20)); Bar(g, R(118, y + 7, 100, 5), percent / 100.0, Ink); T(g, text ?? (percent < 0 ? "?" : percent + "%"), b, Ink, R(222, y, 66, 20), true);
	}
	protected override void OnPaint(PaintEventArgs e) {
		var g = e.Graphics; Edge(g);
		if (live == null) return;
		float w = full ? 304 : 270; bool made = live.Generating && times > 1; double shown = live.Real * (made ? times : 1);
		var number = live.Real <= 0 ? "–" : shown.ToString("0");
		T(g, number, big, Ink, R(16, 6, 150, 58));
		int width = TextRenderer.MeasureText(number, big, new Size(999, 99), TextFormatFlags.NoPadding).Width;
		T(g, "FPS", h, Soft, new Rectangle(P(22) + width, P(34), P(60), P(26)));
		T(g, "BULY", h, Hot, R(w - 86, 12, 70, 24), true);
		T(g, made ? live.Real.ToString("0") + " real  ·  " + times + "×" : "real frames", t, made ? Hot : Soft, R(w - 156, 38, 140, 20), true);
		T(g, "Frame time", t, Soft, R(16, 70, 80, 20)); T(g, live.Real <= 0 ? "" : (1000 / live.Real).ToString("0.0", CultureInfo.InvariantCulture) + " ms", b, Ink, R(92, 70, 80, 20));
		if (!full) { T(g, "1% low", t, Soft, R(170, 70, 50, 20)); T(g, live.Low1.ToString("0"), b, Ink, R(214, 70, 40, 20), true); Graph(g, R(16, 96, 238, 50)); return; }
		Graph(g, R(16, 96, 272, 66));
		float[] x = { 16, 92, 172 }; var names = new[] { "1% low", "0.1% low", "Longest, 1 min" }; var values = new[] { live.Low1.ToString("0"), live.Low01.ToString("0"), live.Longest.ToString("0") + " ms" };
		for (int i = 0; i < 3; i++) { T(g, names[i], t, Soft, R(x[i], 172, 116, 20)); T(g, values[i], b, Ink, R(x[i], 192, 116, 20)); }
		using (var brush = new SolidBrush(Color.FromArgb(28, 24, 22))) g.FillRectangle(brush, R(1, 222, 302, 52));
		string head = "Measuring", tip = "Every 5 seconds";
		if (live.Limit == "GPU") { head = "Limited by the GPU"; tip = "Lower Upscaling mode in F10"; }
		else if (live.Limit == "CPU") { head = "Limited by the CPU"; tip = "Close background programs"; }
		else if (live.Limit == "other program") { head = "Another program uses the GPU"; tip = "Close the browser and recording"; }
		else if (live.Limit != null) { head = "Capped at " + live.Cap + " FPS"; tip = "Frame rate limit in F10"; }
		T(g, head, b, Ink, R(16, 230, 272, 20)); T(g, tip, t, Soft, R(16, 249, 272, 20));
		Meter(g, 284, "GPU", live.Card); Meter(g, 306, "Other apps", live.Other); Meter(g, 328, "CPU", live.Cpu);
		Meter(g, 350, "RAM", Pc.Ram <= 0 ? 0 : (int)(ram / Pc.Ram * 100), ram.ToString("0.0", CultureInfo.InvariantCulture) + " GB");
		T(g, "VRAM", t, Soft, R(16, 380, 80, 20));
		T(g, live.VramBudget == 0 ? "in 30 s" : (live.VramUsed / 1024.0).ToString("0.0", CultureInfo.InvariantCulture) + " of " + (live.VramBudget / 1024.0).ToString("0.0", CultureInfo.InvariantCulture) + " GB", b, Ink, R(120, 380, 168, 20), true);
		if (live.VramBudget > 0) { double part = live.VramUsed / (double)live.VramBudget; Bar(g, R(16, 404, 272, 7), part, part > .92 ? Bad : Ink); }
		using (var pen = new Pen(Line, s)) g.DrawLine(pen, P(16), P(426), P(288), P(426));
		T(g, "Shaders", t, Soft, R(16, 438, 80, 20)); T(g, N(live.Ready) + " ready" + (live.New > 0 ? ", +" + N(live.New) + " new" : ""), b, Ink, R(90, 438, 198, 20), true);
	}
}

// Runs all windows over the game and the F9 and F10 keys. Takes the keys only while the game is in front.
class Hud : NativeWindow, IDisposable {
	readonly float s; readonly MainForm main; readonly Timer timer = new Timer { Interval = 250 };
	readonly ShaderPane shaders; readonly CounterPane counter; MainForm menu;
	Live live; Phase shown; DateTime since, lastNew; int seenNew, tick, pid, own; double ram; bool keys; string counting = "off"; IntPtr window; DateTime opened; bool ahead, escape, touched; // F9 was pressed before: holds after a restart of the game too
	public Hud(float scale, MainForm main) {
		s = scale; this.main = main; shaders = new ShaderPane(s); counter = new CounterPane(s);
		CreateHandle(new CreateParams()); own = Process.GetCurrentProcess().Id;
		timer.Tick += delegate { try { Step(); } catch (Exception e) { Debug.WriteLine(e); } };
		timer.Start();
	}
	public Live Now { get { return live; } }
	public int Times { get { string f = main.Started; return f == null || f == "off" ? 1 : int.Parse(f); } }
	void Keys2(bool on) {
		if (on == keys) return;
		keys = on;
		try {
			if (on) { Win.RegisterHotKey(Handle, 9, 0x4000, 0x78); Win.RegisterHotKey(Handle, 10, 0x4000, 0x79); }
			else { Win.UnregisterHotKey(Handle, 9); Win.UnregisterHotKey(Handle, 10); }
		} catch { }
	}
	protected override void WndProc(ref Message m) {
		if (m.Msg == 0x312) { if ((int)m.WParam == 9) Cycle(); else if ((int)m.WParam == 10) ToggleMenu(); else if ((int)m.WParam == 11 && menu != null && menu.Visible) menu.Back2(); }
		base.WndProc(ref m);
	}
	public void Cycle() { touched = true; counting = counting == "off" ? "small" : counting == "small" ? "full" : "off"; Draw(); }
	public void SetCounter(string mode) { counting = mode; if (live != null) Draw(); }
	public void ToggleMenu() {
		if (menu != null && menu.Visible) { CloseMenu(); return; }
		if (live == null) return;
		if (menu == null) menu = new MainForm(main);
		opened = DateTime.Now; menu.OpenOver(Win.Area(window)); Draw();
	}
	public void CloseMenu() {
		if (menu != null) menu.Hide();
		try { if (window != IntPtr.Zero) Win.SetForegroundWindow(window); } catch { }
		Draw();
	}
	void Gone() { live = null; Keys2(false); if (escape) { escape = false; try { Win.UnregisterHotKey(Handle, 11); } catch { } } shaders.Hide(); counter.Hide(); if (menu != null) menu.Hide(); }
	void Step() {
		tick++;
		bool busy = live != null && live.Phase < Phase.Play;
		var front = IntPtr.Zero; int owner = 0;
		try { front = Win.GetForegroundWindow(); Win.GetWindowThreadProcessId(front, out owner); } catch { }
		bool ours = front == IntPtr.Zero || owner == pid || owner == own && front != main.Handle; // another program or BULY's main window: leave their keys alone
		Keys2(live != null && ours);
		bool playing = false; try { playing = front != IntPtr.Zero && pid != 0 && (owner == pid || Win.Ghost(front, window)); } catch { }
		if (playing != ahead) { ahead = playing; Draw(); } // Alt+Tab: the panels leave with the game
		bool open = menu != null && menu.Visible;
		if (open && front != menu.Handle && ours && (DateTime.Now - opened).TotalSeconds < 3) menu.TakeFocus(); // the game sometimes takes focus back at once
		if (open != escape) { escape = open; try { if (open) Win.RegisterHotKey(Handle, 11, 0x4000, 0x1B); else Win.UnregisterHotKey(Handle, 11); } catch { } }
		if (!busy && tick % (counting == "off" ? 4 : 2) != 0) return; // during play one read is enough, at most twice a second
		if (main.Root == null) { Gone(); return; }
		var all = Process.GetProcessesByName("kyty_emulator");
		window = IntPtr.Zero;
		try { if (all.Length > 0) { pid = all[0].Id; window = all[0].MainWindowHandle; ram = all[0].WorkingSet64 / 1073741824.0; } } catch { }
		foreach (var p in all) p.Dispose();
		if (all.Length == 0) { if (live != null) Gone(); return; }
		if (live == null) { live = new Live(main.Root); shown = Phase.Waiting; since = DateTime.Now; seenNew = 0; lastNew = DateTime.MinValue; if (!touched) counting = main.Option("fps"); }
		live.Update();
		if (live.Phase != shown) { shown = live.Phase; since = DateTime.Now; }
		if (live.New > seenNew) { seenNew = live.New; lastNew = DateTime.Now; }
		Draw();
		if (menu != null && menu.Visible) menu.Invalidate();
	}
	void Draw() {
		if (live == null) return;
		bool away = !ahead || menu != null && menu.Visible; try { away |= window != IntPtr.Zero && Win.IsIconic(window); } catch { }
		var area = Win.Area(window); var mode = main.Option("overlay");
		if (!away && mode != "off" && shaders.Compose(live, mode == "always", (DateTime.Now - since).TotalSeconds, (DateTime.Now - lastNew).TotalSeconds)) shaders.Put(area.X + (area.Width - shaders.Width) / 2, area.Y + (int)(40 * s));
		else shaders.Hide();
		if (!away && counting != "off") { counter.Feed(live, counting == "full", Times, ram); counter.Put(area.X + (int)(18 * s), area.Y + (int)(40 * s)); } else counter.Hide();
	}
	public void Dispose() { timer.Dispose(); Keys2(false); shaders.Dispose(); counter.Dispose(); if (menu != null) menu.Kill(); DestroyHandle(); }
}
}
