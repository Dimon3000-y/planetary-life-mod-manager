using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Json;
using Godot;

namespace PlanetaryLife.Modding.Ui;

/// <summary>
/// "Mod shop" screen: lists releases of a GitHub repository and installs a release's .zip asset
/// into the mods folder, then hot-loads it through ModLoader.Rescan().
/// The repository is configured by the user (owner/name) and stored in user://mods/modloader.cfg.
/// </summary>
public partial class ModStore : Control
{
	private const string DefaultRepo = "Dimon3000-y/planetary-life-mods";

	private enum Mode
	{
		None,
		FetchList,
		Download
	}

	private static readonly Color Mint = new Color("a6fcdb");
	private static readonly Color Grey = new Color(0.72f, 0.72f, 0.72f);
	private static readonly Color Bad = new Color(1f, 0.38f, 0.42f);
	private static readonly Color Pending = new Color(1f, 0.8f, 0.35f);
	private static readonly Color Good = new Color(0.65f, 0.99f, 0.86f);

	private LineEdit _repoEdit = null!;
	private Label _status = null!;
	private VBoxContainer _list = null!;
	private HttpRequest _http = null!;
	private Mode _mode;
	private string _pendingTag = "";
	private string _pendingDigest = "";
	private Action? _onChanged;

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

		Label title = new Label { Text = "MODS_STORE", Uppercase = true };
		title.AddThemeFontSizeOverride("font_size", 30);
		title.AddThemeColorOverride("font_color", new Color("ff0000"));
		root.AddChild(title);
		root.AddChild(new ColorRect { Color = new Color(0.706f, 0.125f, 0.165f, 0.9f), CustomMinimumSize = new Vector2(0, 2), MouseFilter = MouseFilterEnum.Ignore });

		HBoxContainer row = new HBoxContainer();
		row.AddThemeConstantOverride("separation", 10);
		root.AddChild(row);
		Label hint = new Label { Text = "MODS_STORE_REPO", VerticalAlignment = VerticalAlignment.Center };
		hint.AddThemeFontSizeOverride("font_size", 14);
		hint.AddThemeColorOverride("font_color", Mint);
		row.AddChild(hint);
		_repoEdit = new LineEdit { PlaceholderText = DefaultRepo, SizeFlagsHorizontal = SizeFlags.ExpandFill };
		_repoEdit.TextSubmitted += _ => OnSaveRepo();
		row.AddChild(_repoEdit);
		Button save = new Button { Text = "MODS_STORE_SAVE", CustomMinimumSize = new Vector2(90, 0) };
		save.Pressed += OnSaveRepo;
		row.AddChild(save);
		Button refresh = new Button { Text = "MODS_STORE_REFRESH", CustomMinimumSize = new Vector2(110, 0) };
		refresh.Pressed += () => FetchList();
		row.AddChild(refresh);

		_status = new Label { AutowrapMode = TextServer.AutowrapMode.WordSmart };
		_status.AddThemeFontSizeOverride("font_size", 13);
		_status.AddThemeColorOverride("font_color", Grey);
		root.AddChild(_status);

		ScrollContainer scroll = new ScrollContainer { SizeFlagsVertical = SizeFlags.ExpandFill, HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
		root.AddChild(scroll);
		_list = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
		_list.AddThemeConstantOverride("separation", 10);
		scroll.AddChild(_list);

		Button close = new Button { Text = "UI_BACK", CustomMinimumSize = new Vector2(160, 40) };
		close.Pressed += Close;
		root.AddChild(close);

		_http = new HttpRequest { Timeout = 20, MaxRedirects = 10 };
		AddChild(_http);
		_http.RequestCompleted += OnRequestCompleted;

		_repoEdit.Text = StoreConfigRepo;
	}

	public void Open()
	{
		Visible = true;
		_repoEdit.Text = StoreConfigRepo;
		if (!string.IsNullOrWhiteSpace(StoreConfigRepo))
		{
			FetchList();
		}
		else
		{
			SetStatus("MODS_STORE_EMPTY", Grey);
		}
		_repoEdit.GrabFocus();
	}

	public void Close()
	{
		Visible = false;
		_onChanged?.Invoke();
	}

	public override void _Input(InputEvent @event)
	{
		if (Visible && @event.IsActionPressed("ui_cancel"))
		{
			Close();
			GetViewport().SetInputAsHandled();
		}
	}

