using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace PlanetaryLifeModManager;

internal static class Program
{
	private const string DefaultGameDir = @"C:\Program Files (x86)\Steam\steamapps\common\Planetary Life";
	private const string StoreRepo = "Dimon3000-y/planetary-life-mods";

	private static int Main(string[] args)
	{
		try
		{
			return Run(args);
		}
		catch (Exception ex)
		{
			Console.Error.WriteLine("error: " + ex.Message);
			return 1;
		}
	}

	private static int Run(string[] args)
	{
		if (args.Length == 0)
		{
			PrintUsage();
			return 0;
		}

		string command = args[0].ToLowerInvariant();
		var rest = args.Skip(1).ToArray();
		string gameDir = GetOption(rest, "--game-dir") ?? DefaultGameDir;
		string dataDir = Path.Combine(gameDir, "data_PlanetaryLife_windows_x86_64");
		string exePath = Path.Combine(gameDir, "PlanetaryLife.exe");
		string loaderDll = GetOption(rest, "--loader") ?? Path.Combine(AppContext.BaseDirectory, "PlanetaryLifeModLoader.dll");

		switch (command)
		{
			case "status":
				PrintStatus(gameDir, dataDir, exePath);
				return 0;
			case "dump":
				Dump(dataDir);
				return 0;
			case "patch":
			{
				Patcher.Result r = Patcher.Patch(dataDir, loaderDll);
				Console.WriteLine(r.Ok ? "ok: " + r.Message : "error: " + r.Message);
				return r.Ok ? 0 : 1;
			}
			case "unpatch":
			{
				Patcher.Result r = Patcher.Unpatch(dataDir);
				Console.WriteLine(r.Ok ? "ok: " + r.Message : "error: " + r.Message);
				return r.Ok ? 0 : 1;
			}
			case "launch":
			{
				if (!File.Exists(Path.Combine(dataDir, "PlanetaryLife.dll.orig")) && File.Exists(Path.Combine(dataDir, "PlanetaryLife.dll")))
				{
					Patcher.Result pr = Patcher.Patch(dataDir, loaderDll);
					if (!pr.Ok)
					{
						Console.WriteLine("error: " + pr.Message);
						return 1;
					}
				}
				if (!File.Exists(exePath))
				{
					Console.WriteLine("error: game exe not found: " + exePath);
					return 1;
				}
				Process.Start(new ProcessStartInfo(exePath) { WorkingDirectory = gameDir });
				Console.WriteLine("ok: launched " + exePath);
				return 0;
			}
			case "mods":
				return ModsCommand(rest);
			case "store":
				return StoreCommand(rest);
			default:
				PrintUsage();
				return 1;
		}
	}

	private static void PrintUsage()
	{
		Console.WriteLine("Planetary Life Mod Manager");
		Console.WriteLine("  status                          show game/patch status");
		Console.WriteLine("  patch                           apply the reversible IL patch");
		Console.WriteLine("  unpatch                         restore the original game DLL");
		Console.WriteLine("  launch                          patch (once) and start the game");
		Console.WriteLine("  mods                            list installed mods");
		Console.WriteLine("  mods enable|disable <id>        toggle a mod in modloader.cfg");
		Console.WriteLine("  store list                      list GitHub releases of the fixed mod shop");
		Console.WriteLine("  store install <tag>             download and install a release");
		Console.WriteLine("  --game-dir PATH                 game folder (default: Steam path)");
	}

	// ------------------------------------------------------------------ status

	private static void PrintStatus(string gameDir, string dataDir, string exePath)
	{
		Console.WriteLine("game dir : " + gameDir + "  (exists: " + Directory.Exists(gameDir) + ")");
		Console.WriteLine("data dir : " + dataDir + "  (exists: " + Directory.Exists(dataDir) + ")");
		Console.WriteLine("game exe : " + exePath + "  (exists: " + File.Exists(exePath) + ")");
		bool backup = File.Exists(Path.Combine(dataDir, "PlanetaryLife.dll.orig"));
		bool loader = File.Exists(Path.Combine(dataDir, "PlanetaryLifeModLoader.dll"));
		Console.WriteLine("patched  : " + (backup && loader ? "yes (backup present, loader present)" : "no"));
	}

