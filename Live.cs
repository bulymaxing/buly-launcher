// Panel over the game: how many shaders are ready and how many are built during play. Only reads files the emulator writes.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows.Forms;

namespace Tuner {

public enum Phase { Waiting, Programs, Building, Done, FirstGame, Play }

public class Live {
	public Phase Phase = Phase.Waiting;
	public int Ready, Total, Late, New;
	public double Seconds, Fps, Low1, Low01, Real; // Real = real frames in the last second
	public int Card = -1, Other = -1, Cpu = -1, Cap, VramUsed, VramBudget;
	public bool Generating;
	public readonly List<float[]> History = new List<float[]>(); // per second: average ms per frame, longest frame in ms
	public double Longest { get { return History.Count == 0 ? 0 : History.Max(h => Math.Max(h[0], h[1])); } }
	float hitch;
	public string Limit;
	readonly string root, cache;
	readonly Dictionary<string, long> offsets = new Dictionary<string, long>();
	readonly Dictionary<string, int> counts = new Dictionary<string, int>(), first = new Dictionary<string, int>();
	long at;
	string rest = "";

	public Live(string root) {
		this.root = root; cache = Path.Combine(root, "_PipelineCache");
		foreach (var file in Stores()) first[file] = Count(file);
	}
	public static int Stored(string root) { return new Live(root).first.Values.DefaultIfEmpty(0).Max(); }
	string[] Stores() { return Directory.Exists(cache) ? Directory.GetFiles(cache, "*.pipelines") : new string[0]; }
	// Sharing includes delete: the emulator must be able to rewrite or delete the file at any time.
	static FileStream Open(string path) { return new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete); }

	// Records in the file: a header up to the line end, then always length (4 B), content and checksum (8 B).
	int Count(string path) {
		try {
			using (var f = Open(path)) {
				long offset; int count;
				offsets.TryGetValue(path, out offset); counts.TryGetValue(path, out count);
				if (f.Length < offset) { offset = 0; count = 0; }
				if (offset == 0) {
					int b; while ((b = f.ReadByte()) >= 0 && b != '\n' && f.Position < 512) { }
					if (b != '\n') return count;
					offset = f.Position;
				}
				var size = new byte[4];
				while (offset + 12 <= f.Length) {
					f.Position = offset;
					if (f.Read(size, 0, 4) != 4) break;
					long next = offset + 12 + BitConverter.ToUInt32(size, 0);
					if (next > f.Length) break;
					offset = next; count++;
				}
				offsets[path] = offset; counts[path] = count;
				return count;
			}
		} catch (IOException) { int count; counts.TryGetValue(path, out count); return count; }
	}
	// The .building file: '+' start and '-' end of one shader, 9 B per record.
	static int Finished(string path) {
		using (var f = Open(path)) {
			var data = new byte[f.Length]; int length = 0, n;
			while (length < data.Length && (n = f.Read(data, length, data.Length - length)) > 0) length += n;
			int i = Array.IndexOf(data, (byte)'\n', 0, length) + 1, done = 0;
			if (i == 0) return 0;
			for (; i + 9 <= length; i += 9) if (data[i] == '-') done++;
			return done;
		}
	}

	static readonly Regex Queued = new Regex(@"Shader program store: (\d+) programs");
	static readonly Regex Built = new Regex(@"Pipeline store: (\d+) stored; built (\d+) in ([\d.]+)s after ([\d.]+)s .*?(\d+) past the time limit");
	static readonly Regex Time = new Regex(@"^NHL27FRAMETIME t=\d+ frames=\d+ avg_fps=([\d.]+) low1=([\d.]+) low01=([\d.]+)");
	static readonly Regex Second = new Regex(@"^NHL27FPS t=\d+ frame=\d+ fps=([\d.]+)"), Hitch = new Regex(@"^NHL27HITCH t=[\d.]+ dt=([\d.]+)ms"),
		Memory = new Regex(@"^NHL27MEM t=\d+ vram_used_mb=(\d+) budget_mb=(\d+)"), Gate = new Regex(@"^NHL27FG: gate on=(\d)");
	static readonly Regex Load = new Regex(@"^NHL27LOAD t=\d+ card=(-?\d+) other=(-?\d+) cpu=(-?\d+) .*cap=(\d+)");
	static double D(string s) { return double.Parse(s, CultureInfo.InvariantCulture); }

