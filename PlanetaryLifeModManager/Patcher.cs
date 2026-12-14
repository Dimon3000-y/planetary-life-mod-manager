using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using Mono.Cecil;
using Mono.Cecil.Cil;

namespace PlanetaryLifeModManager;

/// <summary>
/// Applies (and reverts) a tiny, reversible IL patch to the game's own PlanetaryLife.dll:
/// four `call` instructions into PlanetaryLifeModLoader.dll.Bootstrap, and a matching entry in
/// PlanetaryLife.deps.json so the game's isolated AssemblyLoadContext resolves our loader next to
/// the game assembly (exactly how the game resolves its own DLL). No game code is shipped; the
/// patch is computed on the user's own file and can be rolled back.
/// </summary>
public static class Patcher
{
	private const string LoaderName = "PlanetaryLifeModLoader";
	private const string LoaderEntry = LoaderName + "/1.0.0";

	public sealed class Result
	{
		public bool Ok;
		public string Message = "";
	}

	public static Result Patch(string dataDir, string loaderDllPath)
	{
		try
		{
			string gameDll = Path.Combine(dataDir, "PlanetaryLife.dll");
			string orig = Path.Combine(dataDir, "PlanetaryLife.dll.orig");
			string deps = Path.Combine(dataDir, "PlanetaryLife.deps.json");
			string depsOrig = Path.Combine(dataDir, "PlanetaryLife.deps.json.orig");
			string loaderDest = Path.Combine(dataDir, "PlanetaryLifeModLoader.dll");

			if (!File.Exists(gameDll))
			{
				return new Result { Message = "PlanetaryLife.dll not found in " + dataDir };
			}
			if (!File.Exists(loaderDllPath))
			{
				return new Result { Message = "PlanetaryLifeModLoader.dll not found next to the manager: " + loaderDllPath };
			}

			// Refuse to patch a copy that already has the old embedded loader: that would load two loaders.
			string checkSource = File.Exists(orig) ? orig : gameDll;
			if (HasEmbeddedLoader(checkSource) || (!File.Exists(orig) && HasEmbeddedLoader(gameDll)))
			{
				return new Result
				{
					Message = "In this game copy the old built-in mod loader is still present. In Steam: Properties -> Installed Files -> Verify integrity of game files. Then delete PlanetaryLife.dll.orig, PlanetaryLife.deps.json.orig and PlanetaryLifeModLoader.dll next to PlanetaryLife.dll, and run patch again."
				};
			}

			if (!File.Exists(orig))
			{
				File.Copy(gameDll, orig);
			}
			if (!File.Exists(depsOrig) && File.Exists(deps))
			{
				File.Copy(deps, depsOrig);
			}

			// Always patch from the pristine backup so the operation is idempotent.
			using (AssemblyDefinition assembly = AssemblyDefinition.ReadAssembly(orig))
			{
				ModuleDefinition module = assembly.MainModule;

				AssemblyNameReference loaderRef = new AssemblyNameReference(LoaderName, new Version(1, 0, 0, 0));
				if (!module.AssemblyReferences.Any(r => r.Name == LoaderName))
				{
					module.AssemblyReferences.Add(loaderRef);
				}
				TypeReference bootstrap = new TypeReference("PlanetaryLife.Modding", "Bootstrap", module, loaderRef);
				AssemblyNameReference godotRef = module.AssemblyReferences.First(r => r.Name == "GodotSharp");
				TypeReference nodeType = new TypeReference("Godot", "Node", module, godotRef);
				TypeReference controlType = new TypeReference("Godot", "Control", module, godotRef);

				MethodReference Call(string name, TypeReference? param = null)
				{
					MethodReference mr = new MethodReference(name, module.TypeSystem.Void, bootstrap);
					if (param != null)
					{
						mr.Parameters.Add(new ParameterDefinition("arg", ParameterAttributes.None, param));
					}
					return mr;
				}

				PatchUniverse(module, nodeType, Call);
				PatchMainMenu(module, controlType, Call);
				PatchMainGame(module, Call);

				string tmp = gameDll + ".tmp";
				assembly.Write(tmp);
				File.Copy(tmp, gameDll, overwrite: true);
				File.Delete(tmp);
			}

			File.Copy(loaderDllPath, loaderDest, overwrite: true);
			PatchDeps(deps);

			return new Result { Ok = true, Message = "Patched " + gameDll };
		}
		catch (Exception ex)
		{
			return new Result { Message = "Patch failed: " + ex };
		}
	}

	public static Result Unpatch(string dataDir)
	{
		try
		{
			string gameDll = Path.Combine(dataDir, "PlanetaryLife.dll");
			string orig = Path.Combine(dataDir, "PlanetaryLife.dll.orig");
			string deps = Path.Combine(dataDir, "PlanetaryLife.deps.json");
			string depsOrig = Path.Combine(dataDir, "PlanetaryLife.deps.json.orig");
			string loaderDest = Path.Combine(dataDir, "PlanetaryLifeModLoader.dll");

			if (!File.Exists(orig))
			{
				return new Result { Message = "No backup (PlanetaryLife.dll.orig) to restore from." };
			}
			File.Copy(orig, gameDll, overwrite: true);
			if (File.Exists(loaderDest))
			{
				File.Delete(loaderDest);
			}
			if (File.Exists(depsOrig))
			{
				File.Copy(depsOrig, deps, overwrite: true);
			}
			return new Result { Ok = true, Message = "Restored the original PlanetaryLife.dll." };
		}
		catch (Exception ex)
		{
			return new Result { Message = "Unpatch failed: " + ex };
		}
	}