	// ------------------------------------------------------------------ mods

	private static int ModsCommand(string[] args)
	{
		string userMods = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Godot", "app_userdata", "Planetary Life", "mods");
		if (args.Length >= 2 && (args[0] == "enable" || args[0] == "disable"))
		{
			bool enable = args[0] == "enable";
			SetModEnabled(userMods, args[1], enable);
			Console.WriteLine("ok: " + (enable ? "enabled" : "disabled") + " " + args[1] + " (takes effect on next game start for an already-loaded mod)");
			return 0;
		}
		List<ModEntry> mods = ListMods(userMods);
		HashSet<string> disabled = ReadDisabled(userMods);
		Console.WriteLine("Mods in " + userMods + ":");
		if (mods.Count == 0)
		{
			Console.WriteLine("  (none)");
		}
		foreach (ModEntry m in mods)
		{
			string state = disabled.Contains(m.Id) ? "disabled" : "enabled";
			Console.WriteLine($"  [{state}] {m.Id}  v{m.Version}  {m.Name}");
		}
		return 0;
	}

	private sealed class ModEntry
	{
		public string Id = "";
		public string Name = "";
		public string Version = "";
	}

	private static List<ModEntry> ListMods(string userMods)
	{
		var list = new List<ModEntry>();
		if (!Directory.Exists(userMods))
		{
			return list;
		}
		foreach (string dir in Directory.GetDirectories(userMods))
		{
			string manifest = Path.Combine(dir, "mod.json");
			if (!File.Exists(manifest))
			{
				continue;
			}
			try
			{
				using JsonDocument doc = JsonDocument.Parse(File.ReadAllText(manifest));
				JsonElement root = doc.RootElement;
				list.Add(new ModEntry
				{
					Id = root.TryGetProperty("id", out JsonElement i) ? i.GetString() ?? "" : "",
					Name = ReadModText(root, "name"),
					Version = root.TryGetProperty("version", out JsonElement v) ? v.GetString() ?? "" : ""
				});
			}
			catch
			{
				// skip broken mod.json
			}
		}
		return list.OrderBy(m => m.Id, StringComparer.OrdinalIgnoreCase).ToList();
	}

	private static string ReadModText(JsonElement root, string field)
	{
		if (!root.TryGetProperty(field, out JsonElement value))
		{
			return "";
		}
		if (value.ValueKind == JsonValueKind.String)
		{
			return value.GetString() ?? "";
		}
		if (value.ValueKind == JsonValueKind.Object)
		{
			if (value.TryGetProperty("en", out JsonElement english) && english.ValueKind == JsonValueKind.String)
			{
				return english.GetString() ?? "";
			}
			foreach (JsonProperty property in value.EnumerateObject())
			{
				if (property.Value.ValueKind == JsonValueKind.String)
				{
					return property.Value.GetString() ?? "";
				}
			}
		}
		return "";
	}

