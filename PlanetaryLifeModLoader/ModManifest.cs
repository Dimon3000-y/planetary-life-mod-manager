using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Text.RegularExpressions;
using Godot;

namespace PlanetaryLife.Modding;

/// <summary>A dependency of one mod on another.</summary>
public sealed class ModDependency
{
	public string Id { get; set; } = "";
	public Version? MinVersion { get; set; }
	public bool Optional { get; set; }
}

/// <summary>A "content" entry from mod.json: a content type and the folder holding its .tres/.json files.</summary>
public sealed class ModContentEntry
{
	public string Type { get; set; } = "";
	public string Path { get; set; } = "";
}

/// <summary>A parsed mod.json.</summary>
public sealed class ModManifest
{
	private static readonly Regex IdRegex = new Regex("^[a-z0-9][a-z0-9_.\\-]{1,47}$", RegexOptions.Compiled);

	public string Id { get; private set; } = "";
	public string Name { get; private set; } = "";
	public Version Version { get; private set; } = new Version(1, 0, 0);
	public string Author { get; private set; } = "";
	public string Description { get; private set; } = "";
	private readonly Dictionary<string, string> _localizedNames = new Dictionary<string, string>();
	private readonly Dictionary<string, string> _localizedDescriptions = new Dictionary<string, string>();

	/// <summary>Name in the current game language, falling back to English and then the base name.</summary>
	public string LocalizedName => GetLocalizedName(TranslationServer.GetLocale());
	public string LocalizedDescription => GetLocalizedDescription(TranslationServer.GetLocale());

	public string GetLocalizedName(string? locale) => ResolveLocalized(_localizedNames, Name, locale);
	public string GetLocalizedDescription(string? locale) => ResolveLocalized(_localizedDescriptions, Description, locale);
	public int ApiVersion { get; private set; } = 1;
	public string? GameVersion { get; private set; }
	public bool StrictGameVersion { get; private set; }
	public bool OverrideGameFiles { get; private set; }
	public string? EntryPoint { get; private set; }
	public string? Icon { get; private set; }
	public List<ModDependency> Dependencies { get; } = new List<ModDependency>();
	public List<string> LoadAfter { get; } = new List<string>();
	public List<string> Assemblies { get; } = new List<string>();
	public List<string> Packs { get; } = new List<string>();
	public List<ModContentEntry> Content { get; } = new List<ModContentEntry>();
	public List<string> Translations { get; } = new List<string>();

	public static bool TryParse(string json, out ModManifest? manifest, out string error)
	{
		manifest = null;
		error = "";
		try
		{
			using JsonDocument doc = JsonDocument.Parse(json, new JsonDocumentOptions
			{
				CommentHandling = JsonCommentHandling.Skip,
				AllowTrailingCommas = true
			});
			JsonElement root = doc.RootElement;
			if (root.ValueKind != JsonValueKind.Object)
			{
				error = "mod.json: the root element must be an object";
				return false;
			}
			ModManifest m = new ModManifest();
			m.Id = GetString(root, "id") ?? "";
			if (!IdRegex.IsMatch(m.Id))
			{
				error = "mod.json: the 'id' field is required and must match ^[a-z0-9][a-z0-9_.-]{1,47}$";
				return false;
			}
			m.Name = ReadLocalized(root, "name", m.Id, m._localizedNames);
			m.Author = GetString(root, "author") ?? "";
			m.Description = ReadLocalized(root, "description", "", m._localizedDescriptions);
			ReadLocalizedAliases(root, new[] { "nameTranslations", "localizedNames", "names" }, m._localizedNames);
			ReadLocalizedAliases(root, new[] { "descriptionTranslations", "localizedDescriptions", "descriptions" }, m._localizedDescriptions);
			string? versionText = GetString(root, "version");
			if (versionText != null)
			{
				if (!TryParseVersion(versionText, out Version? parsed) || parsed == null)
				{
					error = "mod.json: invalid version '" + versionText + "'";
					return false;
				}
				m.Version = parsed;
			}
			if (root.TryGetProperty("apiVersion", out JsonElement api) && api.ValueKind == JsonValueKind.Number && api.TryGetInt32(out int apiValue))
			{
				m.ApiVersion = apiValue;
			}
			m.GameVersion = GetString(root, "gameVersion");
			m.StrictGameVersion = GetBool(root, "strictGameVersion");
			m.OverrideGameFiles = GetBool(root, "overrideGameFiles");
			m.EntryPoint = GetString(root, "entryPoint");
			m.Icon = GetString(root, "icon");
			ReadStringList(root, "loadAfter", m.LoadAfter);
			ReadStringList(root, "assemblies", m.Assemblies);
			ReadStringList(root, "packs", m.Packs);
			ReadStringList(root, "translations", m.Translations);
			if (root.TryGetProperty("dependencies", out JsonElement deps) && deps.ValueKind == JsonValueKind.Array)
			{
				foreach (JsonElement dep in deps.EnumerateArray())
				{
					ModDependency d = new ModDependency();
					if (dep.ValueKind == JsonValueKind.String)
					{
						d.Id = dep.GetString() ?? "";
					}
					else if (dep.ValueKind == JsonValueKind.Object)
					{
						d.Id = GetString(dep, "id") ?? "";
						d.Optional = GetBool(dep, "optional");
						string? min = GetString(dep, "minVersion");
						if (min != null && TryParseVersion(min, out Version? minVersion))
						{
							d.MinVersion = minVersion;
						}
					}
					if (d.Id.Length == 0)
					{
						error = "mod.json: a dependency without an 'id'";
						return false;
					}
					m.Dependencies.Add(d);
				}
			}
			if (root.TryGetProperty("content", out JsonElement content) && content.ValueKind == JsonValueKind.Array)
			{
				foreach (JsonElement entry in content.EnumerateArray())
				{
					string? type = GetString(entry, "type");
					string? path = GetString(entry, "path");
					if (string.IsNullOrWhiteSpace(type) || string.IsNullOrWhiteSpace(path))
					{
						error = "mod.json: a 'content' entry requires 'type' and 'path'";
						return false;
					}
					m.Content.Add(new ModContentEntry { Type = type, Path = path });
				}
			}
			manifest = m;
			return true;
		}
		catch (JsonException ex)
		{
			error = "mod.json: JSON error: " + ex.Message;
			return false;
		}
	}

