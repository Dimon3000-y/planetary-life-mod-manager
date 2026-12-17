using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Godot;

namespace PlanetaryLife.Modding.Ui;

/// <summary>
/// Built-in beginner tutorial screen. The focus is small JSON-only mods (one body part,
/// one fruit/nut, one organelle, one rule) plus a short C# mechanics lesson.
/// Each JSON lesson can copy its code and create a ready starter mod in user://mods.
/// </summary>
public partial class ModTutorials : Control
{
	private sealed class TutorialDoc
	{
		public string Id = "";
		public string Kind = "";
		public string Title = "";
		public string Summary = "";
		public string[] Steps = Array.Empty<string>();
		public string Code = "";
		public string[] Tips = Array.Empty<string>();
		public string? Template;
	}

	private static readonly Color Mint = new Color("a6fcdb");
	private static readonly Color Grey = new Color(0.72f, 0.72f, 0.72f);
	private static readonly Color Dim = new Color(0.62f, 0.62f, 0.62f);
	private static readonly Color Accent = new Color(0.706f, 0.125f, 0.165f);
	private static readonly Color Good = new Color(0.65f, 0.99f, 0.86f);
	private static readonly Color Pending = new Color(1f, 0.8f, 0.35f);

	private VBoxContainer _list = null!;
	private VBoxContainer _details = null!;
	private ScrollContainer _detailsScroll = null!;
	private Label _status = null!;
	private Button _backButton = null!;
	private Button _copyButton = null!;
	private Button _templateButton = null!;
	private TutorialDoc? _current;
	private Action? _onChanged;
	private bool _built;

	private static readonly TutorialDoc[] Docs = BuildDocs();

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
		margin.AddThemeConstantOverride("margin_left", 64);
		margin.AddThemeConstantOverride("margin_right", 64);
		margin.AddThemeConstantOverride("margin_top", 32);
		margin.AddThemeConstantOverride("margin_bottom", 28);
		AddChild(margin);

		VBoxContainer root = new VBoxContainer();
		root.AddThemeConstantOverride("separation", 12);
		margin.AddChild(root);

		HBoxContainer header = new HBoxContainer();
		root.AddChild(header);
		Label title = new Label { Text = "MODS_TUTORIALS", Uppercase = true };
		FontSize(title, 30);
		title.AddThemeColorOverride("font_color", new Color("ff0000"));
		header.AddChild(title);
		header.AddChild(new Control { SizeFlagsHorizontal = SizeFlags.ExpandFill });
		Label hint = new Label { Text = "JSON → C# → мод в магазине", VerticalAlignment = VerticalAlignment.Center };
		FontSize(hint, 13);
		hint.AddThemeColorOverride("font_color", Mint);
		header.AddChild(hint);
		root.AddChild(new ColorRect { Color = new Color(Accent, 0.9f), CustomMinimumSize = new Vector2(0, 2), MouseFilter = MouseFilterEnum.Ignore });

		HBoxContainer body = new HBoxContainer { SizeFlagsVertical = SizeFlags.ExpandFill };
		body.AddThemeConstantOverride("separation", 16);
		root.AddChild(body);

