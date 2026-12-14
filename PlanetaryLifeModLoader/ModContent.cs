using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using Godot;

namespace PlanetaryLife.Modding;

/// <summary>Declarative content: .tres and .json files from mod folders are loaded into the game's registries.</summary>
internal static class ModContent
{
	internal delegate void ContentLoader(ModContext context, string absoluteDirectory);

	internal static readonly Dictionary<string, ContentLoader> Loaders = new Dictionary<string, ContentLoader>(StringComparer.OrdinalIgnoreCase)
	{
		["cell_components"] = (c, d) => LoadInto(c, d, ComponentManager.CellComponents),
		["lifeform_components"] = (c, d) => LoadInto(c, d, ComponentManager.LifeformComponents),
		["plant_components"] = (c, d) => LoadInto(c, d, ComponentManager.PlantComponents),
		["building_components"] = (c, d) => LoadInto(c, d, ComponentManager.BuildingComponents),
		["vehicle_components"] = (c, d) => LoadInto(c, d, ComponentManager.VehicleComponents),
		["buildings"] = (c, d) => LoadInto(c, d, BuildingManager.Buildings),
		["rules"] = (c, d) => LoadInto(c, d, RulesManager.Rules),
		["techs"] = LoadTechs,
		["skills"] = LoadSkillOverrides
	};

	/// <summary>Explicit "content" entries plus content/{type}/ folders found by convention (no duplicates).</summary>
	internal static IEnumerable<ModContentEntry> EnumerateEntries(ModInfo mod)
	{
		HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		foreach (ModContentEntry entry in mod.Manifest.Content)
		{
			string? full = ModManifest.ResolveInside(mod.Directory, entry.Path);
			if (full != null)
			{
				seen.Add(full.TrimEnd('/', '\\') + "|" + entry.Type);
			}
			yield return entry;
		}
		foreach (string type in Loaders.Keys.ToList())
		{
			string relative = "content/" + type;
			string? full = ModManifest.ResolveInside(mod.Directory, relative);
			if (full != null && System.IO.Directory.Exists(full) && !seen.Contains(full.TrimEnd('/', '\\') + "|" + type))
			{
				yield return new ModContentEntry { Type = type, Path = relative };
			}
		}
	}

	internal static void LoadEntry(ModContext context, ModContentEntry entry)
	{
		if (!Loaders.TryGetValue(entry.Type, out ContentLoader? loader))
		{
			context.LogError($"Unknown content type '{entry.Type}' (available: {string.Join(", ", Loaders.Keys)})");
			return;
		}
		string? directory = ModManifest.ResolveInside(context.Directory, entry.Path);
		if (directory == null || !System.IO.Directory.Exists(directory))
		{
			context.LogError($"Content folder not found: {entry.Path}");
			return;
		}
		loader(context, directory);
	}

	/// <summary>Files with the given extension, including subfolders, in a stable order.</summary>
	private static List<string> FindFiles(string directory, string extension)
	{
		List<string> result = new List<string>();
		Collect(directory.TrimEnd('/', '\\'), extension, result);
		result.Sort(StringComparer.OrdinalIgnoreCase);
		return result;
	}

	private static void Collect(string directory, string extension, List<string> result)
	{
		foreach (string file in DirAccess.GetFilesAt(directory))
		{
			if (file.EndsWith(extension, StringComparison.OrdinalIgnoreCase))
			{
				result.Add(directory + "/" + file);
			}
		}
		foreach (string sub in DirAccess.GetDirectoriesAt(directory))
		{
			Collect(directory + "/" + sub, extension, result);
		}
	}

	private static List<ModJsonEntry> ReadJsonEntries(ModContext context, string directory)
	{
		List<ModJsonEntry> entries = new List<ModJsonEntry>();
		foreach (string file in FindFiles(directory, ".json"))
		{
			List<string> problems = new List<string>();
			ModJson.TryReadEntries(file, entries, problems);
			foreach (string problem in problems)
			{
				context.LogError(problem);
			}
		}
		return entries;
	}

