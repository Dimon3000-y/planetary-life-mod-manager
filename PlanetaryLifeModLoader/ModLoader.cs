using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.Loader;
using Godot;

namespace PlanetaryLife.Modding;

/// <summary>Where the game currently is, so hot-loaded mods receive the right lifecycle callbacks.</summary>
public enum LoadPhase
{
	None,
	Menu,
	Game
}

/// <summary>
/// Planetary Life mod loader.
/// Entry points in the game: Universe._Ready() (Initialize / OnResourcesLoaded), Main.cs (menu and game events), MainMenu.cs (version label).
/// </summary>
public static class ModLoader
{
	public const int ApiVersion = 1;
	public const string LoaderVersion = "1.1.2";

	/// <summary>Identifies this assembly load in the log (debugging double-init).</summary>
	public static readonly string InstanceId = Guid.NewGuid().ToString("N").Substring(0, 8);

	private static readonly List<ModInfo> _mods = new List<ModInfo>();
	private static readonly List<string> _searchDirectories = new List<string>();
	private static readonly List<ModProblem> _problems = new List<ModProblem>();
	private static HashSet<string> _disabledIds = new HashSet<string>();
	private static readonly Stopwatch _frameClock = new Stopwatch();
	private static bool _initialized;
	private static bool _resourcesLoaded;
	private static bool _hooksInstalled;
	private static bool _shutdown;
	private static double _lastFrameSeconds;
	private static LoadPhase _phase;
	private static bool _gameStartedOnce;
	private static double _scanTimer;
	private static readonly HashSet<string> _removedReported = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

	public static IReadOnlyList<ModInfo> Mods => _mods;
	public static IReadOnlyList<string> SearchDirectories => _searchDirectories;
	public static IReadOnlyList<ModProblem> Problems => _problems;
	public static bool Initialized => _initialized;
	public static bool Enabled { get; private set; } = true;
	public static LoadPhase Phase => _phase;

	/// <summary>The mods folder under user:// (created automatically).</summary>
	public static string UserModsDirectory => ProjectSettings.GlobalizePath("user://mods");
	public static int LoadedCount => _mods.Count(m => m.State == ModState.Loaded);
	public static int FailedCount => _mods.Count(m => m.State == ModState.Failed);

	/// <summary>Registers a content type usable from mod.json ("content": [{"type": ..., "path": ...}]).</summary>
	public static void RegisterContentLoader(string type, Action<ModContext, string> loader)
	{
		ModContent.Loaders[type] = (context, directory) => loader(context, directory);
	}

	public static ModInfo? GetMod(string id) => _mods.FirstOrDefault(m => m.Id == id);

	/// <summary>Short label for the main menu, e.g. " | Mods: 3".</summary>
	public static string GetVersionSuffix()
	{
		if (!_initialized || !Enabled || _mods.Count == 0)
		{
			return "";
		}
		string suffix = " | Mods: " + LoadedCount;
		if (FailedCount > 0)
		{
			suffix += $" ({FailedCount} failed)";
		}
		return suffix;
	}

	// ---------------------------------------------------------------- Phase 1: before the game's resources are loaded

	public static void Initialize(Node host)
	{
		if (_initialized)
		{
			return;
		}
		_initialized = true;
		try
		{
			InitializeInternal();
		}
		catch (Exception ex)
		{
			Err("Fatal loader error, mods are disabled: " + ex);
			Enabled = false;
		}
	}