		PanelContainer listPanel = MakePanel(new Color(0.196f, 0.169f, 0.157f, 0.62f));
		listPanel.CustomMinimumSize = new Vector2(350, 0);
		listPanel.SizeFlagsHorizontal = SizeFlags.ExpandFill;
		listPanel.SizeFlagsStretchRatio = 0.8f;
		body.AddChild(listPanel);
		VBoxContainer listBox = new VBoxContainer();
		listBox.AddThemeConstantOverride("separation", 10);
		listPanel.AddChild(Padded(listBox, 14));
		Label listTitle = new Label { Text = "УРОКИ", Uppercase = true };
		FontSize(listTitle, 14);
		listTitle.AddThemeColorOverride("font_color", Mint);
		listBox.AddChild(listTitle);
		ScrollContainer listScroll = new ScrollContainer { SizeFlagsVertical = SizeFlags.ExpandFill, HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
		listBox.AddChild(listScroll);
		_list = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
		_list.AddThemeConstantOverride("separation", 8);
		listScroll.AddChild(_list);

		PanelContainer detailsPanel = MakePanel(new Color(0.133f, 0.11f, 0.102f, 0.86f));
		detailsPanel.SizeFlagsHorizontal = SizeFlags.ExpandFill;
		detailsPanel.SizeFlagsStretchRatio = 1.45f;
		body.AddChild(detailsPanel);
		_detailsScroll = new ScrollContainer { HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled, FollowFocus = true };
		detailsPanel.AddChild(Padded(_detailsScroll, 18));
		_details = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
		_details.AddThemeConstantOverride("separation", 10);
		_detailsScroll.AddChild(_details);

		HBoxContainer footer = new HBoxContainer();
		footer.AddThemeConstantOverride("separation", 12);
		root.AddChild(footer);
		_backButton = new Button { Text = "UI_BACK", CustomMinimumSize = new Vector2(160, 40) };
		_backButton.Pressed += Close;
		footer.AddChild(_backButton);
		Button folder = new Button { Text = "MODS_OPEN_FOLDER", CustomMinimumSize = new Vector2(0, 40) };
		folder.Pressed += () => OpenFolder(ModLoader.UserModsDirectory);
		footer.AddChild(folder);
		_copyButton = new Button { Text = "MODS_TUTORIALS_COPY", CustomMinimumSize = new Vector2(0, 40), Visible = false };
		_copyButton.Pressed += CopyCode;
		footer.AddChild(_copyButton);
		_templateButton = new Button { Text = "MODS_TUTORIALS_CREATE", CustomMinimumSize = new Vector2(0, 40), Visible = false };
		_templateButton.Pressed += CreateStarter;
		footer.AddChild(_templateButton);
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
		BuildList();
		ShowDoc(_current ?? Docs[0]);
		Modulate = new Color(1, 1, 1, 0);
		CreateTween().TweenProperty(this, "modulate:a", 1f, 0.15);
		_backButton.GrabFocus();
	}

	public void Close()
	{
		Visible = false;
		_onChanged?.Invoke();
	}

	private void BuildList()
	{
		foreach (Node child in _list.GetChildren())
		{
			child.QueueFree();
		}
		ButtonGroup group = new ButtonGroup();
		foreach (TutorialDoc doc in Docs)
		{
			Button button = new Button
			{
				Text = doc.Title,
				ToggleMode = true,
				ButtonGroup = group,
				Alignment = HorizontalAlignment.Left,
				CustomMinimumSize = new Vector2(0, 40),
				SizeFlagsHorizontal = SizeFlags.ExpandFill
			};
			button.ButtonPressed = doc == _current;
			button.Pressed += () => ShowDoc(doc);
			_list.AddChild(button);
		}
	}

	private void ShowDoc(TutorialDoc doc)
	{
		_current = doc;
		_status.Text = "";
		foreach (Node child in _details.GetChildren())
		{
			child.QueueFree();
		}
		Label kind = new Label { Text = doc.Kind, AutowrapMode = TextServer.AutowrapMode.WordSmart };
		FontSize(kind, 12);
		kind.AddThemeColorOverride("font_color", Mint);
		_details.AddChild(kind);
		Label title = new Label { Text = doc.Title, AutowrapMode = TextServer.AutowrapMode.WordSmart };
		FontSize(title, 24);
		title.AddThemeColorOverride("font_color", new Color(0.95f, 0.95f, 0.95f));
		_details.AddChild(title);
		if (!string.IsNullOrWhiteSpace(doc.Summary))
		{
			Label summary = new Label { Text = doc.Summary, AutowrapMode = TextServer.AutowrapMode.WordSmart };
			FontSize(summary, 14);
			summary.AddThemeColorOverride("font_color", Grey);
			_details.AddChild(summary);
		}
		for (int i = 0; i < doc.Steps.Length; i++)
		{
			Label step = new Label { Text = $"{i + 1}. {doc.Steps[i]}", AutowrapMode = TextServer.AutowrapMode.WordSmart };
			FontSize(step, 14);
			step.AddThemeColorOverride("font_color", new Color(0.9f, 0.9f, 0.9f));
			_details.AddChild(step);
		}
		if (!string.IsNullOrWhiteSpace(doc.Code))
		{
			_details.AddChild(new Label { Text = "КОД", Uppercase = true });
			PanelContainer codePanel = MakePanel(new Color(0.075f, 0.065f, 0.06f, 0.95f));
			TextEdit codeView = new TextEdit
			{
				Text = doc.Code.TrimEnd(),
				Editable = false,
				SelectingEnabled = true,
				ContextMenuEnabled = true,
				WrapMode = TextEdit.LineWrappingMode.None,
				CustomMinimumSize = new Vector2(0, Mathf.Clamp(doc.Code.Split('\n').Length, 4, 28) * 19),
				SizeFlagsHorizontal = SizeFlags.ExpandFill
			};
			codeView.AddThemeFontSizeOverride("font_size", 12);
			codePanel.AddChild(Padded(codeView, 10));
			_details.AddChild(codePanel);
		}
		foreach (string tip in doc.Tips)
		{
			Label note = new Label { Text = "• " + tip, AutowrapMode = TextServer.AutowrapMode.WordSmart };
			FontSize(note, 12);
			note.AddThemeColorOverride("font_color", Dim);
			_details.AddChild(note);
		}
		_copyButton.Visible = !string.IsNullOrWhiteSpace(doc.Code);
		_templateButton.Visible = doc.Template != null;
		_detailsScroll.ScrollVertical = 0;
	}

