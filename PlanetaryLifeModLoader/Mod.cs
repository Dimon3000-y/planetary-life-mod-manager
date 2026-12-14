namespace PlanetaryLife.Modding;

/// <summary>
/// Base class for mods. Inherit from it and override only the methods you need.
/// Any exception thrown inside these methods is caught by the loader and does not crash the game.
/// </summary>
public abstract class Mod
{
	/// <summary>Mod context (logging, paths, config, translations). Assigned by the loader before OnLoad().</summary>
	public ModContext Context { get; internal set; } = null!;

	/// <summary>Right after the assembly is loaded. Packs (.pck/.zip) are already mounted, but the game's resources are not loaded yet.</summary>
	public virtual void OnLoad() { }

	/// <summary>The game's resources and all declarative mod content are loaded (ComponentManager, TechManager, etc. are populated).</summary>
	public virtual void OnResourcesLoaded() { }

	/// <summary>The main menu has been created and shown (once per launch).</summary>
	public virtual void OnMainMenuReady() { }

	/// <summary>A game session has started (after MainGame.StartGame()).</summary>
	public virtual void OnGameStarted() { }

	/// <summary>The player returned to the main menu from a game or an editor.</summary>
	public virtual void OnReturnedToMenu() { }

	/// <summary>Called every frame. If it throws, updates for this mod are disabled.</summary>
	public virtual void OnUpdate(double delta) { }

	/// <summary>The game is shutting down.</summary>
	public virtual void OnShutdown() { }
}
