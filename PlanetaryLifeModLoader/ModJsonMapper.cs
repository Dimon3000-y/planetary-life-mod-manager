using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.Json;
using Godot;

namespace PlanetaryLife.Modding;

/// <summary>
/// Turns JSON into game objects. Only members with the [Export] attribute are filled - exactly the fields
/// that are available in .tres files, so JSON cannot touch an object's internal state.
/// </summary>
internal sealed class ModJsonMapper
{
	internal sealed class Member
	{
		public string Name = "";
		public Type Type = typeof(object);
		public Action<object, object?> Set = (_, _) => { };
	}

	private static readonly Dictionary<Type, Dictionary<string, Member>> MemberCache = new Dictionary<Type, Dictionary<string, Member>>();
	private static readonly Dictionary<string, Texture2D> TextureCache = new Dictionary<string, Texture2D>(StringComparer.OrdinalIgnoreCase);
	private static readonly HashSet<string> ImageExtensions = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { ".png", ".jpg", ".jpeg", ".webp", ".bmp", ".tga", ".svg" };

	private readonly string _baseDirectory;

	public List<string> Errors { get; } = new List<string>();

	public ModJsonMapper(string baseDirectory)
	{
		_baseDirectory = baseDirectory;
	}

	public static Dictionary<string, Member> GetMembers(Type type)
	{
		lock (MemberCache)
		{
			if (MemberCache.TryGetValue(type, out Dictionary<string, Member>? cached))
			{
				return cached;
			}
			Dictionary<string, Member> result = new Dictionary<string, Member>(StringComparer.OrdinalIgnoreCase);
			foreach (PropertyInfo property in type.GetProperties(BindingFlags.Public | BindingFlags.Instance))
			{
				if (property.GetIndexParameters().Length == 0 && property.GetSetMethod() != null && property.GetCustomAttribute<ExportAttribute>() != null)
				{
					PropertyInfo p = property;
					result[p.Name] = new Member { Name = p.Name, Type = p.PropertyType, Set = (o, v) => p.SetValue(o, v) };
				}
			}
			foreach (FieldInfo field in type.GetFields(BindingFlags.Public | BindingFlags.Instance))
			{
				if (!field.IsInitOnly && field.GetCustomAttribute<ExportAttribute>() != null)
				{
					FieldInfo f = field;
					result[f.Name] = new Member { Name = f.Name, Type = f.FieldType, Set = (o, v) => f.SetValue(o, v) };
				}
			}
			MemberCache[type] = result;
			return result;
		}
	}

	private void Error(string path, string message) => Errors.Add($"{path}: {message}");

	/// <summary>Fills an object with fields from a JSON object. Returns false if there were errors (some fields may already have been written).</summary>
	public bool Populate(object target, JsonElement json, string path, IEnumerable<string>? ignoredKeys = null)
	{
		if (json.ValueKind != JsonValueKind.Object)
		{
			Error(path, "expected a JSON object");
			return false;
		}
		HashSet<string> ignored = new HashSet<string>(ignoredKeys ?? Array.Empty<string>(), StringComparer.OrdinalIgnoreCase);
		Dictionary<string, Member> members = GetMembers(target.GetType());
		bool ok = true;
		foreach (JsonProperty prop in json.EnumerateObject())
		{
			if (prop.Name.StartsWith("//") || prop.Name.StartsWith("_") || prop.Name.StartsWith("$") || ignored.Contains(prop.Name))
			{
				continue;
			}
			if (!members.TryGetValue(prop.Name, out Member? member))
			{
				Error(path + "." + prop.Name, "unknown field for " + target.GetType().Name + Suggest(prop.Name, members.Keys));
				ok = false;
				continue;
			}
			int before = Errors.Count;
			object? value = Convert(prop.Value, member.Type, path + "." + member.Name);
			if (Errors.Count != before)
			{
				ok = false;
				continue;
			}
			try
			{
				member.Set(target, value);
			}
			catch (Exception ex)
			{
				Error(path + "." + member.Name, "failed to set the value: " + (ex.InnerException?.Message ?? ex.Message));
				ok = false;
			}
		}
		return ok;
	}