	private void CopyCode()
	{
		if (_current == null || string.IsNullOrWhiteSpace(_current.Code))
		{
			return;
		}
		DisplayServer.ClipboardSet(_current.Code);
		_status.Text = Tr("MODS_TUTORIALS_COPIED");
		_status.AddThemeColorOverride("font_color", Good);
	}

	private void CreateStarter()
	{
		if (_current?.Template == null)
		{
			return;
		}
		try
		{
			string folder = Path.Combine(ModLoader.UserModsDirectory, _current.Template);
			if (Directory.Exists(folder))
			{
				_status.Text = string.Format(Tr("MODS_TUTORIALS_EXISTS"), _current.Template);
				_status.AddThemeColorOverride("font_color", Pending);
				return;
			}
			Dictionary<string, string> files = BuildTemplateFiles(_current.Template);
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
			_onChanged?.Invoke();
			_status.Text = string.Format(Tr("MODS_TUTORIALS_CREATED"), _current.Template);
			_status.AddThemeColorOverride("font_color", Good);
		}
		catch (Exception ex)
		{
			_status.Text = Tr("MODS_TUTORIALS_CREATE_ERROR") + ": " + ex.Message;
			_status.AddThemeColorOverride("font_color", new Color(1f, 0.38f, 0.42f));
		}
	}

