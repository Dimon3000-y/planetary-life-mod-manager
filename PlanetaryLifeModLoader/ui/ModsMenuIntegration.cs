using System;
using Godot;

namespace PlanetaryLife.Modding.Ui;

/// <summary>Adds a "Mods" button to the main menu and wires up the ModsMenu screen. Called from MainMenu._Ready().</summary>
public static class ModsMenuIntegration
{
	public static void Attach(Control mainMenu)
	{
		try
		{
			if (!ModLoader.Initialized || !ModLoader.Enabled)
			{
				return;
			}
			Control gameMain = mainMenu.GetNode<Control>("%Main");
			VBoxContainer buttons = mainMenu.GetNode<VBoxContainer>("%MainMenu");
			Button options = buttons.GetNodeOrNull<Button>("ButtonOptions");

			Button button = new Button { Name = "ButtonMods", Text = "MODS_BUTTON", CustomMinimumSize = new Vector2(0, 32) };
			button.AddThemeFontSizeOverride("font_size", 16);
			buttons.AddChild(button);
			if (options != null)
			{
				buttons.MoveChild(button, options.GetIndex() + 1);
			}
			AddBadge(button);

			ModsMenu menu = new ModsMenu { Name = "ModsMenu" };
			menu.Setup(gameMain, button);
			mainMenu.AddChild(menu);
			button.Pressed += menu.Open;
		}
		catch (Exception ex)
		{
			Global.Log(LogSeverity.ERROR, "[ModLoader] Failed to add the mods button to the menu: " + ex);
		}
	}

	/// <summary>A small badge on the right of the button: the number of loaded mods, or a red "!" if there were errors.</summary>
	private static void AddBadge(Button button)
	{
		int failed = ModLoader.FailedCount + ModLoader.Problems.Count;
		int loaded = ModLoader.LoadedCount;
		if (failed == 0 && loaded == 0)
		{
			return;
		}
		Label badge = new Label
		{
			Text = failed > 0 ? "!" : loaded.ToString(),
			MouseFilter = Control.MouseFilterEnum.Ignore,
			HorizontalAlignment = HorizontalAlignment.Right,
			VerticalAlignment = VerticalAlignment.Center
		};
		badge.AddThemeFontSizeOverride("font_size", 14);
		badge.AddThemeColorOverride("font_color", failed > 0 ? new Color(1f, 0.38f, 0.42f) : new Color("a6fcdb"));
		badge.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
		badge.OffsetRight = -10;
		button.AddChild(badge);
	}
}
