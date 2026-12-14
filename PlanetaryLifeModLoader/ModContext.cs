using System;
using System.Collections.Generic;
using System.IO;
using Godot;

namespace PlanetaryLife.Modding;

/// <summary>Everything a mod receives from the loader. Available as Mod.Context.</summary>
public sealed class ModContext
{
	private readonly ModInfo _info;
	private ConfigFile? _config;

	public string Id => _info.Manifest.Id;
	public string Directory => _info.Directory;
	public System.Version Version => _info.Manifest.Version;
	public ModManifest Manifest => _info.Manifest;

	/// <summary>Mods known to the loader so far.</summary>
	public IReadOnlyList<ModInfo> AllMods => ModLoader.Mods;

	internal ModContext(ModInfo info)
	{
		_info = info;
	}

	public void LogInfo(string message) => Global.Log(LogSeverity.INFO, $"[mod:{Id}] {message}");

	public void LogWarning(string message) => Global.Log(LogSeverity.INFO, $"[mod:{Id}] WARNING: {message}");

	public void LogError(string message) => Global.Log(LogSeverity.ERROR, $"[mod:{Id}] {message}");

	/// <summary>Absolute path inside the mod folder. Escaping the folder is not allowed.</summary>
	public string GetPath(string relativePath)
	{
		return ModManifest.ResolveInside(Directory, relativePath)
			?? throw new ArgumentException("Path escapes the mod folder: " + relativePath);
	}

	public bool TryReadText(string relativePath, out string text)
	{
		text = "";
		string? full = ModManifest.ResolveInside(Directory, relativePath);
		if (full == null || !File.Exists(full))
		{
			return false;
		}
		text = File.ReadAllText(full);
		return true;
	}

	public bool IsModLoaded(string id)
	{
		foreach (ModInfo mod in ModLoader.Mods)
		{
			if (mod.Id == id && mod.State == ModState.Loaded)
			{
				return true;
			}
		}
		return false;
	}

	/// <summary>Adds or updates a translation string. locale: "en", "ru", "de", ...</summary>
	public void AddTranslation(string locale, string key, string value)
	{
		if (!_info.Translations.TryGetValue(locale, out Translation? translation))
		{
			translation = new Translation { Locale = locale };
			_info.Translations[locale] = translation;
			TranslationServer.AddTranslation(translation);
		}
		translation.AddMessage(key, value);
	}

	/// <summary>Adds a node to the root of the scene tree (safe to call from any callback).</summary>
	public void AddNodeToRoot(Node node)
	{
		if (Engine.GetMainLoop() is SceneTree tree)
		{
			tree.Root.CallDeferred(Node.MethodName.AddChild, node);
		}
	}

	/// <summary>
	/// Creates a game object from JSON text (same rules as JSON content). Errors are logged and null is returned.
	/// Example: Context.CreateFromJson&lt;CellComponentBase&gt;("{ \"Name\": \"X\", \"LifeExtra\": 3 }")
	/// </summary>
	public T? CreateFromJson<T>(string json) where T : class
	{
		try
		{
			using System.Text.Json.JsonDocument document = ModJson.Parse(json);
			if (ModJson.TryCreate(document.RootElement, Directory, out T? result, out List<string> errors, ModJson.ReservedKeys))
			{
				return result;
			}
			foreach (string error in errors)
			{
				LogError("JSON: " + error);
			}
		}
		catch (System.Text.Json.JsonException ex)
		{
			LogError("JSON: " + ModJson.Describe(ex));
		}
		return null;
	}

	/// <summary>Writes fields from JSON text into an existing object. Returns false on errors (they are logged).</summary>
	public bool ApplyJson(object target, string json)
	{
		try
		{
			using System.Text.Json.JsonDocument document = ModJson.Parse(json);
			if (ModJson.TryPopulate(target, document.RootElement, Directory, out List<string> errors, ModJson.ReservedKeys))
			{
				return true;
			}
			foreach (string error in errors)
			{
				LogError("JSON: " + error);
			}
		}
		catch (System.Text.Json.JsonException ex)
		{
			LogError("JSON: " + ModJson.Describe(ex));
		}
		return false;
	}

	/// <summary>Per-mod config file: user://mods/config/{id}.cfg</summary>
	public ConfigFile Config
	{
		get
		{
			if (_config == null)
			{
				_config = new ConfigFile();
				_config.Load(ConfigPath);
			}
			return _config;
		}
	}

	public void SaveConfig()
	{
		DirAccess.MakeDirRecursiveAbsolute(ProjectSettings.GlobalizePath("user://mods/config"));
		Config.Save(ConfigPath);
	}

	private string ConfigPath => "user://mods/config/" + Id + ".cfg";
}
