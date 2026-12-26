using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;

namespace Tuner {
// Update key and webhook. On disk they are encrypted by Windows (DPAPI): only this account on this PC can read them.
public static class Vault {
	const string Store = "nhl27-tuner-secret.dat"; public const string Invite = "BULY-invite.dat";
	static readonly byte[] Salt = Encoding.ASCII.GetBytes("BULY vault 1");
	static readonly Dictionary<string, string> Old = new Dictionary<string, string> { { "hook", "nhl27-tuner-webhook.txt" }, { "repo", "nhl27-tuner-repo.txt" }, { "token", "nhl27-tuner-token.txt" } };

	[StructLayout(LayoutKind.Sequential)] struct Blob { public int Size; public IntPtr Data; }
	[DllImport("crypt32.dll", SetLastError = true)] static extern bool CryptProtectData(ref Blob input, IntPtr text, ref Blob entropy, IntPtr reserved, IntPtr prompt, int flags, out Blob output);
	[DllImport("crypt32.dll", SetLastError = true)] static extern bool CryptUnprotectData(ref Blob input, IntPtr text, ref Blob entropy, IntPtr reserved, IntPtr prompt, int flags, out Blob output);
	[DllImport("kernel32.dll")] static extern IntPtr LocalFree(IntPtr memory);
	static byte[] Windows(byte[] data, bool close) {
		Blob a = new Blob { Size = data.Length, Data = Marshal.AllocHGlobal(data.Length) }, b = new Blob { Size = Salt.Length, Data = Marshal.AllocHGlobal(Salt.Length) }, c;
		try {
			Marshal.Copy(data, 0, a.Data, data.Length); Marshal.Copy(Salt, 0, b.Data, Salt.Length);
			if (!(close ? CryptProtectData(ref a, IntPtr.Zero, ref b, IntPtr.Zero, IntPtr.Zero, 1, out c) : CryptUnprotectData(ref a, IntPtr.Zero, ref b, IntPtr.Zero, IntPtr.Zero, 1, out c))) throw new CryptographicException(Marshal.GetLastWin32Error());
			var made = new byte[c.Size]; Marshal.Copy(c.Data, made, 0, c.Size); LocalFree(c.Data); return made;
		} finally { Marshal.FreeHGlobal(a.Data); Marshal.FreeHGlobal(b.Data); }
	}

	static byte[] Pack(Dictionary<string, string> d) { return Encoding.UTF8.GetBytes(string.Join("\n", d.Where(x => x.Value != "").Select(x => x.Key + "=" + x.Value))); }
	static Dictionary<string, string> Unpack(byte[] b) { return Encoding.UTF8.GetString(b).Split('\n').Where(l => l.IndexOf('=') > 0).ToDictionary(l => l.Substring(0, l.IndexOf('=')), l => l.Substring(l.IndexOf('=') + 1)); }
	static Dictionary<string, string> Load(string root) { try { return Unpack(Windows(File.ReadAllBytes(Path.Combine(root, Store)), false)); } catch { return new Dictionary<string, string>(); } }
	static void Save(string root, Dictionary<string, string> d) { var f = Path.Combine(root, Store); File.WriteAllBytes(f + ".new", Windows(Pack(d), true)); if (File.Exists(f)) File.Delete(f); File.Move(f + ".new", f); }

	// Version 1.3 and older kept them as plain text. They are deleted only when the encrypted copy can really be read.
	public static void Upgrade(string root) {
		var found = Old.Where(x => File.Exists(Path.Combine(root, x.Value))).ToList(); if (found.Count == 0) return;
		var d = Load(root);
		foreach (var x in found) { var text = File.ReadAllText(Path.Combine(root, x.Value)).Trim(); if (text != "" && text.IndexOf('\n') < 0 && !d.ContainsKey(x.Key)) d[x.Key] = text; }
		Save(root, d); var back = Load(root);
		if (d.All(x => { string got; return back.TryGetValue(x.Key, out got) && got == x.Value; })) foreach (var x in found) File.Delete(Path.Combine(root, x.Value));
	}
	public static string Get(string root, string name) { string x; return Load(root).TryGetValue(name, out x) ? x : null; }
	public static void Set(string root, string name, string value) { var d = Load(root); if (value == "") d.Remove(name); else d[name] = value; Save(root, d); }
	public static bool Locked(string root) { return root != null && Get(root, "locked") == "1"; }