	private static HashSet<string> ReadDisabled(string userMods)
	{
		var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		string cfg = Path.Combine(userMods, "modloader.cfg");
		if (!File.Exists(cfg))
		{
			return set;
		}
		foreach (string line in File.ReadAllLines(cfg))
		{
			string trimmed = line.Trim();
			if (trimmed.StartsWith("disabled=", StringComparison.OrdinalIgnoreCase))
			{
				string value = trimmed.Substring("disabled=".Length).Trim().Trim('"', '\'');
				foreach (string id in value.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
				{
					set.Add(id);
				}
			}
		}
		return set;
	}

	private static void SetModEnabled(string userMods, string id, bool enabled)
	{
		Directory.CreateDirectory(userMods);
		string cfg = Path.Combine(userMods, "modloader.cfg");
		HashSet<string> disabled = ReadDisabled(userMods);
		if (enabled)
		{
			disabled.Remove(id);
		}
		else
		{
			disabled.Add(id);
		}
		var lines = new List<string> { "[loader]", "disabled=\"" + string.Join(",", disabled.OrderBy(x => x, StringComparer.OrdinalIgnoreCase)) + "\"" };
		File.WriteAllLines(cfg, lines);
	}

	// ------------------------------------------------------------------ store

	private static int StoreCommand(string[] args)
	{
		if (args.Length < 1)
		{
			Console.WriteLine("usage: store list | store install <tag>");
			return 1;
		}
		string sub = args[0];
		var client = new StoreClient();
		if (sub == "list")
		{
			List<ReleaseInfo> releases = client.ListReleases(StoreRepo);
			Console.WriteLine("Releases for " + StoreRepo + ":");
			if (releases.Count == 0)
			{
				Console.WriteLine("  (no releases with a .zip asset)");
			}
			foreach (ReleaseInfo r in releases)
			{
				Console.WriteLine($"  {r.Tag,-20} {r.Name,-30} {FormatSize(r.AssetSize),8}  {r.AssetName}");
			}
			return 0;
		}
		if (sub == "install")
		{
			if (args.Length < 2)
			{
				Console.WriteLine("usage: store install <tag>");
				return 1;
			}
			string tag = args[1];
			List<ReleaseInfo> releases = client.ListReleases(StoreRepo);
			ReleaseInfo? release = client.FindRelease(releases, tag);
			if (release == null)
			{
				Console.WriteLine("error: release '" + tag + "' not found (or has no .zip asset)");
				return 1;
			}
			Console.WriteLine("downloading " + release.AssetName + " (" + FormatSize(release.AssetSize) + ")...");
			byte[] body = client.Download(release.AssetUrl);
			string userMods = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Godot", "app_userdata", "Planetary Life", "mods");
			string? installed = StoreClient.InstallZip(body, userMods);
			if (installed == null)
			{
				Console.WriteLine("error: archive has no valid mod.json");
				return 1;
			}
			Console.WriteLine("ok: installed to " + installed);
			return 0;
		}
		Console.WriteLine("unknown store subcommand: " + sub);
		return 1;
	}

	private static string NormalizeRepo(string repo)
	{
		if (repo.StartsWith("https://github.com/", StringComparison.OrdinalIgnoreCase))
		{
			repo = repo.Substring("https://github.com/".Length).TrimEnd('/');
		}
		return repo;
	}

	private static string FormatSize(long bytes)
	{
		if (bytes < 1024)
		{
			return bytes + " B";
		}
		if (bytes < 1024 * 1024)
		{
			return (bytes / 1024) + " KB";
		}
		return (bytes / (1024 * 1024)) + " MB";
	}

	private static string? GetOption(string[] args, string name)
	{
		for (int i = 0; i < args.Length - 1; i++)
		{
			if (args[i] == name)
			{
				return args[i + 1];
			}
		}
		return null;
	}

	private static void Dump(string dataDir)
	{
		using var asm = Mono.Cecil.AssemblyDefinition.ReadAssembly(Path.Combine(dataDir, "PlanetaryLife.dll"));
		Console.WriteLine("assembly references:");
		foreach (var r in asm.MainModule.AssemblyReferences)
		{
			Console.WriteLine("  " + r.Name + " v" + r.Version + " token=" + (r.PublicKeyToken.Length == 0 ? "(none)" : BitConverter.ToString(r.PublicKeyToken)));
		}
		var universe = asm.MainModule.Types.First(t => t.Name == "Universe");
		var ready = universe.Methods.First(m => m.Name == "_Ready");
		Console.WriteLine("Universe._Ready IL:");
		foreach (var ins in ready.Body.Instructions)
		{
			Console.WriteLine("  " + ins.Offset.ToString("X4") + "  " + ins.OpCode + "  " + ins.Operand);
		}
	}
}
