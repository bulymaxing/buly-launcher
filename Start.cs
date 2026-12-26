// Starts the emulator without Faceoff: same switches, same arguments, same logs as Faceoff 0.70 for an offline game.
using System;
using System.Collections;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;

namespace Tuner {

public static class Starter {
	const string Exe = "kyty_emulator.exe";
	static readonly string[] FrameGenDlls = { "sl.interposer.dll", "sl.common.dll", "sl.dlss_g.dll", "nvngx_dlssg.dll", "sl.reflex.dll", "sl.pcl.dll" };
	static readonly string[] Languages = { "en-US=1", "en-GB=18", "fr-FR=2", "fr-CA=22", "de-DE=4", "sv-SE=13", "fi-FI=12", "cs-CZ=23" };
	// The emulator's default controls. The map is passed only when the player changed it in Faceoff.
	const string KeyDefaults = "LeftStickUp=W|LeftStickDown=S|LeftStickLeft=A|LeftStickRight=D|L3=Left Shift|RightStickUp=T|RightStickDown=G|RightStickLeft=F|RightStickRight=H|R3=Left Ctrl|" +
		"Cross=J|Circle=L|Square=K|Triangle=I|L1=Q|R1=E|L2=Z|R2=C|Up=Up|Down=Down|Left=Left|Right=Right|Options=Return|TouchPad=Backspace|TouchPadRight=Tab|TouchPadMode=F6|" +
		"SpeakerVolume=1|VibrationIntensity=2|TriggerEffectIntensity=3";
	const string PadDefaults = "Cross=South|Circle=East|Square=West|Triangle=North|Up=DpadUp|Down=DpadDown|Left=DpadLeft|Right=DpadRight|L1=LeftShoulder|R1=RightShoulder|" +
		"L2=LeftTrigger|R2=RightTrigger|L3=LeftStick|R3=RightStick|Options=Start|TouchPad=Touchpad";
	static readonly HashSet<string> KeyNames = new HashSet<string>(("Space|Return|Backspace|Tab|Left Shift|Left Ctrl|Left Alt|Insert|Delete|Home|End|PageUp|PageDown|Up|Down|Left|Right|CapsLock|" +
		"F3|F4|F5|F6|F9|F10|F12|F13|F14|F15|F16|F17|F18|F19|F20|F21|F22|F23|F24|Keypad 0|Keypad 1|Keypad 2|Keypad 3|Keypad 4|Keypad 5|Keypad 6|Keypad 7|Keypad 8|Keypad 9|" +
		"Keypad Enter|Keypad /|Keypad *|Keypad -|Keypad +|Keypad .|Mouse:Left|Mouse:Middle|Mouse:Right|Mouse:X1|Mouse:X2").Split('|'));
	static readonly HashSet<string> PadNames = new HashSet<string>(("South|East|West|North|LeftShoulder|RightShoulder|LeftTrigger|RightTrigger|DpadUp|DpadDown|DpadLeft|DpadRight|" +
		"LeftStick|RightStick|Start|Back|Touchpad|Guide|Misc1").Split('|'));

	static string G(double x) { return x.ToString("0.######", CultureInfo.InvariantCulture); }
	static object Get(Dictionary<string, object> d, string key) { object x; return d.TryGetValue(key, out x) ? x : null; }

	// What the emulator can do is read from the text in its exe (older builds do not know some switches and stop on an unknown argument).
	static string scanned; static HashSet<string> found;
	static bool Knows(string exe, string text) {
		var id = exe + File.GetLastWriteTimeUtc(exe).Ticks;
		if (scanned != id) {
			var all = Encoding.GetEncoding(28591).GetString(File.ReadAllBytes(exe));
			found = new HashSet<string>(new[] { "KYTY_OUTPUT_1080P", "KYTY_SKIP_CLEARED_DEPTH_UPLOAD", "KYTY_PLAY_VBLANK_HZ", "NHL27FPSLIMIT", "--no-trophy-notifications", "--keymap", "--controller-volume", "--controller-vibration",
				"KYTY_PRESENT_STRETCH", "KYTY_AUDIO_GAIN", "--console-language" }.Where(t => all.IndexOf(t, StringComparison.Ordinal) >= 0));
			scanned = id;
		}
		return found.Contains(text);
	}

