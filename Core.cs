// Core: options, reading and writing Faceoff's settings. No windows here, so it can be tested alone.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

namespace Tuner {

public enum Kind { Text, Bool, Int, FrameGen, Env, Scene, Present, File, App }

public class Setting {
	public string Id, Section, Group, Label, Default, Help, Fps = "", Delay = "", Key;
	public Kind Kind;
	public string[] Values = new string[0], Names = new string[0];
	public bool Pref { get { return Kind == Kind.Text || Kind == Kind.Bool || Kind == Kind.Int || Kind == Kind.FrameGen; } }
}

public class LastRun {
	public double Fps, Low1;
	public int Card = -1; // average graphics load during play
	public int Minutes, Stutters, Scenes, Cap, Prebuilt = -1, FirstUse = -1;
	public string Limit; // cap, card, other, processor, null
	public List<string> Unknown = new List<string>(); // scene options the game does not know
	public bool Previous;
}

public class Shaders { public int Stored, Built, Late, Failed; public double Seconds; }

public static class Core {
	public static double VramGb; // 0 = unknown
	public static string GpuName = ""; public static int ScreenHeight;
	static Setting S(string section, string group, string id, string label, Kind kind, string def, string values, string names, string help,
		string fps = "", string delay = "", string key = null) {
		return new Setting { Section = section, Group = group, Id = id, Label = label, Kind = kind, Default = def, Values = values.Split('|'),
			Names = names.Split('|'), Help = help, Fps = fps, Delay = delay, Key = key ?? id };
	}
	const string OnOff = "false|true", No = "Off|On";
	public static readonly string[] Sections = { "Graphics", "Display", "Game", "Performance" };