	private static void ReportErrors(ModContext context, ModJsonEntry entry, List<string> errors)
	{
		foreach (string error in errors)
		{
			context.LogError($"{entry.Label} {error}");
		}
		context.LogError($"{entry.Label}: entry skipped because of errors ({errors.Count})");
	}

	/// <summary>
	/// Applies an entry to an existing object so that it stays unchanged on error:
	/// first a trial run on a copy, then the real one.
	/// </summary>
	private static bool PatchInPlace<T>(ModContext context, ModJsonEntry entry, T existing, params string[] ignored) where T : Resource
	{
		T trial = (T)existing.Duplicate();
		ModJsonMapper dry = new ModJsonMapper(context.Directory);
		if (!dry.Populate(trial, entry.Data, "$", ignored))
		{
			ReportErrors(context, entry, dry.Errors);
			return false;
		}
		ModJsonMapper real = new ModJsonMapper(context.Directory);
		real.Populate(existing, entry.Data, "$", ignored);
		return true;
	}

	private static T? BuildNew<T>(ModContext context, ModJsonEntry entry, T? template, params string[] ignored) where T : Resource
	{
		T instance;
		try
		{
			instance = template != null ? (T)template.Duplicate() : Activator.CreateInstance<T>();
		}
		catch (Exception ex)
		{
			context.LogError($"{entry.Label}: failed to create {typeof(T).Name}: {ex.InnerException?.Message ?? ex.Message}");
			return null;
		}
		ModJsonMapper mapper = new ModJsonMapper(context.Directory);
		if (!mapper.Populate(instance, entry.Data, "$", ignored))
		{
			ReportErrors(context, entry, mapper.Errors);
			return null;
		}
		return instance;
	}

	private static void LoadInto<T>(ModContext context, string directory, Dictionary<string, T> target) where T : ResourceBase
	{
		int added = 0;
		int replaced = 0;
		int patched = 0;
		HashSet<string> seen = new HashSet<string>();
		foreach (string path in FindFiles(directory, ".tres"))
		{
			string id = Path.GetFileNameWithoutExtension(path);
			try
			{
				T? resource = ResourceLoader.Load<T>(path, null, ResourceLoader.CacheMode.Reuse);
				if (resource == null)
				{
					context.LogError($"Failed to load {typeof(T).Name}: {path}");
					continue;
				}
				if (!seen.Add(id))
				{
					context.LogWarning($"Duplicate id '{id}' inside the mod; the last file wins");
				}
				resource.Id = id;
				if (target.ContainsKey(id))
				{
					replaced++;
					context.LogWarning($"'{id}' replaces an existing entry");
				}
				else
				{
					added++;
				}
				target[id] = resource;
			}
			catch (Exception ex)
			{
				context.LogError($"Failed to load {path}: {ex.Message}");
			}
		}
		// JSON is processed after .tres, so it can reference those entries in "extends"/"patch".
		foreach (ModJsonEntry entry in ReadJsonEntries(context, directory))
		{
			try
			{
				if (entry.Patch != null)
				{
					if (!target.TryGetValue(entry.Patch, out T? existing))
					{
						context.LogError($"{entry.Label}: nothing to patch, there is no entry '{entry.Patch}'");
					}
					else if (PatchInPlace(context, entry, existing, ModJson.ReservedKeys))
					{
						patched++;
					}
					continue;
				}
				T? template = null;
				if (entry.Extends != null && !target.TryGetValue(entry.Extends, out template))
				{
					context.LogError($"{entry.Label}: base entry '{entry.Extends}' does not exist");
					continue;
				}
				T? created = BuildNew(context, entry, template, ModJson.ReservedKeys);
				if (created == null)
				{
					continue;
				}
				created.Id = entry.Id!;
				if (target.ContainsKey(entry.Id!))
				{
					replaced++;
					context.LogWarning($"'{entry.Id}' replaces an existing entry");
				}
				else
				{
					added++;
				}
				target[entry.Id!] = created;
			}
			catch (Exception ex)
			{
				context.LogError($"{entry.Label}: {ex}");
			}
		}
		context.LogInfo($"{typeof(T).Name}: added {added}, replaced {replaced}, patched {patched} ({directory})");
	}

