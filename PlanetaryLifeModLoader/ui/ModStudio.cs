using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.RegularExpressions;
using Godot;

namespace PlanetaryLife.Modding.Ui;

/// <summary>
/// In-game modding workbench: create a small JSON-only mod via a form, then edit its
/// mod.json/content/translations files with the built-in text editor. Restart applies changes.
/// </summary>
public partial class ModStudio : Control
{
	private static readonly Color Mint = new Color("a6fcdb");
	private static readonly Color Grey = new Color(0.72f, 0.72f, 0.72f);
	private static readonly Color Accent = new Color(0.706f, 0.125f, 0.165f);
	private static readonly Color Good = new Color(0.65f, 0.99f, 0.86f);
	private static readonly Color Bad = new Color(1f, 0.38f, 0.42f);
	private static readonly Color Pending = new Color(1f, 0.8f, 0.35f);
	private static readonly Regex IdRegex = new Regex("^[a-z0-9][a-z0-9_.\\-]{1,47}$", RegexOptions.Compiled);
	private static readonly JsonSerializerOptions JsonOptions = new JsonSerializerOptions { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
	private static readonly string[] KindNames = { "Новая часть тела", "Новый плод-орех", "Новая органелла", "Городское правило" };

	private sealed class StudioMod
	{
		public string Id = "";
		public string Name = "";
		public string Directory = "";
	}

	private OptionButton _kind = null!;
	private LineEdit _idInput = null!;
	private LineEdit _nameInput = null!;
	private LineEdit _descInput = null!;
	private Button _createButton = null!;
	private VBoxContainer _modList = null!;
	private VBoxContainer _fileList = null!;
	private Label _modTitle = null!;
	private Label _fileLabel = null!;
	private Label _status = null!;
	private TextEdit _editor = null!;
	private Button _saveButton = null!;
	private Button _restartButton = null!;
	private Button _backButton = null!;
	private bool _built;
	private Action? _onChanged;
	private string _currentModId = "";
	private string _currentDirectory = "";
	private string _currentFileRelative = "";

	public void Setup(Action onChanged)
	{
		_onChanged = onChanged;
	}

	public override void _Ready()
	{
		Visible = false;
		SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
		MouseFilter = MouseFilterEnum.Stop;

		ColorRect dim = new ColorRect { Color = new Color(0f, 0f, 0f, 0.86f), MouseFilter = MouseFilterEnum.Ignore };
		dim.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
		AddChild(dim);

		MarginContainer margin = new MarginContainer();
		margin.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
		margin.AddThemeConstantOverride("margin_left", 56);
		margin.AddThemeConstantOverride("margin_right", 56);
		margin.AddThemeConstantOverride("margin_top", 28);
		margin.AddThemeConstantOverride("margin_bottom", 24);
		AddChild(margin);

		VBoxContainer root = new VBoxContainer();
		root.AddThemeConstantOverride("separation", 10);
		margin.AddChild(root);

		HBoxContainer header = new HBoxContainer();
		root.AddChild(header);
		Label title = new Label { Text = "MODS_STUDIO", Uppercase = true };
		FontSize(title, 30);
		title.AddThemeColorOverride("font_color", new Color("ff0000"));
		header.AddChild(title);
		header.AddChild(new Control { SizeFlagsHorizontal = SizeFlags.ExpandFill });
		Label hint = new Label { Text = "Создай маленький мод и отредактируй его файлы прямо в игре", VerticalAlignment = VerticalAlignment.Center };
		FontSize(hint, 13);
		hint.AddThemeColorOverride("font_color", Mint);
		header.AddChild(hint);
		root.AddChild(new ColorRect { Color = new Color(Accent, 0.9f), CustomMinimumSize = new Vector2(0, 2), MouseFilter = MouseFilterEnum.Ignore });

		HBoxContainer body = new HBoxContainer { SizeFlagsVertical = SizeFlags.ExpandFill };
		body.AddThemeConstantOverride("separation", 16);
		root.AddChild(body);

		// Left: create form + installed mods.
		PanelContainer leftPanel = MakePanel(new Color(0.196f, 0.169f, 0.157f, 0.62f));
		leftPanel.CustomMinimumSize = new Vector2(390, 0);
		leftPanel.SizeFlagsHorizontal = SizeFlags.ExpandFill;
		leftPanel.SizeFlagsStretchRatio = 0.75f;
		body.AddChild(leftPanel);
		VBoxContainer left = new VBoxContainer();
		left.AddThemeConstantOverride("separation", 7);
		leftPanel.AddChild(Padded(left, 12));
		Label createTitle = new Label { Text = "СОЗДАТЬ МОД", Uppercase = true };
		FontSize(createTitle, 14);
		createTitle.AddThemeColorOverride("font_color", Mint);
		left.AddChild(createTitle);
		_kind = new OptionButton { SizeFlagsHorizontal = SizeFlags.ExpandFill };
		foreach (string kindName in KindNames)
		{
			_kind.AddItem(kindName);
		}
		left.AddChild(_kind);
		_idInput = new LineEdit { PlaceholderText = "id: my_first_mod (латиница)", SizeFlagsHorizontal = SizeFlags.ExpandFill };
		left.AddChild(_idInput);
		_nameInput = new LineEdit { PlaceholderText = "Название мода", SizeFlagsHorizontal = SizeFlags.ExpandFill };
		left.AddChild(_nameInput);
		_descInput = new LineEdit { PlaceholderText = "Короткое описание", SizeFlagsHorizontal = SizeFlags.ExpandFill };
		left.AddChild(_descInput);
		_createButton = new Button { Text = "+ Создать мод", CustomMinimumSize = new Vector2(0, 36) };
		_createButton.Pressed += CreateMod;
		left.AddChild(_createButton);
		Label idHint = new Label { Text = "id: латиница, цифры, _ . - (от 2 символов). Файлы появятся в mods.", AutowrapMode = TextServer.AutowrapMode.WordSmart };
		FontSize(idHint, 11);
		idHint.AddThemeColorOverride("font_color", Grey);
		left.AddChild(idHint);
		left.AddChild(new HSeparator());
		Label modsTitle = new Label { Text = "МОИ МОДЫ", Uppercase = true };
		FontSize(modsTitle, 14);
		modsTitle.AddThemeColorOverride("font_color", Mint);
		left.AddChild(modsTitle);
		ScrollContainer modsScroll = new ScrollContainer { SizeFlagsVertical = SizeFlags.ExpandFill, HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
		left.AddChild(modsScroll);
		_modList = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
		_modList.AddThemeConstantOverride("separation", 5);
		modsScroll.AddChild(_modList);

		// Right: files + editor.
		PanelContainer rightPanel = MakePanel(new Color(0.133f, 0.11f, 0.102f, 0.86f));
		rightPanel.SizeFlagsHorizontal = SizeFlags.ExpandFill;
		rightPanel.SizeFlagsStretchRatio = 1.6f;
		body.AddChild(rightPanel);
		VBoxContainer right = new VBoxContainer();
		right.AddThemeConstantOverride("separation", 7);
		rightPanel.AddChild(Padded(right, 12));
		_modTitle = new Label { Text = "Выбери мод слева или создай новый", AutowrapMode = TextServer.AutowrapMode.WordSmart };
		FontSize(_modTitle, 18);
		_modTitle.AddThemeColorOverride("font_color", new Color(0.95f, 0.95f, 0.95f));
		right.AddChild(_modTitle);
		HBoxContainer editorArea = new HBoxContainer { SizeFlagsVertical = SizeFlags.ExpandFill };
		editorArea.AddThemeConstantOverride("separation", 10);
		right.AddChild(editorArea);

		PanelContainer filesPanel = MakePanel(new Color(0.095f, 0.085f, 0.078f, 0.9f));
		filesPanel.CustomMinimumSize = new Vector2(235, 0);
		editorArea.AddChild(filesPanel);
		ScrollContainer filesScroll = new ScrollContainer { HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled, SizeFlagsVertical = SizeFlags.ExpandFill };
		filesPanel.AddChild(Padded(filesScroll, 8));
		_fileList = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
		_fileList.AddThemeConstantOverride("separation", 4);
		filesScroll.AddChild(_fileList);

		VBoxContainer editorBox = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsVertical = SizeFlags.ExpandFill };
		editorBox.AddThemeConstantOverride("separation", 6);
		editorArea.AddChild(editorBox);
		_fileLabel = new Label { Text = "Файл не выбран", AutowrapMode = TextServer.AutowrapMode.WordSmart };
		FontSize(_fileLabel, 12);
		_fileLabel.AddThemeColorOverride("font_color", Mint);
		editorBox.AddChild(_fileLabel);
		_editor = new TextEdit
		{
			Editable = false,
			SelectingEnabled = true,
			WrapMode = TextEdit.LineWrappingMode.None,
			SizeFlagsVertical = SizeFlags.ExpandFill,
			SizeFlagsHorizontal = SizeFlags.ExpandFill,
			CustomMinimumSize = new Vector2(0, 380)
		};
		_editor.AddThemeFontSizeOverride("font_size", 12);
		editorBox.AddChild(_editor);
		_saveButton = new Button { Text = "Сохранить файл", CustomMinimumSize = new Vector2(0, 36) };
		_saveButton.Pressed += SaveFile;
		editorBox.AddChild(_saveButton);

		HBoxContainer footer = new HBoxContainer();
		footer.AddThemeConstantOverride("separation", 10);
		root.AddChild(footer);
		_backButton = new Button { Text = "UI_BACK", CustomMinimumSize = new Vector2(150, 38) };
		_backButton.Pressed += Close;
		footer.AddChild(_backButton);
		Button openFolder = new Button { Text = "MODS_OPEN_FOLDER", CustomMinimumSize = new Vector2(0, 38) };
		openFolder.Pressed += () => OpenFolder(ModLoader.UserModsDirectory);
		footer.AddChild(openFolder);
		_restartButton = new Button { Text = "MODS_RESTART", CustomMinimumSize = new Vector2(0, 38) };
		_restartButton.Pressed += RestartGame;
		footer.AddChild(_restartButton);
		footer.AddChild(new Control { SizeFlagsHorizontal = SizeFlags.ExpandFill });
		_status = new Label { VerticalAlignment = VerticalAlignment.Center, AutowrapMode = TextServer.AutowrapMode.WordSmart };
		FontSize(_status, 12);
		_status.AddThemeColorOverride("font_color", Pending);
		footer.AddChild(_status);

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

	public void Open()
	{
		if (!_built)
		{
			return;
		}
		Visible = true;
		ModLoader.Rescan();
		RefreshMods();
		_status.Text = "";
		Modulate = new Color(1, 1, 1, 0);
		CreateTween().TweenProperty(this, "modulate:a", 1f, 0.15);
		_backButton.GrabFocus();
	}

	public void Close()
	{
		Visible = false;
		_onChanged?.Invoke();
	}

	private void RefreshMods(string? selectId = null)
	{
		foreach (Node child in _modList.GetChildren())
		{
			child.QueueFree();
		}
		List<StudioMod> mods = new List<StudioMod>();
		string userRoot = Path.GetFullPath(ModLoader.UserModsDirectory).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
		foreach (ModInfo info in ModLoader.Mods.OrderBy(m => m.Manifest.LocalizedName, StringComparer.CurrentCultureIgnoreCase))
		{
			try
			{
				if (!Path.GetFullPath(info.Directory).StartsWith(userRoot, StringComparison.OrdinalIgnoreCase))
				{
					continue;
				}
				mods.Add(new StudioMod { Id = info.Id, Name = info.Manifest.LocalizedName, Directory = info.Directory });
			}
			catch
			{
				// ignore unreadable mod directories
			}
		}
		if (selectId != null)
		{
			_currentModId = selectId;
		}
		if (!mods.Any(m => m.Id == _currentModId))
		{
			_currentModId = mods.Count > 0 ? mods[0].Id : "";
		}
		ButtonGroup group = new ButtonGroup();
		foreach (StudioMod mod in mods)
		{
			StudioMod item = mod;
			Button button = new Button
			{
				Text = item.Name + "  [" + item.Id + "]",
				ToggleMode = true,
				ButtonGroup = group,
				Alignment = HorizontalAlignment.Left,
				CustomMinimumSize = new Vector2(0, 34),
				SizeFlagsHorizontal = SizeFlags.ExpandFill
			};
			button.ButtonPressed = item.Id == _currentModId;
			button.Pressed += () => SelectMod(item.Id);
			_modList.AddChild(button);
		}
		if (mods.Count == 0)
		{
			Label empty = new Label { Text = "Модов пока нет. Создай первый слева.", AutowrapMode = TextServer.AutowrapMode.WordSmart };
			FontSize(empty, 12);
			empty.AddThemeColorOverride("font_color", Grey);
			_modList.AddChild(empty);
		}
		SelectMod(_currentModId);
	}

	private void SelectMod(string modId)
	{
		StudioMod? mod = null;
		foreach (ModInfo info in ModLoader.Mods)
		{
			if (info.Id == modId)
			{
				mod = new StudioMod { Id = info.Id, Name = info.Manifest.LocalizedName, Directory = info.Directory };
				break;
			}
		}
		if (mod == null)
		{
			_currentModId = "";
			_currentDirectory = "";
			_modTitle.Text = "Выбери мод слева или создай новый";
			_fileList.ClearChildren();
			LoadFile("");
			return;
		}
		_currentModId = mod.Id;
		_currentDirectory = mod.Directory;
		_modTitle.Text = mod.Name + "  [" + mod.Id + "]";
		BuildFileList();
	}

	private void BuildFileList()
	{
		_fileList.ClearChildren();
		if (string.IsNullOrEmpty(_currentDirectory) || !Directory.Exists(_currentDirectory))
		{
			LoadFile("");
			return;
		}
		List<string> files = ListEditableFiles(_currentDirectory);
		ButtonGroup group = new ButtonGroup();
		string preferred = files.FirstOrDefault(f => f.StartsWith("content/", StringComparison.OrdinalIgnoreCase)) ?? files.FirstOrDefault() ?? "";
		foreach (string relative in files)
		{
			string rel = relative;
			Button button = new Button
			{
				Text = rel,
				ToggleMode = true,
				ButtonGroup = group,
				Alignment = HorizontalAlignment.Left,
				CustomMinimumSize = new Vector2(0, 30),
				SizeFlagsHorizontal = SizeFlags.ExpandFill
			};
			button.ButtonPressed = rel == preferred;
			button.Pressed += () => LoadFile(rel);
			_fileList.AddChild(button);
		}
		if (files.Count == 0)
		{
			Label empty = new Label { Text = "Нет текстовых файлов", };
			FontSize(empty, 12);
			empty.AddThemeColorOverride("font_color", Grey);
			_fileList.AddChild(empty);
		}
		LoadFile(preferred);
	}

	private void LoadFile(string relative)
	{
		_currentFileRelative = relative;
		if (string.IsNullOrEmpty(relative) || string.IsNullOrEmpty(_currentDirectory))
		{
			_fileLabel.Text = "Файл не выбран";
			_editor.Text = "";
			_editor.Editable = false;
			_saveButton.Disabled = true;
			return;
		}
		try
		{
			string path = Path.Combine(_currentDirectory, relative.Replace('/', Path.DirectorySeparatorChar));
			_editor.Text = File.ReadAllText(path);
			_editor.Editable = true;
			_editor.ScrollVertical = 0;
			_fileLabel.Text = relative;
			_saveButton.Disabled = false;
			_status.Text = "";
		}
		catch (Exception ex)
		{
			_editor.Text = "";
			_editor.Editable = false;
			_fileLabel.Text = relative + " — ошибка чтения";
			_saveButton.Disabled = true;
			SetStatus("Не удалось прочитать файл: " + ex.Message, Bad);
		}
	}

	private void SaveFile()
	{
		if (string.IsNullOrEmpty(_currentDirectory) || string.IsNullOrEmpty(_currentFileRelative))
		{
			return;
		}
		string text = _editor.Text;
		string path = Path.Combine(_currentDirectory, _currentFileRelative.Replace('/', Path.DirectorySeparatorChar));
		if (_currentFileRelative.EndsWith(".json", StringComparison.OrdinalIgnoreCase))
		{
			try
			{
				using JsonDocument doc = JsonDocument.Parse(text, new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
			}
			catch (JsonException ex)
			{
				SetStatus("JSON не сохранён: " + ex.Message, Bad);
				return;
			}
		}
		try
		{
			File.WriteAllText(path, text, new UTF8Encoding(false));
			ModLoader.Rescan();
			_onChanged?.Invoke();
			SetStatus("Сохранено. Перезапусти игру, чтобы применить изменения.", Good);
		}
		catch (Exception ex)
		{
			SetStatus("Ошибка сохранения: " + ex.Message, Bad);
		}
	}

	private void CreateMod()
	{
		string id = _idInput.Text.Trim().ToLowerInvariant();
		string name = _nameInput.Text.Trim();
		string description = _descInput.Text.Trim();
		if (!IdRegex.IsMatch(id))
		{
			SetStatus("id: латиница, цифры, _ . - (от 2 до 48 символов)", Bad);
			return;
		}
		if (name.Length == 0)
		{
			name = id;
		}
		if (description.Length == 0)
		{
			description = name;
		}
		string folder = Path.Combine(ModLoader.UserModsDirectory, id);
		if (Directory.Exists(folder) || ModLoader.GetMod(id) != null)
		{
			SetStatus("Мод с таким id уже существует: " + id, Bad);
			return;
		}
		try
		{
			Dictionary<string, string> files = BuildFiles(_kind.Selected, id, name, description);
			foreach (KeyValuePair<string, string> pair in files)
			{
				string path = Path.Combine(folder, pair.Key.Replace('/', Path.DirectorySeparatorChar));
				string? directory = Path.GetDirectoryName(path);
				if (!string.IsNullOrEmpty(directory))
				{
					Directory.CreateDirectory(directory);
				}
				File.WriteAllText(path, pair.Value, new UTF8Encoding(false));
			}
			ModLoader.Rescan();
			_currentModId = id;
			RefreshMods(id);
			_onChanged?.Invoke();
			SetStatus("Мод создан: " + id + ". Отредактируй файл и перезапусти игру.", Good);
		}
		catch (Exception ex)
		{
			SetStatus("Ошибка создания: " + ex.Message, Bad);
		}
	}

	private static Dictionary<string, string> BuildFiles(int kind, string id, string name, string description)
	{
		Dictionary<string, string> files = new Dictionary<string, string>();
		string keyBase = KeyFromId(id);
		bool rule = kind == 3;
		string nameKey = rule ? keyBase + "_RULE_NAME" : keyBase + "_NAME";
		string descKey = keyBase + "_DESC";

		Dictionary<string, object?> manifest = new Dictionary<string, object?>
		{
			["id"] = id,
			["name"] = new Dictionary<string, string> { ["en"] = name, ["ru"] = name },
			["version"] = "1.0.0",
			["author"] = "you",
			["description"] = new Dictionary<string, string> { ["en"] = description, ["ru"] = description },
			["apiVersion"] = 1,
			["gameVersion"] = "0.7.8.6"
		};
		files["mod.json"] = JsonSerializer.Serialize(manifest, JsonOptions);

		string contentPath;
		if (kind == 0)
		{
			contentPath = "content/lifeform_components/" + id + "_body.json";
			Dictionary<string, object?> content = new Dictionary<string, object?>
			{
				["extends"] = "bd_01",
				["Name"] = nameKey,
				["Description"] = descKey,
				["EnergyConsumed"] = 3,
				["PropertyDefense"] = 3,
				["TaxonomyTerm"] = "Novum"
			};
			files[contentPath] = JsonSerializer.Serialize(content, JsonOptions);
		}
		else if (kind == 1)
		{
			contentPath = "content/plant_components/" + id + "_fruit.json";
			Dictionary<string, object?> content = new Dictionary<string, object?>
			{
				["extends"] = "p_fr_01",
				["Name"] = nameKey,
				["Description"] = descKey,
				["NutritionalValue"] = 8,
				["EnergyConsumed"] = 4,
				["ReproductionRate"] = 2,
				["TaxonomyTerm"] = "Novum"
			};
			files[contentPath] = JsonSerializer.Serialize(content, JsonOptions);
		}
		else if (kind == 2)
		{
			contentPath = "content/cell_components/" + id + "_organelle.json";
			Dictionary<string, object?> content = new Dictionary<string, object?>
			{
				["extends"] = "cell_01_lysosomes",
				["Name"] = nameKey,
				["Description"] = descKey,
				["LifeExtra"] = 12,
				["Defense"] = 2,
				["Speed"] = 1.2,
				["ComponentColor"] = "#55CCFF",
				["TaxonomyTerm"] = "Novum"
			};
			files[contentPath] = JsonSerializer.Serialize(content, JsonOptions);
		}
		else
		{
			contentPath = "content/rules/" + id + "_rule.json";
			Dictionary<string, object?> content = new Dictionary<string, object?>
			{
				["Name"] = nameKey,
				["RuleType"] = "CITY_RULE",
				["RuleGroup"] = "NONE",
				["Properties"] = new[]
				{
					new Dictionary<string, object?> { ["Property"] = "CITY_PROPERTY_HAPPINESS", ["Calculation"] = "SUM", ["Value"] = 8.0 },
					new Dictionary<string, object?> { ["Property"] = "CITY_RESOURCE_FOOD", ["Calculation"] = "PERCENTAGE", ["Value"] = -3.0 }
				}
			};
			files[contentPath] = JsonSerializer.Serialize(content, JsonOptions);
		}

		Dictionary<string, string> en = new Dictionary<string, string> { [nameKey] = name };
		Dictionary<string, string> ru = new Dictionary<string, string> { [nameKey] = name };
		if (!rule)
		{
			en[descKey] = description;
			ru[descKey] = description;
		}
		Dictionary<string, object> translations = new Dictionary<string, object> { ["en"] = en, ["ru"] = ru };
		files["translations/strings.json"] = JsonSerializer.Serialize(translations, JsonOptions);
		files["README.md"] = "# " + name + "\n\nCreated in the in-game Modding studio.\n\n- mod id: `" + id + "`\n- editable file: `" + contentPath + "`\n\nChange values in the JSON, save it here, then restart the game.\n";
		return files;
	}

	private static string KeyFromId(string id)
	{
		StringBuilder builder = new StringBuilder();
		foreach (char c in id.ToUpperInvariant())
		{
			builder.Append(char.IsLetterOrDigit(c) ? c : '_');
		}
		return builder.ToString();
	}

	private static List<string> ListEditableFiles(string root)
	{
		List<string> result = new List<string>();
		try
		{
			foreach (string path in Directory.GetFiles(root, "*", SearchOption.AllDirectories))
			{
				string ext = Path.GetExtension(path).ToLowerInvariant();
				if (ext != ".json" && ext != ".md" && ext != ".txt" && ext != ".cs" && ext != ".csproj" && ext != ".csv")
				{
					continue;
				}
				string relative = Path.GetRelativePath(root, path).Replace('\\', '/');
				result.Add(relative);
			}
		}
		catch
		{
			// show empty list for unreadable folder
		}
		result.Sort((a, b) =>
		{
			if (a == "mod.json") return -1;
			if (b == "mod.json") return 1;
			bool ca = a.StartsWith("content/", StringComparison.OrdinalIgnoreCase);
			bool cb = b.StartsWith("content/", StringComparison.OrdinalIgnoreCase);
			if (ca != cb) return ca ? -1 : 1;
			return string.Compare(a, b, StringComparison.OrdinalIgnoreCase);
		});
		return result;
	}

	private void SetStatus(string text, Color color)
	{
		_status.Text = text;
		_status.AddThemeColorOverride("font_color", color);
	}

	private static void RestartGame()
	{
		List<string> args = new List<string>(OS.GetCmdlineArgs());
		string[] user = OS.GetCmdlineUserArgs();
		if (user.Length > 0)
		{
			args.Add("--");
			args.AddRange(user);
		}
		OS.SetRestartOnExit(true, args.ToArray());
		(Engine.GetMainLoop() as SceneTree)?.Quit();
	}

	private static void OpenFolder(string path)
	{
		try
		{
			OS.ShellShowInFileManager(path, true);
		}
		catch
		{
			// unavailable in some environments
		}
	}

	private static PanelContainer MakePanel(Color color)
	{
		PanelContainer panel = new PanelContainer();
		StyleBoxFlat style = new StyleBoxFlat { BgColor = color, CornerRadiusTopLeft = 5, CornerRadiusTopRight = 5, CornerRadiusBottomLeft = 5, CornerRadiusBottomRight = 5 };
		panel.AddThemeStyleboxOverride("panel", style);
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

	private static void FontSize(Control control, int size)
	{
		control.AddThemeFontSizeOverride("font_size", size);
	}
}

internal static class ControlChildrenExtensions
{
	public static void ClearChildren(this Node node)
	{
		foreach (Node child in node.GetChildren())
		{
			child.QueueFree();
		}
	}
}