	public static readonly Setting[] All = {
		S("Graphics", "Image quality", "upscaler", "Upscaling", Kind.Text, "fsr", "off|fsr|xess|dlss", "Off|FSR 2|XeSS|DLSS",
			"Renders the game at a lower resolution and upscales it. DLSS looks best on RTX cards.", "A lot"),
		S("Graphics", "Image quality", "quality", "Upscaling mode", Kind.Text, "quality", "", "",
			"How many pixels are really rendered. Balanced and Performance take load off the graphics card, the image gets softer.", "A lot", "Helps when the GPU is the limit"),
		S("Graphics", "Image quality", "output_1080", "1080p game output", Kind.Bool, "false", OnOff, No,
			"The game builds its picture and HUD at 1080p instead of 4K. Saves GPU time and VRAM. Works at resolutions up to 1080p.", "A lot"),
		S("Graphics", "Image quality", "sharpness", "Sharpness", Kind.Int, "0", "0|10|20|30|40|50|60|70|80|90|100",
			"Off|10%|20%|30%|40%|50%|60%|70%|80%|90%|100%", "Sharpens the final image. Costs a little.", "A little"),
		S("Graphics", "Scene", "ssr", "Reflections (SSR)", Kind.Scene, "on", "off|on", "Off|On",
			"Screen-space reflections. Without them the ice may look duller. Nobody has measured the FPS gain yet.", "Unknown", "", "WorldRender.ForceDisableSSR=1"),
		S("Graphics", "Scene", "ao", "Ambient occlusion", Kind.Scene, "on", "low|on", "Lowest|Game default",
			"Soft shadows where objects meet. The scene looks flatter on Lowest. Nobody has measured the FPS gain yet.", "Unknown", "", "WorldRender.DynamicAoQualityLevel=0"),
		S("Graphics", "Scene", "lights", "Spotlight shadows", Kind.Scene, "on", "low|on", "Low (test)|Game default",
			"Lower resolution for spotlight shadows. The name comes from the Frostbite engine and is not verified in NHL 27. If the game doesn't know it, Last game will say so.", "Unknown", "", "WorldRender.SpotLightShadowmapResolution=512"),
		S("Graphics", "Scene", "motion", "Motion blur", Kind.Scene, "on", "off|on", "Off|On",
			"Motion is easier to read without blur. The name comes from the Frostbite engine and is not verified in NHL 27. If the game doesn't know it, Last game will say so.", "Unknown", "", "WorldRender.MotionBlurEnable=0"),
		S("Graphics", "Scene", "mip", "Texture detail bias", Kind.Env, "", "|-0.5|-1", "Game default|Sharper|Sharpest",
			"Picks more detailed scene textures, useful with DLSS. Fine patterns may shimmer.", "A little", "", "KYTY_MIP_BIAS"),
		S("Graphics", "Scene", "aniso", "Anisotropic filtering", Kind.Env, "", "|4|8|16", "Game default|At least 4×|At least 8×|At least 16×",
			"Sharper textures at an angle, such as the ice and the boards.", "A little", "", "KYTY_MIN_ANISO"),
		S("Graphics", "Frame generation", "frame_gen", "Frame generation", Kind.FrameGen, "off", "off|2|3|4", "Off|2×|3×|4×",
			"Adds generated frames between the real ones. It looks smoother, but there are fewer real frames and the controls respond slower: an RTX 3060 went from 51 real FPS to 40. 3× and 4× need an RTX 50, or an RTX 40 with the unlocker. Needs DLSS and GPU scheduling (HAGS) in Windows.", "More on screen, fewer real ones", "Adds delay"),
		S("Graphics", "Frame generation", "unlocker", "Frame generation unlocker DLL", Kind.File, "", "", "",
			"RTX 20 and 30 can't do frame generation on their own. Pick MFGUnlocker.dll by dashdogy. Faceoff uses it only while frame generation is on. Don't use it online."),
		S("Graphics", "Frame generation", "reflex", "NVIDIA Reflex", Kind.Env, "", "0||2", "Off|On|On + GPU path",
			"Keeps the frame queue short. In this emulator it runs only together with frame generation. The emulator has no Boost: for the same effect set Power management mode to Prefer maximum performance for kyty_emulator.exe in the NVIDIA app.", "", "Lowers delay", "KYTY_DLSSG_REFLEX_SLEEP"),
		S("Graphics", "DLSS 5", "dlss5", "DLSS 5", Kind.Bool, "false", OnOff, No,
			"Neural rendering. Costs about 3 ms a frame on an RTX 5080, far more on an RTX 3060. Download its file in Faceoff.", "Very heavy", "Adds delay"),
		S("Graphics", "DLSS 5", "dlss5_intensity", "DLSS 5 strength", Kind.Int, "100", "10|20|30|40|50|60|70|80|90|100",
			"10%|20%|30%|40%|50%|60%|70%|80%|90%|100%", "How strongly DLSS 5 changes the image."),

		S("Display", "Screen", "resolution", "Resolution", Kind.Text, "R2560X1440", "R1280X720|R1920X1080|R2560X1440|R3840X2160",
			"1280×720|1920×1080|2560×1440|3840×2160", "Size of the game window. The upscaling mode renders a share of it.", "A lot"),
		S("Display", "Screen", "fullscreen", "Display mode", Kind.Bool, "false", OnOff, "Windowed|Borderless", "Borderless fills the whole screen without a window frame. It is also the emulator's only full screen mode. F11 switches it in the game."),
		S("Display", "Screen", "aspect", "Aspect ratio", Kind.Text, "keep", "keep|stretch", "Keep 16:9|Stretch",
			"On ultrawide and 4:3 monitors: black bars or a stretched image."),
		S("Display", "Screen", "monitor", "Monitor", Kind.Env, "", "|0|1|2", "Auto|1|2|3", "Which monitor the game opens on.", "", "", "KYTY_WINDOW_DISPLAY"),
		S("Display", "Smoothness and input delay", "fps_limit", "Frame rate limit", Kind.Int, "60", "60|120|144|0", "60|120|144|Unlimited",
			"Limits real frames during play. A steady 60 feels better than jumping between 50 and 90. Go higher only with a G-Sync/FreeSync monitor.", "A little", "A higher limit helps only if the PC can hold it"),
		S("Display", "Smoothness and input delay", "menus_60", "Menus and replays at 60 FPS", Kind.Bool, "false", OnOff, No, "Menus, replays and cutscenes at 60 instead of 30 FPS.", "More load outside play"),
		S("Display", "Smoothness and input delay", "present", "VSync", Kind.Present, "Mailbox", "Fifo|Mailbox|Immediate", "On|Fast|Off",
			"Fast shows the newest frame without tearing. Off has the lowest delay but can tear. On adds delay. Has no effect with frame generation.", "", "Off is the fastest"),

		S("Display", "In-game overlay", "fps", "FPS counter (F9)", Kind.App, "off", "off|small|full", "Off|Small|Full",
			"What is shown when the game starts. F9 in the game switches Small, Full and Off. A visible counter can add a little delay. F10 opens these settings in the game.", "Almost none", "Can add a little"),

		S("Game", "Sound and language", "volume", "Game volume", Kind.Int, "100", "50|75|100|125|150|175|200|225|250|275|300",
			"50%|75%|100%|125%|150%|175%|200%|225%|250%|275%|300%", "Volume of the game itself."),
		S("Game", "Sound and language", "language", "Game language", Kind.Text, "auto", "auto|cs-CZ|en-US|en-GB|de-DE|fr-FR|fr-CA|sv-SE|fi-FI",
			"System default|Czech|English (US)|English (UK)|German|French|French (CA)|Swedish|Finnish", "Language of the menus and texts in the game."),
		S("Game", "Controller", "pad_volume", "Controller speaker", Kind.App, "", "|0|25|75|100", "Emulator default (50%)|Off|25%|75%|100%",
			"Volume of the speaker in the DualSense, for sounds the game sends to the controller. Connect the controller with a USB cable. System, Health says if it was found."),
		S("Game", "Controller", "pad_vibration", "Controller vibration", Kind.App, "", "|0|25|50|75", "Emulator default (100%)|Off|25%|50%|75%", "Strength of the DualSense vibration."),
		S("Game", "Launcher", "update", "Automatic updates", Kind.App, "on", "off|on", No,
			"Looks for a new BULY at every start, installs it and starts it. When it is off, use Update in System, Health."),
		S("Game", "Launcher", "trophies", "Trophy pop-ups", Kind.Bool, "true", OnOff, No, "Trophy notifications in the game."),
		S("Game", "Launcher", "start", "Start the game with", Kind.App, "direct", "direct|faceoff", "BULY|Faceoff",
			"BULY starts the game by itself, with the same switches Faceoff uses. Choose Faceoff for online play."),
		S("Game", "Launcher", "auto_start", "Start the game right away", Kind.Bool, "false", OnOff, No,
			"Faceoff starts the game by itself, so one press of PLAY is enough. Hold Shift during start to open the Faceoff window."),

		S("Game", "Logs", "report", "Send reports by itself", Kind.App, "off", "off|crash|always", "Never|After a crash|After every game",
			"Sends the logs, your settings and the PC check to a private channel of BULY. They show what caused the stutters, so the settings can be tuned better for PCs like yours. Names, folders and addresses are removed first."),

		S("Performance", "Shaders", "prebuild", "Shader preparation at start", Kind.Env, "", "|45000|90000|120000", "Up to 15 s|Up to 45 s|Up to 90 s|Up to 120 s",
			"Builds every shader the game has used before, ahead of play. Includes cutscenes you have already seen.", "Less stutter", "", "KYTY_PIPELINE_PREBUILD_MS"),
		S("Performance", "Shaders", "overlay", "Shader panel", Kind.App, "load", "off|load|always", "Off|While loading|Always",
			"Shows over the game how many shaders are ready. Always also appears when new shaders are built during play. Keep BULY running."),
		S("Performance", "Shaders", "ahead", "Build shaders ahead", Kind.Env, "", "|2", "Off|On (test)",
			"Builds new shaders during play a moment before they are needed. The emulator's author has not tried it in the game yet, so it may crash.", "Maybe less stutter", "", "KYTY_PIPELINE_AHEAD"),
		S("Performance", "Shaders", "workers", "Shader threads", Kind.Env, "", "|4|6|8|10", "Auto|4|6|8|10",
			"How many threads build shaders. Auto means 6 on an 8-core CPU. More speeds up the start but can take power from the game.", "A little", "", "KYTY_COMPILE_WORKERS"),
		S("Performance", "Memory and CPU", "vram", "Textures in VRAM", Kind.Env, "", "|2560", "Faceoff default|Keep longer",
			"For 12 GB cards: faster texture cleanup starts at about 8.5 GB instead of 6 GB. Keep Faceoff default on an 8 GB card.", "Maybe less stutter", "", "KYTY_GC_PRESSURE_MARGIN_MB"),
		S("Performance", "Memory and CPU", "priority", "Game priority", Kind.Env, "", "0|1|", "Normal|Display only|High",
			"High helps when other programs run in the background. Lower it only for recording or streaming.", "A little", "", "KYTY_PRESENT_PRIORITY"),
	};
	public static Setting Find(string id) { return All.First(x => x.Id == id); }

