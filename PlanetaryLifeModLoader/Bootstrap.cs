using Godot;

namespace PlanetaryLife.Modding;

/// <summary>
/// Entry points injected into the game by the launcher's IL patch.
/// The game's own assembly is patched to call these four methods; everything else lives here,
/// so the game's code is never shipped or modified beyond a few `call` instructions.
/// </summary>
public static class Bootstrap
{
	public static void Initialize(Node host) => ModLoader.Initialize(host);

	public static void OnResourcesLoaded() => ModLoader.OnResourcesLoaded();

	public static void OnGameStarted() => ModLoader.RaiseGameStarted();

	public static void OnReturnedToMenu() => ModLoader.RaiseReturnedToMenu();

	/// <summary>Runs at the end of MainMenu._Ready: version label, the "Mods" button, then the event.</summary>
	public static void OnMainMenuReady(Control mainMenu)
	{
		try
		{
			Label? version = mainMenu.GetNodeOrNull<Label>("%LabelVersion");
			if (version != null)
			{
				version.Text = "v" + Global.GameVersion + ModLoader.GetVersionSuffix();
			}
		}
		catch
		{
			// the label is cosmetic; never break the menu over it
		}
		Ui.ModsMenuIntegration.Attach(mainMenu);
		ModLoader.RaiseMainMenuReady();
	}
}