	// --- invite for another PC: AES with a key made from the code, the code is sent separately ---
	const string Letters = "ABCDEFGHJKMNPQRSTUVWXYZ23456789";
	static string NewCode() {
		using (var rng = new RNGCryptoServiceProvider()) { var o = new StringBuilder(); var b = new byte[1]; while (o.Length < 14) { rng.GetBytes(b); if (b[0] >= 248) continue; if (o.Length == 4 || o.Length == 9) o.Append('-'); o.Append(Letters[b[0] % 31]); } return o.ToString(); }
	}
	static string Plain(string code) { return new string((code ?? "").ToUpperInvariant().Where(c => Letters.IndexOf(c) >= 0).ToArray()); }
	static void Keys(string code, byte[] salt, out byte[] key, out byte[] mac) { using (var k = new Rfc2898DeriveBytes(Plain(code), salt, 200000)) { key = k.GetBytes(32); mac = k.GetBytes(32); } }

	public static string MakeInvite(string root, string file) {
		var d = Load(root).Where(x => Old.ContainsKey(x.Key)).ToDictionary(x => x.Key, x => x.Value); d["locked"] = "1"; if (!d.ContainsKey("repo")) d["repo"] = Updater.GetRepo(root) ?? "";
		var code = NewCode(); byte[] salt = new byte[16], key, mac; using (var rng = new RNGCryptoServiceProvider()) rng.GetBytes(salt); Keys(code, salt, out key, out mac);
		using (var aes = new RijndaelManaged { KeySize = 256, Key = key }) using (var m = new MemoryStream()) {
			var text = Pack(d); byte[] body; using (var e = aes.CreateEncryptor()) body = e.TransformFinalBlock(text, 0, text.Length);
			m.Write(salt, 0, 16); m.Write(aes.IV, 0, 16); m.Write(body, 0, body.Length);
			byte[] sign; using (var h = new HMACSHA256(mac)) sign = h.ComputeHash(m.ToArray());
			m.Write(sign, 0, 32); File.WriteAllBytes(file, m.ToArray());
		}
		return code;
	}
	// Returns false when the code does not fit or the file is damaged.
	public static bool TakeInvite(string root, string file, string code) {
		var all = File.ReadAllBytes(file); if (all.Length < 80 || all.Length > 10000) return false;
		byte[] key, mac, sign; Keys(code, all.Take(16).ToArray(), out key, out mac);
		using (var h = new HMACSHA256(mac)) sign = h.ComputeHash(all, 0, all.Length - 32);
		int bad = 0; for (int i = 0; i < 32; i++) bad |= sign[i] ^ all[all.Length - 32 + i]; if (bad != 0) return false;
		Dictionary<string, string> d; using (var aes = new RijndaelManaged { KeySize = 256, Key = key, IV = all.Skip(16).Take(16).ToArray() }) using (var e = aes.CreateDecryptor()) d = Unpack(e.TransformFinalBlock(all, 32, all.Length - 64));
		string x;
		if (d.TryGetValue("repo", out x) && !Updater.ValidRepo(x) || d.TryGetValue("token", out x) && !Updater.ValidToken(x) || d.TryGetValue("hook", out x) && !Report.ValidHook(x)) return false;
		Save(root, d); return Load(root).Count == d.Count;
	}
	public static string FindInvite(string root) {
		return new[] { AppDomain.CurrentDomain.BaseDirectory, root }.SelectMany(p => new[] { p, Path.Combine(p, "BULY"), Path.Combine(p, "NHL27-Tuner") }).Select(p => Path.Combine(p, Invite)).FirstOrDefault(File.Exists);
	}
}
}
