using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

namespace Tuner {
// Faceoff next to BULY.exe in one hidden folder: getting the newest one from its page and tidying up what is already on the PC.
public static class Engine {
	public const string Folder = "engine";
	public static string Api = "https://api.github.com/repos/MatusRiedl/nhl27-pc-faceoff/releases/latest", From = "https://github.com/MatusRiedl/nhl27-pc-faceoff/releases/download/"; // changed only by a test
	public static string Home { get { return Path.Combine(AppDomain.CurrentDomain.BaseDirectory, Folder); } }

	static HttpWebResponse Open(string url) {
		ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072;
		var q = (HttpWebRequest)WebRequest.Create(url); q.UserAgent = "BULY"; q.Accept = "application/vnd.github+json, application/octet-stream"; q.Timeout = 30000; q.ReadWriteTimeout = 60000; return (HttpWebResponse)q.GetResponse();
	}
	static void Hide(string dir) { try { File.SetAttributes(dir, File.GetAttributes(dir) | FileAttributes.Hidden); } catch { } }

	// tell(0, MB done, MB total), tell(1, file, total) while unpacking. The finished folder appears only at the end, so an interruption breaks nothing.
	public static string Get(string home, Action<int, int, int> tell) {
		if (Directory.Exists(home) && Directory.EnumerateFileSystemEntries(home).Any()) throw new IOException("the folder " + Folder + " already has files in it");
		string text; using (var r = Open(Api)) using (var s = new StreamReader(r.GetResponseStream(), Encoding.UTF8)) text = s.ReadToEnd();
		var release = new JavaScriptSerializer { MaxJsonLength = 20000000 }.DeserializeObject(text) as Dictionary<string, object>; object list; string url = null, want = null; long size = 0;
		if (release != null && release.TryGetValue("assets", out list)) foreach (var x in ((object[])list).OfType<Dictionary<string, object>>()) {
			if (!Regex.IsMatch(Convert.ToString(x["name"]), @"^Faceoff-v[\d.]+\.zip$", RegexOptions.IgnoreCase)) continue;
			object d; url = Convert.ToString(x["browser_download_url"]); size = Convert.ToInt64(x["size"]); want = x.TryGetValue("digest", out d) ? Convert.ToString(d) : "";
		}
		if (url == null) throw new IOException("the Faceoff page has no download right now");
		if (!url.StartsWith(From, StringComparison.OrdinalIgnoreCase)) throw new IOException("the download address is not Faceoff's");
		var ok = Regex.Match(want, "^sha256:([0-9a-fA-F]{64})$"); if (!ok.Success) throw new IOException("the download has no checksum, get Faceoff by hand");
		try { if (new DriveInfo(Path.GetPathRoot(Path.GetFullPath(home))).AvailableFreeSpace < 3L << 30) throw new IOException("there is less than 3 GB free on this drive"); } catch (ArgumentException) { }
		var work = home + ".new"; if (Directory.Exists(work)) Directory.Delete(work, true); Directory.CreateDirectory(work); Hide(work); var zip = Path.Combine(work, "faceoff.zip");
		try {
			using (var sha = SHA256.Create()) {
				using (var r = Open(url)) using (var s = r.GetResponseStream()) using (var f = File.Create(zip)) {
					var b = new byte[1 << 17]; int n; long have = 0; int last = -1;
					while ((n = s.Read(b, 0, b.Length)) > 0) { f.Write(b, 0, n); sha.TransformBlock(b, 0, n, null, 0); have += n; if (have > size) throw new IOException("the download is longer than it should be"); int mb = (int)(have >> 20); if (mb != last) { last = mb; tell(0, mb, (int)(size >> 20)); } }
					sha.TransformFinalBlock(b, 0, 0);
				}
				if (!BitConverter.ToString(sha.Hash).Replace("-", "").Equals(ok.Groups[1].Value, StringComparison.OrdinalIgnoreCase)) throw new IOException("the download is damaged, try again");
			}
			var files = Path.Combine(work, "files"); Directory.CreateDirectory(files); var full = Path.GetFullPath(files) + Path.DirectorySeparatorChar;
			using (var z = ZipFile2(zip)) {
				var top = z.Entries.Where(e => e.Name.Equals("Faceoff.exe", StringComparison.OrdinalIgnoreCase)).OrderBy(e => e.FullName.Length).FirstOrDefault(); if (top == null) throw new IOException("the download has no Faceoff.exe");
				var lead = top.FullName.Substring(0, top.FullName.Length - top.Name.Length); int i = 0;
				foreach (var e in z.Entries) {
					tell(1, ++i, z.Entries.Count); if (e.Name == "" || !e.FullName.StartsWith(lead, StringComparison.Ordinal)) continue;
					var to = Path.GetFullPath(Path.Combine(files, e.FullName.Substring(lead.Length).Replace('/', Path.DirectorySeparatorChar))); if (!to.StartsWith(full, StringComparison.OrdinalIgnoreCase)) throw new IOException("the download has a file outside its folder");
					Directory.CreateDirectory(Path.GetDirectoryName(to)); using (var a = e.Open()) using (var b = File.Create(to)) a.CopyTo(b);
				}
			}
			if (!Core.IsFaceoffFolder(files)) throw new IOException("the download does not look like Faceoff");
			if (Directory.Exists(home)) Directory.Delete(home); Directory.Move(files, home); Hide(home); return home;
		} finally { try { Directory.Delete(work, true); } catch { } }
	}
	static ZipArchive ZipFile2(string path) { return new ZipArchive(File.OpenRead(path), ZipArchiveMode.Read); }