	private static void InitializeInternal()
	{
		HashSet<string> cmdline = new HashSet<string>(OS.GetCmdlineArgs().Concat(OS.GetCmdlineUserArgs()));
		if (cmdline.Contains("--no-mods"))
		{
			Enabled = false;
			Info("Mods are disabled by the --no-mods switch");
			return;
		}
		Ui.ModLoaderStrings.Register();
		Info($"Mod loader v{LoaderVersion} (API {ApiVersion}), game v{Global.GameVersion}, instance {InstanceId}");
		AssemblyLoadContext? loadContext = AssemblyLoadContext.GetLoadContext(typeof(ModLoader).Assembly);
		Info($"Runtime: {System.Runtime.InteropServices.RuntimeInformation.FrameworkDescription}, load context: {(loadContext == null ? "null" : (loadContext == AssemblyLoadContext.Default ? "Default" : "custom '" + loadContext.Name + "'"))}");

		string userMods = ProjectSettings.GlobalizePath("user://mods");
		DirAccess.MakeDirRecursiveAbsolute(userMods);
		foreach (string arg in cmdline)
		{
			if (arg.StartsWith("--mods-dir="))
			{
				AddSearchDirectory(arg.Substring("--mods-dir=".Length));
			}
		}
		AddSearchDirectory(Path.Combine(OS.GetExecutablePath().GetBaseDir(), "mods"));
		AddSearchDirectory(userMods);

		HashSet<string> disabled = ReadDisabledList();
		_disabledIds = new HashSet<string>(disabled);
		Discover(disabled);
		Resolve();
		foreach (ModInfo mod in _mods.Where(m => m.State == ModState.Discovered).ToList())
		{
			LoadMod(mod);
		}
		InstallHooks();
		Info($"Done: {LoadedCount} loaded, {FailedCount} failed, {_mods.Count} found in total");
	}

	private static void AddSearchDirectory(string path)
	{
		try
		{
			string full = Path.GetFullPath(path);
			if (!_searchDirectories.Contains(full, StringComparer.OrdinalIgnoreCase) && Directory.Exists(full))
			{
				_searchDirectories.Add(full);
			}
		}
		catch (Exception ex)
		{
			Err($"Invalid mods folder '{path}': {ex.Message}");
		}
	}

	private static string ConfigPath => "user://mods/modloader.cfg";

