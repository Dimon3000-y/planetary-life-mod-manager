using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace PlanetaryLife.Modding.Ui;

/// <summary>
/// The "Mods" screen of the main menu: the list of installed mods, details, enabling/disabling.
/// Built entirely in code (the game's scenes live in the original PCK and are not modified here) and uses the game's theme.
/// </summary>
public partial class ModsMenu : Control
{
	private static readonly Color TitleRed = new Color("ff0000");
	private static readonly Color Mint = new Color("a6fcdb");
	private static readonly Color Accent = new Color(0.706f, 0.125f, 0.165f);
	private static readonly Color Grey = new Color(0.72f, 0.72f, 0.72f);
	private static readonly Color Good = new Color(0.65f, 0.99f, 0.86f);
	private static readonly Color Bad = new Color(1f, 0.38f, 0.42f);
	private static readonly Color Off = new Color(0.52f, 0.52f, 0.52f);
	private static readonly Color Pending = new Color(1f, 0.8f, 0.35f);

	private static readonly Color[] AvatarColors =
	{
		new Color("3e6e8e"), new Color("5f8f6b"), new Color("8e6aa8"), new Color("c48a3a"),
		new Color("4f8f8f"), new Color("a85a7a"), new Color("7a7f3e"), new Color("6b6b9c")
	};

	private sealed class RowRefs
	{
		public Button Button = null!;
		public Panel? Dot;
		public Label? Sub;
		public ModSwitch? Switch;
		public ModInfo? Mod;
	}

	private Control _gameMain = null!;
	private Button _openButton = null!;
	private Label _summary = null!;
	private VBoxContainer _list = null!;
	private VBoxContainer _details = null!;
	private Label _restartNotice = null!;
	private Button _restartButton = null!;
	private Button _backButton = null!;
	private readonly Dictionary<string, RowRefs> _rows = new Dictionary<string, RowRefs>();
	private string? _selectedKey;
	private bool _built;
	private ModStore? _store;
	private ModTutorials? _tutorials;
	private ModStudio? _studio;

	public void Setup(Control gameMain, Button openButton)
	{
		_gameMain = gameMain;
		_openButton = openButton;
	}

	// ------------------------------------------------------------------ building the frame