	void Line(string line) {
		Match m;
		if (line.Contains("NHL27STARTUP:") || (m = Queued.Match(line)).Success) { if (Phase == Phase.Waiting) Phase = Phase.Programs; }
		if (line.Contains("Shader warm-up: no records yet")) Phase = Phase.FirstGame;
		if ((m = Built.Match(line)).Success) {
			Total = int.Parse(m.Groups[1].Value); Ready = int.Parse(m.Groups[2].Value); Late = int.Parse(m.Groups[5].Value);
			Seconds = D(m.Groups[3].Value) + D(m.Groups[4].Value);
			Phase = Phase.Done;
		}
		if (line.Contains("NHL27STARTTIME shader start-up end") && Phase == Phase.Programs) Phase = Phase.Done;
		if ((m = Load.Match(line)).Success) { Card = int.Parse(m.Groups[1].Value); Other = int.Parse(m.Groups[2].Value); Cpu = int.Parse(m.Groups[3].Value); Cap = int.Parse(m.Groups[4].Value); }
		if ((m = Hitch.Match(line)).Success) hitch = Math.Max(hitch, (float)D(m.Groups[1].Value));
		if ((m = Second.Match(line)).Success) {
			Real = D(m.Groups[1].Value);
			if (Real > 0) { History.Add(new[] { (float)(1000 / Real), hitch }); hitch = 0; if (History.Count > 60) History.RemoveAt(0); }
		}
		if ((m = Memory.Match(line)).Success) { VramUsed = int.Parse(m.Groups[1].Value); VramBudget = int.Parse(m.Groups[2].Value); }
		if ((m = Gate.Match(line)).Success) Generating = m.Groups[1].Value == "1";
		if ((m = Time.Match(line)).Success) {
			Fps = D(m.Groups[1].Value); Low1 = D(m.Groups[2].Value); Low01 = D(m.Groups[3].Value);
			Limit = Cap != 0 && Fps >= Cap * 0.95 ? "your FPS limit" : Card < 0 ? null : Other >= 15 && Card + Other >= 85 ? "other program" : Card >= 88 ? "GPU" : "CPU";
			if (Phase == Phase.Done || Phase == Phase.FirstGame) Phase = Phase.Play;
		}
	}

	public void Update() {
		var log = Path.Combine(root, "play_log.txt");
		if (File.Exists(log)) {
			try {
				using (var f = Open(log)) {
					if (f.Length < at) { at = 0; rest = ""; }
					f.Position = at;
					var data = new byte[Math.Min(f.Length - at, 4 << 20)];
					int n = f.Read(data, 0, data.Length); at += n;
					var lines = (rest + Encoding.UTF8.GetString(data, 0, n)).Split('\n');
					rest = lines[lines.Length - 1];
					for (int i = 0; i < lines.Length - 1; i++) Line(lines[i].TrimEnd('\r'));
				}
			} catch (IOException) { }
		}
		if (Phase < Phase.Done && Directory.Exists(cache)) {
			var mark = Directory.GetFiles(cache, "*.building").OrderByDescending(File.GetLastWriteTimeUtc).FirstOrDefault();
			if (mark != null) {
				try {
					Ready = Finished(mark); Total = Math.Max(Ready, Count(mark.Substring(0, mark.Length - 9)));
					if (Phase == Phase.Programs) Phase = Phase.Building;
				} catch (IOException) { } // has just finished and deleted the file
			}
		}
		if (Phase == Phase.Play || Phase == Phase.FirstGame) New = Stores().Sum(p => { int was; first.TryGetValue(p, out was); return Math.Max(0, Count(p) - was); });
	}
}

}
