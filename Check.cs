// File checks, run logs, reports and sending them to Discord.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace Tuner {

public class Part {
	public string Name, Text, Version = "", State = "", Detail = "";
	public string[] Files; public bool Optional; public int Level; // 0 not checked, 1 fine, 2 attention, 3 not needed
}

public static class Parts {
	// Fingerprints of build rc16 (Faceoff 0.70). Other builds are judged only by their signatures.
	const string KnownBuild = "rc16";
	static readonly Dictionary<string, string> Known = new Dictionary<string, string> {
		{ "libwinpthread-1.dll", "78ebbc1480d62098aa66307db2ff139abc07c137bc188f5b73bf7b131492932c" },
		{ "libxess.dll", "251659dd84a3e84de67c886a4186e01f3eca49b00641906fe38bb6b807e5d5b7" },
		{ "nvngx.dll_dlssnr.dll", "f4ad3448bf754baf50f23089240ac89b47185ebb32ef5a28e7451bf35759b944" },
		{ "nvngx_dlss.dll", "d00b5b0ab29c3ca101b70c3a5ecb3a01b7ef33766a3383a28a18623083e6123e" },
		{ "nvngx_dlssg.dll", "8d59d49b36410dd6b62fef2503a5871d347415bd85d943fa0848563a95dd50c7" },
		{ "sl.common.dll", "38eea3b4209afc455636ea372b5933d65fcc13becec6c84d101dcfc4d8648f75" },
		{ "sl.dlss_g.dll", "3ed9538df724993bea8a050195a6a78b9c8c8a566d5b05ade477aab3c390e90f" },
		{ "sl.interposer.dll", "b1d7395aebd7b9722841d64dcf7433680020b6a8e421f851c16d5ba0c2182edf" },
		{ "sl.pcl.dll", "5698c38e722318681f215c9fe68e45b9bedd51378acc699d8eee26e961e57770" },
		{ "sl.reflex.dll", "443577e869352436ff7ec8f4d9c90418d3e95368436ce219261e0f4f07a38122" },
		{ "kyty_emulator.exe", "cd8a5dd4d78f83f1e26e9f1a26a199ccab813245d39870f573ef19909f2d2616" }
	};
	static Part P(string name, string text, bool optional, params string[] files) { return new Part { Name = name, Text = text, Optional = optional, Files = files }; }
	public const string Unlocker = "MFG Unlocker";
	public static Part[] List() {
		return new[] {
			P("NHL 27 emulator", "KytyPS5 build that runs the game.", false, "kyty_emulator.exe"),
			P("Thread library", "winpthread, needed by the emulator.", false, "libwinpthread-1.dll"),
			P("NVIDIA DLSS", "DLSS upscaling for GeForce RTX.", false, "nvngx_dlss.dll"),
			P("NVIDIA Streamline", "Frame generation and NVIDIA Reflex.", false, "sl.interposer.dll", "sl.common.dll", "sl.dlss_g.dll", "sl.reflex.dll", "sl.pcl.dll"),
			P("NVIDIA DLSS Frame Generation", "Makes the generated frames.", false, "nvngx_dlssg.dll"),
			P("Visual C++ runtime", "Microsoft Visual C++ Redistributable (x64).", false, "system:vcruntime140_1.dll", "system:msvcp140.dll"),
			P("Vulkan", "Comes with the graphics driver.", false, "system:vulkan-1.dll"),
			P("Intel XeSS", "XeSS upscaling.", true, "libxess.dll"),
			P(Unlocker, "Frame generation on RTX 20 and 30.", true, "root:addons\\mfg-unlocker\\MFGUnlocker.dll"),
			P("DLSS 5", "Neural rendering. Download the file in Faceoff.", true, "nvngx.dll_dlssnr.dll", "root:addons\\dlss5\\nvngx_dlssnr.dll"),
		};
	}
	static string Locate(string file, string root, string build) {
		return file.StartsWith("system:") ? Path.Combine(Environment.SystemDirectory, file.Substring(7)) : file.StartsWith("root:") ? Path.Combine(root, file.Substring(5).Replace('\\', Path.DirectorySeparatorChar)) : Path.Combine(root, "builds", build, file);
	}
	static string Hash(string path) {
		using (var sha = SHA256.Create()) using (var f = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1 << 20)) return string.Concat(sha.ComputeHash(f).Select(b => b.ToString("x2")));
	}
	public static void Verify(Part p, string root, string build) {
		var there = p.Files.Select(f => Locate(f, root, build)).ToArray();
		var missing = p.Files.Where((f, i) => !File.Exists(there[i])).ToArray();
		if (missing.Length > 0) { p.Level = p.Optional ? 3 : 2; p.State = p.Optional ? "Not installed" : "Missing"; p.Detail = string.Join(", ", missing.Select(f => f.Substring(f.LastIndexOfAny(new[] { ':', '\\' }) + 1))); return; }
		try { var v = FileVersionInfo.GetVersionInfo(there[0]); if (v.FileMajorPart > 0) p.Version = v.FileMajorPart + "." + v.FileMinorPart + "." + v.FileBuildPart; } catch { }
		bool same = true, signed = true; var odd = new List<string>();
		for (int i = 0; i < there.Length; i++) {
			string want; bool own = p.Files[i].IndexOf(':') < 0;
			if (own && Known.TryGetValue(p.Files[i], out want) && Hash(there[i]) == want) continue;
			same = false;
			if (own && Known.ContainsKey(p.Files[i]) && build == KnownBuild) odd.Add(p.Files[i]);
			if (!Trust.Signed(there[i])) signed = false;
		}
		p.Level = 1;
		if (same) { p.State = "Verified"; p.Detail = "Same as in Faceoff 0.70"; }
		else if (signed) { p.State = "Signed"; p.Detail = "Valid digital signature"; }
		else if (odd.Count > 0) { p.Level = 2; p.State = "Changed"; p.Detail = string.Join(", ", odd) + " differs from Faceoff 0.70"; }
		else { p.State = "Installed"; p.Detail = p.Files[0].IndexOf(':') < 0 && build != KnownBuild ? "New build, BULY has no fingerprint for it" : ""; }
	}
}