	public static string[] QualityValues(string upscaler) {
		return upscaler == "off" ? new[] { "native" } : upscaler == "fsr" ? new[] { "quality", "balanced", "performance", "ultraperf" } :
			upscaler == "xess" ? new[] { "native", "uqplus", "uquality", "quality", "balanced", "performance", "ultraperf" } :
			new[] { "native", "quality", "balanced", "performance", "ultraperf" };
	}
	public static string[] ValuesOf(Setting x, IDictionary<string, string> v) { return x.Id == "quality" ? QualityValues(v["upscaler"]) : x.Id == "frame_gen" && OnlyDouble ? x.Values.Take(2).ToArray() : x.Values; }
	// RTX 20 and 30 make one frame between two real ones. Asked for more, an RTX 3060 still made one.
	static bool OnlyDouble { get { return new[] { "RTX 20", "RTX 30" }.Any(GpuName.Contains); } }
	public static string NameOf(Setting x, IDictionary<string, string> v) {
		var value = v[x.Id];
		if (x.Id == "quality") {
			switch (value) {
				case "native": return v["upscaler"] == "dlss" ? "DLAA" : v["upscaler"] == "xess" ? "Native AA" : "Full resolution";
				case "uqplus": return "Ultra Quality Plus"; case "uquality": return "Ultra Quality"; case "quality": return "Quality";
				case "balanced": return "Balanced"; case "performance": return "Performance"; case "ultraperf": return "Ultra Performance";
				default: return "Custom";
			}
		}
		int i = Array.IndexOf(x.Values, value);
		return i >= 0 ? x.Names[i] : value + (x.Kind == Kind.Int ? "%" : "");
	}
	public static double Fraction(string up, string q) {
		if (up == "off" || q == "native") return 1;
		if (up == "xess") return q == "uqplus" ? .7692 : q == "uquality" ? .6667 : q == "quality" ? .5882 : q == "balanced" ? .5 : q == "performance" ? .4348 : .3333;
		return q == "quality" ? .6667 : q == "balanced" ? (up == "dlss" ? .58 : .5882) : q == "performance" ? .5 : .3333;
	}
	public static int Height(IDictionary<string, string> v) { return int.Parse(v["resolution"].Split('X')[1]); }
	public static bool Out1080Works(IDictionary<string, string> v) {
		return v["output_1080"] == "true" && Height(v) <= 1080 && Math.Round(Fraction(v["upscaler"], v["quality"]) * Height(v)) <= 720;
	}
	// Rounds to 4 places from the exact value in memory, like Python in Faceoff (Math.Round differs in the last digit).
	public static double Round4(double x) {
		long bits = BitConverter.DoubleToInt64Bits(x); int shift = 1075 - (int)(bits >> 52 & 0x7ff);
		if (x <= 0 || shift < 1 || shift > 60) return Math.Round(x, 4);
		decimal scaled = (decimal)(bits & 0xfffffffffffffL | 1L << 52) * 10000, unit = (decimal)(1UL << shift);
		decimal whole = decimal.Floor(scaled / unit), twice = (scaled - whole * unit) * 2;
		if (twice > unit || twice == unit && whole % 2 == 1) whole++;
		return (double)(whole / 10000);
	}
	static int Up4(double x) { return ((int)(x + 0.0001) + 3) / 4 * 4; }
	// Same maths as the label in Faceoff.
	public static string RenderSize(IDictionary<string, string> v) {
		if (v["quality"] == "custom") return "custom size";
		double full = Out1080Works(v) ? 720 : 1440;
		double s = Math.Max(.25, Math.Min(1, Round4(Fraction(v["upscaler"], v["quality"]) * Height(v) / full)));
		return full == 720 ? Up4(s * 1280) + "×" + Up4(s * 720) : Up4(Math.Floor(3840 * s + .5) / 1.5) + "×" + Up4(Math.Floor(2160 * s + .5) / 1.5);
	}

	public static Dictionary<string, string> Defaults() { return All.Where(x => x.Kind != Kind.File).ToDictionary(x => x.Id, x => x.Default); }