	private static void LoadTechs(ModContext context, string directory)
	{
		int count = 0;
		foreach (string path in FindFiles(directory, ".tres"))
		{
			try
			{
				TechBase? tech = ResourceLoader.Load<TechBase>(path, null, ResourceLoader.CacheMode.Reuse);
				if (tech == null)
				{
					context.LogError("Failed to load TechBase: " + path);
					continue;
				}
				if (TechManager.Techs.ContainsKey(tech.Tech))
				{
					context.LogWarning($"Technology {tech.Tech} replaced");
				}
				TechManager.Techs[tech.Tech] = tech;
				count++;
			}
			catch (Exception ex)
			{
				context.LogError($"Failed to load {path}: {ex.Message}");
			}
		}
		// JSON: "patch": "<TechEnum name>" modifies a technology in place; otherwise the entry creates/replaces a technology (the "Tech" field is required).
		foreach (ModJsonEntry entry in ReadJsonEntries(context, directory))
		{
			try
			{
				if (entry.Patch != null)
				{
					if (!Enum.TryParse(entry.Patch, true, out TechEnum key) || !TechManager.Techs.TryGetValue(key, out TechBase? existing))
					{
						context.LogError($"{entry.Label}: technology '{entry.Patch}' does not exist");
					}
					else if (PatchInPlace(context, entry, existing, ModJson.ReservedKeys))
					{
						count++;
					}
					continue;
				}
				TechBase? created = BuildNew<TechBase>(context, entry, null, ModJson.ReservedKeys);
				if (created == null)
				{
					continue;
				}
				if (TechManager.Techs.ContainsKey(created.Tech))
				{
					context.LogWarning($"Technology {created.Tech} replaced");
				}
				TechManager.Techs[created.Tech] = created;
				count++;
			}
			catch (Exception ex)
			{
				context.LogError($"{entry.Label}: {ex}");
			}
		}
		context.LogInfo($"TechBase: loaded/patched {count}");
	}

	// New skills cannot be added (behavior is defined by the enum and the switch in SkillsManager), but the parameters of existing ones can be overridden.
	private static void LoadSkillOverrides(ModContext context, string directory)
	{
		int count = 0;
		foreach (string path in FindFiles(directory, ".tres"))
		{
			try
			{
				SkillBase? skill = ResourceLoader.Load<SkillBase>(path, null, ResourceLoader.CacheMode.Reuse);
				if (skill == null)
				{
					context.LogError("Failed to load SkillBase: " + path);
					continue;
				}
				if (!SkillsManager.GameSkills.TryGetValue(skill.EnumSkill, out SkillData? data))
				{
					context.LogError($"Skill {skill.EnumSkill} does not exist: only existing skills can be overridden");
					continue;
				}
				data.Data = skill;
				count++;
			}
			catch (Exception ex)
			{
				context.LogError($"Failed to load {path}: {ex.Message}");
			}
		}
		// JSON: only "patch": "<EnumSkills name>" is supported - it edits fields of an existing skill.
		foreach (ModJsonEntry entry in ReadJsonEntries(context, directory))
		{
			try
			{
				if (entry.Patch == null)
				{
					context.LogError($"{entry.Label}: for skills only 'patch' is allowed in JSON (new skills cannot be added)");
				}
				else if (!Enum.TryParse(entry.Patch, true, out EnumSkills key) || !SkillsManager.GameSkills.TryGetValue(key, out SkillData? data) || data.Data == null)
				{
					context.LogError($"{entry.Label}: skill '{entry.Patch}' does not exist");
				}
				else if (PatchInPlace(context, entry, data.Data, ModJson.ReservedKeys))
				{
					count++;
				}
			}
			catch (Exception ex)
			{
				context.LogError($"{entry.Label}: {ex}");
			}
		}
		context.LogInfo($"SkillBase: overridden/patched {count}");
	}