	// Only what belongs to Faceoff and BULY. Anything else in the folder stays where it is.
	static readonly Regex Ours = new Regex(@"^(builds|licenses|addons|_\w+|Faceoff(\.new|\.old(-\d+)?)?\.exe|faceoff(-release)?\.json|game_path\.txt|play_log\w*\.txt|update_log\w*\.txt|freeze_\w+\.dmp|nhl27-[\w.-]+|BULY|BULY_logs|BULY_update|CHANGELOG\.md|LICENSE|Play-NHL27\.cmd|play-nhl27\.ps1|QUICKSTART\.md|README-nhl27[\w-]*\.md)$", RegexOptions.IgnoreCase);
	public static bool CanTidy(string root) {
		try { return root != null && !Same(root, Home) && Same(Path.GetPathRoot(Path.GetFullPath(root)), Path.GetPathRoot(Home)) && !(Directory.Exists(Home) && Directory.EnumerateFileSystemEntries(Home).Any()); } catch { return false; }
	}
	static bool Same(string a, string b) { return string.Equals(Path.GetFullPath(a).TrimEnd('\\', '/'), Path.GetFullPath(b).TrimEnd('\\', '/'), StringComparison.OrdinalIgnoreCase); }
	// Moving inside one drive is only a rename, so even large folders are done at once. If something fails, everything goes back.
	public static string Tidy(string root, string home) {
		var moved = new List<string[]>(); bool made = !Directory.Exists(home); Directory.CreateDirectory(home);
		try {
			foreach (var path in Directory.GetFileSystemEntries(root)) {
				var name = Path.GetFileName(path); if (Same(path, home) || !Ours.IsMatch(name)) continue;
				var to = Path.Combine(home, name); if (Directory.Exists(path)) Directory.Move(path, to); else File.Move(path, to); moved.Add(new[] { path, to });
			}
			if (!Core.IsFaceoffFolder(home)) throw new IOException("Faceoff did not move completely");
		} catch {
			for (int i = moved.Count - 1; i >= 0; i--) try { if (Directory.Exists(moved[i][1])) Directory.Move(moved[i][1], moved[i][0]); else File.Move(moved[i][1], moved[i][0]); } catch { }
			if (made) try { Directory.Delete(home); } catch { }
			throw;
		}
		Hide(home);
		if (!Same(root, AppDomain.CurrentDomain.BaseDirectory)) foreach (var name in new[] { "BULY.exe", "BULY.exe.old" }) try { // an older copy of the app in the old folder
			var old = Path.Combine(root, name); if (File.Exists(old) && System.Diagnostics.FileVersionInfo.GetVersionInfo(old).ProductName == "BULY") File.Delete(old); } catch { }
		try { if (!Directory.EnumerateFileSystemEntries(root).Any()) Directory.Delete(root); } catch { }
		return home;
	}
}
}