static class Trust {
	[StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)] struct FileInfoW { public int Size; public string Path; public IntPtr Handle, Subject; }
	[StructLayout(LayoutKind.Sequential)] struct Data { public int Size; public IntPtr Policy, Sip; public int Ui, Revocation, Choice; public IntPtr File; public int Action; public IntPtr State, Url; public int Flags, Context; public IntPtr Settings; }
	[DllImport("wintrust.dll", CharSet = CharSet.Unicode)] static extern int WinVerifyTrust(IntPtr window, ref Guid action, ref Data data);
	public static bool Signed(string path) {
		var info = new FileInfoW { Size = Marshal.SizeOf(typeof(FileInfoW)), Path = path }; var memory = IntPtr.Zero;
		try {
			memory = Marshal.AllocHGlobal(info.Size); Marshal.StructureToPtr(info, memory, false);
			var data = new Data { Size = Marshal.SizeOf(typeof(Data)), Ui = 2, Choice = 1, File = memory, Flags = 0x1000 }; // no windows, revocation only from cache
			var action = new Guid("00AAC56B-CD44-11d0-8CC2-00C04FC295EE");
			return WinVerifyTrust((IntPtr)(-1), ref action, ref data) == 0;
		} catch { return false; }
		finally { if (memory != IntPtr.Zero) { Marshal.DestroyStructure(memory, typeof(FileInfoW)); Marshal.FreeHGlobal(memory); } }
	}
}

public class Entry { public string Source, Time = "", Text; public bool Shader, Problem; }