	private static Dictionary<string, string> BuildTemplateFiles(string template)
	{
		return template switch
		{
			"tutorial_glow_plates" => new Dictionary<string, string>
			{
				["mod.json"] = """
					{
					  "id": "tutorial_glow_plates",
					  "name": { "en": "Tutorial: Glowing Body Plates", "ru": "Туториал: Светящиеся пластины тела" },
					  "version": "1.0.0",
					  "author": "you",
					  "description": { "en": "A small example: a new body part made only with JSON.", "ru": "Маленький пример: новая часть тела только на JSON." },
					  "apiVersion": 1,
					  "gameVersion": "0.7.8.6"
					}
					""",
				["content/lifeform_components/glow_plates.json"] = """
					{
					  "extends": "bd_01",
					  "Name": "TUT_GLOW_PLATES_NAME",
					  "Description": "TUT_GLOW_PLATES_DESC",
					  "EnergyConsumed": 3,
					  "PropertyDefense": 3,
					  "TaxonomyTerm": "Luminoplaca"
					}
					""",
				["translations/strings.json"] = """
					{
					  "en": {
					    "TUT_GLOW_PLATES_NAME": "Glowing Body Plates",
					    "TUT_GLOW_PLATES_DESC": "A new body detail based on vanilla body plates: +3 defense, costs 3 energy."
					  },
					  "ru": {
					    "TUT_GLOW_PLATES_NAME": "Светящиеся пластины тела",
					    "TUT_GLOW_PLATES_DESC": "Новая деталь тела на основе ванильных пластин: +3 к защите, расход 3 энергии."
					  }
					}
					""",
				["README.md"] = "# Glowing Body Plates\n\nOpen the JSON in `content/lifeform_components/glow_plates.json` and edit `PropertyDefense` or `EnergyConsumed`.\nRestart the game after creating/editing content. New body details can be selected in the creature editor once the required skeleton trait is present.\n"
			},
			"tutorial_iron_nut" => new Dictionary<string, string>
			{
				["mod.json"] = """
					{
					  "id": "tutorial_iron_nut",
					  "name": { "en": "Tutorial: Iron Nut", "ru": "Туториал: Железный орех" },
					  "version": "1.0.0",
					  "author": "you",
					  "description": { "en": "A small example: a new fruit/nut for plants.", "ru": "Маленький пример: новый плод-орех для растений." },
					  "apiVersion": 1,
					  "gameVersion": "0.7.8.6"
					}
					""",
				["content/plant_components/iron_nut.json"] = """
					{
					  "extends": "p_fr_01",
					  "Name": "TUT_IRON_NUT_NAME",
					  "Description": "TUT_IRON_NUT_DESC",
					  "NutritionalValue": 8,
					  "EnergyConsumed": 4,
					  "ReproductionRate": 2,
					  "TaxonomyTerm": "Nucifer"
					}
					""",
				["translations/strings.json"] = """
					{
					  "en": {
					    "TUT_IRON_NUT_NAME": "Iron Nut",
					    "TUT_IRON_NUT_DESC": "A new fruit/nut based on vanilla fruit: more nutritious, slightly more expensive to grow."
					  },
					  "ru": {
					    "TUT_IRON_NUT_NAME": "Железный орех",
					    "TUT_IRON_NUT_DESC": "Новый плод-орех на основе ванильного плода: питательнее и немного дороже в выращивании."
					  }
					}
					""",
				["README.md"] = "# Iron Nut\n\nEdit `NutritionalValue`, `EnergyConsumed` or `ReproductionRate` in `content/plant_components/iron_nut.json`.\nThe new fruit keeps the parent/requirement fields from vanilla fruit `p_fr_01` via `extends`.\n"
			},
			"tutorial_blue_organelle" => new Dictionary<string, string>
			{
				["mod.json"] = """
					{
					  "id": "tutorial_blue_organelle",
					  "name": { "en": "Tutorial: Blue Organelle", "ru": "Туториал: Синяя органелла" },
					  "version": "1.0.0",
					  "author": "you",
					  "description": { "en": "A small example: a new cell organelle made with JSON.", "ru": "Маленький пример: новая органелла клетки только на JSON." },
					  "apiVersion": 1,
					  "gameVersion": "0.7.8.6"
					}
					""",
				["content/cell_components/blue_organelle.json"] = """
					{
					  "extends": "cell_01_lysosomes",
					  "Name": "TUT_BLUE_ORGANELLE_NAME",
					  "Description": "TUT_BLUE_ORGANELLE_DESC",
					  "LifeExtra": 12,
					  "Defense": 2,
					  "Speed": 1.2,
					  "ComponentColor": "#55CCFF",
					  "TaxonomyTerm": "Cyanoplastus"
					}
					""",
				["translations/strings.json"] = """
					{
					  "en": {
					    "TUT_BLUE_ORGANELLE_NAME": "Blue Organelle",
					    "TUT_BLUE_ORGANELLE_DESC": "A cyan organelle based on lysosomes: stores more life energy."
					  },
					  "ru": {
					    "TUT_BLUE_ORGANELLE_NAME": "Синяя органелла",
					    "TUT_BLUE_ORGANELLE_DESC": "Голубая органелла на основе лизосом: даёт больше запаса жизненной энергии."
					  }
					}
					""",
				["README.md"] = "# Blue Organelle\n\nOpen `content/cell_components/blue_organelle.json` and change `LifeExtra`, `Defense`, `Speed` or `ComponentColor`.\nThe `extends` line copies the vanilla lysosome and applies only the fields you list.\n"
			},
			"tutorial_trade_rule" => new Dictionary<string, string>
			{
				["mod.json"] = """
					{
					  "id": "tutorial_trade_rule",
					  "name": { "en": "Tutorial: Trade Rule", "ru": "Туториал: Торговое правило" },
					  "version": "1.0.0",
					  "author": "you",
					  "description": { "en": "A small example: a city rule that changes happiness and food.", "ru": "Маленький пример: городское правило, меняющее счастье и еду." },
					  "apiVersion": 1,
					  "gameVersion": "0.7.8.6"
					}
					""",
				["content/rules/trade_rule.json"] = """
					{
					  "Name": "TUT_TRADE_RULE",
					  "RuleType": "CITY_RULE",
					  "RuleGroup": "NONE",
					  "Properties": [
					    { "Property": "CITY_PROPERTY_HAPPINESS", "Calculation": "SUM", "Value": 8.0 },
					    { "Property": "CITY_RESOURCE_FOOD", "Calculation": "PERCENTAGE", "Value": -3.0 }
					  ]
					}
					""",
				["translations/strings.json"] = """
					{
					  "en": { "TUT_TRADE_RULE": "Trade Rule" },
					  "ru": { "TUT_TRADE_RULE": "Торговое правило" }
					}
					""",
				["README.md"] = "# Trade Rule\n\nEdit `Value` in `content/rules/trade_rule.json` to change the effect. The example adds +8 happiness and -3% food.\nThis is a small mechanic made without any C# code. Rules are applied when a city is created/updated.\n"
			},
			_ => throw new InvalidOperationException("Unknown template: " + template)
		};
	}

