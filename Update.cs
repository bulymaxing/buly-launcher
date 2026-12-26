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
	public const string Version = "1.10";
	public const string Repo = "bulymaxing/buly-launcher";
	static readonly Regex Name = new Regex(@"^[A-Za-z0-9](?:[A-Za-z0-9-]*[A-Za-z0-9])?/[A-Za-z0-9_.-]+$"), Line = new Regex(@"^([0-9a-f]{64})  ([A-Za-z0-9][A-Za-z0-9-]*\.(?:cs|cmd|md|ttf|txt))$");
	// Key for a private repository. Fine-grained only: it can be limited to one repository and to reading.
	public static bool ValidToken(string x) { return Regex.IsMatch(x, @"^github_pat_[A-Za-z0-9_]{20,250}$"); }
	public static string GetToken(string root) { var x = Vault.Get(root, "token"); return x != null && ValidToken(x) ? x : null; }
	public static void SetToken(string root, string x) { Vault.Set(root, "token", x); }
	public class News { public string Version, Base, Error, Token; public List<string[]> Files = new List<string[]>(); }

	public static bool ValidRepo(string x) { return Name.IsMatch(x); }
	// Takes "name/repo" as well as a whole address from the browser.
	public static string Tidy(string x) { x = Regex.Replace(x.Trim(), @"^(https?://)?(www\.)?github\.com/", "", RegexOptions.IgnoreCase); var p = x.Split('/'); x = p.Length >= 2 ? p[0] + "/" + p[1] : x; return x.EndsWith(".git") ? x.Substring(0, x.Length - 4) : x; }
	public static string GetRepo(string root) { var x = Vault.Get(root, "repo"); return x != null && (ValidRepo(x) || Local(x)) ? x : Repo; }
	public static void SetRepo(string root, string x) { Vault.Set(root, "repo", x == Repo ? "" : x); }
	static bool Local(string x) { return Regex.IsMatch(x, @"^http://127\.0\.0\.1:\d+$"); } // only for tests

	static byte[] Get(string url, string token) {
		ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072;
		var q = (HttpWebRequest)WebRequest.Create(url); q.UserAgent = "BULY"; q.Timeout = 20000; q.ReadWriteTimeout = 20000; q.AllowAutoRedirect = false; if (token != null) { q.Headers["Authorization"] = "Bearer " + token; q.Accept = "application/vnd.github.raw+json"; } q.CachePolicy = new System.Net.Cache.RequestCachePolicy(System.Net.Cache.RequestCacheLevel.NoCacheNoStore);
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
	public static News Check(string repo, string token) {
		var news = CheckOnce(repo, token); if (token == null || news == null || news.Error == null || news.Error == "no connection") return news;
		var open = CheckOnce(repo, null); return open == null || open.Error == null ? open : news; // the key is no longer valid, but the repository is public
	}
	static News CheckOnce(string repo, string token) {
		var news = new News { Token = token, Base = (Local(repo) ? repo : token != null ? "https://api.github.com/repos/" + repo + "/contents" : "https://raw.githubusercontent.com/" + repo + "/HEAD") + "/" };
		try {
			var lines = Encoding.UTF8.GetString(Get(news.Base + "version.txt", token)).Replace("\r", "").Split('\n').Where(l => l != "").ToArray();
			if (lines.Length == 0) { news.Error = "version.txt is empty"; return news; }
			news.Version = lines[0].Trim();
			if (!Newer(news.Version, Version) && !(Rename && news.Version == Version)) return null;
			foreach (var l in lines.Skip(1)) { var m = Line.Match(l); if (!m.Success) { news.Error = "version.txt is damaged"; return news; } news.Files.Add(new[] { m.Groups[2].Value, m.Groups[1].Value }); }
			if (!news.Files.Any(f => f[0] == "App.cs")) news.Error = "version.txt is damaged";
		} catch (WebException e) { var r = e.Response as HttpWebResponse; news.Error = r != null && r.StatusCode == HttpStatusCode.NotFound ? token == null ? "nothing found there. A private repository needs a key, see Updates" : "nothing found there, or the key does not cover this repository" : r != null && r.StatusCode == HttpStatusCode.Unauthorized ? "the key is wrong or has expired" : r != null ? "GitHub answered " + (int)r.StatusCode : "no connection"; }
		catch (Exception e) { news.Error = e.Message; }
		return news;
	}

	// The installer from the latest release, checked against GitHub's checksum.
	public static string Site = "https://api.github.com/repos/"; // changed only by a test
	static HttpWebResponse Ask(string url, string token, string accept) {
		ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072;
		var q = (HttpWebRequest)WebRequest.Create(url); q.UserAgent = "BULY"; q.Accept = accept; q.Timeout = 20000; q.ReadWriteTimeout = 30000; q.AllowAutoRedirect = false; if (token != null) q.Headers["Authorization"] = "Bearer " + token; return (HttpWebResponse)q.GetResponse();
	}
	static byte[] All(HttpWebResponse r) { using (r) using (var s = r.GetResponseStream()) using (var m = new MemoryStream()) { var b = new byte[65536]; int n; while ((n = s.Read(b, 0, b.Length)) > 0) { m.Write(b, 0, n); if (m.Length > 60 << 20) throw new IOException("the installer is too big"); } return m.ToArray(); } }
	public static byte[] Setup(string repo, string token) {
		if (token != null) try { return SetupOnce(repo, token); } catch (WebException) { }
		return SetupOnce(repo, null);
	}
	static byte[] SetupOnce(string repo, string token) {
		var release = new System.Web.Script.Serialization.JavaScriptSerializer { MaxJsonLength = 20000000 }.DeserializeObject(Encoding.UTF8.GetString(All(Ask(Site + repo + "/releases/latest", token, "application/vnd.github+json")))) as Dictionary<string, object>;
		object list; var file = release != null && release.TryGetValue("assets", out list) ? ((object[])list).OfType<Dictionary<string, object>>().FirstOrDefault(x => Convert.ToString(x["name"]) == "BULY-Setup.exe") : null; if (file == null) throw new IOException("the release has no installer");
		object digest; var want = Regex.Match(file.TryGetValue("digest", out digest) ? Convert.ToString(digest) : "", "^sha256:([0-9a-f]{64})$"); if (!want.Success) throw new IOException("the installer has no checksum");
		var url = Convert.ToString(file["url"]); if (!url.StartsWith(Site, StringComparison.OrdinalIgnoreCase)) throw new IOException("wrong address");
		var r = Ask(url, token, "application/octet-stream");
		if ((int)r.StatusCode / 100 == 3) { url = r.Headers["Location"] ?? ""; r.Close(); if (!url.StartsWith("https://")) throw new IOException("wrong address"); r = Ask(url, null, "application/octet-stream"); } // never send the key to another server
		var data = All(r); using (var sha = SHA256.Create()) if (BitConverter.ToString(sha.ComputeHash(data)).Replace("-", "").ToLowerInvariant() != want.Groups[1].Value) throw new IOException("the installer is damaged, try again");
		return data;
	}
	// The invite at the end of the installer: data, length (4 bytes), mark. The installer picks it up.
	public static byte[] Attach(byte[] setup, byte[] invite) { return setup.Concat(invite).Concat(BitConverter.GetBytes(invite.Length)).Concat(Encoding.ASCII.GetBytes("BULYINV1")).ToArray(); }

	// Downloads, checks and builds. Returns the path of the new app and overwrites nothing.
	public static string Build(string root, News news, Action<int, int> tell) { // tell: files done, all files; -1 while building
		int done = 0;
		var dir = Path.Combine(root, "BULY_update"); if (Directory.Exists(dir)) Directory.Delete(dir, true); Directory.CreateDirectory(dir);
		foreach (var f in news.Files) {
			var data = Get(news.Base + f[0], news.Token); string got; using (var sha = SHA256.Create()) got = BitConverter.ToString(sha.ComputeHash(data)).Replace("-", "").ToLowerInvariant();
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