	public object? Convert(JsonElement e, Type type, string path)
	{
		Type? nullable = Nullable.GetUnderlyingType(type);
		if (e.ValueKind == JsonValueKind.Null)
		{
			if (type.IsValueType && nullable == null)
			{
				Error(path, "null is not allowed for " + type.Name);
			}
			return null;
		}
		if (nullable != null)
		{
			type = nullable;
		}
		if (type == typeof(string))
		{
			if (e.ValueKind == JsonValueKind.String)
			{
				return e.GetString();
			}
			if (e.ValueKind == JsonValueKind.Number)
			{
				return e.GetRawText();
			}
			Error(path, "expected a string");
			return null;
		}
		if (type == typeof(bool))
		{
			if (e.ValueKind == JsonValueKind.True || e.ValueKind == JsonValueKind.False)
			{
				return e.GetBoolean();
			}
			Error(path, "expected true or false");
			return null;
		}
		if (type.IsEnum)
		{
			return ConvertEnum(e, type, path);
		}
		if (IsNumeric(type))
		{
			return ConvertNumber(e, type, path);
		}
		if (type == typeof(Color))
		{
			return ConvertColor(e, path);
		}
		if (type == typeof(Vector2))
		{
			float[]? v = ReadFloats(e, new[] { "x", "y" }, path);
			return v == null ? null : new Vector2(v[0], v[1]);
		}
		if (type == typeof(Vector3))
		{
			float[]? v = ReadFloats(e, new[] { "x", "y", "z" }, path);
			return v == null ? null : new Vector3(v[0], v[1], v[2]);
		}
		Type? element = type.IsArray ? type.GetElementType() : (type.IsGenericType && type.GetGenericTypeDefinition() == typeof(List<>) ? type.GetGenericArguments()[0] : null);
		if (element != null)
		{
			return ConvertCollection(e, type, element, path);
		}
		if (typeof(Resource).IsAssignableFrom(type))
		{
			return ConvertResource(e, type, path);
		}
		Error(path, "type " + type.Name + " is not supported in JSON");
		return null;
	}

	private static bool IsNumeric(Type t) =>
		t == typeof(int) || t == typeof(long) || t == typeof(short) || t == typeof(byte) || t == typeof(uint) || t == typeof(ulong) || t == typeof(ushort) || t == typeof(sbyte) || t == typeof(float) || t == typeof(double);

	private object? ConvertNumber(JsonElement e, Type type, string path)
	{
		if (e.ValueKind != JsonValueKind.Number || !e.TryGetDouble(out double d))
		{
			Error(path, "expected a number");
			return null;
		}
		if (type != typeof(float) && type != typeof(double) && d != Math.Floor(d))
		{
			Error(path, "expected an integer, got " + e.GetRawText());
			return null;
		}
		try
		{
			return System.Convert.ChangeType(d, type, CultureInfo.InvariantCulture);
		}
		catch (OverflowException)
		{
			Error(path, $"number {e.GetRawText()} is out of range for {type.Name}");
			return null;
		}
	}

	private object? ConvertEnum(JsonElement e, Type type, string path)
	{
		if (e.ValueKind == JsonValueKind.String)
		{
			string text = e.GetString()!.Trim();
			string[] names = Enum.GetNames(type);
			foreach (string name in names)
			{
				if (string.Equals(name, text, StringComparison.OrdinalIgnoreCase))
				{
					return Enum.Parse(type, name);
				}
			}
			Error(path, $"'{text}' is not a value of {type.Name}" + Suggest(text, names));
			return null;
		}
		if (e.ValueKind == JsonValueKind.Number && e.TryGetInt64(out long number))
		{
			return Enum.ToObject(type, number);
		}
		Error(path, "expected a " + type.Name + " value name or a number");
		return null;
	}