	private static TutorialDoc[] BuildDocs()
	{
		const string codeJsonOnly = """
			{
			  "id": "my_first_mod",
			  "name": { "en": "My First Mod", "ru": "Мой первый мод" },
			  "version": "1.0.0",
			  "author": "your_name",
			  "description": { "en": "A tiny content mod.", "ru": "Маленький контент-мод." },
			  "apiVersion": 1,
			  "gameVersion": "0.7.8.6"
			}
			""";
		const string codeCSharp = """
			extern alias loader;
			using loader::PlanetaryLife.Modding;

			public class HelloMechanic : Mod
			{
			    public override void OnLoad()
			    {
			        Context.LogInfo("HelloMechanic loaded!");
			    }

			    // Optional: Harmony lets you patch a game method.
			    // var harmony = new HarmonyLib.Harmony("my_mechanic");
			    // harmony.PatchAll(); // patch classes in your assembly
			}
			""";
		const string codePublish = """
			1) Folder: giant_worlds/mod.json + Assemblies/mod dll + content/ + translations/
			2) Zip the whole mod folder (the folder, not its contents).
			3) GitHub -> repo -> Releases -> New release -> upload .zip
			4) In the game: Mods -> Mod shop -> Install.

			Localized name/description in mod.json:
			{
			  "name": { "en": "My Mod", "ru": "Мой мод" },
			  "description": { "en": "Short text", "ru": "Короткий текст" }
			}
			""";

		return new[]
		{
			new TutorialDoc
			{
				Id = "start",
				Kind = "СТАРТ • 5 МИНУТ",
				Title = "Первый мод без DLL",
				Summary = "Самый простой мод — папка с mod.json, JSON-контентом и переводами. Код и компилятор не нужны.",
				Steps = new[]
				{
					"Создай папку в mods (кнопка «Открыть папку модов» внизу). Название папки — латиницей: my_first_mod.",
					"Положи внутрь mod.json из кода ниже. Поля id, version и apiVersion обязательны; name и description можно переводить.",
					"Создай папки content/<тип>/ и translations/. Например, content/lifeform_components/ для части тела.",
					"Вернись в игру, нажми «Сканировать папку» и перезапусти игру: контент подхватится при загрузке ресурсов.",
					"Открой следующий урок и нажми «Создать мод-шаблон» — он сам положит готовый пример в папку модов."
				},
				Code = codeJsonOnly,
				Tips = new[]
				{
					"JSON можно комментировать через //. Ошибки загрузки видны в консоли/логе с именем файла и id.",
					"Не нужно пересобирать игру: просто добавь/измени файл мода и перезапусти её.",
					"Один маленький мод — одна идея. Начни с одной части или одного правила."
				}
			},
			new TutorialDoc
			{
				Id = "body",
				Kind = "JSON • LIFEFORM_COMPONENTS",
				Title = "Новая часть тела: светящиеся пластины",
				Summary = "Копируем ванильные пластины тела через extends и меняем имя, защиту и расход энергии.",
				Steps = new[]
				{
					"Создай файл content/lifeform_components/glow_plates.json. Его имя станет id нового компонента.",
					"extends: \"bd_01\" копирует ванильные пластины тела (модель, иконку и требования).",
					"Переопредели Name и Description — это ключи перевода, а не готовый текст.",
					"Добавь те же ключи в translations/strings.json (en/ru). Игра покажет перевод по языку игрока.",
					"Перезапусти игру. Новый компонент появится в редакторе существ, когда у существа есть нужный скелет (Prerequirement у bd_01)."
				},
				Code = "{\n  \"extends\": \"bd_01\",\n  \"Name\": \"TUT_GLOW_PLATES_NAME\",\n  \"Description\": \"TUT_GLOW_PLATES_DESC\",\n  \"EnergyConsumed\": 3,\n  \"PropertyDefense\": 3,\n  \"TaxonomyTerm\": \"Luminoplaca\"\n}",
				Tips = new[]
				{
					"Хочешь другую форму — укажи MeshModel1 с путём к своей модели .obj или к ванильной.",
					"PropertyAttack, PropertyDefense, PropertySpeed, PropertyLife — маленькие поля, с которых удобно начать баланс.",
					"После нажатия «Создать мод-шаблон» появится папка tutorial_glow_plates — меняй её JSON и перезапускай игру."
				},
				Template = "tutorial_glow_plates"
			},
			new TutorialDoc
			{
				Id = "nut",
				Kind = "JSON • PLANT_COMPONENTS",
				Title = "Новый плод-орех: железный орех",
				Summary = "Немного меняем ванильный плод: больше питательности, другой расход и скорость размножения.",
				Steps = new[]
				{
					"Создай content/plant_components/iron_nut.json.",
					"extends: \"p_fr_01\" берёт ванильный плод вместе с его требованиями и моделью.",
					"Переопредели NutritionalValue, EnergyConsumed и ReproductionRate — это самые понятные для баланса поля.",
					"Добавь TUT_IRON_NUT_NAME и TUT_IRON_NUT_DESC в translations/strings.json.",
					"Перезапусти игру и проверь дерево эволюции растений: новый плод должен появиться рядом с обычными плодами."
				},
				Code = "{\n  \"extends\": \"p_fr_01\",\n  \"Name\": \"TUT_IRON_NUT_NAME\",\n  \"Description\": \"TUT_IRON_NUT_DESC\",\n  \"NutritionalValue\": 8,\n  \"EnergyConsumed\": 4,\n  \"ReproductionRate\": 2,\n  \"TaxonomyTerm\": \"Nucifer\"\n}",
				Tips = new[]
				{
					"extends сохраняет ParentId, Prerequirement, ComponentType и Trait1 — поэтому новый плод остаётся плодом.",
					"NutritionalValue влияет на питательность, EnergyConsumed — на затраты растения, ReproductionRate — на шанс размножения.",
					"Для своего спрайта/модели можно задать Icon, MeshModel — но для первого мода достаточно клона."
				},
				Template = "tutorial_iron_nut"
			},
			new TutorialDoc
			{
				Id = "organelle",
				Kind = "JSON • CELL_COMPONENTS",
				Title = "Новая органелла клетки",
				Summary = "Берём лизосому, перекрашиваем и увеличиваем запас жизненной энергии — всё в одном JSON-файле.",
				Steps = new[]
				{
					"Создай content/cell_components/blue_organelle.json.",
					"extends: \"cell_01_lysosomes\" копирует ванильную лизосому.",
					"Поменяй LifeExtra, Defense, Speed и ComponentColor. Цвет — строка #RRGGBB или массив RGBA.",
					"Добавь переводы TUT_BLUE_ORGANELLE_NAME и TUT_BLUE_ORGANELLE_DESC.",
					"Перезапусти игру: органелла появится в редакторе клетки среди доступных компонентов."
				},
				Code = "{\n  \"extends\": \"cell_01_lysosomes\",\n  \"Name\": \"TUT_BLUE_ORGANELLE_NAME\",\n  \"Description\": \"TUT_BLUE_ORGANELLE_DESC\",\n  \"LifeExtra\": 12,\n  \"Defense\": 2,\n  \"Speed\": 1.2,\n  \"ComponentColor\": \"#55CCFF\",\n  \"TaxonomyTerm\": \"Cyanoplastus\"\n}",
				Tips = new[]
				{
					"Если не уверен в поле — посмотри файл ванильного компонента в content/ игры или пример JsonOnlyExample.",
					"ComponentColor меняет цвет органеллы в редакторе — так сразу видно, что мод работает."
				},
				Template = "tutorial_blue_organelle"
			},
			new TutorialDoc
			{
				Id = "rule",
				Kind = "JSON • RULES",
				Title = "Маленькая механика: городское правило",
				Summary = "Новое правило города без единой строчки C#: +8 счастья и −3% еды.",
				Steps = new[]
				{
					"Создай content/rules/trade_rule.json.",
					"RuleType: CITY_RULE означает городское правило. RuleGroup: NONE — без привязки к политической группе.",
					"В Properties перечисли эффекты: Property — что меняем, Calculation — как (SUM/PERCENTAGE), Value — число.",
					"Добавь ключ TUT_TRADE_RULE в translations/strings.json — это название правила.",
					"Перезапусти игру и проверь городские правила: новое правило должно быть доступно городам."
				},
				Code = "{\n  \"Name\": \"TUT_TRADE_RULE\",\n  \"RuleType\": \"CITY_RULE\",\n  \"RuleGroup\": \"NONE\",\n  \"Properties\": [\n    { \"Property\": \"CITY_PROPERTY_HAPPINESS\", \"Calculation\": \"SUM\", \"Value\": 8.0 },\n    { \"Property\": \"CITY_RESOURCE_FOOD\", \"Calculation\": \"PERCENTAGE\", \"Value\": -3.0 }\n  ]\n}",
				Tips = new[]
				{
					"Это полноценная маленькая механика: плюс к счастью, минус к еде. Подбери значения под свой баланс.",
					"Список доступных свойств города можно подсмотреть в других файлах content/rules у игры и в примерах."
				},
				Template = "tutorial_trade_rule"
			},
			new TutorialDoc
			{
				Id = "code",
				Kind = "C# • МЕХАНИКА",
				Title = "Если JSON не хватает: код мода",
				Summary = "DLL подключается только тогда, когда нужно. Начни с события OnLoad и лога, потом добавляй Harmony-патчи.",
				Steps = new[]
				{
					"Сделай обычный .NET-проект, который ссылается на PlanetaryLifeModLoader.dll (алиас loader).",
					"Унаследуй класс от loader::PlanetaryLife.Modding.Mod. События: OnLoad, OnResourcesLoaded, OnUpdate, OnGameStarted.",
					"Собери DLL и положи её в папку мода. В mod.json добавь \"assemblies\": [ \"MyMod.dll\" ].",
					"Context.LogInfo пишет в лог игры. Для вмешательства в методы игры можно использовать HarmonyLib, как в Giant Worlds.",
					"Не меняй масштабы всей игры на старте: лучше одна маленькая механика — одно новое условие или одна кнопка."
				},
				Code = codeCSharp,
				Tips = new[]
				{
					"Сначала ищи JSON-решение (компонент, правило, технология). Код — только когда нужен новый процесс.",
					"Для Harmony добавь 0Harmony.dll рядом с DLL мода и ссылку на него в своём проекте.",
					"Лоадер предоставляет Context для логов, путей, переводов и конфига: не пиши свои пути в системные папки."
				}
			},
			new TutorialDoc
			{
				Id = "publish",
				Kind = "ПУБЛИКАЦИЯ",
				Title = "Локализация и публикация в магазине",
				Summary = "Название и описание мода теперь можно перевести прямо в mod.json. Архив — один, внутри одна папка мода.",
				Steps = new[]
				{
					"В mod.json замени строки name/description на объекты с языковыми кодами: en, es, fr, de, it, zh, pt, ru, ja.",
					"Если язык не указан, лоадер возьмёт английский вариант, затем первый доступный.",
					"Тексты компонентов клади в translations/strings.json как раньше: { \"en\": { \"KEY\": \"...\" }, \"ru\": { ... } }.",
					"Упакуй папку мода целиком в .zip (в корне архива должна быть папка с mod.json).",
					"Создай GitHub Release в репозитории магазина и прикрепи .zip. После установки через Mods → Mod shop мод появится в списке."
				},
				Code = "{\n  \"name\": { \"en\": \"My Mod\", \"ru\": \"Мой мод\" },\n  \"description\": { \"en\": \"A tiny mod.\", \"ru\": \"Маленький мод.\" }\n}",
				Tips = new[]
				{
					"Версию мода поднимай при каждом релизе: version: \"1.0.0\" → \"1.0.1\".",
					"Перед публикацией проверь запуск без ошибок в консоли: опечатка в JSON не должна ломать игру."
				}
			},
		};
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

	private static void OpenFolder(string path)
	{
		try
		{
			OS.ShellShowInFileManager(path, true);
		}
		catch
		{
			// In a sandboxed/remote desktop opening the file manager may be unavailable; not critical for the tutorial screen.
		}
	}
}