	public static readonly string[] PadButtons = PadNames.ToArray();
	public static bool GoodKey(string name) { return KeyNames.Contains(name) || name.Length == 1 && !char.IsWhiteSpace(name[0]) && !char.IsControl(name[0]); }
	public static List<KeyValuePair<string, string>> Mapping(string root, bool keys) {
		bool changed; var raw = Core.Child(Core.ReadObject(Path.Combine(root, "faceoff.json")), "settings") ?? new Dictionary<string, object>();
		return Map(Get(raw, keys ? "keys" : "pad"), keys ? KeyDefaults : PadDefaults, keys, out changed);
	}
	static List<KeyValuePair<string, string>> Map(object stored, string defaults, bool keys, out bool changed) {
		var start = defaults.Split('|').Select(x => new KeyValuePair<string, string>(x.Substring(0, x.IndexOf('=')), x.Substring(x.IndexOf('=') + 1))).ToList();
		var raw = stored as Dictionary<string, object>;
		changed = false;
		if (raw == null) return start;
		var used = new HashSet<string>(); var now = new Dictionary<string, string>(); var missing = new List<KeyValuePair<string, string>>();
		foreach (var x in start) {
			var value = Get(raw, x.Key) as string;
			if (keys && value != null && value.Length == 1 && value[0] >= 'a' && value[0] <= 'z') value = value.ToUpperInvariant();
			bool ok = value == "" || value != null && !used.Contains(value) && (keys ? KeyNames.Contains(value) || value.Length == 1 && !char.IsWhiteSpace(value[0]) && !char.IsControl(value[0]) : PadNames.Contains(value));
			if (ok) { now[x.Key] = value; used.Add(value); } else missing.Add(x);
		}
		foreach (var x in missing) { now[x.Key] = used.Contains(x.Value) ? "" : x.Value; used.Add(now[x.Key]); }
		var result = start.Select(x => new KeyValuePair<string, string>(x.Key, now[x.Key])).ToList();
		changed = !result.SequenceEqual(start);
		return result;
	}
	static string Quote(string x) {
		if (x != "" && x.IndexOfAny(new[] { ' ', '\t' }) < 0) return x.Contains("\"") ? Escape(x) : x;
		var text = Escape(x); int slashes = text.Length - text.TrimEnd('\\').Length;
		return "\"" + text + new string('\\', slashes) + "\"";
	}
	static string Escape(string x) {
		var o = new StringBuilder(); int slashes = 0;
		foreach (var c in x) {
			if (c == '\\') { slashes++; continue; }
			o.Append('\\', c == '"' ? slashes * 2 + 1 : slashes); slashes = 0; o.Append(c);
		}
		return o.Append('\\', slashes).ToString();
	}
	public static string LanguageFor(string tag) {
		var names = Languages.Select(x => x.Split('=')[0]).ToArray();
		return names.FirstOrDefault(n => n.Equals(tag, StringComparison.OrdinalIgnoreCase)) ??
			names.FirstOrDefault(n => n.Split('-')[0].Equals(tag.Split('-')[0], StringComparison.OrdinalIgnoreCase)) ?? "en-US";
	}

	public static bool FrameGenReady(string build) { return File.Exists(Path.Combine(build, "nvngx_dlss.dll")) && FrameGenDlls.All(d => File.Exists(Path.Combine(build, d))); }