	private object? ConvertColor(JsonElement e, string path)
	{
		if (e.ValueKind == JsonValueKind.String)
		{
			string text = e.GetString()!.Trim();
			if (Color.HtmlIsValid(text))
			{
				return Color.FromHtml(text);
			}
			Error(path, $"'{text}' is not a color; use #RRGGBB, #RRGGBBAA or [r,g,b,a] (0..1)");
			return null;
		}
		if (e.ValueKind == JsonValueKind.Array && (e.GetArrayLength() == 3 || e.GetArrayLength() == 4))
		{
			float[] v = new float[4] { 0, 0, 0, 1 };
			int i = 0;
			foreach (JsonElement item in e.EnumerateArray())
			{
				if (item.ValueKind != JsonValueKind.Number)
				{
					Error(path, "color components must be numbers in 0..1");
					return null;
				}
				v[i++] = (float)item.GetDouble();
			}
			return new Color(v[0], v[1], v[2], v[3]);
		}
		if (e.ValueKind == JsonValueKind.Object)
		{
			float[]? v = ReadFloats(e, new[] { "r", "g", "b" }, path);
			if (v == null)
			{
				return null;
			}
			float alpha = e.TryGetProperty("a", out JsonElement a) && a.ValueKind == JsonValueKind.Number ? (float)a.GetDouble() : 1f;
			return new Color(v[0], v[1], v[2], alpha);
		}
		Error(path, "expected a color: \"#RRGGBB\", [r,g,b,a] or {r,g,b,a}");
		return null;
	}

	private float[]? ReadFloats(JsonElement e, string[] names, string path)
	{
		float[] result = new float[names.Length];
		if (e.ValueKind == JsonValueKind.Array && e.GetArrayLength() == names.Length)
		{
			int i = 0;
			foreach (JsonElement item in e.EnumerateArray())
			{
				if (item.ValueKind != JsonValueKind.Number)
				{
					Error(path, "expected numbers");
					return null;
				}
				result[i++] = (float)item.GetDouble();
			}
			return result;
		}
		if (e.ValueKind == JsonValueKind.Object)
		{
			for (int i = 0; i < names.Length; i++)
			{
				if (!e.TryGetProperty(names[i], out JsonElement item) || item.ValueKind != JsonValueKind.Number)
				{
					Error(path, "missing numeric field '" + names[i] + "'");
					return null;
				}
				result[i] = (float)item.GetDouble();
			}
			return result;
		}
		Error(path, $"expected an array of {names.Length} numbers or an object {{{string.Join(",", names)}}}");
		return null;
	}

	private object? ConvertCollection(JsonElement e, Type collectionType, Type element, string path)
	{
		if (e.ValueKind != JsonValueKind.Array)
		{
			Error(path, "expected an array");
			return null;
		}
		List<object?> items = new List<object?>();
		int index = 0;
		bool ok = true;
		foreach (JsonElement item in e.EnumerateArray())
		{
			int before = Errors.Count;
			items.Add(Convert(item, element, $"{path}[{index}]"));
			ok &= Errors.Count == before;
			index++;
		}
		if (!ok)
		{
			return null;
		}
		if (collectionType.IsArray)
		{
			Array array = Array.CreateInstance(element, items.Count);
			for (int i = 0; i < items.Count; i++)
			{
				array.SetValue(items[i], i);
			}
			return array;
		}
		IList list = (IList)Activator.CreateInstance(collectionType)!;
		foreach (object? item in items)
		{
			list.Add(item);
		}
		return list;
	}

	private object? ConvertResource(JsonElement e, Type type, string path)
	{
		if (e.ValueKind == JsonValueKind.String)
		{
			return LoadResource(e.GetString()!.Trim(), type, path);
		}
		if (e.ValueKind == JsonValueKind.Object && !type.IsAbstract && GetMembers(type).Count > 0)
		{
			object? instance;
			try
			{
				instance = Activator.CreateInstance(type);
			}
			catch (Exception ex)
			{
				Error(path, "failed to create " + type.Name + ": " + (ex.InnerException?.Message ?? ex.Message));
				return null;
			}
			return instance != null && Populate(instance, e, path) ? instance : null;
		}
		Error(path, $"{type.Name} expects a resource path (res://... or a file in the mod)" + (GetMembers(type).Count > 0 ? " or a nested object" : ""));
		return null;
	}