	public override void _Ready()
	{
		Visible = false;
		SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
		MouseFilter = MouseFilterEnum.Stop;

		ColorRect dim = new ColorRect { Color = new Color(0f, 0f, 0f, 0.8f), MouseFilter = MouseFilterEnum.Ignore };
		dim.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
		AddChild(dim);

		MarginContainer margin = new MarginContainer();
		margin.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
		margin.AddThemeConstantOverride("margin_left", 64);
		margin.AddThemeConstantOverride("margin_right", 64);
		margin.AddThemeConstantOverride("margin_top", 32);
		margin.AddThemeConstantOverride("margin_bottom", 28);
		AddChild(margin);

		VBoxContainer root = new VBoxContainer();
		root.AddThemeConstantOverride("separation", 12);
		margin.AddChild(root);

		// Title
		HBoxContainer header = new HBoxContainer();
		root.AddChild(header);
		Label title = new Label { Text = "MODS_BUTTON", Uppercase = true };
		FontSize(title, 30);
		title.AddThemeColorOverride("font_color", TitleRed);
		header.AddChild(title);
		header.AddChild(new Control { SizeFlagsHorizontal = SizeFlags.ExpandFill });
		_summary = new Label { VerticalAlignment = VerticalAlignment.Center };
		FontSize(_summary, 14);
		_summary.AddThemeColorOverride("font_color", Mint);
		header.AddChild(_summary);
		root.AddChild(new ColorRect { Color = new Color(Accent, 0.9f), CustomMinimumSize = new Vector2(0, 2), MouseFilter = MouseFilterEnum.Ignore });

		// Body: list + details
		HBoxContainer body = new HBoxContainer { SizeFlagsVertical = SizeFlags.ExpandFill };
		body.AddThemeConstantOverride("separation", 16);
		root.AddChild(body);

		PanelContainer listPanel = MakePanel(new Color(0.196f, 0.169f, 0.157f, 0.62f));
		listPanel.CustomMinimumSize = new Vector2(450, 0);
		listPanel.SizeFlagsHorizontal = SizeFlags.ExpandFill;
		listPanel.SizeFlagsStretchRatio = 1f;
		body.AddChild(listPanel);
		VBoxContainer listBox = new VBoxContainer();
		listBox.AddThemeConstantOverride("separation", 10);
		listPanel.AddChild(Padded(listBox, 14));
		Label listTitle = new Label { Text = "MODS_LIST", Uppercase = true };
		FontSize(listTitle, 14);
		listTitle.AddThemeColorOverride("font_color", Mint);
		listBox.AddChild(listTitle);
		ScrollContainer listScroll = new ScrollContainer { SizeFlagsVertical = SizeFlags.ExpandFill, HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled, FollowFocus = true };
		listBox.AddChild(listScroll);
		_list = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
		_list.AddThemeConstantOverride("separation", 8);
		listScroll.AddChild(_list);
		Label trust = new Label { Text = "MODS_TRUST", AutowrapMode = TextServer.AutowrapMode.WordSmart };
		FontSize(trust, 11);
		trust.AddThemeColorOverride("font_color", new Color(0.6f, 0.6f, 0.6f));
		listBox.AddChild(trust);

		PanelContainer detailsPanel = MakePanel(new Color(0.133f, 0.11f, 0.102f, 0.82f));
		detailsPanel.SizeFlagsHorizontal = SizeFlags.ExpandFill;
		detailsPanel.SizeFlagsStretchRatio = 1.45f;
		body.AddChild(detailsPanel);
		ScrollContainer detailsScroll = new ScrollContainer { HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled, FollowFocus = true };
		detailsPanel.AddChild(Padded(detailsScroll, 18));
		_details = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
		_details.AddThemeConstantOverride("separation", 12);
		detailsScroll.AddChild(_details);

		// Footer
		HBoxContainer footer = new HBoxContainer();
		footer.AddThemeConstantOverride("separation", 12);
		root.AddChild(footer);
		_backButton = new Button { Text = "UI_BACK", CustomMinimumSize = new Vector2(160, 40) };
		_backButton.Pressed += Close;
		footer.AddChild(_backButton);
		Button folderButton = new Button { Text = "MODS_OPEN_FOLDER", CustomMinimumSize = new Vector2(0, 40) };
		folderButton.Pressed += () => OpenFolder(ModLoader.UserModsDirectory);
		footer.AddChild(folderButton);
		Button rescanButton = new Button { Text = "MODS_RESCAN", CustomMinimumSize = new Vector2(0, 40) };
		rescanButton.Pressed += () =>
		{
			ModLoader.Rescan();
			Refresh();
		};
		footer.AddChild(rescanButton);
		Button storeButton = new Button { Text = "MODS_STORE", CustomMinimumSize = new Vector2(0, 40) };
		storeButton.Pressed += OpenStore;
		footer.AddChild(storeButton);
		Button tutorialsButton = new Button { Text = "MODS_TUTORIALS", CustomMinimumSize = new Vector2(0, 40) };
		tutorialsButton.Pressed += OpenTutorials;
		footer.AddChild(tutorialsButton);
		Button studioButton = new Button { Text = "MODS_STUDIO", CustomMinimumSize = new Vector2(0, 40) };
		studioButton.Pressed += OpenStudio;
		footer.AddChild(studioButton);
		footer.AddChild(new Control { SizeFlagsHorizontal = SizeFlags.ExpandFill });
		_restartNotice = new Label { Text = "MODS_RESTART_NOTICE", VerticalAlignment = VerticalAlignment.Center, Visible = false };
		FontSize(_restartNotice, 14);
		_restartNotice.AddThemeColorOverride("font_color", Pending);
		footer.AddChild(_restartNotice);
		_restartButton = new Button { Text = "MODS_RESTART", CustomMinimumSize = new Vector2(0, 40), Visible = false };
		_restartButton.Pressed += RestartGame;
		footer.AddChild(_restartButton);

		_built = true;
	}