	/// <summary>JSON translations: { "en": { "KEY": "text" }, "ru": { "KEY": "text" } }</summary>
	internal static void LoadTranslationJson(ModContext context, string file)
	{
		JsonDocument document;
		try
		{
			document = ModJson.Parse(File.ReadAllText(file));
		}
		catch (JsonException ex)
		{
			context.LogError($"Translations '{Path.GetFileName(file)}': JSON error, {ModJson.Describe(ex)}");
			return;
		}
		using (document)
		{
			if (document.RootElement.ValueKind != JsonValueKind.Object)
			{
				context.LogError($"Translations '{Path.GetFileName(file)}': the root must be an object {{ \"en\": {{...}} }}");
				return;
			}
			int keys = 0;
			foreach (JsonProperty locale in document.RootElement.EnumerateObject())
			{
				if (locale.Name.StartsWith("//") || locale.Name.StartsWith("$"))
				{
					continue;
				}
				if (locale.Value.ValueKind != JsonValueKind.Object)
				{
					context.LogError($"Translations '{Path.GetFileName(file)}': '{locale.Name}' must be a key-to-text object");
					continue;
				}
				foreach (JsonProperty item in locale.Value.EnumerateObject())
				{
					if (item.Value.ValueKind == JsonValueKind.String)
					{
						context.AddTranslation(locale.Name, item.Name, item.Value.GetString()!);
						keys++;
					}
				}
			}
			context.LogInfo($"Translations: {keys} strings from {Path.GetFileName(file)}");
		}
	}

	/// <summary>CSV in the game's format: the first column is "key", the others are language codes. Supports quotes, embedded newlines and a BOM.</summary>
	internal static void LoadTranslationCsv(ModContext context, string file)
	{
		string text = File.ReadAllText(file, Encoding.UTF8).TrimStart('\uFEFF');
		List<List<string>> rows = ParseCsv(text);
		if (rows.Count < 2 || rows[0].Count < 2 || !rows[0][0].Trim().Equals("key", StringComparison.OrdinalIgnoreCase))
		{
			context.LogError($"Translations '{Path.GetFileName(file)}': the first row must be 'key,en,ru,...'");
			return;
		}
		List<string> header = rows[0];
		int keys = 0;
		for (int r = 1; r < rows.Count; r++)
		{
			List<string> row = rows[r];
			if (row.Count == 0 || string.IsNullOrWhiteSpace(row[0]))
			{
				continue;
			}
			for (int c = 1; c < header.Count && c < row.Count; c++)
			{
				if (row[c].Length > 0)
				{
					context.AddTranslation(header[c].Trim(), row[0].Trim(), row[c]);
				}
			}
			keys++;
		}
		context.LogInfo($"Translations: {keys} keys from {Path.GetFileName(file)}");
	}

	internal static List<List<string>> ParseCsv(string text)
	{
		List<List<string>> rows = new List<List<string>>();
		List<string> row = new List<string>();
		StringBuilder field = new StringBuilder();
		bool quoted = false;
		for (int i = 0; i < text.Length; i++)
		{
			char ch = text[i];
			if (quoted)
			{
				if (ch == '"')
				{
					if (i + 1 < text.Length && text[i + 1] == '"')
					{
						field.Append('"');
						i++;
					}
					else
					{
						quoted = false;
					}
				}
				else
				{
					field.Append(ch);
				}
				continue;
			}
			switch (ch)
			{
			case '"':
				quoted = true;
				break;
			case ',':
				row.Add(field.ToString());
				field.Clear();
				break;
			case '\r':
				break;
			case '\n':
				row.Add(field.ToString());
				field.Clear();
				rows.Add(row);
				row = new List<string>();
				break;
			default:
				field.Append(ch);
				break;
			}
		}
		if (field.Length > 0 || row.Count > 0)
		{
			row.Add(field.ToString());
			rows.Add(row);
		}
		return rows;
	}
}