	private static HashSet<string> ReadDisabledList()
	{
		ConfigFile config = new ConfigFile();
		HashSet<string> result = new HashSet<string>();
		if (config.Load(ConfigPath) == Error.Ok)
		{
			string raw = (string)config.GetValue("loader", "disabled", "");
			foreach (string id in raw.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
			{
				result.Add(id);
			}
		}
		return result;
	}

	/// <summary>Enables/disables a mod; the change takes effect after the game restarts.</summary>
	public static void SetEnabled(string id, bool enabled)
	{
		HashSet<string> disabled = ReadDisabledList();
		if (enabled)
		{
			disabled.Remove(id);
		}
		else
		{
			disabled.Add(id);
		}
		ConfigFile config = new ConfigFile();
		config.Load(ConfigPath);
		config.SetValue("loader", "disabled", string.Join(",", disabled.OrderBy(x => x)));
		config.Save(ConfigPath);
		_disabledIds = disabled;
		ModInfo? mod = GetMod(id);
		if (mod == null)
		{
			return;
		}
		if (enabled)
		{
			TryEnableLive(mod);
			return;
		}
		if (mod.State == ModState.Loaded)
		{
			Info($"Mod '{id}' is disabled in the config but keeps running: a loaded mod cannot be unloaded without restarting the game");
		}
	}

	/// <summary>Whether the mod is enabled in modloader.cfg (may differ from the current state until restart).</summary>
	public static bool IsEnabled(string id) => !_disabledIds.Contains(id);

	/// <summary>Whether the config differs from what was loaded in this launch.</summary>
	public static bool HasPendingChanges => _mods.Any(m => IsEnabled(m.Id) != m.EnabledAtStart);

	/// <summary>Mods that list the given mod as a required dependency.</summary>
	public static IEnumerable<ModInfo> GetDependents(string id) =>
		_mods.Where(m => m.Manifest.Dependencies.Any(d => d.Id == id && !d.Optional));

	private static void Discover(HashSet<string> disabled)
	{
		foreach (string root in _searchDirectories)
		{
			Info("Scanning for mods: " + root);
			foreach (string directory in Directory.GetDirectories(root).OrderBy(d => d, StringComparer.OrdinalIgnoreCase))
			{
				string manifestPath = Path.Combine(directory, "mod.json");
				if (!File.Exists(manifestPath))
				{
					continue;
				}
				string folderName = Path.GetFileName(directory);
				if (!ModManifest.TryParse(File.ReadAllText(manifestPath), out ModManifest? manifest, out string error) || manifest == null)
				{
					Err($"{folderName}: {error}");
					_problems.Add(new ModProblem(folderName, directory, error));
					continue;
				}
				ModInfo info = new ModInfo(manifest, directory) { EnabledAtStart = !disabled.Contains(manifest.Id) };
				ModInfo? duplicate = _mods.FirstOrDefault(m => m.Id == manifest.Id);
				if (duplicate != null)
				{
					if (manifest.Version > duplicate.Manifest.Version)
					{
						Info($"Mod '{manifest.Id}' found twice, using the newer version {manifest.Version}");
						_mods.Remove(duplicate);
					}
					else
					{
						Info($"Mod '{manifest.Id}' found twice, skipping the duplicate in {directory}");
						continue;
					}
				}
				if (disabled.Contains(manifest.Id))
				{
					info.State = ModState.Disabled;
					Info($"Mod '{manifest.Id}' is disabled in modloader.cfg");
				}
				_mods.Add(info);
			}
		}
	}

	/// <summary>Validates API/dependencies and sorts mods into load order.</summary>
	private static void Resolve()
	{
		foreach (ModInfo mod in _mods.Where(m => m.State == ModState.Discovered))
		{
			if (mod.Manifest.ApiVersion > ApiVersion)
			{
				mod.Fail($"requires API {mod.Manifest.ApiVersion}, the loader supports {ApiVersion}");
			}
			else if (mod.Manifest.GameVersion != null && mod.Manifest.GameVersion != "*" && mod.Manifest.GameVersion != Global.GameVersion)
			{
				if (mod.Manifest.StrictGameVersion)
				{
					mod.Fail($"mod is for game v{mod.Manifest.GameVersion}, installed version is v{Global.GameVersion}");
				}
				else
				{
					Info($"Mod '{mod.Id}' was built for game v{mod.Manifest.GameVersion}, installed version is v{Global.GameVersion} (problems are possible)");
				}
			}
		}
		bool changed = true;
		while (changed)
		{
			changed = false;
			foreach (ModInfo mod in _mods.Where(m => m.State == ModState.Discovered).ToList())
			{
				foreach (ModDependency dep in mod.Manifest.Dependencies)
				{
					ModInfo? target = GetMod(dep.Id);
					bool available = target != null && target.State == ModState.Discovered;
					if (!available)
					{
						if (!dep.Optional)
						{
							mod.Fail($"dependency '{dep.Id}' not found" + (target != null ? $" (state: {target.State})" : ""));
							changed = true;
							break;
						}
					}
					else if (dep.MinVersion != null && target!.Manifest.Version < dep.MinVersion)
					{
						if (!dep.Optional)
						{
							mod.Fail($"requires '{dep.Id}' version {dep.MinVersion} or newer, found {target.Manifest.Version}");
							changed = true;
							break;
						}
					}
				}
			}
		}
		// Topological sort (Kahn's algorithm); ties are broken by id for determinism.
		List<ModInfo> pending = _mods.Where(m => m.State == ModState.Discovered).ToList();
		List<ModInfo> ordered = new List<ModInfo>();
		while (pending.Count > 0)
		{
			ModInfo? next = pending
				.Where(m => PredecessorIds(m).All(id => pending.All(p => p.Id != id)))
				.OrderBy(m => m.Id, StringComparer.Ordinal)
				.FirstOrDefault();
			if (next == null)
			{
				foreach (ModInfo cyc in pending)
				{
					cyc.Fail("circular dependency between mods: " + string.Join(", ", pending.Select(p => p.Id)));
				}
				break;
			}
			pending.Remove(next);
			ordered.Add(next);
		}
		List<ModInfo> rest = _mods.Where(m => m.State != ModState.Discovered).ToList();
		_mods.Clear();
		_mods.AddRange(ordered);
		_mods.AddRange(rest);
		foreach (ModInfo failed in rest.Where(m => m.State == ModState.Failed))
		{
			Err($"Mod '{failed.Id}' will not be loaded: {failed.Error}");
		}
	}

	private static IEnumerable<string> PredecessorIds(ModInfo mod)
	{
		foreach (ModDependency dep in mod.Manifest.Dependencies)
		{
			yield return dep.Id;
		}
		foreach (string id in mod.Manifest.LoadAfter)
		{
			yield return id;
		}
	}

	private static void LoadMod(ModInfo mod)
	{
		mod.Context = new ModContext(mod);
		try
		{
			foreach (ModDependency dep in mod.Manifest.Dependencies.Where(d => !d.Optional))
			{
				ModInfo? target = GetMod(dep.Id);
				if (target == null || target.State != ModState.Loaded)
				{
					throw new InvalidOperationException($"dependency '{dep.Id}' is not loaded");
				}
			}
			foreach (string pack in mod.Manifest.Packs)
			{
				string? path = ModManifest.ResolveInside(mod.Directory, pack);
				if (path == null || !File.Exists(path))
				{
					throw new FileNotFoundException("pack not found: " + pack);
				}
				if (!ProjectSettings.LoadResourcePack(path, mod.Manifest.OverrideGameFiles))
				{
					throw new InvalidOperationException("Godot could not mount the pack: " + pack);
				}
				mod.Context.LogInfo("Mounted pack " + pack + (mod.Manifest.OverrideGameFiles ? " (replacing game files)" : ""));
			}
			AssemblyLoadContext context = AssemblyLoadContext.GetLoadContext(typeof(ModLoader).Assembly) ?? AssemblyLoadContext.Default;
			EnsureResolver(context, mod.Directory);
			foreach (string assemblyName in mod.Manifest.Assemblies)
			{
				string? path = ModManifest.ResolveInside(mod.Directory, assemblyName);
				if (path == null || !File.Exists(path))
				{
					throw new FileNotFoundException("assembly not found: " + assemblyName);
				}
				string simpleName = AssemblyName.GetAssemblyName(path).Name ?? assemblyName;
				Assembly? existing = AppDomain.CurrentDomain.GetAssemblies().FirstOrDefault(a => string.Equals(a.GetName().Name, simpleName, StringComparison.OrdinalIgnoreCase));
				if (existing != null)
				{
					throw new InvalidOperationException($"an assembly named '{simpleName}' is already loaded (by the game or another mod); give the mod assembly a unique AssemblyName");
				}
				Assembly assembly = context.LoadFromAssemblyPath(path);
				mod.Assemblies.Add(assembly);
				foreach (Type type in FindModTypes(assembly, mod.Manifest.EntryPoint))
				{
					Mod instance = (Mod)(Activator.CreateInstance(type) ?? throw new InvalidOperationException("failed to create " + type.FullName));
					instance.Context = mod.Context;
					mod.Instances.Add(instance);
				}
			}
			if (mod.Manifest.Assemblies.Count > 0 && mod.Instances.Count == 0)
			{
				throw new InvalidOperationException("no class inheriting PlanetaryLife.Modding.Mod was found in the assemblies");
			}
			mod.State = ModState.Loaded;
			mod.Context.LogInfo($"v{mod.Manifest.Version} loaded ({mod.Instances.Count} class(es))");
			foreach (Mod instance in mod.Instances.ToList())
			{
				if (!SafeCall(mod, instance, nameof(Mod.OnLoad), () => instance.OnLoad()))
				{
					mod.Fail($"{instance.GetType().Name}.OnLoad threw an exception");
					mod.Instances.Clear();
					Err($"Mod '{mod.Id}' was disabled because of an error in OnLoad (packs are already mounted and cannot be unmounted)");
					return;
				}
			}
		}
		catch (Exception ex)
		{
			mod.Fail(ex is TargetInvocationException tie && tie.InnerException != null ? tie.InnerException.Message : ex.Message);
			Err($"Mod '{mod.Id}' failed to load: {ex}");
		}
	}

	private static readonly List<string> _resolverDirectories = new List<string>();
	private static bool _resolverInstalled;

	private static void EnsureResolver(AssemblyLoadContext context, string modDirectory)
	{
		_resolverDirectories.Add(modDirectory);
		if (_resolverInstalled)
		{
			return;
		}
		_resolverInstalled = true;
		// Fires only when the default lookup fails to find an assembly: lets mods load their own helper DLLs.
		context.Resolving += (_, name) =>
		{
			foreach (string directory in _resolverDirectories)
			{
				string candidate = Path.Combine(directory, name.Name + ".dll");
				if (File.Exists(candidate))
				{
					return context.LoadFromAssemblyPath(candidate);
				}
			}
			return null;
		};
	}

	private static IEnumerable<Type> FindModTypes(Assembly assembly, string? entryPoint)
	{
		Type[] types;
		try
		{
			types = assembly.GetTypes();
		}
		catch (ReflectionTypeLoadException ex)
		{
			types = ex.Types.Where(t => t != null).Cast<Type>().ToArray();
			Err($"Some types of assembly {assembly.GetName().Name} failed to load: {ex.LoaderExceptions.FirstOrDefault()?.Message}");
		}
		IEnumerable<Type> candidates = types.Where(t => typeof(Mod).IsAssignableFrom(t) && !t.IsAbstract && t.IsPublic);
		if (!string.IsNullOrEmpty(entryPoint))
		{
			candidates = candidates.Where(t => t.FullName == entryPoint);
		}
		return candidates.ToList();
	}

	// ---------------------------------------------------------------- Phase 2: the game's resources are loaded

	public static void OnResourcesLoaded()
	{
		if (!_initialized || !Enabled || _resourcesLoaded)
		{
			return;
		}
		_resourcesLoaded = true;
		try
		{
			foreach (ModInfo mod in _mods.Where(m => m.State == ModState.Loaded))
			{
				foreach (ModContentEntry entry in ModContent.EnumerateEntries(mod).ToList())
				{
					try
					{
						ModContent.LoadEntry(mod.Context, entry);
					}
					catch (Exception ex)
					{
						mod.Context.LogError($"Content '{entry.Type}' ({entry.Path}): {ex}");
					}
				}
				foreach (string translation in EnumerateTranslations(mod).ToList())
				{
					try
					{
						LoadTranslations(mod, translation);
					}
					catch (Exception ex)
					{
						mod.Context.LogError($"Translations '{translation}': {ex}");
					}
				}
			}
			ForEachInstance(nameof(Mod.OnResourcesLoaded), m => m.OnResourcesLoaded());
		}
		catch (Exception ex)
		{
			Err("Error in OnResourcesLoaded: " + ex);
		}
	}

	/// <summary>Explicit "translations" paths plus the translations/ folder found by convention.</summary>
	private static IEnumerable<string> EnumerateTranslations(ModInfo mod)
	{
		foreach (string path in mod.Manifest.Translations)
		{
			yield return path;
		}
		string? conventional = ModManifest.ResolveInside(mod.Directory, "translations");
		if (conventional != null && Directory.Exists(conventional)
			&& !mod.Manifest.Translations.Any(t => string.Equals(ModManifest.ResolveInside(mod.Directory, t)?.TrimEnd('/', '\\'), conventional.TrimEnd('/', '\\'), StringComparison.OrdinalIgnoreCase)))
		{
			yield return "translations";
		}
	}

	private static void LoadTranslationFile(ModInfo mod, string file)
	{
		if (file.EndsWith(".json", StringComparison.OrdinalIgnoreCase))
		{
			ModContent.LoadTranslationJson(mod.Context, file);
		}
		else
		{
			ModContent.LoadTranslationCsv(mod.Context, file);
		}
	}

	private static void LoadTranslations(ModInfo mod, string relativePath)
	{
		string? path = ModManifest.ResolveInside(mod.Directory, relativePath);
		if (path == null)
		{
			mod.Context.LogError("Invalid translations path: " + relativePath);
			return;
		}
		if (Directory.Exists(path))
		{
			foreach (string file in Directory.GetFiles(path).Where(f => f.EndsWith(".csv", StringComparison.OrdinalIgnoreCase) || f.EndsWith(".json", StringComparison.OrdinalIgnoreCase)).OrderBy(f => f, StringComparer.Ordinal))
			{
				LoadTranslationFile(mod, file);
			}
		}
		else if (File.Exists(path))
		{
			LoadTranslationFile(mod, path);
		}
		else
		{
			mod.Context.LogError("Translations file not found: " + relativePath);
		}
	}

	// ---------------------------------------------------------------- Game events (raised from Main.cs)

	public static void RaiseMainMenuReady()
	{
		_phase = LoadPhase.Menu;
		Raise(nameof(Mod.OnMainMenuReady), m => m.OnMainMenuReady());
	}

	public static void RaiseGameStarted()
	{
		_gameStartedOnce = true;
		_phase = LoadPhase.Game;
		Raise(nameof(Mod.OnGameStarted), m => m.OnGameStarted());
	}

	public static void RaiseReturnedToMenu()
	{
		// StartMenu() also runs for the very first menu; never report "returned" before a game started.
		if (!_gameStartedOnce)
		{
			_phase = LoadPhase.Menu;
			return;
		}
		_phase = LoadPhase.Menu;
		Raise(nameof(Mod.OnReturnedToMenu), m => m.OnReturnedToMenu());
	}

	private static void Raise(string name, Action<Mod> call)
	{
		if (_initialized && Enabled)
		{
			ForEachInstance(name, call);
		}
	}

	private static void ForEachInstance(string eventName, Action<Mod> call)
	{
		foreach (ModInfo mod in _mods.Where(m => m.State == ModState.Loaded).ToList())
		{
			foreach (Mod instance in mod.Instances.ToList())
			{
				SafeCall(mod, instance, eventName, () => call(instance));
			}
		}
	}

	private static bool SafeCall(ModInfo mod, Mod instance, string what, Action action)
	{
		try
		{
			action();
			return true;
		}
		catch (Exception ex)
		{
			Err($"Mod '{mod.Id}' ({instance.GetType().Name}.{what}) threw an exception: {ex}");
			return false;
		}
	}

	// ---------------------------------------------------------------- Update and shutdown

	private static void InstallHooks()
	{
		if (_hooksInstalled || Engine.GetMainLoop() is not SceneTree tree)
		{
			return;
		}
		_hooksInstalled = true;
		_frameClock.Start();
		_lastFrameSeconds = 0;
		tree.ProcessFrame += OnProcessFrame;
		tree.Root.TreeExiting += Shutdown;
	}

	private static void OnProcessFrame()
	{
		double now = _frameClock.Elapsed.TotalSeconds;
		double delta = now - _lastFrameSeconds;
		_lastFrameSeconds = now;
		TickScan(delta);
		foreach (ModInfo mod in _mods)
		{
			if (mod.State != ModState.Loaded || mod.UpdateFaulted)
			{
				continue;
			}
			foreach (Mod instance in mod.Instances)
			{
				try
				{
					instance.OnUpdate(delta);
				}
				catch (Exception ex)
				{
					mod.UpdateFaulted = true;
					Err($"Mod '{mod.Id}' ({instance.GetType().Name}.OnUpdate) threw an exception; updates for this mod are disabled until restart: {ex}");
					break;
				}
			}
		}
	}

	// ---------------------------------------------------------------- Hot reload: mods dropped in at runtime

	/// <summary>Interval between mods-folder scans, in seconds.</summary>
	private const double ScanInterval = 2.0;

	private static void TickScan(double delta)
	{
		_scanTimer += delta;
		if (_scanTimer < ScanInterval)
		{
			return;
		}
		_scanTimer = 0;
		Rescan();
	}

	/// <summary>
	/// Looks for new mod folders in every search directory and loads them without restarting the game.
	/// Safe to call from the menu or from a running game. A removed mod folder is reported; a mod that is
	/// already loaded cannot be fully unloaded until the game restarts (its DLL stays in memory).
	/// </summary>
	public static void Rescan()
	{
		if (!_initialized || !Enabled)
		{
			return;
		}
		try
		{
			RescanInternal();
		}
		catch (Exception ex)
		{
			Err("Rescan failed: " + ex);
		}
	}

	private static void RescanInternal()
	{
		int changes = 0;
		foreach (string root in _searchDirectories)
		{
			if (!Directory.Exists(root))
			{
				continue;
			}
			foreach (string directory in Directory.GetDirectories(root).OrderBy(d => d, StringComparer.OrdinalIgnoreCase))
			{
				if (IsKnownDirectory(directory))
				{
					continue;
				}
				changes += RescanDirectory(directory);
			}
		}
		foreach (ModInfo mod in _mods.ToList())
		{
			if (Directory.Exists(mod.Directory))
			{
				continue;
			}
			if (mod.State == ModState.Loaded)
			{
				if (_removedReported.Add(mod.Directory))
				{
					Info($"Mod '{mod.Id}' folder was removed; it keeps working until the game restarts");
				}
			}
			else
			{
				_mods.Remove(mod);
				changes++;
			}
		}
		foreach (ModProblem problem in _problems.ToList())
		{
			if (!Directory.Exists(problem.Directory))
			{
				_problems.Remove(problem);
			}
		}
		if (changes > 0)
		{
			Info($"Rescan: {changes} change(s), {LoadedCount} mod(s) active in this session");
		}
	}

	private static bool IsKnownDirectory(string directory)
	{
		string full = Path.GetFullPath(directory);
		return _mods.Any(m => string.Equals(Path.GetFullPath(m.Directory), full, StringComparison.OrdinalIgnoreCase))
			|| _problems.Any(p => string.Equals(Path.GetFullPath(p.Directory), full, StringComparison.OrdinalIgnoreCase));
	}

	private static int RescanDirectory(string directory)
	{
		string manifestPath = Path.Combine(directory, "mod.json");
		if (!File.Exists(manifestPath))
		{
			return 0;
		}
		string folderName = Path.GetFileName(directory);
		if (!ModManifest.TryParse(File.ReadAllText(manifestPath), out ModManifest? manifest, out string error) || manifest == null)
		{
			_problems.Add(new ModProblem(folderName, directory, error));
			Err($"{folderName}: {error}");
			return 1;
		}
		if (GetMod(manifest.Id) != null)
		{
			Info($"New folder '{folderName}' skipped: mod '{manifest.Id}' is already registered (restart the game to replace a version)");
			return 0;
		}
		ModInfo info = new ModInfo(manifest, directory) { EnabledAtStart = IsEnabled(manifest.Id) };
		_mods.Add(info);
		if (!IsEnabled(manifest.Id))
		{
			info.State = ModState.Disabled;
			Info($"Found mod '{manifest.Id}' ({folderName}): disabled in modloader.cfg");
			return 1;
		}
		if (!ValidateManifest(info) || !CheckDependencies(info))
		{
			return 1;
		}
		LoadMod(info);
		if (info.State != ModState.Loaded)
		{
			return 1;
		}
		info.EnabledAtStart = true;
		if (_resourcesLoaded)
		{
			LoadContentFor(info);
		}
		Info($"Hot-loaded mod '{info.Id}' v{info.Manifest.Version} from {folderName}");
		return 1;
	}

	/// <summary>Tries to enable a mod right now instead of after a restart.</summary>
	private static void TryEnableLive(ModInfo mod)
	{
		if (mod.State != ModState.Disabled || !_resourcesLoaded)
		{
			return;
		}
		if (!ValidateManifest(mod) || !CheckDependencies(mod))
		{
			return;
		}
		mod.State = ModState.Discovered;
		LoadMod(mod);
		if (mod.State != ModState.Loaded)
		{
			return;
		}
		LoadContentFor(mod);
		mod.EnabledAtStart = true;
		Info($"Mod '{mod.Id}' enabled without restarting the game");
	}

	private static bool ValidateManifest(ModInfo mod)
	{
		if (mod.Manifest.ApiVersion > ApiVersion)
		{
			mod.Fail($"requires API {mod.Manifest.ApiVersion}, the loader supports {ApiVersion}");
			Err($"Mod '{mod.Id}' will not be loaded: {mod.Error}");
			return false;
		}
		if (mod.Manifest.GameVersion != null && mod.Manifest.GameVersion != "*" && mod.Manifest.GameVersion != Global.GameVersion)
		{
			if (mod.Manifest.StrictGameVersion)
			{
				mod.Fail($"mod is for game v{mod.Manifest.GameVersion}, installed version is v{Global.GameVersion}");
				Err($"Mod '{mod.Id}' will not be loaded: {mod.Error}");
				return false;
			}
			Info($"Mod '{mod.Id}' was built for game v{mod.Manifest.GameVersion}, installed version is v{Global.GameVersion} (problems are possible)");
		}
		return true;
	}

	private static bool CheckDependencies(ModInfo mod)
	{
		foreach (ModDependency dependency in mod.Manifest.Dependencies)
		{
			ModInfo? target = GetMod(dependency.Id);
			bool available = target != null && target.State == ModState.Loaded;
			if (!available)
			{
				if (!dependency.Optional)
				{
					mod.Fail($"dependency '{dependency.Id}' is not loaded");
					Err($"Mod '{mod.Id}' will not be loaded: {mod.Error}");
					return false;
				}
				continue;
			}
			if (dependency.MinVersion != null && target!.Manifest.Version < dependency.MinVersion && !dependency.Optional)
			{
				mod.Fail($"requires '{dependency.Id}' version {dependency.MinVersion} or newer, found {target.Manifest.Version}");
				Err($"Mod '{mod.Id}' will not be loaded: {mod.Error}");
				return false;
			}
		}
		return true;
	}

	/// <summary>Applies a mod's declarative content, translations and OnResourcesLoaded callback after the game's resources are ready.</summary>
	private static void LoadContentFor(ModInfo mod)
	{
		foreach (ModContentEntry entry in ModContent.EnumerateEntries(mod).ToList())
		{
			try
			{
				ModContent.LoadEntry(mod.Context, entry);
			}
			catch (Exception ex)
			{
				mod.Context.LogError($"Content '{entry.Type}' ({entry.Path}): {ex}");
			}
		}
		foreach (string translation in EnumerateTranslations(mod).ToList())
		{
			try
			{
				LoadTranslations(mod, translation);
			}
			catch (Exception ex)
			{
				mod.Context.LogError($"Translations '{translation}': {ex}");
			}
		}
		foreach (Mod instance in mod.Instances.ToList())
		{
			SafeCall(mod, instance, nameof(Mod.OnResourcesLoaded), () => instance.OnResourcesLoaded());
		}
		if (_phase == LoadPhase.Menu)
		{
			foreach (Mod instance in mod.Instances.ToList())
			{
				SafeCall(mod, instance, nameof(Mod.OnMainMenuReady), () => instance.OnMainMenuReady());
			}
		}
		else if (_phase == LoadPhase.Game)
		{
			foreach (Mod instance in mod.Instances.ToList())
			{
				SafeCall(mod, instance, nameof(Mod.OnGameStarted), () => instance.OnGameStarted());
			}
		}
	}

	private static void Shutdown()
	{
		if (_shutdown)
		{
			return;
		}
		_shutdown = true;
		ForEachInstance(nameof(Mod.OnShutdown), m => m.OnShutdown());
	}

	private static void Info(string message) => Global.Log(LogSeverity.INFO, "[ModLoader] " + message);

	private static void Err(string message) => Global.Log(LogSeverity.ERROR, "[ModLoader] " + message);
}