	// ------------------------------------------------------------------ settings

	private static string StoreConfigRepo
	{
		get
		{
			ConfigFile config = new ConfigFile();
			if (config.Load("user://mods/modloader.cfg") == Error.Ok)
			{
				string repo = (string)config.GetValue("store", "repo", "");
				if (!string.IsNullOrWhiteSpace(repo))
				{
					return repo;
				}
			}
			return DefaultRepo;
		}
	}

	private void OnSaveRepo()
	{
		string repo = _repoEdit.Text.Trim();
		if (repo.StartsWith("https://github.com/", StringComparison.OrdinalIgnoreCase))
		{
			repo = repo.Substring("https://github.com/".Length).TrimEnd('/');
		}
		if (!IsValidRepo(repo))
		{
			SetStatus("MODS_STORE_BAD_REPO", Bad);
			return;
		}
		ConfigFile config = new ConfigFile();
		config.Load("user://mods/modloader.cfg");
		config.SetValue("store", "repo", repo);
		config.Save("user://mods/modloader.cfg");
		_repoEdit.Text = repo;
		FetchList();
	}

	private static bool IsValidRepo(string repo)
	{
		string[] parts = repo.Split('/');
		return parts.Length == 2 && parts.All(p => p.Length > 0 && p.IndexOfAny(new[] { ' ', '\\', '?' }) < 0);
	}

	// ------------------------------------------------------------------ GitHub

	private void FetchList()
	{
		string repo = _repoEdit.Text.Trim();
		if (!IsValidRepo(repo))
		{
			SetStatus("MODS_STORE_BAD_REPO", Bad);
			return;
		}
		if (_mode != Mode.None)
		{
			return;
		}
		Mode previous = _mode;
		_mode = Mode.FetchList;
		ClearList();
		SetStatus("MODS_STORE_LOADING", Pending);
		string url = $"https://api.github.com/repos/{repo}/releases?per_page=30";
		Error error = _http.Request(url, new[]
		{
			"User-Agent: PlanetaryLife-ModStore",
			"Accept: application/vnd.github+json"
		});
		if (error != Error.Ok)
		{
			_mode = previous;
			SetStatusText(Tr("MODS_STORE_ERROR") + ": " + error, Bad);
		}
	}

	private void OnRequestCompleted(long result, long responseCode, string[] headers, byte[] body)
	{
		Mode mode = _mode;
		_mode = Mode.None;
		if (result != (long)HttpRequest.Result.Success)
		{
			SetStatusText(Tr("MODS_STORE_ERROR") + ": HTTPRequest result " + result, Bad);
			return;
		}
		if (responseCode == 403)
		{
			SetStatus("MODS_STORE_RATE_LIMIT", Bad);
			return;
		}
		if (responseCode == 404)
		{
			SetStatus("MODS_STORE_NOT_FOUND", Bad);
			return;
		}
		if (responseCode != 200)
		{
			SetStatusText(Tr("MODS_STORE_ERROR") + ": HTTP " + responseCode, Bad);
			return;
		}
		if (mode == Mode.Download)
		{
			FinishDownload(body);
			return;
		}
		FillReleases(body);
	}