	public override void _Input(InputEvent @event)
	{
		if (Visible && @event.IsActionPressed("ui_cancel"))
		{
			Close();
			GetViewport().SetInputAsHandled();
		}
	}

	// ------------------------------------------------------------------ opening / closing

	public void Open()
	{
		if (!_built)
		{
			return;
		}
		_gameMain.Visible = false;
		Visible = true;
		ModLoader.Rescan();
		Refresh();
		Modulate = new Color(1, 1, 1, 0);
		CreateTween().TweenProperty(this, "modulate:a", 1f, 0.18);
		if (_rows.Count > 0 && _rows.TryGetValue(_selectedKey ?? "", out RowRefs? selected))
		{
			selected.Button.GrabFocus();
		}
		else
		{
			_backButton.GrabFocus();
		}
	}

	public void Close()
	{
		Visible = false;
		_gameMain.Visible = true;
		_openButton.GrabFocus();
	}

	private void RestartGame()
	{
		// Godot restarts the process after exit; the original command line is preserved in the arguments.
		List<string> args = new List<string>(OS.GetCmdlineArgs());
		string[] user = OS.GetCmdlineUserArgs();
		if (user.Length > 0)
		{
			args.Add("--");
			args.AddRange(user);
		}
		OS.SetRestartOnExit(true, args.ToArray());
		GetTree().Quit();
	}

	private static void OpenFolder(string path)
	{
		try
		{
			OS.ShellShowInFileManager(path, true);
		}
		catch (Exception ex)
		{
			Global.Log(LogSeverity.ERROR, "[ModLoader] Failed to open the folder: " + ex.Message);
		}
	}

	// ------------------------------------------------------------------ list

	private void Refresh()
	{
		int installed = ModLoader.Mods.Count;
		_summary.Text = string.Format(Tr("MODS_SUMMARY"), installed, ModLoader.LoadedCount, ModLoader.FailedCount + ModLoader.Problems.Count);
		BuildList();
		UpdateFooter();
		BuildDetails();
	}

	private void UpdateFooter()
	{
		bool pending = ModLoader.HasPendingChanges;
		_restartNotice.Visible = pending;
		_restartButton.Visible = pending;
	}

	private void BuildList()
	{
		foreach (Node child in _list.GetChildren())
		{
			child.QueueFree();
		}
		_rows.Clear();

		List<ModInfo> mods = ModLoader.Mods.OrderBy(m => m.Manifest.LocalizedName, StringComparer.CurrentCultureIgnoreCase).ToList();
		if (mods.Count == 0 && ModLoader.Problems.Count == 0)
		{
			VBoxContainer empty = new VBoxContainer();
			empty.AddThemeConstantOverride("separation", 8);
			Label text = new Label { Text = Tr("MODS_EMPTY"), AutowrapMode = TextServer.AutowrapMode.WordSmart };
			FontSize(text, 14);
			text.AddThemeColorOverride("font_color", Grey);
			empty.AddChild(text);
			Label path = new Label { Text = ModLoader.UserModsDirectory, AutowrapMode = TextServer.AutowrapMode.Arbitrary };
			FontSize(path, 12);
			path.AddThemeColorOverride("font_color", Mint);
			empty.AddChild(path);
			_list.AddChild(empty);
			_selectedKey = null;
			return;
		}

		foreach (ModInfo mod in mods)
		{
			AddRow(mod);
		}
		foreach (ModProblem problem in ModLoader.Problems)
		{
			AddProblemRow(problem);
		}
		if (_selectedKey == null || !_rows.ContainsKey(_selectedKey))
		{
			_selectedKey = _rows.Keys.FirstOrDefault();
		}
		StyleRows();
	}

