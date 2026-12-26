using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Runtime.InteropServices;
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
		var work = home + ".new";
		try { var files = Fetch(work, Newest(), tell); if (Directory.Exists(home)) Directory.Delete(home); Directory.Move(files, home); Hide(home); return home; }
		finally { try { Directory.Delete(work, true); } catch { } }
	}
	public class Release { public string Version, Url, Sum; public long Size; }
	// The version of the package that is on the PC: the top one in its list of changes.
	public static string Installed(string root) {
		try { using (var x = new StreamReader(Path.Combine(root, "CHANGELOG.md"))) for (int i = 0; i < 60; i++) { var l = x.ReadLine(); if (l == null) break; var m = Regex.Match(l, @"^#+ .*?\bv?(\d+\.\d+(?:\.\d+)?)\b"); if (m.Success) return m.Groups[1].Value; } } catch { }
		return null;
	}
	public static bool Newer(string a, string b) { Version x, y; return Version.TryParse(a ?? "", out x) && Version.TryParse(b ?? "", out y) && x > y; }
	// Puts the newest package over the one on the PC, also to repair it. Saves, shaders, settings and older builds stay.
	public static string Renew(string root, Release what, Action<int, int, int> tell) {
		var work = root.TrimEnd('\\', '/') + ".new"; string set = null;
		try {
			var files = Fetch(work, what, tell); int i = 0;
			foreach (var dir in Directory.GetDirectories(Path.Combine(files, "builds"))) {
				var id = Path.GetFileName(dir); if (!File.Exists(Path.Combine(dir, "kyty_emulator.exe"))) continue; if (set == null || Rank(id) > Rank(set)) set = id;
				var to = Path.Combine(root, "builds", id); if (!Directory.Exists(to)) { Directory.Move(dir, to); continue; }
				var all = Directory.GetFiles(dir, "*", SearchOption.AllDirectories);
				foreach (var f in all) { var rel = f.Substring(dir.Length + 1); tell(2, ++i, all.Length); if (rel.Equals("cfgGlobal.json", StringComparison.OrdinalIgnoreCase)) continue; Put(f, Path.Combine(to, rel)); }
			}
			foreach (var dir in Directory.GetDirectories(files)) if (!Path.GetFileName(dir).Equals("builds", StringComparison.OrdinalIgnoreCase)) foreach (var f in Directory.GetFiles(dir, "*", SearchOption.AllDirectories)) Put(f, Path.Combine(root, f.Substring(files.Length + 1)));
			foreach (var f in Directory.GetFiles(files)) Put(f, Path.Combine(root, Path.GetFileName(f)));
			if (set != null) Core.SelectBuild(root, set); return set;
		} finally { try { Directory.Delete(work, true); } catch { } }
	}
	static int Rank(string id) { int n; return int.TryParse(Regex.Match(id, @"\d+").Value, out n) ? n : 0; } // rc100 is newer than rc99
	static void Put(string from, string to) { Directory.CreateDirectory(Path.GetDirectoryName(to)); var side = to + ".new"; File.Copy(from, side, true); if (File.Exists(to)) File.Delete(to); File.Move(side, to); }
	public static Release Newest() {
		string text; using (var r = Open(Api)) using (var s = new StreamReader(r.GetResponseStream(), Encoding.UTF8)) text = s.ReadToEnd();
		var release = new JavaScriptSerializer { MaxJsonLength = 20000000 }.DeserializeObject(text) as Dictionary<string, object>; object list; string url = null, want = null; long size = 0;
		if (release != null && release.TryGetValue("assets", out list)) foreach (var x in ((object[])list).OfType<Dictionary<string, object>>()) {
			if (!Regex.IsMatch(Convert.ToString(x["name"]), @"^Faceoff-v[\d.]+\.zip$", RegexOptions.IgnoreCase)) continue;
			object d; url = Convert.ToString(x["browser_download_url"]); size = Convert.ToInt64(x["size"]); want = x.TryGetValue("digest", out d) ? Convert.ToString(d) : "";
		}
		if (url == null) throw new IOException("the page has no download right now");
		if (!url.StartsWith(From, StringComparison.OrdinalIgnoreCase)) throw new IOException("the download address is wrong");
		var ok = Regex.Match(want, "^sha256:([0-9a-fA-F]{64})$"); if (!ok.Success) throw new IOException("the download has no checksum");
		return new Release { Url = url, Size = size, Sum = ok.Groups[1].Value, Version = Regex.Match(url, @"Faceoff-v([\d.]+)\.zip$", RegexOptions.IgnoreCase).Groups[1].Value };
	}
	static string Fetch(string work, Release what, Action<int, int, int> tell) { // the unpacked files
		string url = what.Url; long size = what.Size;
		try { if (new DriveInfo(Path.GetPathRoot(Path.GetFullPath(work))).AvailableFreeSpace < 3L << 30) throw new IOException("there is less than 3 GB free on this drive"); } catch (ArgumentException) { }
		if (Directory.Exists(work)) Directory.Delete(work, true); Directory.CreateDirectory(work); Hide(work); var zip = Path.Combine(work, "faceoff.zip");
			using (var sha = SHA256.Create()) {
				using (var r = Open(url)) using (var s = r.GetResponseStream()) using (var f = File.Create(zip)) {
					var b = new byte[1 << 17]; int n; long have = 0; int last = -1;
					while ((n = s.Read(b, 0, b.Length)) > 0) { f.Write(b, 0, n); sha.TransformBlock(b, 0, n, null, 0); have += n; if (have > size) throw new IOException("the download is longer than it should be"); int mb = (int)(have >> 20); if (mb != last) { last = mb; tell(0, mb, (int)(size >> 20)); } }
					sha.TransformFinalBlock(b, 0, 0);
				}
				if (!BitConverter.ToString(sha.Hash).Replace("-", "").Equals(what.Sum, StringComparison.OrdinalIgnoreCase)) throw new IOException("the download is damaged, try again");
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
			if (!Core.IsFaceoffFolder(files)) throw new IOException("the download does not look like the emulator package");
			return files;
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

// Finds the game on the drives of this PC. Only looks at folder names and at param.json of what could be a game.
public static class Finder {
	static readonly string[] Skip = { "windows", "programdata", "appdata", "node_modules", "system volume information", "recovery", "perflogs", "windowsapps", "engine", "_savedata" };
	// The game itself and not a patch: eboot.bin together with the data.
	public static bool IsGame(string dir) {
		try {
			if (!File.Exists(Path.Combine(dir, "eboot.bin")) || !Directory.Exists(Path.Combine(dir, "Data")) && Directory.GetFiles(dir, "ampr_zstd-*.pak").Length == 0) return false;
			var about = Path.Combine(dir, "sce_sys", "param.json"); if (!File.Exists(about) || new FileInfo(about).Length > 1 << 20) return true;
			var text = File.ReadAllText(about); return text.IndexOf("NHL", StringComparison.OrdinalIgnoreCase) >= 0 || text.IndexOf("PPSA34063", StringComparison.OrdinalIgnoreCase) >= 0;
		} catch { return false; }
	}
	// What a complete game folder would still need. Only names, nothing is opened.
	public static string Missing(string dir) {
		var gone = new List<string>();
		try {
			foreach (var x in new[] { "eboot.bin", "Engine.Render.Core2.PlatformPs5.prx" }) if (!File.Exists(Path.Combine(dir, x)) || new FileInfo(Path.Combine(dir, x)).Length == 0) gone.Add(x);
			foreach (var x in new[] { "sce_module", "sce_sys" }) if (!Directory.Exists(Path.Combine(dir, x))) gone.Add(x);
			var packs = Directory.GetFiles(dir, "ampr_zstd-*.pak").Select(f => new FileInfo(f)).ToList();
			if (packs.Count == 0 && !Directory.Exists(Path.Combine(dir, "Data"))) gone.Add("Data");
			if (packs.Count > 0) {
				if (!File.Exists(Path.Combine(dir, "ampr_zstd.index"))) gone.Add("ampr_zstd.index");
				var numbers = packs.Where(f => f.Length > 0).Select(f => { int n; return int.TryParse(Path.GetFileNameWithoutExtension(f.Name).Substring(10), out n) ? n : -1; }).Where(n => n >= 0).ToList();
				if (numbers.Count > 0) for (int i = 0; i <= numbers.Max(); i++) if (!numbers.Contains(i)) gone.Add("ampr_zstd-" + i.ToString("000") + ".pak");
			}
		} catch { }
		return gone.Count == 0 ? null : string.Join(", ", gone.Take(3)) + (gone.Count > 3 ? " and " + (gone.Count - 3) + " more" : "");
	}
	// Somebody picks the folder above by mistake: look two levels down.
	public static string Near(string dir) {
		if (File.Exists(Path.Combine(dir, "eboot.bin"))) return dir;
		return Walk(new[] { dir }, 2, DateTime.Now.AddSeconds(3), null).FirstOrDefault();
	}
	public static List<string> Everywhere(Action<string> found) {
		var starts = new List<string>(); foreach (var d in DriveInfo.GetDrives()) try { if (d.DriveType == DriveType.Fixed && d.IsReady || d.DriveType == DriveType.Removable && d.IsReady) starts.Add(d.RootDirectory.FullName); } catch { }
		return Walk(starts, 5, DateTime.Now.AddSeconds(25), found);
	}
	static List<string> Walk(IEnumerable<string> starts, int depth, DateTime end, Action<string> found) {
		var list = new List<string>(); var level = starts.ToList();
		for (int i = 0; i <= depth && level.Count > 0; i++) { // level by level, games are rarely deep
			var next = new List<string>();
			foreach (var dir in level) {
				if (DateTime.Now > end) return list;
				if (IsGame(dir)) { list.Add(dir); if (found != null) found(dir); continue; }
				if (i == depth) continue;
				try { foreach (var x in new DirectoryInfo(dir).GetDirectories()) if (x.Name[0] != '$' && x.Name[0] != '.' && (x.Attributes & FileAttributes.ReparsePoint) == 0 && !Skip.Contains(x.Name.ToLowerInvariant())) next.Add(x.FullName); } catch { }
			}
			level = next;
		}
		return list;
	}

	// The folder window of Windows Explorer instead of the old little tree.
	[ComImport, Guid("DC1C5A9C-E88A-4dde-A5A1-60F82A20AEF7")] class OpenDialog { }
	[ComImport, Guid("43826D1E-E718-42EE-BC55-A1E261C37BFE"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
	interface IItem { void BindToHandler(IntPtr a, ref Guid b, ref Guid c, out IntPtr d); void GetParent(out IItem x); void GetDisplayName(uint kind, [MarshalAs(UnmanagedType.LPWStr)] out string name); }
	[ComImport, Guid("42f85136-db7e-439c-85f1-e4075d135fc8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
	interface IDialog {
		[PreserveSig] int Show(IntPtr owner); void SetFileTypes(uint n, IntPtr x); void SetFileTypeIndex(uint i); void GetFileTypeIndex(out uint i); void Advise(IntPtr x, out uint c); void Unadvise(uint c);
		void SetOptions(uint x); void GetOptions(out uint x); void SetDefaultFolder(IItem x); void SetFolder(IItem x); void GetFolder(out IItem x); void GetCurrentSelection(out IItem x);
		void SetFileName([MarshalAs(UnmanagedType.LPWStr)] string x); void GetFileName([MarshalAs(UnmanagedType.LPWStr)] out string x); void SetTitle([MarshalAs(UnmanagedType.LPWStr)] string x);
		void SetOkButtonLabel([MarshalAs(UnmanagedType.LPWStr)] string x); void SetFileNameLabel([MarshalAs(UnmanagedType.LPWStr)] string x); void GetResult(out IItem x);
	}
	public static string Ask(System.Windows.Forms.IWin32Window owner, string title) {
		try {
			var d = (IDialog)new OpenDialog(); uint o; d.GetOptions(out o); d.SetOptions(o | 0x20 | 0x40 | 0x800); d.SetTitle(title); d.SetOkButtonLabel("Use this folder");
			int code = d.Show(owner.Handle); if (code == unchecked((int)0x800704C7)) return null; Marshal.ThrowExceptionForHR(code);
			IItem x; d.GetResult(out x); string path; x.GetDisplayName(0x80058000, out path); return path;
		} catch (Exception) {
			using (var old = new System.Windows.Forms.FolderBrowserDialog { Description = title, ShowNewFolderButton = false }) return old.ShowDialog(owner) == System.Windows.Forms.DialogResult.OK ? old.SelectedPath : null;
		}
	}
}
}