	private void FillReleases(byte[] body)
	{
		ClearList();
		try
		{
			using JsonDocument document = JsonDocument.Parse(body);
			int count = 0;
			foreach (JsonElement release in document.RootElement.EnumerateArray())
			{
				if (release.TryGetProperty("draft", out JsonElement draft) && draft.GetBoolean())
				{
					continue;
				}
				JsonElement? asset = null;
				foreach (JsonElement candidate in release.GetProperty("assets").EnumerateArray())
				{
					string name = candidate.TryGetProperty("name", out JsonElement n) ? n.GetString() ?? "" : "";
					if (name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
					{
						asset = candidate;
						break;
					}
				}
				if (asset == null)
				{
					continue;
				}
				AddReleaseRow(release, asset.Value);
				count++;
			}
			if (count == 0)
			{
				SetStatus("MODS_STORE_NO_RELEASES", Pending);
			}
			else
			{
				SetStatusText(string.Format(Tr("MODS_STORE_FOUND"), count), Good);
			}
		}
		catch (Exception exception)
		{
			SetStatusText(Tr("MODS_STORE_ERROR") + ": " + exception.Message, Bad);
		}
	}

	private void AddReleaseRow(JsonElement release, JsonElement asset)
	{
		string name = release.TryGetProperty("name", out JsonElement n) ? n.GetString() ?? "" : "";
		string tag = release.TryGetProperty("tag_name", out JsonElement t) ? t.GetString() ?? "" : "";
		string notes = release.TryGetProperty("body", out JsonElement b) ? b.GetString() ?? "" : "";
		string url = asset.TryGetProperty("browser_download_url", out JsonElement u) ? u.GetString() ?? "" : "";
		long size = asset.TryGetProperty("size", out JsonElement s) ? s.GetInt64() : 0;
		string digest = asset.TryGetProperty("digest", out JsonElement d) && d.ValueKind == JsonValueKind.String ? d.GetString() ?? "" : "";
		if (string.IsNullOrWhiteSpace(name))
		{
			name = tag;
		}

		PanelContainer panel = new PanelContainer();
		StyleBoxFlat style = new StyleBoxFlat { BgColor = new Color(0.196f, 0.169f, 0.157f, 0.85f), CornerRadiusTopLeft = 5, CornerRadiusTopRight = 5, CornerRadiusBottomLeft = 5, CornerRadiusBottomRight = 5 };
		panel.AddThemeStyleboxOverride("panel", style);
		_list.AddChild(panel);

		VBoxContainer box = new VBoxContainer();
		box.AddThemeConstantOverride("separation", 6);
		panel.AddChild(Padded(box, 12));

		HBoxContainer head = new HBoxContainer();
		head.AddThemeConstantOverride("separation", 10);
		box.AddChild(head);
		Label title = new Label { Text = name, SizeFlagsHorizontal = SizeFlags.ExpandFill, ClipText = true, TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis };
		title.AddThemeFontSizeOverride("font_size", 17);
		title.AddThemeColorOverride("font_color", new Color(0.95f, 0.95f, 0.95f));
		head.AddChild(title);
		Label version = new Label { Text = tag, VerticalAlignment = VerticalAlignment.Center };
		version.AddThemeFontSizeOverride("font_size", 12);
		version.AddThemeColorOverride("font_color", Mint);
		head.AddChild(version);

		if (!string.IsNullOrWhiteSpace(notes))
		{
			string shortNotes = notes.Trim();
			if (shortNotes.Length > 400)
			{
				shortNotes = shortNotes.Substring(0, 400) + "…";
			}
			Label notesLabel = new Label { Text = shortNotes, AutowrapMode = TextServer.AutowrapMode.WordSmart };
			notesLabel.AddThemeFontSizeOverride("font_size", 12);
			notesLabel.AddThemeColorOverride("font_color", Grey);
			box.AddChild(notesLabel);
		}

		HBoxContainer footer = new HBoxContainer();
		footer.AddThemeConstantOverride("separation", 10);
		box.AddChild(footer);
		Label sizeLabel = new Label { Text = FormatSize(size), VerticalAlignment = VerticalAlignment.Center, SizeFlagsHorizontal = SizeFlags.ExpandFill };
		sizeLabel.AddThemeFontSizeOverride("font_size", 12);
		sizeLabel.AddThemeColorOverride("font_color", Grey);
		footer.AddChild(sizeLabel);
		Button install = new Button { Text = "MODS_STORE_INSTALL", CustomMinimumSize = new Vector2(130, 34) };
		install.Pressed += () => Download(url, tag, digest);
		footer.AddChild(install);
	}

	private static string FormatSize(long bytes)
	{
		if (bytes <= 0)
		{
			return "";
		}
		if (bytes < 1024 * 1024)
		{
			return (bytes / 1024) + " KB";
		}
		return (bytes / (1024 * 1024)) + " MB";
	}

	// ------------------------------------------------------------------ install

	private void Download(string url, string tag, string digest)
	{
		if (_mode != Mode.None)
		{
			return;
		}
		if (string.IsNullOrWhiteSpace(url))
		{
			SetStatus("MODS_STORE_ERROR", Bad);
			return;
		}
		_pendingTag = tag;
		_pendingDigest = digest;
		_mode = Mode.Download;
		SetStatusText(Tr("MODS_STORE_DOWNLOADING") + " " + tag, Pending);
		Error error = _http.Request(url, new[] { "User-Agent: PlanetaryLife-ModStore" });
		if (error != Error.Ok)
		{
			_mode = Mode.None;
			SetStatusText(Tr("MODS_STORE_ERROR") + ": " + error, Bad);
		}
	}

	private void FinishDownload(byte[] body)
	{
		try
		{
			if (!string.IsNullOrWhiteSpace(_pendingDigest))
			{
				string expected = _pendingDigest.StartsWith("sha256:", StringComparison.OrdinalIgnoreCase) ? _pendingDigest.Substring(7) : _pendingDigest;
				string actual = Convert.ToHexString(SHA256.HashData(body)).ToLowerInvariant();
				if (!string.Equals(actual, expected, StringComparison.OrdinalIgnoreCase))
				{
					SetStatus("MODS_STORE_BAD_HASH", Bad);
					return;
				}
			}
			SetStatus("MODS_STORE_INSTALLING", Pending);
			string id = InstallZip(body, _pendingTag);
			if (string.IsNullOrWhiteSpace(id))
			{
				SetStatus("MODS_STORE_BAD_ZIP", Bad);
				return;
			}
			ModLoader.Rescan();
			SetStatusText(string.Format(Tr("MODS_STORE_DONE"), id), Good);
			_onChanged?.Invoke();
		}
		catch (Exception exception)
		{
			SetStatusText(Tr("MODS_STORE_ERROR") + ": " + exception.Message, Bad);
		}
	}

	/// <summary>Unpacks a release zip into user://mods/{id}. Returns the mod id or an empty string.</summary>
	private static string InstallZip(byte[] body, string tag)
	{
		string tempPath = ProjectSettings.GlobalizePath("user://mods/_store/") + Sanitize(tag) + ".zip";
		Directory.CreateDirectory(Path.GetDirectoryName(tempPath)!);
		File.WriteAllBytes(tempPath, body);

		ZipReader zip = new ZipReader();
		try
		{
			if (zip.Open(tempPath) != Error.Ok)
			{
				return "";
			}
			string[] files = zip.GetFiles();
			string? manifestEntry = files
				.Where(f => f.EndsWith("mod.json", StringComparison.OrdinalIgnoreCase))
				.OrderBy(f => f.Length)
				.FirstOrDefault();
			if (manifestEntry == null)
			{
				return "";
			}
			string prefix = manifestEntry.Substring(0, manifestEntry.Length - "mod.json".Length);
			byte[] manifestBytes = zip.ReadFile(manifestEntry);
			if (!ModManifest.TryParse(System.Text.Encoding.UTF8.GetString(manifestBytes), out ModManifest? manifest, out _) || manifest == null)
			{
				return "";
			}
			string target = Path.Combine(ModLoader.UserModsDirectory, Sanitize(manifest.Id));
			if (Directory.Exists(target))
			{
				Directory.Delete(target, true);
			}
			Directory.CreateDirectory(target);
			foreach (string entry in files)
			{
				if (entry.EndsWith("/") || !entry.StartsWith(prefix, StringComparison.Ordinal))
				{
					continue;
				}
				string relative = entry.Substring(prefix.Length);
				if (relative.Length == 0 || relative.Contains("..", StringComparison.Ordinal) || Path.IsPathRooted(relative))
				{
					continue;
				}
				string destination = Path.Combine(target, relative.Replace('/', Path.DirectorySeparatorChar));
				Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
				File.WriteAllBytes(destination, zip.ReadFile(entry));
			}
			return manifest.Id;
		}
		finally
		{
			zip.Close();
			try
			{
				File.Delete(tempPath);
			}
			catch
			{
				// ignored: a locked temp file is harmless
			}
		}
	}

	private static string Sanitize(string value)
	{
		char[] invalid = Path.GetInvalidFileNameChars();
		string result = new string(value.Select(c => invalid.Contains(c) || c == '/' || c == '\\' ? '_' : c).ToArray()).Trim();
		return result.Length == 0 ? "mod" : result;
	}

	// ------------------------------------------------------------------ helpers

	private void SetStatus(string key, Color color)
	{
		SetStatusText(Tr(key), color);
	}

	private void SetStatusText(string text, Color color)
	{
		_status.Text = text;
		_status.AddThemeColorOverride("font_color", color);
	}

	private void ClearList()
	{
		foreach (Node child in _list.GetChildren())
		{
			child.QueueFree();
		}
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
}