	private void AddRow(ModInfo mod)
	{
		RowRefs refs = new RowRefs { Mod = mod };
		Button row = NewRowButton();
		refs.Button = row;
		string key = mod.Id;
		row.Pressed += () => Select(key);
		_rows[key] = refs;
		_list.AddChild(row);

		HBoxContainer content = RowContent(row);
		content.AddChild(MakeAvatar(mod, 40));
		VBoxContainer texts = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsVertical = SizeFlags.ShrinkCenter, MouseFilter = MouseFilterEnum.Ignore };
		texts.AddThemeConstantOverride("separation", 2);
		content.AddChild(texts);
		Label name = new Label { Text = mod.Manifest.LocalizedName, ClipText = true, TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis, MouseFilter = MouseFilterEnum.Ignore };
		FontSize(name, 14);
		texts.AddChild(name);
		refs.Sub = new Label { ClipText = true, TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis, MouseFilter = MouseFilterEnum.Ignore };
		FontSize(refs.Sub, 11);
		texts.AddChild(refs.Sub);

		refs.Dot = MakeDot();
		content.AddChild(refs.Dot);
		refs.Switch = new ModSwitch { Value = ModLoader.IsEnabled(mod.Id) };
		refs.Switch.Toggled += on => OnToggled(mod, on);
		content.AddChild(refs.Switch);
		UpdateRow(refs);
	}

	private void AddProblemRow(ModProblem problem)
	{
		RowRefs refs = new RowRefs();
		Button row = NewRowButton();
		refs.Button = row;
		string key = "problem:" + problem.Directory;
		row.Pressed += () => Select(key);
		_rows[key] = refs;
		_list.AddChild(row);

		HBoxContainer content = RowContent(row);
		PanelContainer avatar = new PanelContainer { CustomMinimumSize = new Vector2(40, 40), MouseFilter = MouseFilterEnum.Ignore };
		avatar.AddThemeStyleboxOverride("panel", Flat(new Color(0.45f, 0.1f, 0.14f), radius: 5));
		avatar.AddChild(new Label { Text = "!", HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, MouseFilter = MouseFilterEnum.Ignore });
		content.AddChild(avatar);
		VBoxContainer texts = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsVertical = SizeFlags.ShrinkCenter, MouseFilter = MouseFilterEnum.Ignore };
		content.AddChild(texts);
		Label name = new Label { Text = problem.FolderName, ClipText = true, TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis, MouseFilter = MouseFilterEnum.Ignore };
		FontSize(name, 14);
		texts.AddChild(name);
		Label sub = new Label { Text = Tr("MODS_BROKEN"), MouseFilter = MouseFilterEnum.Ignore };
		FontSize(sub, 11);
		sub.AddThemeColorOverride("font_color", Bad);
		texts.AddChild(sub);
		Panel dot = MakeDot();
		SetDotColor(dot, Bad);
		content.AddChild(dot);
	}

	private static Button NewRowButton()
	{
		return new Button
		{
			CustomMinimumSize = new Vector2(0, 62),
			SizeFlagsHorizontal = SizeFlags.ExpandFill,
			ClipContents = true,
			FocusMode = FocusModeEnum.All
		};
	}

	private static HBoxContainer RowContent(Button row)
	{
		MarginContainer margin = new MarginContainer { MouseFilter = MouseFilterEnum.Ignore };
		margin.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
		margin.AddThemeConstantOverride("margin_left", 10);
		margin.AddThemeConstantOverride("margin_right", 12);
		margin.AddThemeConstantOverride("margin_top", 8);
		margin.AddThemeConstantOverride("margin_bottom", 8);
		row.AddChild(margin);
		HBoxContainer content = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
		content.AddThemeConstantOverride("separation", 10);
		margin.AddChild(content);
		return content;
	}

	private void StyleRows()
	{
		foreach (KeyValuePair<string, RowRefs> pair in _rows)
		{
			bool selected = pair.Key == _selectedKey;
			Button button = pair.Value.Button;
			StyleBoxFlat normal = Flat(selected ? new Color(0.357f, 0.192f, 0.22f) : new Color(0.196f, 0.169f, 0.157f, 0.85f), selected ? Accent : new Color(0, 0, 0, 0), selected ? 2 : 0, 5);
			StyleBoxFlat hover = Flat(new Color(0.357f, 0.192f, 0.22f), Accent, 2, 5);
			StyleBoxFlat focus = Flat(new Color(0, 0, 0, 0), new Color(1, 1, 1, 0.85f), 1, 5);
			button.AddThemeStyleboxOverride("normal", normal);
			button.AddThemeStyleboxOverride("pressed", normal);
			button.AddThemeStyleboxOverride("hover", hover);
			button.AddThemeStyleboxOverride("hover_pressed", hover);
			button.AddThemeStyleboxOverride("focus", focus);
		}
	}

	private void UpdateRow(RowRefs refs)
	{
		if (refs.Mod == null || refs.Sub == null || refs.Dot == null)
		{
			return;
		}
		(string status, Color color) = StatusOf(refs.Mod);
		string by = string.IsNullOrWhiteSpace(refs.Mod.Manifest.Author) ? "" : "  |  " + refs.Mod.Manifest.Author;
		refs.Sub.Text = $"v{refs.Mod.Manifest.Version}{by}";
		refs.Sub.AddThemeColorOverride("font_color", Grey);
		SetDotColor(refs.Dot, color);
	}

	private void Select(string key)
	{
		_selectedKey = key;
		StyleRows();
		BuildDetails();
	}

	private void OnToggled(ModInfo mod, bool enabled)
	{
		_selectedKey = mod.Id;
		ModLoader.SetEnabled(mod.Id, enabled);
		Refresh();
	}

	private void OpenStore()
	{
		if (_store == null)
		{
			_store = new ModStore { Name = "ModStore" };
			_store.Setup(() =>
			{
				ModLoader.Rescan();
				Refresh();
			});
			AddChild(_store);
		}
		_store.Open();
	}

	private void OpenTutorials()
	{
		if (_tutorials == null)
		{
			_tutorials = new ModTutorials { Name = "ModTutorials" };
			_tutorials.Setup(Refresh);
			AddChild(_tutorials);
		}
		_tutorials.Open();
	}

	private void OpenStudio()
	{
		if (_studio == null)
		{
			_studio = new ModStudio { Name = "ModStudio" };
			_studio.Setup(Refresh);
			AddChild(_studio);
		}
		_studio.Open();
	}

	private (string, Color) StatusOf(ModInfo mod)
	{
		bool want = ModLoader.IsEnabled(mod.Id);
		if (want != mod.EnabledAtStart)
		{
			return (Tr(want ? "MODS_STATUS_ENABLE_PENDING" : "MODS_STATUS_DISABLE_PENDING"), Pending);
		}
		return mod.State switch
		{
			ModState.Loaded => (Tr("MODS_STATUS_LOADED"), Good),
			ModState.Failed => (Tr("MODS_STATUS_FAILED"), Bad),
			_ => (Tr("MODS_STATUS_DISABLED"), Off)
		};
	}

	// ------------------------------------------------------------------ details

	private void BuildDetails()
	{
		foreach (Node child in _details.GetChildren())
		{
			child.QueueFree();
		}
		if (_selectedKey == null || !_rows.TryGetValue(_selectedKey, out RowRefs? refs))
		{
			Label hint = new Label { Text = Tr("MODS_SELECT"), HorizontalAlignment = HorizontalAlignment.Center, AutowrapMode = TextServer.AutowrapMode.WordSmart, SizeFlagsVertical = SizeFlags.ExpandFill, VerticalAlignment = VerticalAlignment.Center };
			FontSize(hint, 14);
			hint.AddThemeColorOverride("font_color", Grey);
			_details.AddChild(hint);
			return;
		}
		if (refs.Mod != null)
		{
			BuildModDetails(refs.Mod);
		}
		else
		{
			ModProblem? problem = ModLoader.Problems.FirstOrDefault(p => "problem:" + p.Directory == _selectedKey);
			if (problem != null)
			{
				BuildProblemDetails(problem);
			}
		}
	}

	private void BuildProblemDetails(ModProblem problem)
	{
		Label title = new Label { Text = problem.FolderName, AutowrapMode = TextServer.AutowrapMode.Arbitrary };
		FontSize(title, 24);
		_details.AddChild(title);
		_details.AddChild(ErrorBox(problem.Error));
		AddKeyValue(_details, Tr("MODS_FOLDER"), problem.Directory, Grey);
		Button show = new Button { Text = "MODS_SHOW_FOLDER", CustomMinimumSize = new Vector2(0, 34), SizeFlagsHorizontal = SizeFlags.ShrinkBegin };
		show.Pressed += () => OpenFolder(problem.Directory);
		_details.AddChild(show);
	}

	private void BuildModDetails(ModInfo mod)
	{
		ModManifest manifest = mod.Manifest;

		// Header
		HBoxContainer head = new HBoxContainer();
		head.AddThemeConstantOverride("separation", 14);
		_details.AddChild(head);
		head.AddChild(MakeAvatar(mod, 64));
		VBoxContainer titles = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsVertical = SizeFlags.ShrinkCenter };
		titles.AddThemeConstantOverride("separation", 4);
		head.AddChild(titles);
		Label name = new Label { Text = manifest.LocalizedName, AutowrapMode = TextServer.AutowrapMode.WordSmart };
		FontSize(name, 24);
		titles.AddChild(name);
		string author = string.IsNullOrWhiteSpace(manifest.Author) ? "" : $"   {Tr("MODS_AUTHOR")}: {manifest.Author}";
		Label meta = new Label { Text = $"{Tr("MODS_VERSION")} {manifest.Version}{author}", AutowrapMode = TextServer.AutowrapMode.WordSmart };
		FontSize(meta, 12);
		meta.AddThemeColorOverride("font_color", Grey);
		titles.AddChild(meta);

		// Status and toggle
		(string status, Color color) = StatusOf(mod);
		HBoxContainer statusRow = new HBoxContainer();
		statusRow.AddThemeConstantOverride("separation", 10);
		_details.AddChild(statusRow);
		Panel dot = MakeDot();
		SetDotColor(dot, color);
		statusRow.AddChild(dot);
		Label statusLabel = new Label { Text = status, SizeFlagsHorizontal = SizeFlags.ExpandFill, VerticalAlignment = VerticalAlignment.Center };
		FontSize(statusLabel, 14);
		statusLabel.AddThemeColorOverride("font_color", color);
		statusRow.AddChild(statusLabel);
		Label enabledLabel = new Label { Text = Tr("MODS_ENABLED"), VerticalAlignment = VerticalAlignment.Center };
		FontSize(enabledLabel, 14);
		statusRow.AddChild(enabledLabel);
		ModSwitch big = new ModSwitch { Value = ModLoader.IsEnabled(mod.Id), CustomMinimumSize = new Vector2(52, 26) };
		big.Toggled += on => OnToggled(mod, on);
		statusRow.AddChild(big);

		if (mod.State == ModState.Failed && !string.IsNullOrWhiteSpace(mod.Error))
		{
			_details.AddChild(ErrorBox(mod.Error));
		}
		List<string> dependents = ModLoader.GetDependents(mod.Id).Where(d => d.State == ModState.Loaded).Select(d => d.Manifest.LocalizedName).ToList();
		if (dependents.Count > 0 && !ModLoader.IsEnabled(mod.Id))
		{
			Label warning = new Label { Text = string.Format(Tr("MODS_WARN_DEPENDENTS"), string.Join(", ", dependents)), AutowrapMode = TextServer.AutowrapMode.WordSmart };
			FontSize(warning, 12);
			warning.AddThemeColorOverride("font_color", Pending);
			_details.AddChild(warning);
		}

		// Description
		AddSection(Tr("MODS_DESCRIPTION"));
		string descriptionText = manifest.LocalizedDescription;
		Label description = new Label
		{
			Text = string.IsNullOrWhiteSpace(descriptionText) ? Tr("MODS_NO_DESCRIPTION") : descriptionText,
			AutowrapMode = TextServer.AutowrapMode.WordSmart
		};
		FontSize(description, 14);
		description.AddThemeColorOverride("font_color", string.IsNullOrWhiteSpace(descriptionText) ? Off : new Color(0.92f, 0.92f, 0.92f));
		_details.AddChild(description);

		// Contents
		AddSection(Tr("MODS_CONTENTS"));
		bool any = false;
		if (manifest.Assemblies.Count > 0)
		{
			AddKeyValue(_details, Tr("MODS_CONTENT_CODE"), string.Join(", ", manifest.Assemblies));
			any = true;
		}
		if (manifest.Content.Count > 0)
		{
			AddKeyValue(_details, Tr("MODS_CONTENT_DATA"), string.Join(", ", manifest.Content.Select(c => c.Type).Distinct()));
			any = true;
		}
		if (manifest.Translations.Count > 0)
		{
			AddKeyValue(_details, Tr("MODS_CONTENT_TRANSLATIONS"), string.Join(", ", manifest.Translations));
			any = true;
		}
		if (manifest.Packs.Count > 0)
		{
			AddKeyValue(_details, Tr("MODS_CONTENT_PACKS"), string.Join(", ", manifest.Packs));
			any = true;
		}
		if (!any)
		{
			AddKeyValue(_details, "", Tr("MODS_CONTENT_NONE"), Off);
		}

		// Dependencies
		if (manifest.Dependencies.Count > 0)
		{
			AddSection(Tr("MODS_DEPENDENCIES"));
			foreach (ModDependency dep in manifest.Dependencies)
			{
				ModInfo? target = ModLoader.GetMod(dep.Id);
				string state;
				Color stateColor;
				if (target != null && target.State == ModState.Loaded)
				{
					state = Tr("MODS_DEP_FOUND");
					stateColor = Good;
				}
				else if (dep.Optional)
				{
					state = Tr("MODS_DEP_OPTIONAL");
					stateColor = Off;
				}
				else
				{
					state = Tr("MODS_DEP_MISSING");
					stateColor = Bad;
				}
				string version = dep.MinVersion != null ? $" >= {dep.MinVersion}" : "";
				AddKeyValue(_details, dep.Id + version, state, stateColor);
			}
		}
		List<string> requiredBy = ModLoader.GetDependents(mod.Id).Select(d => d.Manifest.LocalizedName).ToList();
		if (requiredBy.Count > 0)
		{
			AddSection(Tr("MODS_REQUIRED_BY"));
			AddKeyValue(_details, "", string.Join(", ", requiredBy));
		}

		// Technical information
		AddSection("ID / API");
		AddKeyValue(_details, "ID", manifest.Id);
		AddKeyValue(_details, "API", manifest.ApiVersion.ToString());
		AddKeyValue(_details, Tr("MODS_FOLDER"), mod.Directory, Grey);
		Button show = new Button { Text = "MODS_SHOW_FOLDER", CustomMinimumSize = new Vector2(0, 34), SizeFlagsHorizontal = SizeFlags.ShrinkBegin };
		show.Pressed += () => OpenFolder(mod.Directory);
		_details.AddChild(show);
	}

	private Control ErrorBox(string message)
	{
		PanelContainer box = new PanelContainer();
		box.AddThemeStyleboxOverride("panel", Flat(new Color(0.32f, 0.07f, 0.1f, 0.92f), Accent, 2, 5));
		VBoxContainer inner = new VBoxContainer();
		inner.AddThemeConstantOverride("separation", 4);
		Label caption = new Label { Text = Tr("MODS_ERROR"), Uppercase = true };
		FontSize(caption, 12);
		caption.AddThemeColorOverride("font_color", Bad);
		inner.AddChild(caption);
		Label text = new Label { Text = message, AutowrapMode = TextServer.AutowrapMode.WordSmart };
		FontSize(text, 12);
		text.AddThemeColorOverride("font_color", new Color(1f, 0.85f, 0.85f));
		inner.AddChild(text);
		box.AddChild(Padded(inner, 10));
		return box;
	}

	private void AddSection(string title)
	{
		Label label = new Label { Text = title, Uppercase = true };
		FontSize(label, 12);
		label.AddThemeColorOverride("font_color", Mint);
		_details.AddChild(label);
	}

	private static void AddKeyValue(Container parent, string key, string value, Color? valueColor = null)
	{
		HBoxContainer row = new HBoxContainer();
		row.AddThemeConstantOverride("separation", 12);
		if (key.Length > 0)
		{
			Label k = new Label { Text = key, CustomMinimumSize = new Vector2(150, 0), AutowrapMode = TextServer.AutowrapMode.Arbitrary, SizeFlagsVertical = SizeFlags.ShrinkBegin };
			FontSize(k, 12);
			k.AddThemeColorOverride("font_color", Grey);
			row.AddChild(k);
		}
		Label v = new Label { Text = value, SizeFlagsHorizontal = SizeFlags.ExpandFill, AutowrapMode = TextServer.AutowrapMode.Arbitrary };
		FontSize(v, 12);
		if (valueColor.HasValue)
		{
			v.AddThemeColorOverride("font_color", valueColor.Value);
		}
		row.AddChild(v);
		parent.AddChild(row);
	}

	// ------------------------------------------------------------------ small helpers

	private static Control MakeAvatar(ModInfo mod, int size)
	{
		Texture2D? icon = mod.GetIcon();
		if (icon != null)
		{
			return new TextureRect
			{
				Texture = icon,
				ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
				StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
				CustomMinimumSize = new Vector2(size, size),
				MouseFilter = MouseFilterEnum.Ignore
			};
		}
		int hash = 0;
		foreach (char c in mod.Id)
		{
			hash = (hash * 31 + c) & 0x7fffffff;
		}
		PanelContainer panel = new PanelContainer { CustomMinimumSize = new Vector2(size, size), SizeFlagsVertical = SizeFlags.ShrinkCenter, MouseFilter = MouseFilterEnum.Ignore };
		panel.AddThemeStyleboxOverride("panel", Flat(AvatarColors[hash % AvatarColors.Length], new Color(1, 1, 1, 0.18f), 2, 5));
		string localizedName = mod.Manifest.LocalizedName;
		string letter = string.IsNullOrWhiteSpace(localizedName) ? "?" : localizedName.Trim()[..1].ToUpperInvariant();
		Label label = new Label { Text = letter, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, MouseFilter = MouseFilterEnum.Ignore };
		FontSize(label, size >= 56 ? 30 : 18);
		panel.AddChild(label);
		return panel;
	}

	private static Panel MakeDot()
	{
		return new Panel { CustomMinimumSize = new Vector2(10, 10), SizeFlagsVertical = SizeFlags.ShrinkCenter, MouseFilter = MouseFilterEnum.Ignore };
	}

	private static void SetDotColor(Panel dot, Color color)
	{
		dot.AddThemeStyleboxOverride("panel", Flat(color, radius: 5));
	}

	private static PanelContainer MakePanel(Color color)
	{
		PanelContainer panel = new PanelContainer();
		panel.AddThemeStyleboxOverride("panel", Flat(color, radius: 5));
		return panel;
	}

	private static MarginContainer Padded(Control child, int padding)
	{
		MarginContainer margin = new MarginContainer();
		margin.AddThemeConstantOverride("margin_left", padding);
		margin.AddThemeConstantOverride("margin_right", padding);
		margin.AddThemeConstantOverride("margin_top", padding);
		margin.AddThemeConstantOverride("margin_bottom", padding);
		margin.AddChild(child);
		return margin;
	}

	private static StyleBoxFlat Flat(Color background, Color? border = null, int borderWidth = 0, int radius = 0)
	{
		StyleBoxFlat style = new StyleBoxFlat
		{
			BgColor = background,
			CornerRadiusTopLeft = radius,
			CornerRadiusTopRight = radius,
			CornerRadiusBottomLeft = radius,
			CornerRadiusBottomRight = radius,
			AntiAliasing = false
		};
		if (border.HasValue && borderWidth > 0)
		{
			style.BorderColor = border.Value;
			style.BorderWidthLeft = borderWidth;
			style.BorderWidthTop = borderWidth;
			style.BorderWidthRight = borderWidth;
			style.BorderWidthBottom = borderWidth;
		}
		return style;
	}

	private static void FontSize(Control control, int size)
	{
		control.AddThemeFontSizeOverride("font_size", size);
	}
}