public static class Journal {
	public const string Folder = "BULY_logs"; const int Keep = 15; const string Own = "buly.log";
	static readonly Regex Dated = new Regex(@"^\d{4}-\d\d-\d\d \d\d-\d\d-\d\d$");
	static string Dir(string root) { return Path.Combine(root, Folder); }
	public static void Add(string root, string text) {
		if (root == null || text == "") return;
		try {
			Directory.CreateDirectory(Dir(root)); var file = Path.Combine(Dir(root), Own);
			if (File.Exists(file) && new FileInfo(file).Length > 400000) { var tail = File.ReadAllLines(file); File.WriteAllLines(file, tail.Skip(tail.Length / 2)); }
			File.AppendAllText(file, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture) + " " + text.Replace("\r", "").Replace("\n", " ") + Environment.NewLine);
		} catch (IOException) { } catch (UnauthorizedAccessException) { }
	}
	// Every game has its own folder; the oldest are deleted, only when they have our name with a date.
	public static void Archive(string root) {
		var log = Path.Combine(root, "play_log.txt");
		if (!File.Exists(log) || new FileInfo(log).Length == 0) return;
		var to = Path.Combine(Dir(root), File.GetLastWriteTime(log).ToString("yyyy-MM-dd HH-mm-ss", CultureInfo.InvariantCulture));
		if (Directory.Exists(to)) return;
		Directory.CreateDirectory(to);
		foreach (var name in new[] { "play_log.txt", "play_log_errors.txt" }) { var from = Path.Combine(root, name); if (File.Exists(from) && new FileInfo(from).Length > 0) File.Copy(from, Path.Combine(to, name), true); }
		foreach (var old in Directory.GetDirectories(Dir(root)).Where(d => Dated.IsMatch(Path.GetFileName(d))).OrderByDescending(d => d, StringComparer.Ordinal).Skip(Keep)) {
			foreach (var f in Directory.GetFiles(old, "play_log*.txt")) File.Delete(f);
			if (Directory.GetFileSystemEntries(old).Length == 0) Directory.Delete(old);
		}
	}
	public static string Tail(string path, int bytes) {
		if (!File.Exists(path)) return "";
		using (var f = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete)) {
			bool cut = f.Length > bytes; if (cut) f.Position = f.Length - bytes;
			using (var r = new StreamReader(f, Encoding.UTF8)) { if (cut) r.ReadLine(); return r.ReadToEnd(); }
		}
	}
	static readonly Regex Bad = new Regex(@"error|fail|exception|crash|!!!|device.?lost|WARN|out of memory|NHL27HITCH |NHL27FREEZE|ignored:|cannot|could not", RegexOptions.IgnoreCase | RegexOptions.Compiled);
	static readonly Regex Shade = new Regex(@"shader|pipeline|PIPE|WARMUP", RegexOptions.IgnoreCase | RegexOptions.Compiled);
	static readonly Regex Fine = new Regex(@"0 failed|failed=0|errors?=0|error=0", RegexOptions.IgnoreCase | RegexOptions.Compiled);
	public static List<Entry> Read(string root) {
		var list = new List<Entry>();
		foreach (var line in Tail(Path.Combine(Dir(root), Own), 60000).Split('\n')) {
			var t = line.TrimEnd('\r'); if (t.Length < 21) continue;
			var e = new Entry { Source = "launcher", Time = t.Substring(11, 8), Text = t.Substring(20) }; e.Problem = Bad.IsMatch(e.Text); list.Add(e);
		}
		foreach (var name in new[] { "play_log.txt", "play_log_errors.txt" }) foreach (var line in Tail(Path.Combine(root, name), 3 << 20).Split('\n')) {
			var t = line.TrimEnd('\r'); if (t == "") continue;
			list.Add(new Entry { Source = "game", Text = t, Shader = Shade.IsMatch(t), Problem = name != "play_log.txt" || Bad.IsMatch(Fine.Replace(t, "")) && !t.StartsWith("NHL27ENV") });
		}
		return list;
	}
}

public static class Report {
	
	static readonly Regex Hook = new Regex(@"^https://(ptb\.|canary\.)?discord(app)?\.com/api/webhooks/\d+/[\w-]+$");
	public static bool ValidHook(string url) { return Hook.IsMatch(url); }
	public static string GetHook(string root) { var x = Vault.Get(root, "hook"); return x != null && ValidHook(x) ? x : null; }
	public static void SetHook(string root, string url) { Vault.Set(root, "hook", url); }