	// --- profiles ---
	public static readonly string[] Presets = { "Recommended", "Smooth", "Max FPS", "Quality" };
	public static Dictionary<string, string> Preset(string name, IDictionary<string, string> now) {
		// A profile never touches language, volume, monitor or other personal options.
		var v = new Dictionary<string, string>(now);
		foreach (var p in new[] { "resolution=R1920X1080", "upscaler=dlss", "quality=balanced", "output_1080=true", "sharpness=0", "ssr=off", "ao=low", "mip=",
			"aniso=", "frame_gen=off", "reflex=", "dlss5=false", "fps_limit=60", "menus_60=false", "present=Mailbox", "prebuild=90000", "ahead=", "workers=",
			"vram=" + (VramGb >= 11 ? "2560" : ""), "priority=" }) { var kv = p.Split('='); v[kv[0]] = kv[1]; }
		if (name == "Max FPS") v["quality"] = "performance";
		if (name == "Quality") { v["quality"] = "quality"; v["ssr"] = v["ao"] = "on"; v["aniso"] = "8"; }
		if (name == "Recommended") Recommend(v);
		return v;
	}
	// Rough class of the card: 1 weak, 2 middle, 3 good, 4 strong. An RTX 3070 ran a match on Quality with reflections at only about 45 % load.
	public static int Tier(string gpu, double vram) {
		int t = 2; Match m; Func<Match, int> num = x => int.Parse(x.Groups[1].Value);
		if ((m = Regex.Match(gpu, @"RTX (\d{4})")).Success) {
			int n = num(m), gen = n / 1000, cls = n % 100; bool ti = Regex.IsMatch(gpu, @"\bTi\b", RegexOptions.IgnoreCase);
			t = cls >= 80 ? (gen <= 2 ? 3 : 4) : cls >= 70 ? (gen <= 2 ? 2 : gen == 3 ? 3 : 4) : cls >= 60 ? (gen <= 2 ? 2 : gen >= 5 || ti ? 3 : 2) : gen >= 5 ? 2 : 1;
		} else if (gpu.Contains("GTX")) t = 1;
		else if ((m = Regex.Match(gpu, @"RX (\d{4})")).Success) { int n = num(m), cls = n % 1000 / 100; t = n >= 9000 ? (n >= 9070 ? 4 : 3) : n < 6000 ? (n >= 5700 ? 2 : 1) : cls >= 8 ? 4 : cls == 7 ? 3 : cls == 6 ? 2 : 1; }
		else if (gpu.Contains("Arc")) t = Regex.IsMatch(gpu, @"\b(A7|B5|B7)\d\d") ? 2 : 1;
		else if (gpu.Contains("Radeon") || gpu.Contains("Intel")) t = 1; // graphics built into the processor
		if (gpu.Contains("Laptop")) t--;
		if (vram > 0 && vram < 7.5) t--;
		return Math.Max(1, t);
	}
	// What a full game taught us. Level 1-4 like Tier, Ceiling = never go above this, the card could not keep up there.
	public class Learned { public string Gpu, Limit; public int Level, Ceiling = 4, Fps, Low, Card, Minutes; public bool Changed; }
	public static Learned Known; const string LearnedFile = "nhl27-tuner-learned.json"; public const int FullGame = 8; // minutes of real play
	// Files that had other names in early versions.
	public static void OldNames(string root) {
		try {
			var file = Directory.GetFiles(root, "nhl27-tuner-z*.json").FirstOrDefault(); var now = Path.Combine(root, "nhl27-tuner-backup.json"); if (file != null && !File.Exists(now)) File.Move(file, now);
			var dir = Directory.GetDirectories(root, "_SaveData_z*").FirstOrDefault(); now = Path.Combine(root, "_SaveData_backups"); if (dir != null && !Directory.Exists(now)) Directory.Move(dir, now);
		} catch { }
	}
	public static void LoadLearned(string root) {
		Known = null;
		try {
			var o = ReadObject(Path.Combine(root, LearnedFile)); if (o.Count == 0) return; Func<string, int> n = k => Convert.ToInt32(o[k]);
			var x = new Learned { Gpu = (string)o["gpu"], Limit = o["limit"] as string, Level = Math.Max(1, Math.Min(4, n("level"))), Ceiling = Math.Max(1, Math.Min(4, n("ceiling"))), Fps = n("fps"), Low = n("low"), Card = n("card"), Minutes = n("minutes") };
			if (x.Gpu == GpuName) Known = x; // another card = start again
		} catch { }
	}
	static int LevelOf(IDictionary<string, string> v) {
		if (v["upscaler"] == "off") return 4;
		return v["quality"] == "performance" ? 1 : v["quality"] == "balanced" ? 2 : v["quality"] == "quality" ? (Height(v) > 1080 ? 4 : 3) : Tier(GpuName, VramGb);
	}
	// played = the settings the game ran with. Returns true when there was something to learn.
	public static bool Learn(string root, LastRun run, IDictionary<string, string> played) {
		if (run == null || run.Previous || run.Minutes < FullGame || run.Limit == null || run.Limit == "other") return false;
		int was = Known != null ? Known.Level : Tier(GpuName, VramGb), used = LevelOf(played), top = Known != null ? Known.Ceiling : 4, level = Math.Min(used, top);
		if (run.Limit == "card" && run.Fps < 55) { level = Math.Max(1, used - 1); top = Math.Min(top, level); }
		else if (run.Limit == "cap" && run.Card >= 0 && run.Card < 55) level = Math.Min(top, used + 1);
		else if (run.Limit == "processor" && used < 3 && run.Card >= 0 && run.Card < 50) level = Math.Min(top, used + 1); // the processor is the limit, a softer picture would not help
		if (level == 4 && ScreenHeight < 1440) level = Math.Min(3, top);
		Known = new Learned { Gpu = GpuName, Limit = run.Limit, Level = level, Ceiling = top, Fps = (int)Math.Round(run.Fps), Low = (int)Math.Round(run.Low1), Card = run.Card, Minutes = run.Minutes, Changed = level != was };
		WriteText(Path.Combine(root, LearnedFile), Json().Serialize(new Dictionary<string, object> { { "gpu", Known.Gpu }, { "limit", Known.Limit }, { "level", level }, { "ceiling", top }, { "fps", Known.Fps }, { "low", Known.Low }, { "card", Known.Card }, { "minutes", Known.Minutes } }));
		return true;
	}
	// The line under the profiles: where the recommendation comes from.
	public static string Reason() {
		if (Known == null) return "Based on your hardware. Play one full game without skipping cutscenes and it learns from it.";
		var k = Known; var o = "Learned from your game: " + k.Fps + " fps. ";
		return o + (k.Limit == "cap" ? "The frame limit was held" + (k.Card >= 0 ? " with the graphics card at " + k.Card + "%." : ".") : k.Limit == "card" ? k.Fps < 55 ? "The graphics card was the limit, so the picture is lighter now." : "The graphics card had just enough power." :
			"The processor is the limit, so the picture stays sharp.");
	}
	static void Recommend(IDictionary<string, string> v) {
		int t = Known != null ? Known.Level : Tier(GpuName, VramGb); bool big = t == 4 && ScreenHeight >= 1440;
		v["upscaler"] = GpuName.Contains("RTX") ? "dlss" : GpuName.Contains("Arc") ? "xess" : "fsr";
		v["quality"] = t >= 3 ? "quality" : t == 2 ? "balanced" : "performance";
		v["ssr"] = t >= 3 ? "on" : "off"; v["ao"] = t >= 2 ? "on" : "low"; v["aniso"] = t == 4 ? "8" : "";
		v["resolution"] = big ? "R2560X1440" : "R1920X1080"; v["output_1080"] = big || v["upscaler"] == "xess" ? "false" : "true";
	}
	public static string Why(IDictionary<string, string> v) {
		return NameOf(Find("upscaler"), v) + " " + NameOf(Find("quality"), v) + " at " + Height(v) + "p" + (GpuName == "" ? "" : " for your " + GpuName + (VramGb > 0 ? " with " + VramGb.ToString("0") + " GB" : "")) + (Known != null ? ", learned from your game." : ".");
	}
	public static string PresetName(IDictionary<string, string> v) {
		return Presets.FirstOrDefault(n => Preset(n, v).All(x => v[x.Key] == x.Value)) ?? "Custom";
	}

	// --- files ---
	static JavaScriptSerializer Json() { return new JavaScriptSerializer { MaxJsonLength = int.MaxValue, RecursionLimit = 200 }; }

	public static bool IsFaceoffFolder(string dir) {
		return !string.IsNullOrEmpty(dir) && File.Exists(Path.Combine(dir, "Faceoff.exe")) && Directory.Exists(Path.Combine(dir, "builds"));
	}

	public static Dictionary<string, object> ReadObject(string path) {
		if (!File.Exists(path)) return new Dictionary<string, object>();
		var data = Json().DeserializeObject(File.ReadAllText(path)) as Dictionary<string, object>;
		if (data == null) throw new InvalidDataException(Path.GetFileName(path) + " has unexpected content.");
		return data;
	}
	public static Dictionary<string, object> Child(Dictionary<string, object> data, string key) {
		object value;
		return data.TryGetValue(key, out value) ? value as Dictionary<string, object> : null;
	}

