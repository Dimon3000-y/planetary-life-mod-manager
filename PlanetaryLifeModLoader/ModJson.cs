using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;

namespace PlanetaryLife.Modding;

/// <summary>A single entry from a JSON content file.</summary>
public sealed class ModJsonEntry
{
	/// <summary>Source file (used in error messages).</summary>
	public string File { get; internal set; } = "";

	/// <summary>Identifier of the new entry ("id", or the file name for a single-object file).</summary>
	public string? Id { get; internal set; }

	/// <summary>"patch": modifies an existing entry in place.</summary>
	public string? Patch { get; internal set; }

	/// <summary>"extends": creates a copy of an existing entry and applies the fields on top.</summary>
	public string? Extends { get; internal set; }

	/// <summary>The entry's whole JSON object.</summary>
	public JsonElement Data { get; internal set; }

	public string Label => System.IO.Path.GetFileName(File) + ":" + (Id ?? Patch ?? "?");
}

/// <summary>
/// The loader's JSON layer: parses content files and maps JSON fields onto game objects.
/// Also available to DLL mods: ModJson.TryPopulate / TryCreate.
/// </summary>
public static class ModJson
{
	/// <summary>Entry keys that are not resource fields.</summary>
	public static readonly string[] ReservedKeys = { "id", "extends", "patch" };

	public static readonly JsonDocumentOptions Options = new JsonDocumentOptions
	{
		CommentHandling = JsonCommentHandling.Skip,
		AllowTrailingCommas = true
	};

	/// <summary>Short description of a syntax error: line, position, cause.</summary>
	public static string Describe(JsonException ex)
	{
		string message = ex.Message;
		int cut = message.IndexOf(" LineNumber:", StringComparison.Ordinal);
		if (cut > 0)
		{
			message = message.Substring(0, cut);
		}
		return $"line {(ex.LineNumber ?? 0) + 1}, position {(ex.BytePositionInLine ?? 0) + 1}: {message}";
	}

	/// <summary>Parses JSON allowing comments (// and /* */) and trailing commas.</summary>
	public static JsonDocument Parse(string text) => JsonDocument.Parse(text, Options);

	/// <summary>
	/// Reads a content file. Accepted shapes:
	/// 1) a single object (id = file name when "id" is not given);
	/// 2) an array of objects;
	/// 3) an object { "entries": [ ... ] }.
	/// </summary>
	internal static bool TryReadEntries(string file, List<ModJsonEntry> entries, List<string> problems)
	{
		string name = Path.GetFileName(file);
		JsonDocument document;
		try
		{
			document = Parse(File.ReadAllText(file));
		}
		catch (JsonException ex)
		{
			problems.Add($"{name}: JSON error, {Describe(ex)}");
			return false;
		}
		using (document)
		{
			JsonElement root = document.RootElement;
			if (root.ValueKind == JsonValueKind.Array)
			{
				AddArray(file, root, entries, problems);
			}
			else if (root.ValueKind == JsonValueKind.Object)
			{
				if (TryGetIgnoreCase(root, "entries", out JsonElement list) && list.ValueKind == JsonValueKind.Array)
				{
					AddArray(file, list, entries, problems);
				}
				else
				{
					AddEntry(file, root, Path.GetFileNameWithoutExtension(file), entries, problems);
				}
			}
			else
			{
				problems.Add($"{name}: the root must be an object or an array");
				return false;
			}
		}
		return true;
	}

	private static void AddArray(string file, JsonElement array, List<ModJsonEntry> entries, List<string> problems)
	{
		int index = 0;
		foreach (JsonElement item in array.EnumerateArray())
		{
			if (item.ValueKind != JsonValueKind.Object)
			{
				problems.Add($"{Path.GetFileName(file)}[{index}]: the element must be an object");
			}
			else
			{
				AddEntry(file, item, null, entries, problems, index);
			}
			index++;
		}
	}

	private static void AddEntry(string file, JsonElement obj, string? defaultId, List<ModJsonEntry> entries, List<string> problems, int index = -1)
	{
		string? id = GetString(obj, "id");
		string? patch = GetString(obj, "patch");
		string? extends = GetString(obj, "extends");
		if (patch != null && (id != null || extends != null))
		{
			problems.Add($"{Path.GetFileName(file)}{(index >= 0 ? "[" + index + "]" : "")}: 'patch' cannot be combined with 'id' or 'extends'");
			return;
		}
		if (patch == null && id == null)
		{
			id = defaultId;
		}
		if (patch == null && id == null)
		{
			problems.Add($"{Path.GetFileName(file)}[{index}]: missing 'id' (or 'patch')");
			return;
		}
		entries.Add(new ModJsonEntry { File = file, Id = id, Patch = patch, Extends = extends, Data = obj.Clone() });
	}

	private static string? GetString(JsonElement obj, string name) =>
		TryGetIgnoreCase(obj, name, out JsonElement value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

	internal static bool TryGetIgnoreCase(JsonElement obj, string name, out JsonElement value)
	{
		foreach (JsonProperty p in obj.EnumerateObject())
		{
			if (string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase))
			{
				value = p.Value;
				return true;
			}
		}
		value = default;
		return false;
	}

	/// <summary>
	/// Writes the fields of a JSON object into an existing game object (only members marked [Export]).
	/// Relative image/audio paths are resolved against baseDirectory (usually Context.Directory).
	/// </summary>
	public static bool TryPopulate(object target, JsonElement json, string baseDirectory, out List<string> errors, params string[] ignoredKeys)
	{
		ModJsonMapper mapper = new ModJsonMapper(baseDirectory);
		bool ok = mapper.Populate(target, json, "$", ignoredKeys);
		errors = mapper.Errors;
		return ok;
	}

	/// <summary>Creates a new object of type T from JSON (T must have a public parameterless constructor).</summary>
	public static bool TryCreate<T>(JsonElement json, string baseDirectory, out T? result, out List<string> errors, params string[] ignoredKeys) where T : class
	{
		result = null;
		T instance;
		try
		{
			instance = Activator.CreateInstance<T>();
		}
		catch (Exception ex)
		{
			errors = new List<string> { "$: failed to create " + typeof(T).Name + ": " + (ex.InnerException?.Message ?? ex.Message) };
			return false;
		}
		if (!TryPopulate(instance, json, baseDirectory, out errors, ignoredKeys))
		{
			return false;
		}
		result = instance;
		return true;
	}
}