	private object? LoadResource(string value, Type type, string path)
	{
		if (value.StartsWith("res://") || value.StartsWith("user://"))
		{
			if (!ResourceLoader.Exists(value))
			{
				Error(path, "resource not found: " + value);
				return null;
			}
			Resource? loaded = ResourceLoader.Load(value);
			if (loaded == null || !type.IsInstanceOfType(loaded))
			{
				Error(path, $"{value} is a {loaded?.GetType().Name ?? "null"}, but {type.Name} is required");
				return null;
			}
			return loaded;
		}
		string? full = ModManifest.ResolveInside(_baseDirectory, value);
		if (full == null)
		{
			Error(path, "path escapes the mod folder: " + value);
			return null;
		}
		if (!File.Exists(full))
		{
			Error(path, "file not found in the mod: " + value);
			return null;
		}
		string extension = Path.GetExtension(full);
		if (type.IsAssignableFrom(typeof(ImageTexture)) && ImageExtensions.Contains(extension))
		{
			lock (TextureCache)
			{
				if (TextureCache.TryGetValue(full, out Texture2D? cached))
				{
					return cached;
				}
				Image? image = Image.LoadFromFile(full);
				if (image == null || image.IsEmpty())
				{
					Error(path, "failed to read the image: " + value);
					return null;
				}
				ImageTexture texture = ImageTexture.CreateFromImage(image);
				TextureCache[full] = texture;
				return texture;
			}
		}
		if (type.IsAssignableFrom(typeof(AudioStreamOggVorbis)) && extension.Equals(".ogg", StringComparison.OrdinalIgnoreCase))
		{
			AudioStreamOggVorbis? stream = AudioStreamOggVorbis.LoadFromFile(full);
			if (stream == null)
			{
				Error(path, "failed to read the .ogg file: " + value);
				return null;
			}
			return stream;
		}
		if (extension.Equals(".tres", StringComparison.OrdinalIgnoreCase) || extension.Equals(".res", StringComparison.OrdinalIgnoreCase) || extension.Equals(".tscn", StringComparison.OrdinalIgnoreCase) || extension.Equals(".scn", StringComparison.OrdinalIgnoreCase))
		{
			Resource? loaded = ResourceLoader.Load(full);
			if (loaded == null || !type.IsInstanceOfType(loaded))
			{
				Error(path, $"{value} is not a {type.Name}");
				return null;
			}
			return loaded;
		}
		Error(path, $"format '{extension}' cannot be loaded into {type.Name} from a mod file (images: png/jpg/webp/svg, audio: ogg, resources: tres/res/tscn); or reference a game resource via res://");
		return null;
	}

	/// <summary>A "Did you mean: ..." hint built from similar names.</summary>
	internal static string Suggest(string input, IEnumerable<string> candidates)
	{
		List<string> best = candidates
			.Select(c => (name: c, distance: Distance(input.ToLowerInvariant(), c.ToLowerInvariant())))
			.Where(x => x.distance <= Math.Max(1, input.Length / 3) || x.name.Contains(input, StringComparison.OrdinalIgnoreCase))
			.OrderBy(x => x.distance)
			.Take(4)
			.Select(x => x.name)
			.ToList();
		return best.Count == 0 ? "" : ". Did you mean: " + string.Join(", ", best);
	}

	private static int Distance(string a, string b)
	{
		int[,] d = new int[a.Length + 1, b.Length + 1];
		for (int i = 0; i <= a.Length; i++) d[i, 0] = i;
		for (int j = 0; j <= b.Length; j++) d[0, j] = j;
		for (int i = 1; i <= a.Length; i++)
		{
			for (int j = 1; j <= b.Length; j++)
			{
				int cost = a[i - 1] == b[j - 1] ? 0 : 1;
				d[i, j] = Math.Min(Math.Min(d[i - 1, j] + 1, d[i, j - 1] + 1), d[i - 1, j - 1] + cost);
			}
		}
		return d[a.Length, b.Length];
	}
}
