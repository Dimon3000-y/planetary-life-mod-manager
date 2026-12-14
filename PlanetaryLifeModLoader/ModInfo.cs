using System.Collections.Generic;
using System.Reflection;

namespace PlanetaryLife.Modding;

public enum ModState
{
	Discovered,
	Disabled,
	Failed,
	Loaded
}

/// <summary>Runtime state of a mod as tracked by the loader.</summary>
public sealed class ModInfo
{
	public ModManifest Manifest { get; }
	public string Directory { get; }
	public ModState State { get; internal set; } = ModState.Discovered;
	public string Error { get; internal set; } = "";
	public List<Mod> Instances { get; } = new List<Mod>();
	public List<Assembly> Assemblies { get; } = new List<Assembly>();
	public ModContext Context { get; internal set; } = null!;
	internal bool UpdateFaulted;
	private Godot.Texture2D? _icon;
	private bool _iconLoaded;

	/// <summary>Whether the mod was enabled in modloader.cfg when the game started (used to show a "changes after restart" marker).</summary>
	public bool EnabledAtStart { get; internal set; } = true;
	internal Dictionary<string, Godot.Translation> Translations { get; } = new Dictionary<string, Godot.Translation>();

	public string Id => Manifest.Id;

	internal ModInfo(ModManifest manifest, string directory)
	{
		Manifest = manifest;
		Directory = directory;
	}

	internal void Fail(string reason)
	{
		State = ModState.Failed;
		Error = reason;
	}

	/// <summary>The mod icon from the manifest's "icon" field (png/jpg/webp), or null.</summary>
	public Godot.Texture2D? GetIcon()
	{
		if (_iconLoaded)
		{
			return _icon;
		}
		_iconLoaded = true;
		if (string.IsNullOrWhiteSpace(Manifest.Icon))
		{
			return null;
		}
		try
		{
			string? path = ModManifest.ResolveInside(Directory, Manifest.Icon);
			if (path != null && System.IO.File.Exists(path))
			{
				Godot.Image? image = Godot.Image.LoadFromFile(path);
				if (image != null && !image.IsEmpty())
				{
					_icon = Godot.ImageTexture.CreateFromImage(image);
				}
			}
		}
		catch (System.Exception ex)
		{
			Context?.LogWarning("Failed to load icon: " + ex.Message);
		}
		return _icon;
	}
}

/// <summary>A folder with a mod.json that could not be parsed.</summary>
public sealed class ModProblem
{
	public string FolderName { get; }
	public string Directory { get; }
	public string Error { get; }

	internal ModProblem(string folderName, string directory, string error)
	{
		FolderName = folderName;
		Directory = directory;
		Error = error;
	}
}