	// v: BULY's options, raw: "settings" from faceoff.json (for options BULY does not show).
	public static string Plan(string root, string build, string game, IDictionary<string, string> v, Dictionary<string, object> raw, Dictionary<string, string> env) {
		var extra = new List<string>(); var exe = Path.Combine(build, Exe);
		foreach (var name in new[] { "cfgGlobal.json", "cfgPPSA34063.json" }) {
			var file = Path.Combine(build, name);
			if (!File.Exists(file)) continue;
			var emu = Core.Child(Core.ReadObject(file), "emu") ?? new Dictionary<string, object>();
			foreach (var x in Core.Child(emu, "env") ?? new Dictionary<string, object>()) env[x.Key] = Convert.ToString(x.Value, CultureInfo.InvariantCulture);
			var more = Get(emu, "extra_args");
			if (more is string && (string)more != "") extra.Add((string)more); else if (more is object[]) extra.AddRange(((object[])more).Select(Convert.ToString));
		}
		// Graphics
		bool can1080 = Knows(exe, "KYTY_OUTPUT_1080P") && Knows(exe, "KYTY_SKIP_CLEARED_DEPTH_UPLOAD");
		double share = 1;
		if (v["quality"] == "custom") { try { share = Convert.ToDouble(Get(raw, "scale") ?? 0.6667, CultureInfo.InvariantCulture); } catch { share = 0.6667; } share = Math.Max(.25, Math.Min(1, share));
			if (Get(raw, "scale_of") as string != "resolution") share = Math.Max(.25, Math.Min(1, Core.Round4(share * 1440 / Core.Height(v)))); } // scale from versions before 0.20
		else share = Core.Fraction(v["upscaler"], v["quality"]);
		int height = Core.Height(v);
		bool out1080 = can1080 && v["output_1080"] == "true" && height <= 1080 && Math.Round(share * height) <= 720;
		env["KYTY_NHL_RES_SCALE"] = G(Math.Max(.25, Math.Min(1, Core.Round4(share * height / (out1080 ? 720 : 1440)))));
		if (can1080) env["KYTY_OUTPUT_1080P"] = out1080 ? "1" : "0";
		bool dlss = File.Exists(Path.Combine(build, "nvngx_dlss.dll")), xess = File.Exists(Path.Combine(build, "libxess.dll"));
		var up = v["upscaler"] == "dlss" && !dlss || v["upscaler"] == "xess" && !xess ? "fsr" : v["upscaler"];
		env["KYTY_FACEOFF_UPSCALER"] = up;
		if (dlss || xess) { env["KYTY_DLSS"] = up == "dlss" ? "1" : "0"; env["KYTY_XESS"] = up == "xess" ? "1" : "0"; }
		if (FrameGenReady(build)) {
			bool on = v["frame_gen"] != "off" && up == "dlss";
			env["KYTY_DLSSG"] = env["KYTY_DLSSG_CAMERA_SCAN"] = on ? "1" : "0";
			if (on) env["KYTY_DLSSG_FRAMES"] = (int.Parse(v["frame_gen"]) - 1).ToString();
		}
		if (dlss && File.Exists(Path.Combine(build, "nvngx.dll_dlssnr.dll"))) {
			var addons = Path.Combine(root, "addons", "dlss5"); bool own = !(Get(raw, "dlss5_own") is bool) || (bool)Get(raw, "dlss5_own");
			var model = (own ? new[] { Path.Combine(addons, "own", "nvngx_dlssnr.dll"), Path.Combine(build, "nvngx_dlssnr.dll"), Path.Combine(addons, "nvngx_dlssnr.dll") } :
				new[] { Path.Combine(addons, "nvngx_dlssnr.dll") }).FirstOrDefault(File.Exists);
			bool on = v["dlss5"] == "true" && up == "dlss" && model != null;
			env["KYTY_DLSS5"] = on ? "1" : "0";
			if (on) { env["KYTY_DLSS5_INTENSITY"] = G(int.Parse(v["dlss5_intensity"]) / 100.0); env["KYTY_DLSS5_MODEL_PATH"] = Path.GetFullPath(model); }
		}
		if (up == "dlss" || up == "xess") {
			env["KYTY_FSR3_NHL27_PRESENT"] = "1";
			var prefix = up == "dlss" ? "KYTY_DLSS_" : "KYTY_XESS_";
			var exposure = Get(raw, "auto_exposure") as string;
			if (exposure == "on" || exposure == "off") env[prefix + "AUTOEXPOSURE"] = exposure == "on" ? "1" : "0";
			var flips = new Dictionary<string, string> { { "flipx", "-1,1" }, { "flipy", "1,-1" }, { "flipxy", "-1,-1" } }; string flip;
			if (flips.TryGetValue(Get(raw, "jitter") as string ?? "", out flip)) env[prefix + "JITTER"] = flip;
			if (up == "dlss" && flips.TryGetValue(Get(raw, "mv") as string ?? "", out flip)) env["KYTY_DLSS_MV"] = flip;
		}
		env["KYTY_FSR1"] = v["sharpness"] == "0" ? "0" : "1";
		if (v["sharpness"] != "0") env["KYTY_FSR_SHARPNESS"] = G(int.Parse(v["sharpness"]) / 100.0);
		if (Knows(exe, "KYTY_PLAY_VBLANK_HZ") && Knows(exe, "NHL27FPSLIMIT")) {
			env["KYTY_PLAY_VBLANK_HZ"] = v["fps_limit"] == "60" ? "0" : v["fps_limit"] == "0" ? "1000" : v["fps_limit"];
			env["KYTY_MENU_VBLANK_HZ"] = v["menus_60"] == "true" ? "120" : "0";
		}
		// Arguments
		var size = v["resolution"].Substring(1).Split('X');
		var args = new List<string> { "--game", "\"" + game + "\"", "--screen-width", size[0], "--screen-height", size[1] };
		if (v["fullscreen"] == "true") args.Add("--fullscreen");
		if (v["trophies"] == "false" && Knows(exe, "--no-trophy-notifications")) args.Add("--no-trophy-notifications");
		if (v["pad_volume"] != "" && Knows(exe, "--controller-volume")) { args.Add("--controller-volume"); args.Add(v["pad_volume"]); }
		if (v["pad_vibration"] != "" && Knows(exe, "--controller-vibration")) { args.Add("--controller-vibration"); args.Add(v["pad_vibration"]); }
		if (Knows(exe, "--keymap")) {
			bool changed;
			var map = Map(Get(raw, "keys"), KeyDefaults, true, out changed).Where(x => x.Value != "").Select(x => x.Key + "=" + x.Value).ToList();
			if (changed) args.AddRange((map.Count == 0 ? new List<string> { "Keyboard=Disabled" } : map).Select(x => "--keymap " + Quote(x)));
			map = Map(Get(raw, "pad"), PadDefaults, false, out changed).Where(x => x.Value != "").Select(x => "Pad:" + x.Key + "=" + x.Value).ToList();
			if (changed) args.AddRange((map.Count == 0 ? new List<string> { "Pad=Disabled" } : map).Select(x => "--keymap " + Quote(x)));
		}
		if (v["aspect"] == "stretch" && Knows(exe, "KYTY_PRESENT_STRETCH")) env["KYTY_PRESENT_STRETCH"] = "1";
		if (v["volume"] != "100" && Knows(exe, "KYTY_AUDIO_GAIN")) env["KYTY_AUDIO_GAIN"] = v["volume"];
		var language = v["language"] == "auto" ? LanguageFor(CultureInfo.CurrentUICulture.Name) : v["language"];
		if (language != "en-US" && Knows(exe, "--console-language") && Knows(exe, "KYTY_AUDIO_GAIN")) { args.Add("--console-language"); args.Add(Languages.First(x => x.StartsWith(language)).Split('=')[1]); }
		return string.Join(" ", args.Concat(extra));
	}