	// Writes through a temporary file, so a power cut never leaves half a file.
	static void WriteText(string path, string text) {
		var temp = path + ".tuner.tmp";
		File.WriteAllText(temp, text, new UTF8Encoding(false));
		if (!File.Exists(path)) { File.Move(temp, path); return; }
		var flags = File.GetAttributes(path);
		if ((flags & FileAttributes.ReadOnly) != 0) File.SetAttributes(path, flags & ~FileAttributes.ReadOnly);
		try { File.Replace(temp, path, null); }
		catch (Exception e) { // some drives (exFAT) and antivirus programs refuse the swap but allow overwriting
			if (!(e is IOException || e is UnauthorizedAccessException || e is PlatformNotSupportedException)) throw;
			File.Copy(temp, path, true); File.Delete(temp);
		}
	}

	// Same rule as Faceoff: the chosen build, else the newest installed one (rc16 = 16).
	public static string SelectedBuild(string root) {
		var builds = Path.Combine(root, "builds");
		if (!Directory.Exists(builds)) return null;
		var all = Directory.GetDirectories(builds).Where(d => File.Exists(Path.Combine(d, "kyty_emulator.exe")) &&
			File.Exists(Path.Combine(d, "cfgGlobal.json"))).Select(Path.GetFileName).ToList();
		object wanted;
		if (ReadObject(Path.Combine(root, "faceoff.json")).TryGetValue("build", out wanted) && all.Contains(wanted as string)) return (string)wanted;
		return all.OrderBy(Number).ThenBy(n => n, StringComparer.Ordinal).LastOrDefault();
	}
	static long Number(string name) {
		long value;
		return long.TryParse(Regex.Replace(name, "[^0-9]", ""), out value) ? value : 0;
	}

	const string Saved = "nhl27-tuner.json", Backup = "nhl27-tuner-backup.json", SceneKey = "KYTY_NHL_SET";
	static readonly string[] EnvKeys = All.Where(x => x.Kind == Kind.Env).Select(x => x.Key).Concat(new[] { SceneKey }).ToArray();
	static readonly Setting[] PrefSettings = All.Where(x => x.Pref).ToArray();
	static string[] PrefKeys(Setting x) { return x.Kind == Kind.FrameGen ? new[] { "frame_gen", "frame_gen_mult" } : new[] { x.Key }; }

	static void ReadPrefs(Dictionary<string, object> from, Dictionary<string, string> v) {
		if (!from.ContainsKey("upscaler") && from.ContainsKey("scale")) { // a file from the time when only the scale could be set
			double scale; try { scale = Convert.ToDouble(from["scale"], CultureInfo.InvariantCulture); } catch { scale = .6667; }
			var near = QualityValues("fsr").FirstOrDefault(q => Math.Abs(Fraction("fsr", q) - scale) <= .002);
			from = new Dictionary<string, object>(from); from["upscaler"] = scale >= .999 ? "off" : "fsr"; from["quality"] = scale >= .999 ? "native" : near ?? "custom";
		}
		foreach (var x in PrefSettings) {
			object raw;
			if (x.Kind == Kind.FrameGen) {
				object on, times;
				from.TryGetValue("frame_gen", out on); from.TryGetValue("frame_gen_mult", out times);
				v[x.Id] = on is bool && (bool)on ? (times == null ? "2" : Convert.ToString(times, CultureInfo.InvariantCulture)) : "off";
			} else if (from.TryGetValue(x.Key, out raw) && raw != null) {
				v[x.Id] = raw is bool ? ((bool)raw ? "true" : "false") : Convert.ToString(raw, CultureInfo.InvariantCulture);
			}
			// A nonsense value: Faceoff would use the default, so do we.
			if (x.Kind != Kind.Int && x.Id != "quality" && !x.Values.Contains(v[x.Id])) v[x.Id] = x.Default;
			if (x.Kind == Kind.FrameGen && v[x.Id] != "off" && !ValuesOf(x, v).Contains(v[x.Id])) v[x.Id] = "2";
		}
		if (v["quality"] != "custom" && !QualityValues(v["upscaler"]).Contains(v["quality"])) v["quality"] = QualityValues(v["upscaler"])[0];
	}
	static object ToJson(Setting x, string value) {
		int n;
		return x.Kind == Kind.Bool ? (object)(value == "true") : x.Kind == Kind.Int && int.TryParse(value, out n) ? (object)n : value;
	}

	static string ConfigPath(string root) {
		var build = SelectedBuild(root);
		if (build == null) throw new InvalidDataException("Faceoff has no build installed. Start it and let it download one.");
		return Path.Combine(root, "builds", build, "cfgGlobal.json");
	}
	static void ReadConfig(string text, Dictionary<string, string> v) {
		var emu = Child(Json().DeserializeObject(text) as Dictionary<string, object> ?? new Dictionary<string, object>(), "emu") ?? new Dictionary<string, object>();
		var env = Child(emu, "env") ?? new Dictionary<string, object>();
		object raw;
		foreach (var x in All.Where(a => a.Kind == Kind.Env)) if (env.TryGetValue(x.Key, out raw)) v[x.Id] = Convert.ToString(raw, CultureInfo.InvariantCulture);
		var scene = env.TryGetValue(SceneKey, out raw) ? raw as string ?? "" : "";
		foreach (var x in All.Where(a => a.Kind == Kind.Scene)) v[x.Id] = scene.Split(',').Contains(x.Key) ? x.Values[0] : "on";
		var mode = Regex.Match(emu.TryGetValue("extra_args", out raw) ? raw as string ?? "" : "", @"--present-mode (\w+)");
		v["present"] = mode.Success ? mode.Groups[1].Value : "Mailbox";
	}

	public static Dictionary<string, string> Load(string root) {
		var v = Defaults();
		ReadPrefs(Child(ReadObject(Path.Combine(root, "faceoff.json")), "settings") ?? new Dictionary<string, object>(), v);
		ReadConfig(File.ReadAllText(ConfigPath(root)), v);
		var own = ReadObject(Path.Combine(root, Saved)); // BULY's own options, Faceoff does not know them
		foreach (var x in All.Where(a => a.Kind == Kind.App)) { object value; if (own.TryGetValue(x.Id, out value) && x.Values.Contains(value as string)) v[x.Id] = (string)value; }
		return v;
	}

