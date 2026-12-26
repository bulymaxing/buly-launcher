using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace Tuner {
// Updates: the sources are downloaded from the GitHub repository, their checksums are checked and they are built on this PC, the same way as in Build.cmd.
public static class Updater {
	public const string Version = "1.11";
	public const string Repo = "bulymaxing/buly-launcher";
	static readonly Regex Line = new Regex(@"^([0-9a-f]{64})  ([A-Za-z0-9][A-Za-z0-9-]*\.(?:cs|cmd|md|ttf|txt))$");
	public class News { public string Version, Base, Error; public List<string[]> Files = new List<string[]>(); }

	static byte[] Get(string url) {
		ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072;
		var q = (HttpWebRequest)WebRequest.Create(url); q.UserAgent = "BULY"; q.Timeout = 20000; q.ReadWriteTimeout = 20000; q.AllowAutoRedirect = false; q.CachePolicy = new System.Net.Cache.RequestCachePolicy(System.Net.Cache.RequestCacheLevel.NoCacheNoStore);
		using (var r = (HttpWebResponse)q.GetResponse()) using (var s = r.GetResponseStream()) using (var m = new MemoryStream()) {
			if (r.StatusCode != HttpStatusCode.OK) throw new IOException("GitHub answered " + (int)r.StatusCode);
			var b = new byte[65536]; int n; while ((n = s.Read(b, 0, b.Length)) > 0) { m.Write(b, 0, n); if (m.Length > 8 << 20) throw new IOException("the file is too big"); }
			return m.ToArray();
		}
	}
	// Up to version 1.3 the app had another name. Under the old name even the same version installs once, to get the new name and icon.
	public const string OldName = "NHL27-Tuner.exe"; const string Icon = "BULY-icon.txt";
	static bool Rename { get { return string.Equals(Path.GetFileName(System.Windows.Forms.Application.ExecutablePath), OldName, StringComparison.OrdinalIgnoreCase); } }
	static bool Newer(string a, string b) { System.Version x, y; return System.Version.TryParse(a, out x) && System.Version.TryParse(b, out y) && x > y; }

	// Returns null when everything is up to date.
	public static News Check() {
		var news = new News { Base = "https://raw.githubusercontent.com/" + Repo + "/HEAD/" };
		try {
			var lines = Encoding.UTF8.GetString(Get(news.Base + "version.txt")).Replace("\r", "").Split('\n').Where(l => l != "").ToArray();
			if (lines.Length == 0) { news.Error = "version.txt is empty"; return news; }
			news.Version = lines[0].Trim();
			if (!Newer(news.Version, Version) && !(Rename && news.Version == Version)) return null;
			foreach (var l in lines.Skip(1)) { var m = Line.Match(l); if (!m.Success) { news.Error = "version.txt is damaged"; return news; } news.Files.Add(new[] { m.Groups[2].Value, m.Groups[1].Value }); }
			if (!news.Files.Any(f => f[0] == "App.cs")) news.Error = "version.txt is damaged";
		} catch (WebException e) { var r = e.Response as HttpWebResponse; news.Error = r == null ? "no connection" : r.StatusCode == HttpStatusCode.NotFound ? "there is nothing to download yet" : "GitHub answered " + (int)r.StatusCode; }
		catch (Exception e) { news.Error = e.Message; }
		return news;
	}

	// Downloads, checks and builds. Returns the path of the new app and overwrites nothing.
	public static string Build(string root, News news, Action<int, int> tell) { // tell: files done, all files; -1 while building
		int done = 0;
		var dir = Path.Combine(root, "BULY_update"); if (Directory.Exists(dir)) Directory.Delete(dir, true); Directory.CreateDirectory(dir);
		foreach (var f in news.Files) {
			var data = Get(news.Base + f[0]); string got; using (var sha = SHA256.Create()) got = BitConverter.ToString(sha.ComputeHash(data)).Replace("-", "").ToLowerInvariant();
			if (got != f[1]) throw new IOException(f[0] + " does not match version.txt, try again in a few minutes");
			File.WriteAllBytes(Path.Combine(dir, f[0]), data); if (tell != null) tell(++done, news.Files.Count);
		}
		var csc = Path.Combine(System.Runtime.InteropServices.RuntimeEnvironment.GetRuntimeDirectory(), "csc.exe");
		if (!File.Exists(csc)) csc = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), @"Microsoft.NET\Framework64\v4.0.30319\csc.exe");
		if (!File.Exists(csc)) throw new IOException("the Windows compiler is missing");
		if (tell != null) tell(-1, news.Files.Count);
		var made = Path.Combine(dir, "BULY.exe");
		// Same references as Build.cmd: names the compiler already has in its configuration. Full paths would load them twice (CS1703).
		var gac = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), @"Microsoft.NET\assembly\GAC_MSIL\System.IO.Compression\v4.0_4.0.0.0__b77a5c561934e089\System.IO.Compression.dll");
		var refs = new[] { "System.Web.Extensions.dll", "System.Windows.Forms.dll", "System.Drawing.dll", File.Exists(gac) ? gac : "System.IO.Compression.dll" }.Select(r => "/r:\"" + r + "\"");
		var args = "/nologo /codepage:65001 /target:winexe /optimize+ /nowarn:108 " + string.Join(" ", refs) + (news.Files.Any(f => f[0] == Icon) ? " /win32icon:" + Icon : "") + " /out:\"" + made + "\"" +
			string.Concat(news.Files.Where(f => f[0].EndsWith(".ttf")).Select(f => " /resource:" + f[0] + "," + f[0])) + string.Concat(news.Files.Where(f => f[0].EndsWith(".cs")).Select(f => " " + f[0]));
		using (var p = Process.Start(new ProcessStartInfo(csc, args) { WorkingDirectory = dir, UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true })) {
			var text = p.StandardOutput.ReadToEnd(); p.WaitForExit();
			if (p.ExitCode != 0 || !File.Exists(made)) { File.WriteAllText(Path.Combine(dir, "error.txt"), text); throw new IOException("the new version could not be built, see BULY_update\\error.txt"); }
		}
		return made;
	}
	// Windows allows renaming a running exe. The old version stays as .old in case the new one does not start.
	public static void Swap(string root, string made, News news) {
		var exe = System.Windows.Forms.Application.ExecutablePath; var old = exe + ".old"; var next = Rename ? Path.Combine(Path.GetDirectoryName(exe), "BULY.exe") : exe;
		if (next != exe && File.Exists(next)) File.Delete(next);
		if (File.Exists(old)) File.Delete(old);
		File.Move(exe, old);
		try { File.Move(made, next); } catch { File.Move(old, exe); throw; }
		var src = Path.Combine(root, "BULY"); // sources next to the app, so a later Build.cmd does not bring the old version back
		if (File.Exists(Path.Combine(src, "App.cs"))) foreach (var f in news.Files) try { File.Copy(Path.Combine(root, "BULY_update", f[0]), Path.Combine(src, f[0]), true); } catch { }
		try { Directory.Delete(Path.Combine(root, "BULY_update"), true); } catch { }
		Process.Start(new ProcessStartInfo(next, "--updated") { UseShellExecute = false, WorkingDirectory = root });
	}
}
}