	public static bool TryParseVersion(string text, out Version? version)
	{
		text = text.Trim();
		if (!text.Contains('.'))
		{
			text += ".0";
		}
		return Version.TryParse(text, out version);
	}

	private static string? GetString(JsonElement element, string name)
	{
		if (element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out JsonElement value) && value.ValueKind == JsonValueKind.String)
		{
			return value.GetString();
		}
		return null;
	}

	/// <summary>
	/// Reads a string or a per-language object: { "en": "...", "ru": "..." }.
	/// Returns the English/first value as the base/fallback and fills the localization map.
	/// </summary>
	private static string ReadLocalized(JsonElement root, string name, string fallback, Dictionary<string, string> target)
	{
		if (!root.TryGetProperty(name, out JsonElement value))
		{
			return fallback;
		}
		if (value.ValueKind == JsonValueKind.String)
		{
			return value.GetString() ?? fallback;
		}
		if (value.ValueKind == JsonValueKind.Object)
		{
			string? english = null;
			string? first = null;
			foreach (JsonProperty property in value.EnumerateObject())
			{
				if (property.Name.StartsWith("//") || property.Name.StartsWith("$") || property.Value.ValueKind != JsonValueKind.String)
				{
					continue;
				}
				string key = NormalizeLocale(property.Name);
				string text = property.Value.GetString() ?? "";
				target[key] = text;
				first ??= text;
				if (key == "en" || key == "default")
				{
					english = text;
				}
			}
			return english ?? first ?? fallback;
		}
		return fallback;
	}

	/// <summary>Optional separate maps like "nameTranslations": { "ru": "..." }.</summary>
	private static void ReadLocalizedAliases(JsonElement root, string[] names, Dictionary<string, string> target)
	{
		foreach (string name in names)
		{
			if (!root.TryGetProperty(name, out JsonElement value) || value.ValueKind != JsonValueKind.Object)
			{
				continue;
			}
			foreach (JsonProperty property in value.EnumerateObject())
			{
				if (property.Name.StartsWith("//") || property.Name.StartsWith("$") || property.Value.ValueKind != JsonValueKind.String)
				{
					continue;
				}
				target[NormalizeLocale(property.Name)] = property.Value.GetString() ?? "";
			}
			return;
		}
	}

	private static string NormalizeLocale(string locale)
	{
		return locale.Trim().ToLowerInvariant().Replace('-', '_');
	}

	private static string ResolveLocalized(Dictionary<string, string> map, string fallback, string? locale)
	{
		string key = NormalizeLocale(locale ?? "");
		if (map.TryGetValue(key, out string? exact) && !string.IsNullOrWhiteSpace(exact))
		{
			return exact;
		}
		int separator = key.IndexOf('_');
		if (separator > 0)
		{
			key = key.Substring(0, separator);
			if (map.TryGetValue(key, out string? language) && !string.IsNullOrWhiteSpace(language))
			{
				return language;
			}
		}
		if (map.TryGetValue("en", out string? english) && !string.IsNullOrWhiteSpace(english))
		{
			return english;
		}
		foreach (string value in map.Values)
		{
			if (!string.IsNullOrWhiteSpace(value))
			{
				return value;
			}
		}
		return fallback;
	}

	private static bool GetBool(JsonElement element, string name)
	{
		return element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out JsonElement value) && value.ValueKind == JsonValueKind.True;
	}

	private static void ReadStringList(JsonElement element, string name, List<string> target)
	{
		if (!element.TryGetProperty(name, out JsonElement value))
		{
			return;
		}
		if (value.ValueKind == JsonValueKind.String)
		{
			target.Add(value.GetString() ?? "");
		}
		else if (value.ValueKind == JsonValueKind.Array)
		{
			foreach (JsonElement item in value.EnumerateArray())
			{
				if (item.ValueKind == JsonValueKind.String)
				{
					target.Add(item.GetString() ?? "");
				}
			}
		}
	}

	/// <summary>Safely builds a path inside the mod folder; returns null if the path escapes it.</summary>
	public static string? ResolveInside(string modDirectory, string relativePath)
	{
		if (string.IsNullOrWhiteSpace(relativePath) || Path.IsPathRooted(relativePath))
		{
			return null;
		}
		string root = Path.GetFullPath(modDirectory).TrimEnd('/', '\\') + Path.DirectorySeparatorChar;
		string full = Path.GetFullPath(Path.Combine(root, relativePath));
		return full.StartsWith(root, StringComparison.OrdinalIgnoreCase) ? full : null;
	}
}