	public static string PatchConfig(string text, IDictionary<string, string> v) {
		var env = new List<KeyValuePair<string, string>>();
		foreach (var x in All.Where(a => a.Kind == Kind.Env && v[a.Id] != "")) env.Add(new KeyValuePair<string, string>(x.Key, v[x.Id]));
		var scene = All.Where(a => a.Kind == Kind.Scene && v[a.Id] != "on").Select(a => a.Key).ToList();
		if (scene.Count > 0) env.Add(new KeyValuePair<string, string>(SceneKey, string.Join(",", scene)));
		foreach (var key in EnvKeys) text = Regex.Replace(text, "(?m)^[ \\t]*\"" + key + "\"[ \\t]*:[ \\t]*\"[^\"]*\",[ \\t]*\\r?\\n", "");
		if (env.Count > 0) {
			var start = Regex.Match(text, "\"env\"[ \\t]*:[ \\t]*\\{[ \\t]*(\\r?\\n)");
			if (!start.Success) throw new InvalidDataException("cfgGlobal.json doesn't look as expected.");
			text = text.Insert(start.Index + start.Length, string.Concat(env.Select(e => "      \"" + e.Key + "\": \"" + e.Value + "\"," + start.Groups[1].Value)));
		}
		text = Regex.Replace(text, @" --present-mode \w+", "");
		if (v["present"] != "Mailbox") {
			var args = Regex.Match(text, "\"extra_args\"[ \\t]*:[ \\t]*\"[^\"]*");
			if (!args.Success) throw new InvalidDataException("cfgGlobal.json has no extra_args line, VSync can't be changed.");
			text = text.Insert(args.Index + args.Length, " --present-mode " + v["present"]);
		}
		// Check: the file is valid and reads back exactly what was written.
		var check = Defaults();
		ReadConfig(text, check);
		foreach (var x in All.Where(a => a.Kind == Kind.Env || a.Kind == Kind.Scene || a.Kind == Kind.Present)) {
			if (check[x.Id] != v[x.Id]) throw new InvalidDataException("The check of cfgGlobal.json failed (" + x.Label + ").");
		}
		return text;
	}
	static bool WriteConfig(string root, IDictionary<string, string> v) {
		var file = ConfigPath(root);
		var old  = File.ReadAllText(file);
		var text = PatchConfig(old, v);
		if (text == old) return false;
		WriteText(file, text);
		return true;
	}

	public static void Save(string root, IDictionary<string, string> v) {
		// Read and check everything first, only then write.
		var path     = Path.Combine(root, "faceoff.json");
		var prefs    = ReadObject(path);
		var settings = Child(prefs, "settings") ?? new Dictionary<string, object>();
		PatchConfig(File.ReadAllText(ConfigPath(root)), v);
		var backup = Path.Combine(root, Backup);
		if (!File.Exists(backup)) WriteText(backup, Json().Serialize(PrefSettings.SelectMany(PrefKeys).Where(settings.ContainsKey).ToDictionary(k => k, k => settings[k])));
		foreach (var x in PrefSettings) {
			if (x.Kind == Kind.FrameGen) {
				if (v[x.Id] != "off" || settings.ContainsKey("frame_gen")) settings["frame_gen"] = v[x.Id] != "off";
				if (v[x.Id] != "off") settings["frame_gen_mult"] = int.Parse(v[x.Id]);
			} else if (v[x.Id] != x.Default || settings.ContainsKey(x.Key) || x.Id == "upscaler" || x.Id == "quality") settings[x.Key] = ToJson(x, v[x.Id]);
		}
		WriteConfig(root, v);
		prefs["settings"] = settings;
		WriteText(path, Indent(Json().Serialize(prefs)) + "\n");
		WriteText(Path.Combine(root, Saved), Indent(Json().Serialize(All.Where(x => !x.Pref && x.Kind != Kind.File).ToDictionary(x => x.Id, x => (object)v[x.Id]))) + "\n");
	}

	public static void SelectBuild(string root, string id) { var path = Path.Combine(root, "faceoff.json"); var d = ReadObject(path); d["build"] = id; WriteText(path, Indent(Json().Serialize(d)) + "\n"); }
	// Keys and buttons, kept where the emulator package keeps them. null = the defaults.
	public static void SetMap(string root, string kind, IDictionary<string, string> map) {
		var path = Path.Combine(root, "faceoff.json"); var d = ReadObject(path); var x = Child(d, "settings") ?? new Dictionary<string, object>();
		if (map == null) x.Remove(kind); else x[kind] = map.ToDictionary(a => a.Key, a => (object)a.Value);
		d["settings"] = x; WriteText(path, Indent(Json().Serialize(d)) + "\n");
	}
	// Settings from before the first change.
	public static bool HasOriginal(string root) { return File.Exists(Path.Combine(root, Backup)); }
	public static Dictionary<string, string> Original(string root) {
		var v = Defaults();
		ReadPrefs(ReadObject(Path.Combine(root, Backup)), v);
		return v;
	}

	// After a Faceoff update a new build comes with a clean configuration: put the saved options in.
	public static bool Repair(string root) {
		var file = Path.Combine(root, Saved);
		if (!File.Exists(file)) return false;
		var v = Defaults();
		foreach (var item in ReadObject(file)) if (v.ContainsKey(item.Key) && item.Value is string) v[item.Key] = (string)item.Value;
		return WriteConfig(root, v);
	}

	// --- shaders: what the emulator prepared at the last start ---
	static readonly Regex Built = new Regex(@"Pipeline store: (\d+) stored; built (\d+) in ([\d.]+)s after ([\d.]+)s .*?(\d+) failed, (\d+) past the time limit", RegexOptions.Compiled);
	public static Shaders ReadShaders(string root) {
		foreach (var name in new[] { "play_log.txt", "play_log_previous.txt" }) {
			var path = Path.Combine(root, name);
			if (!File.Exists(path)) continue;
			using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
			using (var reader = new StreamReader(stream)) {
				string line;
				while ((line = reader.ReadLine()) != null) {
					if (line.IndexOf("Pipeline store: ", StringComparison.Ordinal) < 0) continue;
					var m = Built.Match(line);
					if (m.Success) return new Shaders { Stored = int.Parse(m.Groups[1].Value), Built = int.Parse(m.Groups[2].Value),
						Seconds = D(m.Groups[3].Value) + D(m.Groups[4].Value), Failed = int.Parse(m.Groups[5].Value), Late = int.Parse(m.Groups[6].Value) };
				}
			}
		}
		return null;
	}
	public static long FolderSize(string dir) {
		return Directory.Exists(dir) ? new DirectoryInfo(dir).GetFiles("*", SearchOption.AllDirectories).Sum(f => f.Length) : 0;
	}
	public static string GameFolder(string root) {
		var file = Path.Combine(root, "game_path.txt");
		return File.Exists(file) ? (File.ReadAllLines(file).FirstOrDefault() ?? "").Trim() : "";
	}