	// Nothing that identifies a person or a PC belongs in a report.
	public static string Clean(string text, string root, string game) {
		var pairs = new List<string[]> { new[] { game, "<game>" }, new[] { root, "<faceoff>" }, new[] { Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "<home>" }, new[] { Environment.UserName, "<user>" }, new[] { Environment.MachineName, "<pc>" } };
		foreach (var p in pairs) {
			var x = (p[0] ?? "").TrimEnd('\\', '/'); if (x.Length < 3) continue;
			bool word = p[1] == "<user>" || p[1] == "<pc>"; // a name only as a whole word, or it would break other text
			foreach (var form in new[] { x, x.Replace("\\", "/"), x.Replace("\\", "\\\\") }.Distinct()) text = Regex.Replace(text, (word ? @"(?<!\w)" : "") + Regex.Escape(form) + (word ? @"(?!\w)" : ""), p[1], RegexOptions.IgnoreCase);
		}
		// Line by line, and only lines that can hold something: a log has tens of thousands of them.
		var o = new StringBuilder(text.Length); int at = 0;
		while (at < text.Length) {
			int end = text.IndexOf('\n', at); end = end < 0 ? text.Length : end + 1; var line = text.Substring(at, end - at); at = end;
			if (Maybe.IsMatch(line)) foreach (var p in Private) line = p.Key.Replace(line, p.Value);
			o.Append(line);
		}
		return o.ToString();
	}
	// Addresses and identifiers, whoever wrote them into the logs. Rather one harmless number too many than one address left in.
	static readonly Regex Maybe = new Regex(@"@|webhooks/|github_pat_|gh[pousr]_|bearer|S-1-5-|luid|[\\/]Users[\\/]|Documents and|[0-9a-f]{2}[:-][0-9a-f]{2}[:-][0-9a-f]{2}|[0-9a-f]{1,4}::|(?:[0-9a-f]{1,4}:){3}|\d\.\d{1,3}\.\d{1,3}\.\d|[0-9a-f]{4}-[0-9a-f]{4}-", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled);
	static readonly KeyValuePair<Regex, string>[] Private = {
		Hidden(@"https?://[\w.-]*discord(app)?\.com/api/webhooks/[\w/-]+", "<webhook>"), Hidden(@"\b(github_pat_|gh[pousr]_)\w+", "<key>"), Hidden(@"\bBearer\s+[\w.~+/=-]+", "Bearer <key>"),
		Hidden(@"(?<![\w.+-])[\w.+-]{1,64}@[\w-]+(\.[\w-]+)+", "<email>"), Hidden(@"\bS-1-5-21(-\d+)+", "<sid>"),
		Hidden(@"(?<![\w-])[0-9a-f]{8}-([0-9a-f]{4}-){3}[0-9a-f]{12}(?![\w-])", "<id>"),
		Hidden(@"(?<![\w:-])[0-9a-f]{2}([:-])([0-9a-f]{2}\1){4}[0-9a-f]{2}(?![\w:-])", "<mac>"),
		Hidden(@"(?<![\w:])([0-9a-f]{1,4}:){7}[0-9a-f]{1,4}(?![\w:])", "<ip>"), Hidden(@"(?<![\w:])(fe[89ab][0-9a-f]|f[cd][0-9a-f]{2}|[23][0-9a-f]{3}):[0-9a-f:]*::?[0-9a-f]{1,4}(%\w+)?(?![\w:])", "<ip>"),
		Hidden(@"(?<![\w.])((25[0-5]|2[0-4]\d|1?\d?\d)\.){3}(25[0-5]|2[0-4]\d|1?\d?\d)(?![\w.]*\w)", "<ip>"),
		Hidden(@"\b(luid(?:: \{ |\W{0,3}))(?:0x[0-9a-f]+, )?(?:0x)?[0-9a-f:]{4,}", "$1<id>"),
		Hidden(@"([\\/](?:Users|Documents and Settings)[\\/]+)[^\\/\r\n""'<>|]+", "$1<user>"),
	};
	static KeyValuePair<Regex, string> Hidden(string find, string put) { return new KeyValuePair<Regex, string>(new Regex(find, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled), put); }
	public static string Make(string root, IDictionary<string, string> v, string facts, IEnumerable<Part> parts) {
		var game = Core.GameFolder(root); var now = DateTime.Now;
		var path = Path.Combine(root, Journal.Folder, "BULY report " + now.ToString("yyyy-MM-dd HH-mm-ss", CultureInfo.InvariantCulture) + ".zip"); Directory.CreateDirectory(Path.GetDirectoryName(path));
		var run = Core.ReadRun(root); var shaders = Core.ReadShaders(root); var o = new StringBuilder();
		o.AppendLine("BULY report " + now.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture)).AppendLine().AppendLine(facts).AppendLine("Build: " + Core.SelectedBuild(root)).AppendLine("Profile: " + Core.PresetName(v));
		o.AppendLine().AppendLine("LAST GAME").AppendLine(run == null ? "no play yet" : string.Format(CultureInfo.InvariantCulture, "{0:0.0} fps, 1% low {1:0.0}, stutters {2} in play / {3} elsewhere, {4} shaders built in play, limit {5}, cap {6}, {7} min", run.Fps, run.Low1, run.Stutters, run.Scenes, run.FirstUse, run.Limit, run.Cap, run.Minutes));
		if (run != null && run.Unknown.Count > 0) o.AppendLine("Unknown to the game: " + string.Join(", ", run.Unknown));
		if (shaders != null) o.AppendLine("Shaders: " + shaders.Built + " of " + shaders.Stored + " in " + shaders.Seconds.ToString("0.0", CultureInfo.InvariantCulture) + " s, " + shaders.Late + " not finished, " + shaders.Failed + " failed");
		var stops = Stops(Path.Combine(root, "play_log.txt")); o.AppendLine().AppendLine("STOPS").AppendLine(StopText(stops));
		foreach (var x in stops.Take(400)) o.AppendLine("  " + Clock(x.Time).PadLeft(6) + "  " + Sec(x.Ms).PadLeft(7) + "  " + (x.Play ? "play " : "scene") + "  " + x.Why);
		o.AppendLine().AppendLine("FILES"); foreach (var p in parts) o.AppendLine(p.Name + " " + p.Version + ": " + (p.State == "" ? "not checked" : p.State) + (p.Detail == "" ? "" : " (" + p.Detail + ")"));
		o.AppendLine().AppendLine("SETTINGS"); foreach (var x in Core.All.Where(a => a.Kind != Kind.File)) o.AppendLine((v[x.Id] != x.Default ? "* " : "  ") + x.Label + ": " + Core.NameOf(x, v));
		using (var zip = new ZipArchive(new FileStream(path, FileMode.CreateNew), ZipArchiveMode.Create)) {
			Action<string, string> put = (name, text) => { if (text == "") return; using (var w = new StreamWriter(zip.CreateEntry(name).Open(), new UTF8Encoding(false))) w.Write(Clean(text, root, game)); };
			put("report.txt", o.ToString());
			foreach (var name in new[] { "play_log.txt", "play_log_previous.txt", "play_log_errors.txt" }) put(name, Journal.Tail(Path.Combine(root, name), name == "play_log.txt" ? 24 << 20 : 4 << 20));
			put("buly.log", Journal.Tail(Path.Combine(root, Journal.Folder, "buly.log"), 200000));
			put("cfgGlobal.json", File.ReadAllText(Path.Combine(root, "builds", Core.SelectedBuild(root), "cfgGlobal.json")));
		}
		return path;
	}
	// When the game stopped and why. Reads the whole log, the tail alone would lose the beginning of a longer game.
	public class Stop { public double Time, Ms; public bool Play; public string Why; }
	static readonly Regex StopLine = new Regex(@"^NHL27HITCHWHY t=([\d.]+) dt=([\d.]+)ms rate=(\d+)", RegexOptions.Compiled);
	static readonly Regex Field = new Regex(@" ([a-z]_[a-z]+)=([\d.]+)(?:\+([\d.]+)\+([\d.]+))?", RegexOptions.Compiled);
	static double N(string x) { double d; return double.TryParse(x, NumberStyles.Float, CultureInfo.InvariantCulture, out d) ? d : 0; }
	public static List<Stop> Stops(string path) {
		var list = new List<Stop>(); if (!File.Exists(path)) return list;
		using (var f = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete)) using (var r = new StreamReader(f)) {
			string line;
			while ((line = r.ReadLine()) != null) {
				var m = StopLine.Match(line); if (!m.Success || N(m.Groups[2].Value) < 250) continue;
				double build = 0, read = 0;
				foreach (Match x in Field.Matches(line)) {
					var k = x.Groups[1].Value; double sum = N(x.Groups[2].Value) + N(x.Groups[3].Value) + N(x.Groups[4].Value);
					if (k == "d_pipe" || k == "d_cwait" || k == "d_compile" || k == "g_compile") build += sum; else if (k == "g_read") read += sum;
				}
				var ms = N(m.Groups[2].Value);
				list.Add(new Stop { Time = N(m.Groups[1].Value), Ms = ms, Play = m.Groups[3].Value == "0", Why = build >= ms * 0.4 ? "new shaders" : read >= ms * 0.4 ? "reading from the graphics card" : "other" });
			}
		}
		return list;
	}
	// The game opened the channel for the controller speaker (type 4).
	public static bool PadPort(string path) {
		try { if (File.Exists(path)) using (var f = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete)) using (var r = new StreamReader(f)) { string l; while ((l = r.ReadLine()) != null) if (l.StartsWith("NHL27AUDIO: output type=4", StringComparison.Ordinal) || l.StartsWith("DualSenseHaptics: playing", StringComparison.Ordinal)) return true; } } catch { }
		return false;
	}
	static string Clock(double t) { return (int)t / 60 + ":" + ((int)t % 60).ToString("00"); }
	static string Sec(double ms) { return (ms / 1000).ToString("0.0", CultureInfo.InvariantCulture) + " s"; }
	public static string StopText(List<Stop> all) {
		if (all.Count == 0) return "No stops over 0.25 s";
		var o = new StringBuilder(all.Count + " stops over 0.25 s, " + Sec(all.Sum(x => x.Ms)) + " in total\n");
		foreach (var g in all.GroupBy(x => (int)(x.Time / 300)).OrderBy(g => g.Key)) o.Append("  " + g.Key * 5 + "-" + (g.Key * 5 + 5) + " min: " + g.Count() + "x, " + Sec(g.Sum(x => x.Ms)) + " (" + string.Join(", ", g.GroupBy(x => x.Why).OrderByDescending(w => w.Sum(x => x.Ms)).Select(w => w.Key + " " + Sec(w.Sum(x => x.Ms)))) + ")\n");
		return o.ToString().TrimEnd();
	}
	// The Discord message: the main facts without opening the ZIP.
	public static string Message(string root, IDictionary<string, string> v, string why, string pc) {
		var log = Path.Combine(root, "play_log.txt"); var run = Core.ReadRun(root); var stops = Stops(log); var o = new StringBuilder("**BULY: " + why + "** · " + pc + "\n");
		o.Append(Core.PresetName(v) + (run == null || run.Previous ? "" : string.Format(CultureInfo.InvariantCulture, " · {0:0} fps, 1% low {1:0}, limited by {2} · {3} new shaders", run.Fps, run.Low1, run.Limit == "card" ? "GPU" : run.Limit == "processor" ? "CPU" : run.Limit ?? "?", Math.Max(0, run.FirstUse))) + "\n");
		o.Append("```\n" + StopText(stops) + "\n```");
		if (stops.Count > 0) o.Append("Longest: " + string.Join(", ", stops.OrderByDescending(x => x.Ms).Take(5).Select(x => "**" + Clock(x.Time) + "** " + Sec(x.Ms) + " " + x.Why + (x.Play ? "" : " (scene or menu)"))));
		var text = Clean(o.ToString(), root, Core.GameFolder(root)); return text.Length > 1900 ? text.Substring(0, 1900) : text;
	}
	// Returns null when it was sent, else the reason.
	public static string Send(string url, string file, string text) {
		try {
			if (new System.IO.FileInfo(file).Length > 9 << 20) return "the report is bigger than Discord allows";
			ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072; // TLS 1.2
			var mark = "----buly" + DateTime.Now.Ticks.ToString("x"); var q = (HttpWebRequest)WebRequest.Create(url);
			q.Method = "POST"; q.ContentType = "multipart/form-data; boundary=" + mark; q.UserAgent = "BULY"; q.Timeout = 60000; q.AllowAutoRedirect = false;
			var body = new MemoryStream(); Action<string> w = x => { var b = Encoding.UTF8.GetBytes(x); body.Write(b, 0, b.Length); };
			w("--" + mark + "\r\nContent-Disposition: form-data; name=\"payload_json\"\r\nContent-Type: application/json\r\n\r\n" + new System.Web.Script.Serialization.JavaScriptSerializer().Serialize(new Dictionary<string, object> { { "content", text }, { "allowed_mentions", new Dictionary<string, object> { { "parse", new string[0] } } } }) + "\r\n");
			w("--" + mark + "\r\nContent-Disposition: form-data; name=\"files[0]\"; filename=\"" + Path.GetFileName(file).Replace(' ', '_') + "\"\r\nContent-Type: application/zip\r\n\r\n");
			var data = File.ReadAllBytes(file); body.Write(data, 0, data.Length); w("\r\n--" + mark + "--\r\n");
			q.ContentLength = body.Length; using (var s = q.GetRequestStream()) body.WriteTo(s);
			using (var r = (HttpWebResponse)q.GetResponse()) return (int)r.StatusCode < 300 ? null : "Discord answered " + (int)r.StatusCode;
		} catch (WebException e) { var r = e.Response as HttpWebResponse; return r != null ? "Discord answered " + (int)r.StatusCode : e.Status.ToString(); }
		catch (Exception e) { return e.Message; }
	}
}
}
