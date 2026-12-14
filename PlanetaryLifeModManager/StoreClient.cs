using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net.Http;
using System.Text.Json;

namespace PlanetaryLifeModManager;

public sealed class ReleaseInfo
{
	public string Tag = "";
	public string Name = "";
	public string Notes = "";
	public string AssetName = "";
	public string AssetUrl = "";
	public long AssetSize;
	public string Digest = "";
}

public sealed class StoreClient
{
	private readonly HttpClient _http;

	public StoreClient()
	{
		_http = new HttpClient();
		_http.Timeout = TimeSpan.FromSeconds(60);
		_http.DefaultRequestHeaders.UserAgent.ParseAdd("PlanetaryLifeModManager");
		_http.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
	}

	public List<ReleaseInfo> ListReleases(string repo)
	{
		string url = $"https://api.github.com/repos/{repo}/releases?per_page=30";
		byte[] body = _http.GetByteArrayAsync(url).GetAwaiter().GetResult();
		using JsonDocument doc = JsonDocument.Parse(body);
		var releases = new List<ReleaseInfo>();
		foreach (JsonElement rel in doc.RootElement.EnumerateArray())
		{
			if (rel.TryGetProperty("draft", out JsonElement draft) && draft.GetBoolean())
			{
				continue;
			}
			JsonElement? zip = null;
			foreach (JsonElement asset in rel.GetProperty("assets").EnumerateArray())
			{
				string name = asset.TryGetProperty("name", out JsonElement n) ? n.GetString() ?? "" : "";
				if (name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
				{
					zip = asset;
					break;
				}
			}
			if (zip == null)
			{
				continue;
			}
			releases.Add(new ReleaseInfo
			{
				Tag = rel.TryGetProperty("tag_name", out JsonElement t) ? t.GetString() ?? "" : "",
				Name = rel.TryGetProperty("name", out JsonElement nm) ? nm.GetString() ?? "" : "",
				Notes = rel.TryGetProperty("body", out JsonElement b) ? b.GetString() ?? "" : "",
				AssetName = zip.Value.TryGetProperty("name", out JsonElement an) ? an.GetString() ?? "" : "",
				AssetUrl = zip.Value.TryGetProperty("browser_download_url", out JsonElement u) ? u.GetString() ?? "" : "",
				AssetSize = zip.Value.TryGetProperty("size", out JsonElement s) ? s.GetInt64() : 0,
				Digest = zip.Value.TryGetProperty("digest", out JsonElement d) && d.ValueKind == JsonValueKind.String ? d.GetString() ?? "" : ""
			});
		}
		return releases;
	}

	public ReleaseInfo? FindRelease(List<ReleaseInfo> releases, string tag) =>
		releases.FirstOrDefault(r => string.Equals(r.Tag, tag, StringComparison.OrdinalIgnoreCase));

	public byte[] Download(string url) => _http.GetByteArrayAsync(url).GetAwaiter().GetResult();

	/// <summary>Unpacks a release zip into modsDir/{id}. Returns the installed folder path, or null.</summary>
	public static string? InstallZip(byte[] body, string modsDir)
	{
		using MemoryStream stream = new MemoryStream(body);
		using ZipArchive archive = new ZipArchive(stream, ZipArchiveMode.Read);
		string? manifestEntry = archive.Entries
			.Where(e => e.FullName.EndsWith("mod.json", StringComparison.OrdinalIgnoreCase))
			.OrderBy(e => e.FullName.Length)
			.Select(e => e.FullName)
			.FirstOrDefault();
		if (manifestEntry == null)
		{
			return null;
		}
		string id;
		using (Stream ms = archive.GetEntry(manifestEntry)!.Open())
		{
			using JsonDocument doc = JsonDocument.Parse(ms);
			id = doc.RootElement.TryGetProperty("id", out JsonElement idEl) ? idEl.GetString() ?? "" : "";
		}
		if (string.IsNullOrWhiteSpace(id))
		{
			return null;
		}
		string prefix = manifestEntry.Substring(0, manifestEntry.Length - "mod.json".Length);
		string target = Path.Combine(modsDir, id);
		if (Directory.Exists(target))
		{
			Directory.Delete(target, true);
		}
		Directory.CreateDirectory(target);
		foreach (ZipArchiveEntry entry in archive.Entries)
		{
			if (string.IsNullOrEmpty(entry.Name) || !entry.FullName.StartsWith(prefix, StringComparison.Ordinal))
			{
				continue;
			}
			string relative = entry.FullName.Substring(prefix.Length);
			if (relative.Contains("..", StringComparison.Ordinal) || Path.IsPathRooted(relative))
			{
				continue;
			}
			string destination = Path.Combine(target, relative.Replace('/', Path.DirectorySeparatorChar));
			Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
			entry.ExtractToFile(destination, overwrite: true);
		}
		return target;
	}
}