	// --- save backups: nothing is deleted, a restore first sets the current saves aside ---
	public static string SaveFolder(string root) { return Path.Combine(root, "_SaveData"); }
	public static string BackupFolder(string root) { return Path.Combine(root, "_SaveData_backups"); }
	static void Copy(string from, string to) {
		Directory.CreateDirectory(to);
		foreach (var f in Directory.GetFiles(from)) File.Copy(f, Path.Combine(to, Path.GetFileName(f)));
		foreach (var d in Directory.GetDirectories(from)) Copy(d, Path.Combine(to, Path.GetFileName(d)));
	}
	static string NewBackup(string root, string suffix) {
		var name = DateTime.Now.ToString("yyyy-MM-dd HH-mm-ss", CultureInfo.InvariantCulture) + suffix;
		var path = Path.Combine(BackupFolder(root), name);
		for (int i = 2; Directory.Exists(path); i++) path = Path.Combine(BackupFolder(root), name + " " + i);
		return path;
	}
	public static string[] Backups(string root) {
		return Directory.Exists(BackupFolder(root)) ? Directory.GetDirectories(BackupFolder(root)).Where(d => !d.EndsWith(".cast")).Select(Path.GetFileName).OrderByDescending(n => n, StringComparer.Ordinal).ToArray() : new string[0];
	}
	public static void BackupSaves(string root) {
		if (FolderSize(SaveFolder(root)) == 0) throw new InvalidDataException("There are no saves yet.");
		var target = NewBackup(root, "");
		Copy(SaveFolder(root), target + ".cast"); // only a finished copy gets the final name
		Directory.Move(target + ".cast", target);
	}
	public static void RestoreSaves(string root, string name) {
		var fresh = NewBackup(root, " restore.cast");
		Copy(Path.Combine(BackupFolder(root), name), fresh);
		if (Directory.Exists(SaveFolder(root))) Directory.Move(SaveFolder(root), NewBackup(root, " before restore"));
		Directory.Move(fresh, SaveFolder(root));
	}

	// --- frame generation unlocker: Faceoff takes it from addons/mfg-unlocker and puts it next to the emulator only when frame generation is on ---
	static readonly string[] Beside = { "version.dll", "winmm.dll" };
	static string UnlockerPath(string root) { return Path.Combine(root, "addons", "mfg-unlocker", "MFGUnlocker.dll"); }
	public static bool HasUnlocker(string root) { return root != null && File.Exists(UnlockerPath(root)); }
	static bool Same(string a, string b) {
		return File.Exists(a) && File.Exists(b) && new FileInfo(a).Length == new FileInfo(b).Length && File.ReadAllBytes(a).SequenceEqual(File.ReadAllBytes(b));
	}
	// Before a game with frame generation put the DLL next to the emulator, before one without it take it away. Never overwrites a foreign file.
	public static void PlaceUnlocker(string root, string build, bool wanted) {
		var kept = UnlockerPath(root);
		if (!File.Exists(kept)) return;
		var placed = Beside.Select(n => Path.Combine(build, n)).Where(p => Same(p, kept)).ToList();
		if (!wanted) { foreach (var p in placed) File.Delete(p); return; }
		if (placed.Count > 0) return;
		var free = Beside.Select(n => Path.Combine(build, n)).FirstOrDefault(p => !File.Exists(p));
		if (free == null) throw new InvalidDataException("Another tool has the unlocker's place beside the emulator.");
		File.Copy(kept, free);
	}
	public static void RemoveUnlocker(string root) {
		var kept = UnlockerPath(root);
		if (!File.Exists(kept)) return;
		foreach (var build in Directory.GetDirectories(Path.Combine(root, "builds"))) foreach (var name in Beside) {
			var copy = Path.Combine(build, name);
			if (Same(copy, kept)) File.Delete(copy); // only a copy of the same file, nothing foreign
		}
		File.Delete(kept);
	}
	// The player's own DLSS 5 file. The emulator looks for it in addons/dlss5/own first.
	public static void SetDlss5(string root, string source) {
		var x = new FileInfo(source); if (x.Length < 20 << 20 || x.Length > 1L << 30) throw new InvalidDataException("This is not nvngx_dlssnr.dll, the size does not fit.");
		using (var f = File.OpenRead(source)) if (f.ReadByte() != 'M' || f.ReadByte() != 'Z') throw new InvalidDataException("This is not nvngx_dlssnr.dll.");
		var v = System.Diagnostics.FileVersionInfo.GetVersionInfo(source); if (((v.FileDescription ?? "") + (v.ProductName ?? "") + (v.InternalName ?? "") + (v.OriginalFilename ?? "")).IndexOf("DLSS", StringComparison.OrdinalIgnoreCase) < 0) throw new InvalidDataException("This is not nvngx_dlssnr.dll by NVIDIA.");
		var to = Path.Combine(root, "addons", "dlss5", "own"); Directory.CreateDirectory(to); File.Copy(source, Path.Combine(to, "nvngx_dlssnr.dll"), true);
	}
	public static void SetUnlocker(string root, string source) {
		if (new FileInfo(source).Length > 64 << 20) throw new InvalidDataException("This is not MFGUnlocker.dll, the file is too big.");
		var data = File.ReadAllBytes(source);
		var text = Encoding.GetEncoding(28591).GetString(data).Replace("\0", "");
		if (data.Length < 2 || data[0] != 'M' || data[1] != 'Z' || text.IndexOf("RTX40MFG", StringComparison.Ordinal) < 0) {
			throw new InvalidDataException("This is not MFGUnlocker.dll by dashdogy.");
		}
		RemoveUnlocker(root);
		Directory.CreateDirectory(Path.GetDirectoryName(UnlockerPath(root)));
		File.WriteAllBytes(UnlockerPath(root), data);
	}

	// Indentation only, so the file stays readable.
	static string Indent(string json) {
		var result = new StringBuilder();
		int depth = 0; bool quoted = false;
		for (int i = 0; i < json.Length; i++) {
			char c = json[i];
			if (quoted) {
				result.Append(c);
				if (c == '\\') result.Append(json[++i]); else if (c == '"') quoted = false;
			} else if (c == '"') { quoted = true; result.Append(c); }
			else if ((c == '{' || c == '[') && json[i + 1] == (c == '{' ? '}' : ']')) { result.Append(c).Append(json[++i]); }
			else if (c == '{' || c == '[') result.Append(c).Append('\n').Append(' ', ++depth * 2);
			else if (c == '}' || c == ']') result.Append('\n').Append(' ', --depth * 2).Append(c);
			else if (c == ',') result.Append(",\n").Append(' ', depth * 2);
			else if (c == ':') result.Append(": ");
			else result.Append(c);
		}
		return result.ToString();
	}

	static double D(string s) { return double.Parse(s, CultureInfo.InvariantCulture); }