	// ------------------------------------------------------------------ method injection

	private static void PatchUniverse(ModuleDefinition module, TypeReference nodeType, Func<string, TypeReference?, MethodReference> call)
	{
		TypeDefinition? universe = module.Types.FirstOrDefault(t => t.Name == "Universe");
		MethodDefinition? ready = universe?.Methods.FirstOrDefault(m => m.Name == "_Ready" && m.Parameters.Count == 0);
		if (ready == null || !ready.HasBody)
		{
			throw new InvalidOperationException("Universe._Ready not found");
		}
		ILProcessor il = ready.Body.GetILProcessor();
		Instruction first = ready.Body.Instructions[0];
		Emit(il, first, il.Create(OpCodes.Ldarg_0), il.Create(OpCodes.Call, call("Initialize", nodeType)));
		Instruction ret = FindRet(ready);
		Emit(il, ret, il.Create(OpCodes.Call, call("OnResourcesLoaded", null)));
	}

	private static void PatchMainMenu(ModuleDefinition module, TypeReference controlType, Func<string, TypeReference?, MethodReference> call)
	{
		TypeDefinition? menu = module.Types.FirstOrDefault(t => t.Name == "MainMenu");
		if (menu == null)
		{
			throw new InvalidOperationException("MainMenu not found");
		}
		MethodDefinition? ready = menu.Methods.FirstOrDefault(m => m.Name == "_Ready" && m.Parameters.Count == 0);
		if (ready == null || !ready.HasBody)
		{
			throw new InvalidOperationException("MainMenu._Ready not found");
		}
		ILProcessor il = ready.Body.GetILProcessor();
		Emit(il, FindRet(ready), il.Create(OpCodes.Ldarg_0), il.Create(OpCodes.Call, call("OnMainMenuReady", controlType)));

		MethodDefinition? startMenu = menu.Methods.FirstOrDefault(m => m.Name == "StartMenu" && m.Parameters.Count == 0);
		if (startMenu == null || !startMenu.HasBody)
		{
			throw new InvalidOperationException("MainMenu.StartMenu not found");
		}
		ILProcessor il2 = startMenu.Body.GetILProcessor();
		Emit(il2, FindRet(startMenu), il2.Create(OpCodes.Call, call("OnReturnedToMenu", null)));
	}

	private static void PatchMainGame(ModuleDefinition module, Func<string, TypeReference?, MethodReference> call)
	{
		TypeDefinition? game = module.Types.FirstOrDefault(t => t.Name == "MainGame");
		MethodDefinition? start = game?.Methods.FirstOrDefault(m => m.Name == "StartGame" && m.Parameters.Count == 0);
		if (start == null || !start.HasBody)
		{
			throw new InvalidOperationException("MainGame.StartGame not found");
		}
		ILProcessor il = start.Body.GetILProcessor();
		Emit(il, FindRet(start), il.Create(OpCodes.Call, call("OnGameStarted", null)));
	}

	/// <summary>Inserts `instructions` (in execution order) immediately before `anchor`.</summary>
	private static void Emit(ILProcessor il, Instruction anchor, params Instruction[] instructions)
	{
		for (int i = 0; i < instructions.Length; i++)
		{
			il.InsertBefore(anchor, instructions[i]);
		}
	}

	private static bool HasEmbeddedLoader(string dllPath)
	{
		try
		{
			using AssemblyDefinition assembly = AssemblyDefinition.ReadAssembly(dllPath);
			return assembly.MainModule.Types.Any(t => t.FullName == "PlanetaryLife.Modding.ModLoader");
		}
		catch
		{
			return false;
		}
	}

	private static Instruction FindRet(MethodDefinition method)
	{
		Instruction? ret = method.Body.Instructions.LastOrDefault(i => i.OpCode == OpCodes.Ret);
		return ret ?? throw new InvalidOperationException(method.FullName + " has no ret");
	}

	private static void PatchDeps(string depsPath)
	{
		string text = File.ReadAllText(depsPath);
		JsonNode? root = JsonNode.Parse(text) ?? throw new InvalidOperationException("deps.json is not valid JSON");
		string rid = (string?)root["runtimeTarget"]?["name"] ?? ".NETCoreApp,Version=v10.0/win-x64";
		JsonObject targets = (root["targets"] as JsonObject) ?? throw new InvalidOperationException("targets missing");
		JsonObject target = (targets[rid] as JsonObject) ?? throw new InvalidOperationException("target RID missing: " + rid);
		if (!target.ContainsKey(LoaderEntry))
		{
			target[LoaderEntry] = new JsonObject { ["runtime"] = new JsonObject { [LoaderName + ".dll"] = new JsonObject() } };
		}
		JsonObject libraries = (root["libraries"] as JsonObject) ?? throw new InvalidOperationException("libraries missing");
		if (!libraries.ContainsKey(LoaderEntry))
		{
			libraries[LoaderEntry] = new JsonObject { ["type"] = "project", ["serviceable"] = false, ["sha512"] = "" };
		}
		File.WriteAllText(depsPath, root.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
	}
}
