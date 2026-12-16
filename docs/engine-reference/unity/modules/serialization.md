# Unity 6.3 — Save & Serialization Module Reference

**Last verified:** 2026-11-27
**Engine target:** Unity 6.0–6.3 LTS (`6000.x`, .NET Standard 2.1 / C# 9)

---

## Overview

Unity runtime save and serialization options:
- **`JsonUtility`** (RECOMMENDED for simple DTOs): Fast engine-native serializer bound to `[Serializable]` structs/classes with fixed schemas and zero polymorphic type execution.
- **`System.Text.Json.JsonSerializer`** (RECOMMENDED for nested dictionaries/polymorphic DTOs with explicit `[JsonDerivedType]`): Safe, high-performance .NET serializer.
- **Newtonsoft `Json.NET` (`com.unity.nuget.newtonsoft-json`)**: Safe ONLY with `TypeNameHandling.None` (default). Never enable `TypeNameHandling.All`, `Auto`, or `Objects` on untrusted save data.
- **`ScriptableObject`**: Authoring-time read-only game config assets — never mutate as a runtime player save store in shipping builds.
- **`PlayerPrefs`**: Non-sensitive local preferences (audio volume, display settings) — never store currencies, progression, or credentials here.

**Forbidden / Unsafe Serializers (RCE Risk):**
- **`BinaryFormatter`**, **`SoapFormatter`**, **`NetDataContractSerializer`**, **`LosFormatter`**: Arbitrary code execution via gadget chains on untrusted bytes — prohibited in all runtime save/network paths.

---

## Safe Save File Pattern (`Application.persistentDataPath`)

Store these golden saves separately. `ags check save-compat` checks integer `save_version` fields and adjacent migrator names in source or tests. Run the C# test below to verify the migration and reload.

`tests/fixtures/saves/v1.json`
```json
{"save_version":1,"player_health":73,"gold":9,"energy":37}
```

`tests/fixtures/saves/v2.json`
```json
{"save_version":2,"player_health":73,"gold":9,"stamina_max":37}
```

This example uses `com.unity.nuget.newtonsoft-json` to check the JSON field types before populating the DTO. Construct `new SafeSaveStorage(Application.persistentDataPath)` on the main thread. Use one writer per slot on platforms supporting `File.Replace`.

```csharp
using System;
using System.IO;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

[Serializable]
public sealed class SaveSlotDto
{
    public int save_version = 2;
    public int player_health = 100;
    public int gold = 0;
    public int stamina_max;
}

public sealed class SafeSaveStorage
{
    private const int MaxSaveBytes = 4 * 1024 * 1024; // 4 MB cap
    private readonly string root;
    public SafeSaveStorage(string directory) => root = Path.GetFullPath(directory);

    public string ResolveSafeSlotPath(string slotId)
    {
        // Strip path separators to prevent directory traversal outside persistentDataPath
        string safeName = Path.GetFileName(slotId ?? string.Empty);
        if (string.IsNullOrWhiteSpace(safeName) || safeName != slotId || safeName.Contains(".."))
            throw new ArgumentException("Invalid save slot identifier.");

        string full = Path.GetFullPath(Path.Combine(root, $"{safeName}.sav.json"));
        if (!full.StartsWith(root, StringComparison.OrdinalIgnoreCase))
            throw new UnauthorizedAccessException("Save path escaped persistentDataPath.");
        return full;
    }

    private static int Number(JObject data, string key)
    {
        JToken value = data[key];
        if (value?.Type != JTokenType.Integer || !int.TryParse(value.ToString(), out int n))
            throw new InvalidDataException(key);
        return n;
    }

    private static JObject migrate_v1_to_v2(JObject old)
    {
        var next = (JObject)old.DeepClone();
        next["stamina_max"] = Number(old, "energy");
        next.Remove("energy");
        next["save_version"] = 2;
        return next;
    }

    public static SaveSlotDto ReadFile(string path)
    {
        if (new FileInfo(path).Length > MaxSaveBytes)
            throw new InvalidDataException("Save exceeds size ceiling.");
        JObject data = JObject.Parse(File.ReadAllText(path, Encoding.UTF8));
        if (Number(data, "save_version") == 1) data = migrate_v1_to_v2(data);
        if (Number(data, "save_version") != 2) throw new NotSupportedException("Unsupported save version.");

        // Clamp gameplay bounds after deserialization
        return new SaveSlotDto {
            player_health = Math.Clamp(Number(data, "player_health"), 0, 9999),
            gold = Math.Max(0, Number(data, "gold")),
            stamina_max = Math.Clamp(Number(data, "stamina_max"), 0, 9999)
        };
    }

    public SaveSlotDto LoadValidated(string slotId)
    {
        string path = ResolveSafeSlotPath(slotId);
        try { return ReadFile(path); }
        catch (Exception e) when (File.Exists(path + ".bak") &&
             (e is IOException || e is JsonException || e is InvalidDataException))
        { return ReadFile(path + ".bak"); }
    }

    public void Write(string slotId, SaveSlotDto dto)
    {
        if (dto.save_version != 2) throw new InvalidDataException("Expected v2.");
        string path = ResolveSafeSlotPath(slotId), tmp = path + ".tmp";
        byte[] bytes = Encoding.UTF8.GetBytes(JsonConvert.SerializeObject(dto));
        using (var file = File.Create(tmp)) {
            file.Write(bytes, 0, bytes.Length);
            file.Flush(true);
        }
        ReadFile(tmp);
        if (File.Exists(path)) {
            ReadFile(path); // Never rotate a corrupt primary over a valid backup.
            File.Replace(tmp, path, path + ".bak");
        } else File.Move(tmp, path);
    }
}
```

Call `SaveTest.Check` with `tests/fixtures/saves` and an empty scratch directory. File errors fail the test. The last load simulates a lost primary after a backup was made.

```csharp
public static class SaveTest
{
    public static void Check(string fixtures, string scratch)
    {
        var store = new SafeSaveStorage(scratch);
        var expected = JObject.Parse(File.ReadAllText(Path.Combine(fixtures, "v2.json")));
        store.Write("test", SafeSaveStorage.ReadFile(Path.Combine(fixtures, "v1.json")));
        string path = store.ResolveSafeSlotPath("test");
        if (!JToken.DeepEquals(JObject.Parse(File.ReadAllText(path)), expected))
            throw new Exception("Migration changed the save.");
        var loaded = store.LoadValidated("test");
        if (!JToken.DeepEquals(JObject.FromObject(loaded), expected)) throw new Exception("Reload failed.");
        store.Write("test", loaded);
        File.Delete(path);
        if (!JToken.DeepEquals(JObject.FromObject(store.LoadValidated("test")), expected))
            throw new Exception("Backup recovery failed.");
    }
}
```

---

## Security Audit Floor Patterns (`ags-diagnose security`)

Scan `Assets/**/*.cs` for these sourced serialization and file I/O entrypoints:
- **Unity & JSON Serializers**: `JsonUtility`, `FromJson`, `FromJsonOverwrite`, `JsonSerializer`, `JsonConvert`, `TypeNameHandling`, `PlayerPrefs`
- **Unsafe .NET Deserializers (CRITICAL if reachable)**: `BinaryFormatter`, `SoapFormatter`, `NetDataContractSerializer`, `XmlSerializer`, `Assembly.Load`, `Activator.CreateInstance`
- **File & Path I/O**: `Application.persistentDataPath`, `Application.streamingAssetsPath`, `File.ReadAllText`, `File.ReadAllBytes`, `File.WriteAllText`, `File.Open`, `FileStream`, `StreamReader`, `BinaryReader`

### Mandatory Security Checks
1. **No polymorphic type resolution**: Reject `BinaryFormatter` and `TypeNameHandling != TypeNameHandling.None`.
2. **Path traversal guard**: Any player-entered profile or slot name passed to `Path.Combine` with `Application.persistentDataPath` MUST sanitize via `Path.GetFileName` and verify `Path.GetFullPath` stays inside the save root.
3. **Size & bounds validation**: Enforce maximum file byte length before reading into memory, validate `save_version`, and clamp loaded numeric stats to legal GDD bounds.
4. **Interrupted writes**: Ignore `.tmp` on startup. Report recovery to the player and preserve unreadable originals. Use the platform save API where `File.Replace` is unavailable.

---

## Sources
- https://docs.unity3d.com/6000.0/Documentation/Manual/script-serialization.html
- https://docs.unity3d.com/6000.0/Documentation/ScriptReference/JsonUtility.html
- https://docs.unity3d.com/6000.0/Documentation/ScriptReference/Application-persistentDataPath.html
- https://docs.unity3d.com/Packages/com.unity.nuget.newtonsoft-json@3.2/manual/index.html
- https://learn.microsoft.com/en-us/dotnet/api/system.io.file.replace
- https://learn.microsoft.com/en-us/dotnet/standard/serialization/binaryformatter-security-guide