	// Last game: only the parts where a match is played (flip rate 0), without the first minute.
	public static LastRun ReadRun(string root) {
		return ReadLog(Path.Combine(root, "play_log.txt"), false) ?? ReadLog(Path.Combine(root, "play_log_previous.txt"), true);
	}
	static readonly Regex Rate = new Regex(@"^NHL27FPS: .*rate=(\d+)", RegexOptions.Compiled);
	static readonly Regex LoadLine = new Regex(@"^NHL27LOAD t=\d+ card=(-?\d+) other=(-?\d+) .*cap=(\d+)", RegexOptions.Compiled);
	static readonly Regex Time = new Regex(@"^NHL27FRAMETIME t=(\d+) frames=(\d+) avg_fps=([\d.]+) low1=([\d.]+) .*?over50=(\d+)", RegexOptions.Compiled);
	static readonly Regex Store = new Regex(@"^NHL27PIPESTORE prebuilt=(\d+) .*first_use=(\d+)", RegexOptions.Compiled);
	static LastRun ReadLog(string path, bool previous) {
		if (!File.Exists(path)) return null;
		int rate = -1, before = -1, card = -1, other = -1, cap = 0, windows = 0, stutters = 0, scenes = 0, prebuilt = -1, first = -1;
		double fps = 0, low = 0; int cards = 0, cardSum = 0;
		var limits = new Dictionary<string, int>(); var unknown = new List<string>();
		using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
		using (var reader = new StreamReader(stream)) {
			string line;
			while ((line = reader.ReadLine()) != null) {
				if (!line.StartsWith("NHL27", StringComparison.Ordinal)) continue;
				Match m;
				if (line.StartsWith("NHL27SET ignored: ", StringComparison.Ordinal)) { unknown.Add(line.Substring(18).Trim()); continue; }
				if ((m = Rate.Match(line)).Success) rate = int.Parse(m.Groups[1].Value);
				else if ((m = Store.Match(line)).Success) { prebuilt = int.Parse(m.Groups[1].Value); first = int.Parse(m.Groups[2].Value); }
				else if ((m = LoadLine.Match(line)).Success) {
					card = int.Parse(m.Groups[1].Value); other = int.Parse(m.Groups[2].Value); cap = int.Parse(m.Groups[3].Value);
				} else if ((m = Time.Match(line)).Success) {
					bool play = rate == 0 && before == 0 && D(m.Groups[1].Value) >= 60;
					before = rate;
					if (rate > 0 && D(m.Groups[1].Value) >= 60) scenes += int.Parse(m.Groups[5].Value); // menus, replays and cutscenes
					if (!play) continue;
					var now = D(m.Groups[3].Value);
					if (card >= 0) { cards++; cardSum += card; }
					windows++; fps += now; low += D(m.Groups[4].Value); stutters += int.Parse(m.Groups[5].Value);
					var limit = cap != 0 && now >= cap * 0.95 ? "cap" : card < 0 ? null :
						other >= 15 && card + other >= 85 ? "other" : card >= 88 ? "card" : "processor";
					if (limit != null) { int n; limits.TryGetValue(limit, out n); limits[limit] = n + 1; }
				}
			}
		}
		if (windows < 6) return null; // less than half a minute of play says nothing
		return new LastRun { Card = cards == 0 ? -1 : cardSum / cards, Fps = fps / windows, Low1 = low / windows, Minutes = Math.Max(1, windows * 5 / 60), Stutters = stutters, Scenes = scenes, Cap = cap, Prebuilt = prebuilt, FirstUse = first,
			Previous = previous, Unknown = unknown, Limit = limits.Count == 0 ? null : limits.OrderByDescending(l => l.Value).First().Key };
	}

	public static string Advice(LastRun run, IDictionary<string, string> v) {
		if (run == null) return "Play at least one match. Then you will see the real FPS here and a tip on what to change.";
		if (run.FirstUse > 150) return "" + run.FirstUse + " shaders were built during play, which causes stutter. They will be ready next time, so play one more match.";
		if (run.Scenes > 20 && run.Scenes > run.Stutters * 2) return "Most stutters come from cutscenes and menus. Play once more without skipping scenes. If they stay, try Build shaders ahead in Performance.";
		if (run.Limit == "cap") return "The game holds the frame rate limit. No change needed.";
		if (run.Limit == "other") return "Another program was using the GPU. Close the browser, recording and overlays.";
		if (run.Limit == "card") return PresetName(v) == "Max FPS" ? "The GPU is the limit and there is no sensible lower setting. Close other programs."
			: PresetName(v) == "Smooth" ? "The GPU is the limit. Try the Max FPS profile." : "The GPU is the limit. Try the Smooth profile.";
		if (run.Limit == "processor") return run.Cap > 60 ? "The CPU is the limit. Set the frame rate limit back to 60, it will be smoother."
			: "The CPU is the limit. Graphics settings won't help much, close background programs.";
		return "The log doesn't say what the limit was.";
	}

	// Scene options the emulator reads from a file while it runs. The name is relative: the game's working folder is Faceoff's folder.
	public const string LiveFile = "nhl27-live.txt";
	public static void WriteLive(string root, IDictionary<string, string> v) {
		var text = string.Join("\n", All.Where(a => a.Kind == Kind.Scene && v[a.Id] != "on").Select(a => a.Key)) + "\n";
		for (int i = 0; ; i++) {
			try { File.WriteAllText(Path.Combine(root, LiveFile), text, new UTF8Encoding(false)); return; }
			catch (IOException) { if (i == 5) throw; System.Threading.Thread.Sleep(20); } // the emulator is reading it right now
		}
	}
	public static void SetGameFolder(string root, string game) { WriteText(Path.Combine(root, "game_path.txt"), game + "\n"); }

	// A warning for one option when it has no effect in this combination.
	public static string Warning(Setting x, IDictionary<string, string> v, bool unlocker) {
		bool fg = v["frame_gen"] != "off";
		if (x.Id == "auto_start" && v["start"] == "direct") return "Not active: BULY starts the game itself.";
		if (x.Id == "output_1080" && v[x.Id] == "true" && !Out1080Works(v)) return "Not active: needs a resolution up to 1080p and DLSS or FSR at Quality or lower.";
		if (x.Id == "frame_gen" && fg && v["upscaler"] != "dlss") return "Not active: turn on DLSS.";
		if (x.Id == "frame_gen" && fg && !unlocker) return "On RTX 20 and 30, pick the unlocker DLL below first.";
		if (x.Id == "reflex" && !fg) return "Not active: frame generation is off.";
		if (x.Id == "dlss5" && v[x.Id] == "true" && v["upscaler"] != "dlss") return "Not active: turn on DLSS.";
		if (x.Id == "dlss5_intensity" && v["dlss5"] != "true") return "Not active: DLSS 5 is off.";
		if (x.Id == "present" && fg) return "Not active: frame generation controls presentation itself.";
		return null;
	}
}
}