	// --- process: output goes straight to a file, so the game keeps running when BULY closes ---
	[StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
	struct StartInfo {
		public int Size; public string Reserved, Desktop, Title; public int X, Y, W, H, Columns, Rows, Fill, Flags; public short Show, Extra; public IntPtr More, In, Out, Err;
	}
	[StructLayout(LayoutKind.Sequential)] struct Info { public IntPtr Process, Thread; public int Id, ThreadId; }
	[DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
	static extern bool CreateProcessW(string app, StringBuilder command, IntPtr security, IntPtr thread, bool inherit, uint flags, IntPtr environment, string folder, ref StartInfo start, out Info info);
	[DllImport("kernel32.dll", SetLastError = true)] static extern bool SetHandleInformation(IntPtr handle, uint mask, uint flags);
	[DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr handle);

	public static Process Run(string root, IDictionary<string, string> v, Dictionary<string, string> extra = null) {
		var name = Core.SelectedBuild(root);
		if (name == null) throw new InvalidDataException("Faceoff has no build installed. Start it and let it download one.");
		var build = Path.Combine(root, "builds", name); var game = Core.GameFolder(root).TrimEnd('\\', '/');
		if (game == "" || !File.Exists(Path.Combine(game, "eboot.bin"))) throw new InvalidDataException("The game folder has no eboot.bin.");
		var raw = Core.Child(Core.ReadObject(Path.Combine(root, "faceoff.json")), "settings") ?? new Dictionary<string, object>();
		var add = new Dictionary<string, string>();
		var args = Plan(root, build, game, v, raw, add);
		if (extra != null) foreach (var x in extra) add[x.Key] = x.Value;
		Core.WriteLive(root, v); add.Remove("KYTY_NHL_SET"); add["KYTY_NHL_SET_FILE"] = Core.LiveFile;
		string on; Core.PlaceUnlocker(root, build, add.TryGetValue("KYTY_DLSSG", out on) && on == "1");

		var env = new SortedDictionary<string, string>(StringComparer.OrdinalIgnoreCase);
		foreach (DictionaryEntry x in Environment.GetEnvironmentVariables()) env[(string)x.Key] = (string)x.Value;
		env.Remove("CROSSCREASE_ONLINE_CONFIG"); env.Remove("KYTY_INPUT_PIPE"); // this start is always offline
		foreach (var x in add) env[x.Key] = x.Value;
		var block = string.Concat(env.Select(x => x.Key + "=" + x.Value + "\0")) + "\0";

		var log = Path.Combine(root, "play_log.txt"); var before = Path.Combine(root, "play_log_previous.txt");
		if (File.Exists(log)) { File.Copy(log, before, true); }
		var memory = Marshal.StringToHGlobalUni(block);
		try {
			using (var output = new FileStream(log, FileMode.Create, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete))
			using (var errors = new FileStream(Path.Combine(root, "play_log_errors.txt"), FileMode.Create, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete)) {
				var start = new StartInfo { Flags = 0x100, Out = output.SafeFileHandle.DangerousGetHandle(), Err = errors.SafeFileHandle.DangerousGetHandle() };
				if (!SetHandleInformation(start.Out, 1, 1) || !SetHandleInformation(start.Err, 1, 1)) throw new Win32Exception(); // the game may inherit them
				start.Size = Marshal.SizeOf(typeof(StartInfo));
				Info info;
				var exe = Path.Combine(build, Exe);
				if (!CreateProcessW(exe, new StringBuilder("\"" + exe + "\" " + args), IntPtr.Zero, IntPtr.Zero, true, 0x08000000 | 0x400, memory, root, ref start, out info)) throw new Win32Exception();
				Process process = null;
				try { process = Process.GetProcessById(info.Id); GC.KeepAlive(process.Handle); } catch (ArgumentException) { } // ended at once
				CloseHandle(info.Thread); CloseHandle(info.Process);
				return process;
			}
		} finally { Marshal.FreeHGlobal(memory); }
	}
}
}
